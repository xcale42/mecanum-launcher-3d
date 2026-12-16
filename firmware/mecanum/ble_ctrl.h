#pragma once

/**
 * @file    ble_ctrl.h
 * @brief   BLE Nordic UART Service server (0xCC binary stream, 0xCD calibration,
 *          generic UART text commands, and 0xBB/0xBC status & calibration telemetry).
 *          Runs independently of Wi-Fi/MQTT so BLE works standalone or alongside MQTT.
 */

#include "config.h"
#include "robot_state.h"
#include "calibration.h"
#include "command_parser.h"

#if ENABLE_BLE

#include <BLEDevice.h>
#include <BLEServer.h>
#include <BLEUtils.h>
#include <BLE2902.h>
#include <string.h>

BLEServer*         pServer = nullptr;
BLECharacteristic* pTxChar = nullptr;
BLE2902*           pTx2902 = nullptr;

inline void sendCalibNotifyPacket() {
  if (pTxChar == nullptr) return;
  WheelCalib cal;
  portENTER_CRITICAL(&stateMux);
  cal = sharedCalib;
  portEXIT_CRITICAL(&stateMux);

  uint8_t flags = (calibSavedInFlash.load() ? 0x01 : 0) |
                  (calibJustSavedAck.exchange(false) ? 0x02 : 0);
  uint8_t pkt[10] = {
    PKT_CALIB_INFO, flags,
    cal.gainPct[0], cal.gainPct[1], cal.gainPct[2], cal.gainPct[3],
    cal.minPwm[0],  cal.minPwm[1],  cal.minPwm[2],  cal.minPwm[3]
  };
  pTxChar->setValue(pkt, sizeof(pkt));
  pTxChar->notify();
}

// ============================================================================
// BLE Callbacks (Core 0)
// ============================================================================

class ServerCallbacks : public BLEServerCallbacks {
  void onConnect(BLEServer* server) override {
    (void)server;
    deviceConnected.store(true);
    needMotorPinReclaim.store(true);
    Serial.println("[BLE] Connected!");
  }

  void onDisconnect(BLEServer* server) override {
    (void)server;
    deviceConnected.store(false);
    if (pTx2902 != nullptr) {
      pTx2902->setNotifications(false);
    }

    portENTER_CRITICAL(&stateMux);
    binEdge.valid = false;
    portEXIT_CRITICAL(&stateMux);

    // Stop ONLY BLE-owned controls; preserve active MQTT defense & HTTP controls
    clearSourceState(CmdSource::BLE_BIN);
    clearSourceState(CmdSource::BLE_TEXT);

    Serial.println("[BLE] Disconnected!");
    needRestartAdv.store(true);
  }
};

class CommandCallbacks : public BLECharacteristicCallbacks {
  void onWrite(BLECharacteristic* pCharacteristic) override {
    const uint8_t* data = pCharacteristic->getData();
    size_t         len  = pCharacteristic->getLength();
    if (data == nullptr || len == 0) return;

    // 5-byte binary control frame from Web BLE controller (0xCC cannot collide with ASCII)
    if (len == 5 && data[0] == PKT_CONTROL) {
      applyBinaryControl(
        static_cast<int8_t>(data[1]),
        static_cast<int8_t>(data[2]),
        static_cast<int8_t>(data[3]),
        data[4],
        millis()
      );
      return;
    }

    // 10-byte (or 2-byte GET) binary 4-wheel calibration frame (0xCD cannot collide with ASCII)
    if (data[0] == PKT_CALIB_SET && (len == 10 || (len == 2 && data[1] == 3))) {
      applyBinaryCalib(data[1], (len == 10) ? &data[2] : nullptr, (len == 10) ? &data[6] : nullptr);
      return;
    }

    // Generic BLE UART text command (no heartbeat or binary verification required)
    char   buf[48];
    size_t copyLen = (len < sizeof(buf) - 1) ? len : (sizeof(buf) - 1);
    memcpy(buf, data, copyLen);
    buf[copyLen] = '\0';

    bool ok = executeTextCommand(buf, CmdSource::BLE_TEXT);
    printCleanState("BLE TEXT", nullptr, buf, ok);
  }
};

