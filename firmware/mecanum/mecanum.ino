/**
 * @file    mecanum.ino
 * @brief   Modular ESP32 Mecanum wheel robot controller supporting:
 *            1. BLE (0xCC binary stream, 0xCD wheel calibration, generic UART text)
 *            2. MQTT defense-only control (/ME301/<GROUP_ID>/defense/cmd)
 *            3. Optional built-in Wi-Fi HTTP Web UI (http://<ESP32_IP>/)
 *
 *          BLE and MQTT run independently and can be connected simultaneously
 *          or separately at runtime (or toggled at compile time in config.h).
 *
 * @section Module Layout
 *          - config.h         : Feature switches, Wi-Fi/MQTT/BLE config, pins, tuning constants
 *          - robot_state.h    : Thread-safe shared state (per-channel defense) & atomic flags
 *          - motor_driver.h   : L298N motor driver, WheelGuard reversal protection, kinematics math
 *          - calibration.h    : 4-wheel gain/minPwm calibration & NVS Flash persistence
 *          - command_parser.h : Command dispatchers, 0xCC binary handler, BLE/HTTP text parser
 *          - ble_ctrl.h       : BLE GATT server, callbacks, and Core 0 telemetry task
 *          - web_ui.h         : Built-in HTTP Web Controller UI & JSON API
 *          - mqtt_defense.h   : Wi-Fi coexistence manager & defense-only MQTT subscriber
 *          - motor_task.h     : Core 1 Priority 2 50Hz motor + LDR auto-fire control loop
 *
 * @note    Arduino IDE build requirements (Wi-Fi + BLE coexistence):
 *          - Partition Scheme: "Huge APP (3MB No OTA/1MB SPIFFS)" or "Minimal SPIFFS"
 *          - Library: PubSubClient (by Nick O'Leary zip)
 */

#include "config.h"
#include "robot_state.h"
#include "motor_driver.h"
#include "calibration.h"
#include "command_parser.h"
#include "ble_ctrl.h"
#include "web_ui.h"
#include "mqtt_defense.h"
#include "motor_task.h"

void setup() {
  // Drive aux L298N IN1/IN3 LOW immediately (before Serial/BLE/Wi-Fi) since ENA/ENB jumpers are ON
  reclaimAuxL298NPins(false, false);

  Serial.begin(115200);

  // Configure ADC1 input for photoresistor auto-fire (GPIO 34, 12-bit 0..4095, full 3.3V range)
  pinMode(PIN_LDR, INPUT);
  analogReadResolution(12);
  analogSetPinAttenuation(PIN_LDR, ADC_11db);

  initAllMotors();
  loadWheelCalibFromFlash();

  initBLE();
  setupNetwork();

  reclaimAllMotorDirPins();
  reclaimAuxL298NPins(false, false);

#if ENABLE_BLE
  xTaskCreatePinnedToCore(bleMonitorTask,   "BLE_Monitor", 4096, nullptr, 1, nullptr, 0);
#endif
  xTaskCreatePinnedToCore(motorControlTask, "Motor_Ctrl",  4096, nullptr, 2, nullptr, 1);

  Serial.println("====================");
  Serial.println("Mecanum Robot Ready!");
  Serial.println("====================");
}

void loop() {
  // Runs in Arduino loopTask (Core 1, Priority 1, 8 KB stack) so Wi-Fi/MQTT/HTTP
  // and NVS Flash writes never block Priority 2 50Hz motor control or Core 0 BLE tasks.
  if (needCalibSave.exchange(false)) {
    saveWheelCalibToFlash();
  }
  maintainNetwork();
  vTaskDelay(pdMS_TO_TICKS(10));
}
