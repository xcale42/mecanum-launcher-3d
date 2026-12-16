#pragma once

/**
 * @file    motor_driver.h
 * @brief   L298N drive & aux motor hardware abstraction, reversal guard, and kinematics math.
 */

#include "config.h"
#include "robot_state.h"
#include <driver/gpio.h>
#include <driver/rtc_io.h>
#include <math.h>

// ============================================================================
// Drive Motor & Polarity Reversal Guard
// ============================================================================

struct Motor {
  int       in1;
  int       in2;
  int       en;
  bool      inverted;
  int       minPwm;
  float     gain;
  MotorMode mode;

  // Re-assert digital GPIO ownership on IN1/IN2 (detaches RTC/DAC/ADC2 mux
  // interference on GPIO 25/26 after Wi-Fi/BLE RF startup or connection).
  void reclaimDirPins() {
    ledcWrite(en, 0);
    const int pins[2] = { in1, in2 };
    for (int p : pins) {
      gpio_num_t g = static_cast<gpio_num_t>(p);
      if (rtc_gpio_is_valid_gpio(g)) {
        rtc_gpio_deinit(g);
      }
      gpio_reset_pin(g);
      pinMode(p, OUTPUT);
      digitalWrite(p, LOW);
    }
    mode = MotorMode::COAST;
  }

  void init() {
    ledcAttach(en, PWM_FREQ_HZ, PWM_RES_BITS);
    ledcWrite(en, 0);
    reclaimDirPins();
    coast();
  }

  void coast() {
    ledcWrite(en, 0);
    digitalWrite(in1, LOW);
    digitalWrite(in2, LOW);
    mode = MotorMode::COAST;
  }

  void brake() {
    if (mode != MotorMode::BRAKE) {
      ledcWrite(en, 0); // Disable output before changing bridge state
      // Lower-bridge dynamic brake (IN1=LOW, IN2=LOW, EN=255): fail-safe if a direction wire loosens
      digitalWrite(in1, LOW);
      digitalWrite(in2, LOW);
      mode = MotorMode::BRAKE;
    }
    ledcWrite(en, BRAKE_PWM);
  }

  void drive(int power) {
    if (inverted) power = -power;
    power = constrain(power, -PWM_LIMIT_MAX, PWM_LIMIT_MAX);

    if (power > 0) {
      if (mode != MotorMode::FWD) {
        ledcWrite(en, 0); // Prevent microsecond full-duty pulse during brake/dir transition
        digitalWrite(in1, HIGH);
        digitalWrite(in2, LOW);
        mode = MotorMode::FWD;
      }
      ledcWrite(en, power);
    } else if (power < 0) {
      if (mode != MotorMode::REV) {
        ledcWrite(en, 0);
        digitalWrite(in1, LOW);
        digitalWrite(in2, HIGH);
        mode = MotorMode::REV;
      }
      ledcWrite(en, -power);
    } else {
      coast();
    }
  }
};

struct WheelGuard {
  int lastDir   = 0; /**< Last active spin direction (-1, 0, +1). */
  int outPwm    = 0; /**< Last applied PWM output. */
  int holdTicks = 0; /**< Remaining reversal brake-hold ticks. */

  void reset() {
    lastDir   = 0;
    outPwm    = 0;
    holdTicks = 0;
  }

  int apply(int targetPwm, int minPwm, bool& wantBrake) {
    wantBrake = false;
    int dir = (targetPwm > 0) ? 1 : (targetPwm < 0 ? -1 : 0);

    // Enforce dynamic braking hold whenever polarity flips to prevent back-EMF brownouts
    if (lastDir != 0 && dir != 0 && dir != lastDir) {
      holdTicks = REVERSE_HOLD_TICKS;
      lastDir   = 0;
      outPwm    = 0;
    }

    if (holdTicks > 0) {
      holdTicks--;
      outPwm    = 0;
      wantBrake = true;
      return 0;
    }

    if (dir == 0) {
      outPwm = 0;
      return 0;
    }

    lastDir = dir;

    // Smooth recovery when re-engaging from 0 directly into a high target PWM
    if (outPwm == 0 && abs(targetPwm) > minPwm) {
      outPwm = (targetPwm > 0) ? minPwm : -minPwm;
    } else if (abs(targetPwm) > abs(outPwm) + WHEEL_RECOVERY_STEP) {
      outPwm += (targetPwm > outPwm) ? WHEEL_RECOVERY_STEP : -WHEEL_RECOVERY_STEP;
    } else {
      outPwm = targetPwm;
    }
    return outPwm;
  }
};

