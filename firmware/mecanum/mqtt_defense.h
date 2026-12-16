#pragma once

/**
 * @file    mqtt_defense.h
 * @brief   Wi-Fi management and defense-only MQTT subscriber (runs in loopTask).
 *
 *          - MQTT ONLY subscribes to TOPIC_DEFENSE_CMD ("/ME301/<GROUP_ID>/defense/cmd")
 *            and ONLY controls the DEFEND actuator (ON / OFF / 1 / 0 / TOGGLE).
 *            Movement, FIRE, PWM, calibration, and E-STOP are never controlled by MQTT.
 *          - Non-blocking reconnect with Wi-Fi backoff ensures BLE-only mode, MQTT-only
 *            mode, and simultaneous BLE + MQTT mode all operate smoothly and independently.
 */

#include "config.h"
#include "robot_state.h"
#include "command_parser.h"
#include "web_ui.h"

#if ENABLE_WIFI

#include <WiFi.h>
#include <stdio.h>
#include <string.h>

#if ENABLE_MQTT
#include <PubSubClient.h>

WiFiClient   espClient;
PubSubClient mqttClient(espClient);

// Strictly defense-only MQTT callback: ignores all non-defense topics & payloads.
inline void mqttDefenseCallback(char* topic, byte* payload, unsigned int length) {
  char         msg[48];
  unsigned int copyLen = (length < sizeof(msg) - 1) ? length : (sizeof(msg) - 1);
  memcpy(msg, payload, copyLen);
  msg[copyLen] = '\0';

  if (strcmp(topic, TOPIC_DEFENSE_CMD) != 0) {
    printCleanState("MQTT DEF", topic, msg, false);
    return;
  }

  char norm[32];
  normalizeCmd(msg, norm, sizeof(norm));

  const char* arg = norm;
  const char* rest = nullptr;
  if (matchCmd(norm, "DEFEND", rest) || matchCmd(norm, "DEFENSE", rest)) {
    arg = skipDelims(rest);
  }

  bool ok = false;
  if (strcmp(arg, "ON") == 0 || strcmp(arg, "1") == 0) {
    setDefendCommand(true, CmdSource::MQTT);
    ok = true;
  } else if (strcmp(arg, "OFF") == 0 || strcmp(arg, "0") == 0) {
    setDefendCommand(false, CmdSource::MQTT);
    ok = true;
  } else if (strcmp(arg, "TOGGLE") == 0 ||
             (*arg == '\0' && (strcmp(norm, "DEFEND") == 0 || strcmp(norm, "DEFENSE") == 0))) {
    toggleDefendCommand(CmdSource::MQTT);
    ok = true;
  }

  printCleanState("MQTT DEF", topic, msg, ok);
}
#endif // ENABLE_MQTT

inline void setupNetwork() {
  WiFi.mode(WIFI_STA);
  WiFi.setSleep(true);          // Required for stable Wi-Fi + BLE 2.4 GHz coexistence
  WiFi.setAutoReconnect(false); // Reconnect timing managed explicitly by maintainNetwork()

#if ENABLE_MQTT
  mqttClient.setServer(MQTT_SERVER, MQTT_PORT);
  mqttClient.setCallback(mqttDefenseCallback);
  mqttClient.setKeepAlive(10);
  mqttClient.setSocketTimeout(2);
#endif

  setupWebServer();
  Serial.println("[NET] Wi-Fi / MQTT(Defense-Only) Ready!");
}

