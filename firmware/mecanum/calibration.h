#pragma once

/**
 * @file    calibration.h
 * @brief   4-wheel gain & minPwm calibration with ESP32 NVS Flash persistence.
 *          Order: [0]=FL (MOTOR_B), [1]=FR (MOTOR_A), [2]=RL (MOTOR_C), [3]=RR (MOTOR_D)
 */

#include "config.h"
#include "robot_state.h"
#include "motor_driver.h"
#include <Preferences.h>
#include <string.h>

inline void applyWheelCalibToMotors(const WheelCalib& cal) {
  MOTOR_B.gain   = cal.gainPct[0] * 0.01f;
  MOTOR_B.minPwm = cal.minPwm[0];
  MOTOR_A.gain   = cal.gainPct[1] * 0.01f;
  MOTOR_A.minPwm = cal.minPwm[1];
  MOTOR_C.gain   = cal.gainPct[2] * 0.01f;
  MOTOR_C.minPwm = cal.minPwm[2];
  MOTOR_D.gain   = cal.gainPct[3] * 0.01f;
  MOTOR_D.minPwm = cal.minPwm[3];
}

inline void printWheelCalib(const char* tag, const WheelCalib& cal) {
#if DEBUG_SERIAL
  Serial.printf(
    "[%s] FL=%u%%/%u  FR=%u%%/%u  RL=%u%%/%u  RR=%u%%/%u\n",
    tag,
    cal.gainPct[0], cal.minPwm[0],
    cal.gainPct[1], cal.minPwm[1],
    cal.gainPct[2], cal.minPwm[2],
    cal.gainPct[3], cal.minPwm[3]
  );
#else
  (void)tag; (void)cal;
#endif
}

inline uint8_t calcCalibChecksum(const uint8_t* payload8) {
  uint8_t csum = CALIB_FLASH_MAGIC;
  for (int i = 0; i < 8; i++) csum ^= payload8[i];
  return csum;
}

inline void loadWheelCalibFromFlash() {
  Preferences prefs;
  WheelCalib  cal;
  bool        loaded = false;

  if (prefs.begin("mecanum", true)) {
    uint8_t buf[10];
    if (prefs.getBytesLength("wcal") == sizeof(buf) &&
        prefs.getBytes("wcal", buf, sizeof(buf)) == sizeof(buf) &&
        buf[0] == CALIB_FLASH_MAGIC &&
        buf[1] == calcCalibChecksum(&buf[2])) {
      for (int i = 0; i < 4; i++) {
        cal.gainPct[i] = static_cast<uint8_t>(constrain(static_cast<int>(buf[2 + i]), CALIB_GAIN_MIN, CALIB_GAIN_MAX));
        cal.minPwm[i]  = static_cast<uint8_t>(constrain(static_cast<int>(buf[6 + i]), CALIB_MINPWM_MIN, CALIB_MINPWM_MAX));
      }
      loaded = true;
    }
    prefs.end();
  }

  portENTER_CRITICAL(&stateMux);
  sharedCalib = cal;
  portEXIT_CRITICAL(&stateMux);
  applyWheelCalibToMotors(cal);
  calibSavedInFlash.store(loaded);

  if (loaded) {
    printWheelCalib("CAL LOAD", cal);
  } else {
    printWheelCalib("CAL DEF ", cal);
  }
}

inline void saveWheelCalibToFlash() {
  WheelCalib cal;
  portENTER_CRITICAL(&stateMux);
  cal = sharedCalib;
  portEXIT_CRITICAL(&stateMux);

  uint8_t buf[10];
  buf[0] = CALIB_FLASH_MAGIC;
  for (int i = 0; i < 4; i++) {
    buf[2 + i] = cal.gainPct[i];
    buf[6 + i] = cal.minPwm[i];
  }
  buf[1] = calcCalibChecksum(&buf[2]);

  Preferences prefs;
  bool ok = false;
  if (prefs.begin("mecanum", false)) {
    ok = (prefs.putBytes("wcal", buf, sizeof(buf)) == sizeof(buf));
    prefs.end();
  }

  calibSavedInFlash.store(ok);
  calibJustSavedAck.store(ok);
  needCalibNotify.store(true);
  printWheelCalib(ok ? "CAL SAVE" : "CAL ERR ", cal);
}

inline void applyBinaryCalib(uint8_t action, const uint8_t* gains, const uint8_t* mins) {
  if (action > 3) return;
  if (action == 3) {
    calibJustSavedAck.store(false);
    needCalibNotify.store(true);
    return;
  }

  WheelCalib next;
  if (action == 2) {
    // Reset to defaults and persist to Flash
    for (int i = 0; i < 4; i++) {
      next.gainPct[i] = CALIB_GAIN_DEFAULT;
      next.minPwm[i]  = CALIB_MINPWM_DEF;
    }
  } else {
    if (gains == nullptr || mins == nullptr) return;
    for (int i = 0; i < 4; i++) {
      next.gainPct[i] = static_cast<uint8_t>(constrain(static_cast<int>(gains[i]), CALIB_GAIN_MIN, CALIB_GAIN_MAX));
      next.minPwm[i]  = static_cast<uint8_t>(constrain(static_cast<int>(mins[i]),  CALIB_MINPWM_MIN, CALIB_MINPWM_MAX));
    }
  }

  bool changed = false;
  portENTER_CRITICAL(&stateMux);
  changed     = (memcmp(&sharedCalib, &next, sizeof(WheelCalib)) != 0);
  sharedCalib = next;
  portEXIT_CRITICAL(&stateMux);

  if (action == 1 || action == 2) {
    needCalibSave.store(true);
  } else if (changed) {
    calibJustSavedAck.store(false);
    printWheelCalib("CAL LIVE", next);
  }
}