// ============================================================================
// Global Motor Instances & GPIO Reclaim Helpers
// ============================================================================

Motor MOTOR_A = {26, 25, 14, false, 50, 1.00f, MotorMode::COAST}; /**< Front-Right (FR) */
Motor MOTOR_B = {32, 33, 27, true,  50, 1.00f, MotorMode::COAST}; /**< Front-Left (FL) */
Motor MOTOR_C = {22, 21, 23, true,  50, 1.00f, MotorMode::COAST}; /**< Rear-Left (RL) */
Motor MOTOR_D = {16, 17, 18, false, 50, 1.00f, MotorMode::COAST}; /**< Rear-Right (RR) */

inline void initAllMotors() {
  MOTOR_A.init();
  MOTOR_B.init();
  MOTOR_C.init();
  MOTOR_D.init();
}

inline void reclaimAllMotorDirPins() {
  MOTOR_A.reclaimDirPins();
  MOTOR_B.reclaimDirPins();
  MOTOR_C.reclaimDirPins();
  MOTOR_D.reclaimDirPins();
}

// Re-assert digital GPIO ownership on aux L298N IN1/IN3 pins (GPIO 19 & GPIO 13;
// GPIO 13 is ADC2_CH4/RTC_GPIO14 so detaching RTC/ADC2 mux avoids Wi-Fi glitches).
inline void reclaimAuxL298NPins(bool fireOn, bool defendOn) {
  const int  pins[2]   = { PIN_FIRE, PIN_DEFEND };
  const bool states[2] = { fireOn,   defendOn   };
  for (int i = 0; i < 2; i++) {
    gpio_num_t g = static_cast<gpio_num_t>(pins[i]);
    if (rtc_gpio_is_valid_gpio(g)) {
      rtc_gpio_deinit(g);
    }
    gpio_reset_pin(g);
    pinMode(pins[i], OUTPUT);
    digitalWrite(pins[i], states[i] ? HIGH : LOW);
  }
}

// ============================================================================
// Kinematics & PWM Math Helpers
// ============================================================================

inline int decodeMaxPwm(uint8_t flags) {
  uint8_t code = (flags >> 2) & 0x3F;
  if (code == 0) return DEFAULT_MAX_PWM;
  return constrain(78 + static_cast<int>(code) * 2, PWM_LIMIT_MIN, PWM_LIMIT_MAX);
}

inline void rampKinematics(float& cx, float& cy, float& cr, float tx, float ty, float tr) {
  float dx   = tx - cx;
  float dy   = ty - cy;
  float dr   = tr - cr;
  float dist = sqrtf(dx * dx + dy * dy + dr * dr);

  if (dist < 1e-4f) {
    cx = tx; cy = ty; cr = tr;
    return;
  }

  float curMag  = sqrtf(cx * cx + cy * cy + cr * cr);
  float dot     = cx * dx + cy * dy + cr * dr;
  bool  isAccel = (curMag < 1e-4f) || (dot > 0.0f);
  float step    = KIN_DECEL_STEP;

  if (isAccel) {
    static const float INV_LOG_DENOM = 1.0f / logf(1.0f + LOG_CURVE_K);
    float norm      = constrain(curMag, 0.0f, 1.0f);
    float logFactor = logf(1.0f + LOG_CURVE_K * norm) * INV_LOG_DENOM;
    step            = KIN_ACCEL_MIN + logFactor * (KIN_ACCEL_MAX - KIN_ACCEL_MIN);
  }

  if (dist <= step) {
    cx = tx; cy = ty; cr = tr;
  } else {
    float s = step / dist;
    cx += dx * s;
    cy += dy * s;
    cr += dr * s;
  }
}

inline int ratioToPWM(float ratio, int minPwm, int maxPwm, float deadband) {
  float mag = fabsf(ratio);
  if (mag < deadband) return 0;
  float remapped = constrain((mag - deadband) / max(1e-3f, 1.0f - deadband), 0.0f, 1.0f);
  int   ceilPwm  = max(minPwm, constrain(maxPwm, PWM_LIMIT_MIN, PWM_LIMIT_MAX));
  int   pwm      = static_cast<int>(roundf(minPwm + remapped * (ceilPwm - minPwm)));
  pwm            = constrain(pwm, minPwm, ceilPwm);
  return (ratio > 0) ? pwm : -pwm;
}
