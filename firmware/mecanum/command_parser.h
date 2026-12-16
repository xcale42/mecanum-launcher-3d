#pragma once

/**
 * @file    command_parser.h
 * @brief   Thread-safe command dispatchers, 0xCC binary handler, and UART/HTTP text parser.
 *
 *          Defense control is tracked independently per channel (BLE binary hold,
 *          MQTT defense latch, and BLE text/HTTP toggle) so BLE and MQTT can be
 *          connected simultaneously or separately without interfering with each other.
 */

#include "config.h"
#include "robot_state.h"
#include "motor_driver.h"
#include "calibration.h"
#include <ctype.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

// ============================================================================
// Unified Multi-Channel Command Dispatchers
// ============================================================================

inline void setDriveCommand(int8_t x, int8_t y, int8_t r, CmdSource src) {
  x = static_cast<int8_t>(constrain(static_cast<int>(x), -100, 100));
  y = static_cast<int8_t>(constrain(static_cast<int>(y), -100, 100));
  r = static_cast<int8_t>(constrain(static_cast<int>(r), -100, 100));
  bool active = (x != 0 || y != 0 || r != 0);

  portENTER_CRITICAL(&stateMux);
  sharedState.x           = x;
  sharedState.y           = y;
  sharedState.r           = r;
  sharedState.driveSource = active ? src : CmdSource::NONE;
  portEXIT_CRITICAL(&stateMux);
}

inline void setFireCommand(bool on, CmdSource src) {
  portENTER_CRITICAL(&stateMux);
  sharedState.fireOn     = on;
  sharedState.fireSource = on ? src : CmdSource::NONE;
  portEXIT_CRITICAL(&stateMux);
}

inline void toggleFireCommand(CmdSource src) {
  portENTER_CRITICAL(&stateMux);
  sharedState.fireOn     = !sharedState.fireOn;
  sharedState.fireSource = sharedState.fireOn ? src : CmdSource::NONE;
  portEXIT_CRITICAL(&stateMux);
}

inline void setDefendCommand(bool on, CmdSource src) {
  if (!BLE_CONTROL_DEFEND && (src == CmdSource::BLE_BIN || src == CmdSource::BLE_TEXT)) {
    return;
  }
  portENTER_CRITICAL(&stateMux);
  if (src == CmdSource::MQTT) {
    sharedState.defendMqtt = on;
  } else if (src == CmdSource::BLE_BIN) {
    sharedState.defendBleBin = on;
  } else {
    sharedState.defendText       = on;
    sharedState.defendTextSource = on ? src : CmdSource::NONE;
    if (!on) {
      // Explicit manual "DEFEND OFF" from BLE text or Web UI also clears MQTT latch
      sharedState.defendMqtt = false;
    }
  }
  portEXIT_CRITICAL(&stateMux);
}

inline void toggleDefendCommand(CmdSource src) {
  if (!BLE_CONTROL_DEFEND && (src == CmdSource::BLE_BIN || src == CmdSource::BLE_TEXT)) {
    return;
  }
  portENTER_CRITICAL(&stateMux);
  if (src == CmdSource::MQTT) {
    sharedState.defendMqtt = !sharedState.defendMqtt;
  } else {
    if (sharedState.isDefendOn()) {
      sharedState.defendText       = false;
      sharedState.defendTextSource = CmdSource::NONE;
      sharedState.defendMqtt       = false;
    } else {
      sharedState.defendText       = true;
      sharedState.defendTextSource = src;
    }
  }
  portEXIT_CRITICAL(&stateMux);
}

inline void setMaxPwmCommand(int pwm) {
  int clamped = constrain(pwm, PWM_LIMIT_MIN, PWM_LIMIT_MAX);
  portENTER_CRITICAL(&stateMux);
  sharedState.maxPwm = clamped;
  portEXIT_CRITICAL(&stateMux);
}