// ============================================================================
// BLE Telemetry & Advertising Task (Core 0)
// ============================================================================

inline void bleMonitorTask(void* pvParameters) {
  (void)pvParameters;
  uint32_t lastSendMs           = 0;
  bool     prevNotifySubscribed = false;
  uint8_t  lastSentStateFlags   = 0xFF;

  for (;;) {
    if (needRestartAdv.exchange(false)) {
      vTaskDelay(pdMS_TO_TICKS(ADV_RESTART_DELAY));
      if (!deviceConnected.load()) {
        BLEDevice::startAdvertising();
      }
    }

    uint32_t now       = millis();
    bool     connected = deviceConnected.load();

    // Snapshot actuator flags for real-time two-way BLE status sync
    bool fireNow = false, defendNow = false;
    portENTER_CRITICAL(&stateMux);
    fireNow   = sharedState.fireOn;
    defendNow = sharedState.isDefendOn();
    portEXIT_CRITICAL(&stateMux);

    // Send 2-byte status packet once client has enabled CCCD via BLE2902
    bool notifySubscribed = connected && (pTx2902 != nullptr) && pTx2902->getNotifications();
    bool justSubscribed   = notifySubscribed && !prevNotifySubscribed;
    prevNotifySubscribed  = notifySubscribed;

    uint8_t stateFlags = (wifiConnected.load() ? 0x01 : 0) |
                         (mqttConnected.load() ? 0x02 : 0) |
                         (defendNow ? 0x04 : 0) |
                         (fireNow   ? 0x08 : 0) |
                         (estopActive.load() ? 0x10 : 0);
    bool stateChanged = notifySubscribed && (stateFlags != lastSentStateFlags);

    bool sentStatus = false;
    if (!notifySubscribed) {
      lastSentStateFlags = 0xFF;
    } else if (justSubscribed || stateChanged || (now - lastSendMs >= STATUS_NOTIFY_MS)) {
      lastSendMs         = now;
      lastSentStateFlags = stateFlags;

      if (pTxChar != nullptr) {
        uint8_t pkt[2] = { PKT_STATUS, stateFlags };
        pTxChar->setValue(pkt, 2);
        pTxChar->notify();
        sentStatus = true;
      }
    }

    // Sync 4-wheel calibration snapshot to Web BLE client on subscribe or after Flash save/reset/get
    if (notifySubscribed && (justSubscribed || needCalibNotify.exchange(false))) {
      if (sentStatus) {
        vTaskDelay(pdMS_TO_TICKS(30));
      }
      sendCalibNotifyPacket();
    }

    vTaskDelay(pdMS_TO_TICKS(100));
  }
}

inline void initBLE() {
  BLEDevice::init(DEVICE_NAME);
  pServer = BLEDevice::createServer();
  pServer->setCallbacks(new ServerCallbacks());

  BLEService* pService = pServer->createService(SERVICE_UUID);

  BLECharacteristic* pRxChar = pService->createCharacteristic(
    CHAR_RX_UUID,
    BLECharacteristic::PROPERTY_WRITE | BLECharacteristic::PROPERTY_WRITE_NR
  );
  pRxChar->setCallbacks(new CommandCallbacks());

  pTxChar = pService->createCharacteristic(
    CHAR_TX_UUID,
    BLECharacteristic::PROPERTY_NOTIFY
  );
  pTx2902 = new BLE2902();
  pTxChar->addDescriptor(pTx2902);

  pService->start();

  BLEAdvertising* pAdvertising = BLEDevice::getAdvertising();
  pAdvertising->addServiceUUID(SERVICE_UUID);
  pAdvertising->setScanResponse(true);
  pAdvertising->setMinPreferred(0x06); // 7.5 ms preferred min connection interval
  pAdvertising->setMaxPreferred(0x12); // 22.5 ms preferred max connection interval
  BLEDevice::startAdvertising();
  Serial.println("[BLE] Ready & Advertising!");
}

#else

inline void initBLE() {}

#endif // ENABLE_BLE
