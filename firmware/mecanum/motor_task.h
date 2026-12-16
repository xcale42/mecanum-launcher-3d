#pragma once

/**
 * @file    motor_task.h
 * @brief   50 Hz FreeRTOS motor control loop (Core 1, Priority 2):
 *          - BLE binary failsafe (does not affect MQTT defense or BLE text/HTTP)
 *          - E-STOP hard dynamic brake
 *          - LDR photoresistor auto-fire (EMA + Schmitt hysteresis + debounce)
 *          - Mecanum vector kinematic ramp + per-wheel reversal guard
 */

#include "config.h"
#include "robot_state.h"
#include "motor_driver.h"
#include "calibration.h"
#include <esp_task_wdt.h>
#include <math.h>

inline void motorControlTask(void* pvParameters) {
  (void)pvParameters;
  bool wdtSubscribed = (esp_task_wdt_add(nullptr) == ESP_OK);

  TickType_t       lastWakeTime = xTaskGetTickCount();
  const TickType_t frequency    = pdMS_TO_TICKS(20); // 50 Hz

  float      curX = 0.0f, curY = 0.0f, curR = 0.0f;
  WheelGuard guardFL, guardFR, guardRL, guardRR;

  uint32_t lastEstopSeq     = 0;
  bool     hardBraking      = false;
  uint32_t hardBrakeStartMs = 0;
  uint32_t hardBrakeDurMs   = 0;

  // Photoresistor (LDR) EMA filter, Schmitt trigger, debounce, and E-STOP clear latch
  int  ldrFiltered            = analogRead(PIN_LDR);
  bool ldrTriggered           = false;
  int  ldrDebounceCount       = 0;
  bool ldrWaitClearAfterEstop = false;
  ldrValueAtomic.store(ldrFiltered);

  for (;;) {
    if (wdtSubscribed) {
      esp_task_wdt_reset();
    }

    uint32_t now        = millis();
    bool     bleAlive   = deviceConnected.load();
    bool     binTripped = false;

    // Atomically snapshot shared command & wheel calibration state, and enforce 500ms
    // heartbeat timeout ONLY on 0xCC binary stream controls (MQTT defense / BLE text / HTTP unaffected).
    RobotControlState cmd;
    WheelCalib        cal;
    portENTER_CRITICAL(&stateMux);
    bool binTimedOut = (!bleAlive) || (now - sharedState.lastBinMs > BIN_FAILSAFE_MS);
    if (binTimedOut) {
      if (sharedState.driveSource == CmdSource::BLE_BIN) {
        sharedState.x           = 0;
        sharedState.y           = 0;
        sharedState.r           = 0;
        sharedState.driveSource = CmdSource::NONE;
        binTripped              = true;
      }
      if (sharedState.fireSource == CmdSource::BLE_BIN) {
        sharedState.fireOn     = false;
        sharedState.fireSource = CmdSource::NONE;
      }
      sharedState.defendBleBin = false;
    }
    cmd = sharedState;
    cal = sharedCalib;
    portEXIT_CRITICAL(&stateMux);

    applyWheelCalibToMotors(cal);

    // ---- Emergency Stop (E-STOP): bypass ramp, cut FIRE/DEFEND, lock 500ms hard brake ----
    bool estopTriggered = (cmd.estopSeq != lastEstopSeq);
    if (estopTriggered) {
      lastEstopSeq = cmd.estopSeq;
#if DEBUG_SERIAL
      Serial.println("[E-STOP]   Hard dynamic brake (500ms) + FIRE/DEFEND OFF");
#endif
      curX = curY = curR = 0.0f;
      guardFL.reset();
      guardFR.reset();
      guardRL.reset();
      guardRR.reset();
      hardBraking      = true;
      hardBrakeStartMs = now;
      hardBrakeDurMs   = ESTOP_BRAKE_MS;
      estopActive.store(true);
      if (ldrTriggered) {
        // Keep LDR auto-fire locked out after E-STOP until the ball/obstruction clears
        ldrWaitClearAfterEstop = true;
      }
    } else if (binTripped) {
#if DEBUG_SERIAL
      Serial.println("[FAILSAFE] BLE binary timeout -> hard brake (400ms)");
#endif
      curX = curY = curR = 0.0f;
      guardFL.reset();
      guardFR.reset();
      guardRL.reset();
      guardRR.reset();
      hardBraking      = true;
      hardBrakeStartMs = now;
      hardBrakeDurMs   = FAILSAFE_BRAKE_MS;
    }

    // ---- Photoresistor (LDR on GPIO 34) Auto-Fire with EMA + Hysteresis + Debounce ----
    int  ldrRaw = analogRead(PIN_LDR);
    ldrFiltered = (ldrFiltered * 3 + ldrRaw) / 4;
    ldrValueAtomic.store(ldrFiltered);

    bool ldrAuto   = ldrAutoEnabled.load();
    bool darkHigh  = ldrDarkIsHigh.load();
    int  thr       = ldrThreshold.load();
    bool wantLdrOn = ldrTriggered;
    if (!ldrAuto) {
      wantLdrOn              = false;
      ldrWaitClearAfterEstop = false;
    } else if (darkHigh) {
      if (!ldrTriggered && ldrFiltered >= thr) {
        wantLdrOn = true;
      } else if (ldrTriggered && ldrFiltered <= max(0, thr - LDR_HYSTERESIS)) {
        wantLdrOn = false;
      }
    } else {
      if (!ldrTriggered && ldrFiltered <= thr) {
        wantLdrOn = true;
      } else if (ldrTriggered && ldrFiltered >= min(4095, thr + LDR_HYSTERESIS)) {
        wantLdrOn = false;
      }
    }

    if (wantLdrOn != ldrTriggered) {
      ldrDebounceCount++;
      if (ldrDebounceCount >= LDR_DEBOUNCE_TICKS) {
        ldrTriggered     = wantLdrOn;
        ldrDebounceCount = 0;
        if (!ldrTriggered) {
          ldrWaitClearAfterEstop = false;
        }
#if DEBUG_SERIAL
        Serial.printf(
          "[LDR]     adc=%d (thr=%d) -> AUTO FIRE %s%s\n",
          ldrFiltered,
          thr,
          ldrTriggered ? "ON" : "OFF",
          (ldrTriggered && ldrWaitClearAfterEstop) ? " (E-STOP HELD)" : ""
        );
#endif
      }
    } else {
      ldrDebounceCount = 0;
    }

    bool estopBlocking = estopActive.load();
    if (estopBlocking && ldrTriggered) {
      // Keep LDR auto-fire locked out after E-STOP until the ball/obstruction clears
      ldrWaitClearAfterEstop = true;
    }

    bool ldrFireNow = ldrAuto && ldrTriggered && !ldrWaitClearAfterEstop;
    ldrFireActive.store(ldrFireNow);

    bool effectiveFire   = (!estopBlocking) && (cmd.fireOn || ldrFireNow);
    bool effectiveDefend = (!estopBlocking) && cmd.isDefendOn();

    if (needMotorPinReclaim.exchange(false)) {
      reclaimAllMotorDirPins();
      reclaimAuxL298NPins(effectiveFire, effectiveDefend);
#if DEBUG_SERIAL
      Serial.println("[GPIO] Reclaimed drive & aux L298N IN pins (RTC/DAC/ADC2 detached)");
#endif
    }

    // Drive aux L298N IN1 (FIRE: manual OR LDR auto-fire) and IN3 (DEFEND); IN2/IN4=GND, ENA/ENB jumpers ON
    digitalWrite(PIN_FIRE,   effectiveFire   ? HIGH : LOW);
    digitalWrite(PIN_DEFEND, effectiveDefend ? HIGH : LOW);

    bool cmdActive = (cmd.x != 0 || cmd.y != 0 || cmd.r != 0);

    if (hardBraking && !cmdActive && (now - hardBrakeStartMs < hardBrakeDurMs)) {
      MOTOR_B.brake();
      MOTOR_A.brake();
      MOTOR_C.brake();
      MOTOR_D.brake();
    } else {
      if (hardBraking) {
        hardBraking = false;
        estopActive.store(false);
      }

      float tgtX = constrain(cmd.x / SLIDER_MAX, -1.0f, 1.0f);
      float tgtY = constrain(cmd.y / SLIDER_MAX, -1.0f, 1.0f);
      float tgtR = constrain(cmd.r / SLIDER_MAX, -1.0f, 1.0f);

      rampKinematics(curX, curY, curR, tgtX, tgtY, tgtR);

      bool vecActive = (fabsf(curX) > 1e-3f || fabsf(curY) > 1e-3f || fabsf(curR) > 1e-3f);
      int  tgtFL = 0, tgtFR = 0, tgtRL = 0, tgtRR = 0;

      if (vecActive) {
        float fl = (curY + curX + curR) * MOTOR_B.gain;
        float fr = (curY - curX - curR) * MOTOR_A.gain;
        float rl = (curY - curX + curR) * MOTOR_C.gain;
        float rr = (curY + curX - curR) * MOTOR_D.gain;

        float maxMag = max(max(fabsf(fl), fabsf(fr)), max(fabsf(rl), fabsf(rr)));
        if (maxMag > 1.0f) {
          fl /= maxMag; fr /= maxMag; rl /= maxMag; rr /= maxMag;
          maxMag = 1.0f;
        }

        float wheelDeadband = max(MOTOR_ABS_DEADBAND, MOTOR_REL_DEADBAND * maxMag);
        tgtFL = ratioToPWM(fl, MOTOR_B.minPwm, cmd.maxPwm, wheelDeadband);
        tgtFR = ratioToPWM(fr, MOTOR_A.minPwm, cmd.maxPwm, wheelDeadband);
        tgtRL = ratioToPWM(rl, MOTOR_C.minPwm, cmd.maxPwm, wheelDeadband);
        tgtRR = ratioToPWM(rr, MOTOR_D.minPwm, cmd.maxPwm, wheelDeadband);
      }

      bool revBrakeFL = false, revBrakeFR = false, revBrakeRL = false, revBrakeRR = false;
      int  outFL = guardFL.apply(tgtFL, MOTOR_B.minPwm, revBrakeFL);
      int  outFR = guardFR.apply(tgtFR, MOTOR_A.minPwm, revBrakeFR);
      int  outRL = guardRL.apply(tgtRL, MOTOR_C.minPwm, revBrakeRL);
      int  outRR = guardRR.apply(tgtRR, MOTOR_D.minPwm, revBrakeRR);

      bool anyDriving = (outFL != 0 || outFR != 0 || outRL != 0 || outRR != 0);
      bool anyRevHold = (revBrakeFL || revBrakeFR || revBrakeRL || revBrakeRR);

      if (cmdActive || anyDriving || anyRevHold) {
        (revBrakeFL || (vecActive && outFL == 0)) ? MOTOR_B.brake() : MOTOR_B.drive(outFL);
        (revBrakeFR || (vecActive && outFR == 0)) ? MOTOR_A.brake() : MOTOR_A.drive(outFR);
        (revBrakeRL || (vecActive && outRL == 0)) ? MOTOR_C.brake() : MOTOR_C.drive(outRL);
        (revBrakeRR || (vecActive && outRR == 0)) ? MOTOR_D.brake() : MOTOR_D.drive(outRR);
      } else {
        // Normal STOP: smooth kinematic decel finishes into freewheel coast (distinct from E-STOP hard brake)
        MOTOR_B.coast();
        MOTOR_A.coast();
        MOTOR_C.coast();
        MOTOR_D.coast();
        guardFL.reset();
        guardFR.reset();
        guardRL.reset();
        guardRR.reset();
      }
    }

    vTaskDelayUntil(&lastWakeTime, frequency);
  }
}
