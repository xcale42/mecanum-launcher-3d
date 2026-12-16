#pragma once

/**
 * @file    config.h
 * @brief   Feature switches, Wi-Fi/MQTT/BLE settings, pinout, and motor control constants.
 *
 * @note    Arduino IDE build requirements (Wi-Fi + BLE coexistence):
 *          - Partition Scheme: "Huge APP (3MB No OTA/1MB SPIFFS)" or "Minimal SPIFFS"
 *          - Library: PubSubClient (by Nick O'Leary / Workshop5 zip)
 */

#include <Arduino.h>
#include <stdint.h>

// ============================================================================
// Feature Switches (Both enabled by default: simultaneous OR separate runtime)
// - Runtime: BLE-only, MQTT-only, or BLE + MQTT simultaneously all work out of the box.
// - Compile-time: Set ENABLE_BLE or ENABLE_MQTT to 0 if you want a single-mode build.
// ============================================================================

#define ENABLE_BLE     1 /**< Enable BLE server (0xCC binary, 0xCD calib, UART text, status notify). */
#define ENABLE_MQTT    1 /**< Enable MQTT defense-only subscriber (/ME301/<GROUP_ID>/defense/cmd). */
#define ENABLE_WEB_UI  1 /**< Enable built-in Wi-Fi HTTP Web UI (http://<ESP32_IP>/). */

#define ENABLE_WIFI    (ENABLE_MQTT || ENABLE_WEB_UI)

constexpr bool BLE_CONTROL_DEFEND = true; /**< true: BLE can control DEFEND; false: BLE ignores DEFEND commands (MQTT-only defense). */

// ============================================================================
// Group, Wi-Fi & MQTT Configuration (Defense-Only MQTT)
// ============================================================================

#define GROUP_ID     "14"
#define DEBUG_SERIAL 1 /**< Set to 0 to disable incoming command Serial Monitor logs. */

constexpr const char* WIFI_SSID     = "YOUR_WIFI_SSID";     /**< Replace with your Wi-Fi SSID before flashing. */
constexpr const char* WIFI_PASSWORD = "YOUR_WIFI_PASSWORD"; /**< Replace with your Wi-Fi password before flashing. */

constexpr const char* MQTT_SERVER       = "YOUR_MQTT_BROKER_HOST"; /**< Replace with your MQTT broker IP or hostname. */
constexpr int         MQTT_PORT         = 1883;                    /**< Replace with your MQTT broker port (default 1883). */
constexpr const char* TOPIC_DEFENSE_CMD = "/ME301/" GROUP_ID "/defense/cmd"; /**< Defense-only MQTT topic (ON/OFF/1/0/TOGGLE). */
constexpr const char* TOPIC_STATUS      = "/ME301/" GROUP_ID "/status";      /**< Online status publish topic. */

constexpr uint32_t WIFI_RETRY_MS     = 10000; /**< Initial Wi-Fi reconnect interval (ms). */
constexpr uint32_t WIFI_RETRY_MAX_MS = 30000; /**< Backoff cap when Wi-Fi is unavailable (keeps BLE-only smooth). */
constexpr uint32_t MQTT_RETRY_MS     = 3000;  /**< MQTT reconnect interval (ms). */

// ============================================================================
// BLE Configuration (Nordic UART Service)
// ============================================================================

#define DEVICE_NAME   "mecanum-bot"
#define SERVICE_UUID  "6E400001-B5A3-F393-E0A9-E50E24DCCA9E"
#define CHAR_RX_UUID  "6E400002-B5A3-F393-E0A9-E50E24DCCA9E"
#define CHAR_TX_UUID  "6E400003-B5A3-F393-E0A9-E50E24DCCA9E"

constexpr uint8_t PKT_STATUS     = 0xBB; /**< Status notify: [0xBB, stateFlags(bit0=wifi,bit1=mqtt,bit2=def,bit3=fire,bit4=estop)] */
constexpr uint8_t PKT_CALIB_INFO = 0xBC; /**< Calib notify:  [0xBC, flags(bit0=inFlash,bit1=savedAck), gainFL..RR, minFL..RR] */
constexpr uint8_t PKT_CONTROL    = 0xCC; /**< Control frame: [0xCC, x, y, r, flags] */
constexpr uint8_t PKT_CALIB_SET  = 0xCD; /**< Calib write:   [0xCD, action(0=live,1=save,2=reset,3=get), gainFL..RR, minFL..RR] */

constexpr uint8_t CALIB_GAIN_MIN     = 50;   /**< Min per-wheel gain % (0.50). */
constexpr uint8_t CALIB_GAIN_MAX     = 130;  /**< Max per-wheel gain % (1.30). */
constexpr uint8_t CALIB_GAIN_DEFAULT = 100;  /**< Default per-wheel gain % (1.00). */
constexpr uint8_t CALIB_MINPWM_MIN   = 0;    /**< Min per-wheel minPwm. */
constexpr uint8_t CALIB_MINPWM_MAX   = 120;  /**< Max per-wheel minPwm. */
constexpr uint8_t CALIB_MINPWM_DEF   = 50;   /**< Default per-wheel minPwm. */
constexpr uint8_t CALIB_FLASH_MAGIC  = 0xC4; /**< NVS calibration blob magic byte. */