// Handle DriftPad SP,{speed}:
//   0..100  -> speed percentage (rescales active non-binary drive live without double-scaling maxPwm)
//   > 100   -> direct PWM ceiling (clamped to [PWM_LIMIT_MIN, PWM_LIMIT_MAX])
inline void setSpeedSettingCommand(int val) {
  portENTER_CRITICAL(&stateMux);
  if (val > 100) {
    sharedState.maxPwm          = constrain(val, PWM_LIMIT_MIN, PWM_LIMIT_MAX);
    sharedState.defaultSpeedPct = 100;
  } else {
    int pct = constrain(val, 0, 100);
    sharedState.defaultSpeedPct = pct;

    if (sharedState.driveSource != CmdSource::NONE &&
        sharedState.driveSource != CmdSource::BLE_BIN) {
      int peak = max(abs(static_cast<int>(sharedState.x)),
                     max(abs(static_cast<int>(sharedState.y)),
                         abs(static_cast<int>(sharedState.r))));
      if (pct == 0) {
        sharedState.x           = 0;
        sharedState.y           = 0;
        sharedState.r           = 0;
        sharedState.driveSource = CmdSource::NONE;
      } else if (peak > 0) {
        sharedState.x = static_cast<int8_t>(roundf(sharedState.x * static_cast<float>(pct) / peak));
        sharedState.y = static_cast<int8_t>(roundf(sharedState.y * static_cast<float>(pct) / peak));
        sharedState.r = static_cast<int8_t>(roundf(sharedState.r * static_cast<float>(pct) / peak));
      }
    }
  }
  portEXIT_CRITICAL(&stateMux);
}

inline int getDefaultSpeedPct() {
  portENTER_CRITICAL(&stateMux);
  int pct = sharedState.defaultSpeedPct;
  portEXIT_CRITICAL(&stateMux);
  return pct;
}

inline void triggerEmergencyStop() {
  portENTER_CRITICAL(&stateMux);
  sharedState.x                = 0;
  sharedState.y                = 0;
  sharedState.r                = 0;
  sharedState.fireOn           = false;
  sharedState.defendBleBin     = false;
  sharedState.defendMqtt       = false;
  sharedState.defendText       = false;
  sharedState.driveSource      = CmdSource::NONE;
  sharedState.fireSource       = CmdSource::NONE;
  sharedState.defendTextSource = CmdSource::NONE;
  sharedState.estopSeq++;
  portEXIT_CRITICAL(&stateMux);
}

inline void clearSourceState(CmdSource src) {
  portENTER_CRITICAL(&stateMux);
  if (sharedState.driveSource == src) {
    sharedState.x           = 0;
    sharedState.y           = 0;
    sharedState.r           = 0;
    sharedState.driveSource = CmdSource::NONE;
  }
  if (sharedState.fireSource == src) {
    sharedState.fireOn     = false;
    sharedState.fireSource = CmdSource::NONE;
  }
  if (src == CmdSource::BLE_BIN) {
    sharedState.defendBleBin = false;
  } else if (src == CmdSource::MQTT) {
    sharedState.defendMqtt = false;
  } else if (sharedState.defendTextSource == src) {
    sharedState.defendText       = false;
    sharedState.defendTextSource = CmdSource::NONE;
  }
  portEXIT_CRITICAL(&stateMux);
}

// ============================================================================
// Debug Logging & 0xCC Binary Control Handler
// ============================================================================

inline void printCleanState(const char* prefix, const char* topic, const char* raw, bool ok) {
#if DEBUG_SERIAL
  RobotControlState snap;
  portENTER_CRITICAL(&stateMux);
  snap = sharedState;
  portEXIT_CRITICAL(&stateMux);

  char   cleanRaw[48];
  size_t len = 0;
  if (raw != nullptr) {
    while (*raw && len < sizeof(cleanRaw) - 1) {
      char c = *raw++;
      if (c != '\r' && c != '\n') cleanRaw[len++] = c;
    }
  }
  cleanRaw[len] = '\0';

  if (topic != nullptr) {
    if (ok) {
      Serial.printf(
        "[%s] topic=\"%s\" raw=\"%s\" -> x=%d y=%d r=%d | FIRE=%d DEF=%d (MQTT=%d) | PWM=%d SPD=%d%%\n",
        prefix, topic, cleanRaw,
        static_cast<int>(snap.x), static_cast<int>(snap.y), static_cast<int>(snap.r),
        snap.fireOn ? 1 : 0, snap.isDefendOn() ? 1 : 0, snap.defendMqtt ? 1 : 0,
        snap.maxPwm, snap.defaultSpeedPct
      );
    } else {
      Serial.printf("[%s] topic=\"%s\" raw=\"%s\" -> [IGNORED/INVALID]\n", prefix, topic, cleanRaw);
    }
  } else {
    if (ok) {
      Serial.printf(
        "[%s] raw=\"%s\" -> x=%d y=%d r=%d | FIRE=%d DEF=%d | PWM=%d SPD=%d%%\n",
        prefix, cleanRaw,
        static_cast<int>(snap.x), static_cast<int>(snap.y), static_cast<int>(snap.r),
        snap.fireOn ? 1 : 0, snap.isDefendOn() ? 1 : 0,
        snap.maxPwm, snap.defaultSpeedPct
      );
    } else {
      Serial.printf("[%s] raw=\"%s\" -> [ERROR] Unknown/Invalid\n", prefix, cleanRaw);
    }
  }
#else
  (void)prefix; (void)topic; (void)raw; (void)ok;
#endif
}