inline void maintainNetwork() {
  static bool     wifiAttempted    = false;
  static uint32_t lastWiFiAttempt  = 0;
  static uint32_t wifiRetryDelay   = WIFI_RETRY_MS;
  static bool     wifiWasConnected = false;

#if ENABLE_MQTT
  static bool     mqttAttempted    = false;
  static uint32_t lastMQTTAttempt  = 0;
  static bool     mqttWasConnected = false;
#endif

  uint32_t now = millis();

  // ---- Wi-Fi Connection ----
  if (WiFi.status() != WL_CONNECTED) {
    if (wifiWasConnected) {
      // Network loss stops ONLY MQTT defense & HTTP controls; BLE stays unaffected
      clearSourceState(CmdSource::MQTT);
      clearSourceState(CmdSource::HTTP);
#if ENABLE_MQTT
      mqttClient.disconnect();
      mqttWasConnected = false;
#endif
      stopWebServer();
      wifiRetryDelay = WIFI_RETRY_MS;
      Serial.println("[WiFi] Disconnected!");
    }

    wifiWasConnected = false;
    wifiConnected.store(false);
    mqttConnected.store(false);

    if (!wifiAttempted || (now - lastWiFiAttempt >= wifiRetryDelay)) {
      bool isFirstAttempt = !wifiAttempted;
      wifiAttempted   = true;
      lastWiFiAttempt = now;
      Serial.println("[WiFi] Connecting...");
      WiFi.begin(WIFI_SSID, WIFI_PASSWORD);

      // Reclaim motor pins only on initial RF startup; avoid motor stutters during BLE-only retries
      if (isFirstAttempt) {
        needMotorPinReclaim.store(true);
      } else if (wifiRetryDelay < WIFI_RETRY_MAX_MS) {
        uint32_t nextDelay = wifiRetryDelay + WIFI_RETRY_MS;
        wifiRetryDelay = (nextDelay < WIFI_RETRY_MAX_MS) ? nextDelay : WIFI_RETRY_MAX_MS;
      }
    }
    return;
  }

  if (!wifiWasConnected) {
    wifiWasConnected = true;
    wifiRetryDelay   = WIFI_RETRY_MS;
    wifiConnected.store(true);
    needMotorPinReclaim.store(true);
    Serial.println("[WiFi] Connected!");
#if ENABLE_WEB_UI
    Serial.print("[WEB] http://");
    Serial.print(WiFi.localIP());
    Serial.println("/");
    startWebServer();
#endif
  }

  handleWebServer();

#if ENABLE_MQTT
  // ---- MQTT Connection (Defense-Only) ----
  if (mqttClient.connected()) {
    mqttWasConnected = true;
    mqttConnected.store(true);
    mqttClient.loop();
    return;
  }

  if (mqttWasConnected) {
    mqttWasConnected = false;
    mqttConnected.store(false);
    // MQTT loss stops ONLY MQTT defense; BLE & HTTP stay unaffected
    clearSourceState(CmdSource::MQTT);
    Serial.println("[MQTT] Disconnected!");
  }

  if (mqttAttempted && (now - lastMQTTAttempt < MQTT_RETRY_MS)) {
    return;
  }
  mqttAttempted   = true;
  lastMQTTAttempt = now;

  uint64_t mac = ESP.getEfuseMac();
  char     clientId[48];
  snprintf(
    clientId,
    sizeof(clientId),
    "SoccerESP32-%s-%04x%08x",
    GROUP_ID,
    static_cast<unsigned int>(mac >> 32),
    static_cast<unsigned int>(mac & 0xFFFFFFFFULL)
  );

  Serial.println("[MQTT] Connecting (Defense-Only)...");

  if (mqttClient.connect(clientId)) {
    if (!mqttClient.subscribe(TOPIC_DEFENSE_CMD)) {
      clearSourceState(CmdSource::MQTT);
      mqttClient.disconnect();
      Serial.println("[MQTT] Subscribe failed!");
      return;
    }

    mqttWasConnected = true;
    mqttConnected.store(true);
    needMotorPinReclaim.store(true);

    Serial.println("[MQTT] Connected (Defense-Only)!");
    Serial.print("[MQTT CLIENT ID] ");
    Serial.println(clientId);
    Serial.print("[MQTT TOPIC] ");
    Serial.println(TOPIC_DEFENSE_CMD);

    mqttClient.publish(TOPIC_STATUS, "ESP32 Online");
  } else {
    Serial.print("[MQTT] Failed, rc=");
    Serial.println(mqttClient.state());
  }
#endif // ENABLE_MQTT
}

#else

inline void setupNetwork()    {}
inline void maintainNetwork() {}

#endif // ENABLE_WIFI
