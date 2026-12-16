#pragma once

/**
 * @file    robot_state.h
 * @brief   Thread-safe shared control state, calibration state, and cross-core atomic flags.
 */

#include "config.h"
#include <atomic>

// ============================================================================
// Data Structures
// ============================================================================

enum class MotorMode : uint8_t { COAST, BRAKE, FWD, REV };
enum class CmdSource : uint8_t { NONE, BLE_BIN, BLE_TEXT, MQTT, HTTP };

struct RobotControlState {
  int8_t    x                = 0;
  int8_t    y                = 0;
  int8_t    r                = 0;
  int       maxPwm           = DEFAULT_MAX_PWM;
  int       defaultSpeedPct  = 100;
  bool      fireOn           = false;

  // Per-channel defense flags so BLE and MQTT can operate simultaneously or
  // independently without overwriting each other's defense state.
  bool      defendBleBin     = false; /**< Momentary hold from 0xCC BLE binary stream. */
  bool      defendMqtt       = false; /**< Latch from MQTT /defense/cmd topic. */
  bool      defendText       = false; /**< Latch from BLE text or HTTP Web UI. */

  CmdSource driveSource      = CmdSource::NONE;
  CmdSource fireSource       = CmdSource::NONE;
  CmdSource defendTextSource = CmdSource::NONE;
  uint32_t  lastBinMs        = 0;
  uint32_t  estopSeq         = 0;

  bool isDefendOn() const {
    return defendBleBin || defendMqtt || defendText;
  }
};

struct BinaryEdgeState {
  bool   valid   = false;
  int8_t x       = 0;
  int8_t y       = 0;
  int8_t r       = 0;
  bool   fire    = false;
  bool   defend  = false;
  int    maxPwm  = DEFAULT_MAX_PWM;
};

// Wheel calibration order: [0]=FL (MOTOR_B), [1]=FR (MOTOR_A), [2]=RL (MOTOR_C), [3]=RR (MOTOR_D)
struct WheelCalib {
  uint8_t gainPct[4] = { CALIB_GAIN_DEFAULT, CALIB_GAIN_DEFAULT, CALIB_GAIN_DEFAULT, CALIB_GAIN_DEFAULT };
  uint8_t minPwm[4]  = { CALIB_MINPWM_DEF,   CALIB_MINPWM_DEF,   CALIB_MINPWM_DEF,   CALIB_MINPWM_DEF   };
};

// ============================================================================
// Shared Global State & Cross-Core Atomic Flags
// ============================================================================

portMUX_TYPE      stateMux = portMUX_INITIALIZER_UNLOCKED;
RobotControlState sharedState;
BinaryEdgeState   binEdge;
WheelCalib        sharedCalib;

std::atomic<bool> deviceConnected{false};
std::atomic<bool> needRestartAdv{false};
std::atomic<bool> wifiConnected{false};
std::atomic<bool> mqttConnected{false};
std::atomic<bool> estopActive{false};
std::atomic<bool> needMotorPinReclaim{false};
std::atomic<bool> needCalibSave{false};
std::atomic<bool> needCalibNotify{false};
std::atomic<bool> calibSavedInFlash{false};
std::atomic<bool> calibJustSavedAck{false};
std::atomic<bool> ldrAutoEnabled{LDR_AUTO_FIRE_DEFAULT};
std::atomic<bool> ldrDarkIsHigh{LDR_DARK_IS_HIGH};
std::atomic<int>  ldrThreshold{LDR_THRESHOLD_DEFAULT};
std::atomic<int>  ldrValueAtomic{0};
std::atomic<bool> ldrFireActive{false};