inline void applyBinaryControl(int8_t x, int8_t y, int8_t r, uint8_t flags, uint32_t now) {
  bool binFire   = (flags & 0x01) != 0;
  bool binDefend = (flags & 0x02) != 0;
  int  binMaxPwm = decodeMaxPwm(flags);

  bool              anyChanged = false;
  RobotControlState snap;

  portENTER_CRITICAL(&stateMux);
  sharedState.lastBinMs = now;

  // Only update axes when non-zero or edge-changed so idle 100ms Web BLE
  // heartbeats never overwrite active HTTP / BLE-text commands.
  bool axesChanged = !binEdge.valid || (x != binEdge.x || y != binEdge.y || r != binEdge.r);
  if (x != 0 || y != 0 || r != 0 || (binEdge.valid && axesChanged)) {
    sharedState.x           = x;
    sharedState.y           = y;
    sharedState.r           = r;
    sharedState.driveSource = (x != 0 || y != 0 || r != 0) ? CmdSource::BLE_BIN : CmdSource::NONE;
  }

  bool fireEdge = binEdge.valid && (binFire != binEdge.fire);
  if (fireEdge || (!binEdge.valid && binFire)) {
    if (binFire != sharedState.fireOn) {
      sharedState.fireOn     = binFire;
      sharedState.fireSource = binFire ? CmdSource::BLE_BIN : CmdSource::NONE;
    }
  }

  // BLE binary defend owns only defendBleBin (disabled when BLE_CONTROL_DEFEND == false)
  bool defendEdge = false;
  if (BLE_CONTROL_DEFEND) {
    defendEdge = binEdge.valid && (binDefend != binEdge.defend);
    if (defendEdge || (!binEdge.valid && binDefend)) {
      sharedState.defendBleBin = binDefend;
    }
  } else {
    sharedState.defendBleBin = false;
  }

  bool pwmEdge = binEdge.valid && (binMaxPwm != binEdge.maxPwm);
  if (pwmEdge || (!binEdge.valid && binMaxPwm != DEFAULT_MAX_PWM)) {
    sharedState.maxPwm = binMaxPwm;
  }

  anyChanged = (!binEdge.valid) || axesChanged || fireEdge || defendEdge || pwmEdge;

  binEdge.valid  = true;
  binEdge.x      = x;
  binEdge.y      = y;
  binEdge.r      = r;
  binEdge.fire   = binFire;
  binEdge.defend = binDefend;
  binEdge.maxPwm = binMaxPwm;
  snap           = sharedState;
  portEXIT_CRITICAL(&stateMux);

#if DEBUG_SERIAL
  if (anyChanged) {
    Serial.printf(
      "[BLE BIN]  raw=[CC %d %d %d 0x%02X] -> x=%d y=%d r=%d | FIRE=%d DEF=%d | PWM=%d\n",
      static_cast<int>(x), static_cast<int>(y), static_cast<int>(r), flags,
      static_cast<int>(snap.x), static_cast<int>(snap.y), static_cast<int>(snap.r),
      snap.fireOn ? 1 : 0, snap.isDefendOn() ? 1 : 0, snap.maxPwm
    );
  }
#endif
}

// ============================================================================
// Text Command Normalization & Parser (Used by BLE UART Text & HTTP Web UI)
// ============================================================================

inline void normalizeCmd(const char* src, char* dst, size_t dstSize) {
  size_t len = 0;
  while (*src && isspace(static_cast<unsigned char>(*src))) src++;
  while (*src && len < dstSize - 1) {
    dst[len++] = static_cast<char>(toupper(static_cast<unsigned char>(*src++)));
  }
  while (len > 0 && isspace(static_cast<unsigned char>(dst[len - 1]))) {
    len--;
  }
  dst[len] = '\0';
}