// ============================================================================
// Hardware Pin Definitions
// Note:
// - Add external 10kOhm pull-down resistors on drive L298N EN pins (especially
//   GPIO 14) and aux L298N IN1/IN3 pins (GPIO 19/13) to prevent boot pulses.
// - Aux L298N (FIRE + DEFEND, no EN wires needed — keep ENA & ENB jumper caps ON):
//     * Channel A (FIRE   motor on OUT1/OUT2): IN1 = GPIO 19, IN2 = GND
//     * Channel B (DEFEND motor on OUT3/OUT4): IN3 = GPIO 13, IN4 = GND
//     * LOW  -> INx=LOW,  INy=GND -> L298N lower-bridge dynamic brake (STOP)
//     * HIGH -> INx=HIGH, INy=GND -> L298N full-speed ON (swap OUT wires if reversed)
// - Photoresistor (LDR) auto-fire input (ADC1 input-only, Wi-Fi safe, 3.3V MAX!):
//     * Wire 3.3V -> 10kOhm -> GPIO 34 -> LDR -> GND  (or LDR module: VCC->3V3, GND->GND, AO->GPIO 34)
//     * Darker = higher ADC (LDR_DARK_IS_HIGH = true). If wired 3.3V->LDR->GPIO 34->10k->GND, set false.
// ============================================================================

constexpr int  PIN_FIRE              = 19;   /**< Aux L298N IN1 for FIRE motor (Active HIGH; IN2=GND, ENA jumper ON). */
constexpr int  PIN_DEFEND            = 13;   /**< Aux L298N IN3 for DEFEND motor (Active HIGH; IN4=GND, ENB jumper ON). */
constexpr int  PIN_LDR               = 34;   /**< ADC1 analog input for photoresistor auto-fire (Wi-Fi safe, 3.3V max). */
constexpr bool LDR_AUTO_FIRE_DEFAULT = true; /**< Enable photoresistor auto-fire on boot. */
constexpr bool LDR_DARK_IS_HIGH      = true; /**< true: dark/blocked = higher ADC (module AO or 3.3V-10k-GPIO34-LDR-GND). */
constexpr int  LDR_THRESHOLD_DEFAULT = 2400; /**< 12-bit ADC trigger threshold (0-4095); tune via "LDR <val>". */
constexpr int  LDR_HYSTERESIS        = 200;  /**< Schmitt trigger deadband to prevent relay/L298N chatter. */
constexpr int  LDR_DEBOUNCE_TICKS    = 2;    /**< Consecutive 20ms samples (40ms) required to confirm state change. */

// ============================================================================
// System Timing & Motor Control Parameters
// ============================================================================

constexpr uint32_t BIN_FAILSAFE_MS   = 500;  /**< Heartbeat failsafe for 0xCC binary stream only (ms). */
constexpr uint32_t ESTOP_BRAKE_MS    = 500;  /**< Hard dynamic brake duration on E-STOP (ms). */
constexpr uint32_t FAILSAFE_BRAKE_MS = 400;  /**< Hard dynamic brake duration on link-loss failsafe (ms). */
constexpr uint32_t STATUS_NOTIFY_MS  = 1000; /**< Periodic BLE status notification interval (ms). */
constexpr uint32_t ADV_RESTART_DELAY = 200;  /**< Delay before restarting BLE advertising (ms). */

// Fixed 1.5 kHz PWM: smooth armature current for small 3V-6V motors on 3S 18650
// while keeping L298N Darlington switching loss negligible (< 1% of conduction loss).
constexpr uint32_t PWM_FREQ_HZ  = 1500;
constexpr uint8_t  PWM_RES_BITS = 8;                        /**< 8-bit PWM resolution (0-255). */
constexpr int      BRAKE_PWM    = (1 << PWM_RES_BITS) - 1;  /**< Full duty for dynamic braking (0V across motor). */

constexpr float SLIDER_MAX          = 100.0f; /**< Maximum normalized axis value. */
constexpr int   DEFAULT_MAX_PWM     = 150;    /**< Default safe PWM ceiling for 3V-6V motors on 3S 18650. */
constexpr int   PWM_LIMIT_MIN       = 80;     /**< Minimum adjustable PWM ceiling (above minPwm ~50). */
constexpr int   PWM_LIMIT_MAX       = 200;    /**< Hard safety PWM ceiling for 3V-6V motors on 3S 18650. */
constexpr float KIN_ACCEL_MIN       = 0.04f;  /**< Minimum kinematic vector step per 20ms cycle. */
constexpr float KIN_ACCEL_MAX       = 0.16f;  /**< Maximum kinematic vector step at high speed. */
constexpr float KIN_DECEL_STEP      = 0.20f;  /**< Kinematic deceleration step per 20ms cycle (~100ms full stop). */
constexpr float LOG_CURVE_K         = 9.0f;   /**< Logarithmic curvature factor for acceleration ramp. */
constexpr int   REVERSE_HOLD_TICKS  = 6;      /**< Dynamic brake dwell on polarity reversal (6 x 20ms = 120ms). */
constexpr int   WHEEL_RECOVERY_STEP = 12;     /**< Max PWM recovery step per 20ms after a reversal hold. */
constexpr float MOTOR_ABS_DEADBAND  = 0.005f; /**< Absolute per-wheel ratio cutoff. */
constexpr float MOTOR_REL_DEADBAND  = 0.06f;  /**< Relative per-wheel deadband to prevent 45-deg diagonal jitter. */