inline bool matchCmd(const char* cmd, const char* kw, const char*& rest) {
  size_t kwLen = strlen(kw);
  if (strncmp(cmd, kw, kwLen) != 0) return false;
  char next = cmd[kwLen];
  if (next != '\0' && next != ',' && next != ':' && next != ' ' && next != '\t' && next != '_') {
    return false;
  }
  rest = cmd + kwLen;
  return true;
}

inline const char* skipDelims(const char* s) {
  while (*s && (*s == ',' || *s == ':' || *s == '_' || isspace(static_cast<unsigned char>(*s)))) {
    s++;
  }
  return s;
}

inline int8_t parseSpeedPct(const char* rest) {
  const char* arg = skipDelims(rest);
  if (*arg == '\0') {
    return static_cast<int8_t>(constrain(getDefaultSpeedPct(), 0, 100));
  }
  char* endPtr = nullptr;
  long  val    = strtol(arg, &endPtr, 10);
  if (endPtr == arg) {
    return static_cast<int8_t>(constrain(getDefaultSpeedPct(), 0, 100));
  }
  if (val <= 0) return 0;
  if (val <= 100) return static_cast<int8_t>(val);
  int scaled = static_cast<int>(roundf(constrain(static_cast<float>(val), 0.0f, 255.0f) * (100.0f / 255.0f)));
  return static_cast<int8_t>(constrain(scaled, 1, 100));
}

inline bool executeTextCommand(const char* rawCmd, CmdSource src) {
  char cmd[48];
  normalizeCmd(rawCmd, cmd, sizeof(cmd));
  if (cmd[0] == '\0') return false;

  const char* rest = nullptr;

  // ---- Emergency Stop (bypasses ramp, 500 ms hard brake, kills FIRE & DEFEND) ----
  if (strcmp(cmd, "ESTOP") == 0 || strcmp(cmd, "E-STOP") == 0 ||
      strcmp(cmd, "STOPALL") == 0 || strcmp(cmd, "ALLSTOP") == 0 ||
      strcmp(cmd, "EMERGENCY") == 0) {
    triggerEmergencyStop();
    return true;
  }
  // ---- Normal Stop (smooth decel ramp -> coast, keeps FIRE & DEFEND untouched) ----
  if (strcmp(cmd, "STOP") == 0 || strcmp(cmd, "ST") == 0 || strcmp(cmd, "S") == 0) {
    setDriveCommand(0, 0, 0, src);
    return true;
  }

  // ---- Speed ("SP,{speed}") & PWM Ceiling ("PWM <80..200>") ----
  if (matchCmd(cmd, "SP", rest) || matchCmd(cmd, "SPEED", rest)) {
    const char* arg = skipDelims(rest);
    if (*arg != '\0') {
      setSpeedSettingCommand(atoi(arg));
      return true;
    }
    return false;
  }
  if (matchCmd(cmd, "PWM", rest)) {
    const char* arg = skipDelims(rest);
    if (*arg != '\0') {
      setMaxPwmCommand(atoi(arg));
      return true;
    }
    return false;
  }

  // ---- Explicit FIRE shorthands checked before single-letter "F" ----
  if (strcmp(cmd, "F_ON") == 0) {
    setFireCommand(true, src);
    return true;
  }
  if (strcmp(cmd, "F_OFF") == 0) {
    setFireCommand(false, src);
    return true;
  }

  // ---- Directional Movement (optional ",speed" / ":speed" / " speed") ----
  if (matchCmd(cmd, "FW", rest) || matchCmd(cmd, "FORWARD", rest) || matchCmd(cmd, "F", rest)) {
    setDriveCommand(0, parseSpeedPct(rest), 0, src);
    return true;
  }
  if (matchCmd(cmd, "BW", rest) || matchCmd(cmd, "BACKWARD", rest) ||
      matchCmd(cmd, "BACK", rest) || matchCmd(cmd, "B", rest)) {
    setDriveCommand(0, -parseSpeedPct(rest), 0, src);
    return true;
  }
  if (matchCmd(cmd, "SL", rest) || matchCmd(cmd, "LEFT", rest) || matchCmd(cmd, "L", rest)) {
    setDriveCommand(-parseSpeedPct(rest), 0, 0, src);
    return true;
  }
  if (matchCmd(cmd, "SR", rest) || matchCmd(cmd, "RIGHT", rest) || matchCmd(cmd, "R", rest)) {
    setDriveCommand(parseSpeedPct(rest), 0, 0, src);
    return true;
  }
  if (matchCmd(cmd, "FL", rest)) {
    int8_t spd = parseSpeedPct(rest);
    setDriveCommand(-spd, spd, 0, src);
    return true;
  }
  if (matchCmd(cmd, "FR", rest)) {
    int8_t spd = parseSpeedPct(rest);
    setDriveCommand(spd, spd, 0, src);
    return true;
  }
  if (matchCmd(cmd, "BL", rest)) {
    int8_t spd = parseSpeedPct(rest);
    setDriveCommand(-spd, -spd, 0, src);
    return true;
  }
  if (matchCmd(cmd, "BR", rest)) {
    int8_t spd = parseSpeedPct(rest);
    setDriveCommand(spd, -spd, 0, src);
    return true;
  }
  if (matchCmd(cmd, "RR", rest) || matchCmd(cmd, "CW", rest)) {
    setDriveCommand(0, 0, parseSpeedPct(rest), src);
    return true;
  }
  if (matchCmd(cmd, "RL", rest) || matchCmd(cmd, "CCW", rest)) {
    setDriveCommand(0, 0, -parseSpeedPct(rest), src);
    return true;
  }

  // ---- Proportional vector move: "MOVE x y r", "M x y r", or "x,y,r" ----
  {
    int vx = 0, vy = 0, vr = 0;
    if (sscanf(cmd, "MOVE %d %d %d", &vx, &vy, &vr) == 3 ||
        sscanf(cmd, "M %d %d %d", &vx, &vy, &vr) == 3 ||
        sscanf(cmd, "%d,%d,%d", &vx, &vy, &vr) == 3) {
      setDriveCommand(static_cast<int8_t>(vx), static_cast<int8_t>(vy), static_cast<int8_t>(vr), src);
      return true;
    }
  }

  // ---- FIRE TT motor ----
  if (matchCmd(cmd, "FIRE", rest)) {
    const char* arg = skipDelims(rest);
    if (*arg == '\0' || strcmp(arg, "TOGGLE") == 0) {
      toggleFireCommand(src);
      return true;
    }
    if (strcmp(arg, "ON") == 0 || strcmp(arg, "1") == 0) {
      setFireCommand(true, src);
      return true;
    }
    if (strcmp(arg, "OFF") == 0 || strcmp(arg, "0") == 0) {
      setFireCommand(false, src);
      return true;
    }
    return false;
  }

  // ---- DEFEND TT motor ----
  if (strcmp(cmd, "ON") == 0 || strcmp(cmd, "1") == 0) {
    if (src == CmdSource::BLE_TEXT && !BLE_CONTROL_DEFEND) return false;
    setDefendCommand(true, src);
    return true;
  }
  if (strcmp(cmd, "OFF") == 0 || strcmp(cmd, "0") == 0) {
    if (src == CmdSource::BLE_TEXT && !BLE_CONTROL_DEFEND) return false;
    setDefendCommand(false, src);
    return true;
  }
  if (matchCmd(cmd, "DEFEND", rest) || matchCmd(cmd, "DEFENSE", rest)) {
    if (src == CmdSource::BLE_TEXT && !BLE_CONTROL_DEFEND) return false;
    const char* arg = skipDelims(rest);
    if (*arg == '\0' || strcmp(arg, "TOGGLE") == 0) {
      toggleDefendCommand(src);
      return true;
    }
    if (strcmp(arg, "ON") == 0 || strcmp(arg, "1") == 0) {
      setDefendCommand(true, src);
      return true;
    }
    if (strcmp(arg, "OFF") == 0 || strcmp(arg, "0") == 0) {
      setDefendCommand(false, src);
      return true;
    }
    return false;
  }

  // ---- 4-Wheel Calibration ----
  if (matchCmd(cmd, "CAL", rest)) {
    const char* arg = skipDelims(rest);
    if (*arg == '\0' || strcmp(arg, "GET") == 0) {
      WheelCalib snap;
      portENTER_CRITICAL(&stateMux);
      snap = sharedCalib;
      portEXIT_CRITICAL(&stateMux);
      printWheelCalib("CAL GET ", snap);
      calibJustSavedAck.store(false);
      needCalibNotify.store(true);
      return true;
    }
    if (strcmp(arg, "SAVE") == 0) {
      needCalibSave.store(true);
      return true;
    }
    if (strcmp(arg, "RESET") == 0) {
      applyBinaryCalib(2, nullptr, nullptr);
      return true;
    }
    int a = 0, b = 0, c = 0, d = 0;
    if (sscanf(arg, "GAIN %d %d %d %d", &a, &b, &c, &d) == 4) {
      portENTER_CRITICAL(&stateMux);
      sharedCalib.gainPct[0] = static_cast<uint8_t>(constrain(a, CALIB_GAIN_MIN, CALIB_GAIN_MAX));
      sharedCalib.gainPct[1] = static_cast<uint8_t>(constrain(b, CALIB_GAIN_MIN, CALIB_GAIN_MAX));
      sharedCalib.gainPct[2] = static_cast<uint8_t>(constrain(c, CALIB_GAIN_MIN, CALIB_GAIN_MAX));
      sharedCalib.gainPct[3] = static_cast<uint8_t>(constrain(d, CALIB_GAIN_MIN, CALIB_GAIN_MAX));
      portEXIT_CRITICAL(&stateMux);
      calibJustSavedAck.store(false);
      needCalibNotify.store(true);
      return true;
    }
    if (sscanf(arg, "MIN %d %d %d %d", &a, &b, &c, &d) == 4) {
      portENTER_CRITICAL(&stateMux);
      sharedCalib.minPwm[0] = static_cast<uint8_t>(constrain(a, CALIB_MINPWM_MIN, CALIB_MINPWM_MAX));
      sharedCalib.minPwm[1] = static_cast<uint8_t>(constrain(b, CALIB_MINPWM_MIN, CALIB_MINPWM_MAX));
      sharedCalib.minPwm[2] = static_cast<uint8_t>(constrain(c, CALIB_MINPWM_MIN, CALIB_MINPWM_MAX));
      sharedCalib.minPwm[3] = static_cast<uint8_t>(constrain(d, CALIB_MINPWM_MIN, CALIB_MINPWM_MAX));
      portEXIT_CRITICAL(&stateMux);
      calibJustSavedAck.store(false);
      needCalibNotify.store(true);
      return true;
    }
    char wheel[4] = {0};
    int  gVal = 0, mVal = 0;
    int  matched = sscanf(arg, "%2s %d %d", wheel, &gVal, &mVal);
    if (matched >= 2) {
      int idx = -1;
      if (strcmp(wheel, "FL") == 0) idx = 0;
      else if (strcmp(wheel, "FR") == 0) idx = 1;
      else if (strcmp(wheel, "RL") == 0) idx = 2;
      else if (strcmp(wheel, "RR") == 0) idx = 3;
      if (idx >= 0) {
        portENTER_CRITICAL(&stateMux);
        sharedCalib.gainPct[idx] = static_cast<uint8_t>(constrain(gVal, CALIB_GAIN_MIN, CALIB_GAIN_MAX));
        if (matched >= 3) {
          sharedCalib.minPwm[idx] = static_cast<uint8_t>(constrain(mVal, CALIB_MINPWM_MIN, CALIB_MINPWM_MAX));
        }
        portEXIT_CRITICAL(&stateMux);
        calibJustSavedAck.store(false);
        needCalibNotify.store(true);
        return true;
      }
    }
    return false;
  }

  // ---- Photoresistor (LDR) Auto-Fire Config ----
  if (matchCmd(cmd, "LDR", rest)) {
    const char* arg = skipDelims(rest);
    if (*arg == '\0' || strcmp(arg, "GET") == 0) {
      Serial.printf(
        "[LDR]     adc=%d | thr=%d hys=%d | mode=%s | auto=%s | trigger=%d\n",
        ldrValueAtomic.load(),
        ldrThreshold.load(),
        LDR_HYSTERESIS,
        ldrDarkIsHigh.load() ? "DARK_HIGH" : "DARK_LOW",
        ldrAutoEnabled.load() ? "ON" : "OFF",
        ldrFireActive.load() ? 1 : 0
      );
      return true;
    }
    if (strcmp(arg, "ON") == 0 || strcmp(arg, "1") == 0) {
      ldrAutoEnabled.store(true);
      return true;
    }
    if (strcmp(arg, "OFF") == 0 || strcmp(arg, "0") == 0) {
      ldrAutoEnabled.store(false);
      return true;
    }
    if (strcmp(arg, "INV") == 0 || strcmp(arg, "INVERT") == 0) {
      ldrDarkIsHigh.store(!ldrDarkIsHigh.load());
      return true;
    }
    char* endPtr = nullptr;
    long  val    = strtol(arg, &endPtr, 10);
    if (endPtr != arg) {
      ldrThreshold.store(constrain(static_cast<int>(val), 100, 4000));
      return true;
    }
    return false;
  }

  return false;
}
