/**
 * Default ESP32 Team14 Mecanum Firmware Sketch & Arduino IDE 2.x Syntax Highlighter
 *
 * Provides the built-in default .ino source code for the 4-wheel Mecanum robot
 * along with HTML escaping and Arduino IDE 2.x token syntax highlighting.
 */
(() => {
  'use strict';

  const DEFAULT_FULL_SKETCH = [
    '#include <BLEDevice.h>',
    '#include <BLEServer.h>',
    '#include <BLEUtils.h>',
    '#include <BLE2902.h>',
    '#include <atomic>',
    '#include <math.h>',
    '',
    '#define DEVICE_NAME   "team14"',
    '#define SERVICE_UUID  "6E400001-B5A3-F393-E0A9-E50E24DCCA9E"',
    '#define CHAR_RX_UUID  "6E400002-B5A3-F393-E0A9-E50E24DCCA9E"',
    '#define CHAR_TX_UUID  "6E400003-B5A3-F393-E0A9-E50E24DCCA9E"',
    '',
    'constexpr uint8_t PKT_BATTERY = 0xBB;',
    'constexpr uint8_t PKT_CONTROL = 0xCC;',
    '',
    'constexpr int PIN_FIRE    = 19;',
    'constexpr int PIN_DEFEND  = 13;',
    'constexpr int BAT_ADC_PIN = 34;',
    '',
    'constexpr uint32_t FAILSAFE_TIMEOUT_MS = 400;',
    'constexpr uint32_t PWM_FREQ_HZ         = 50;',
    'constexpr uint8_t  PWM_RES_BITS        = 8;',
    '',
    'constexpr float SLIDER_MAX  = 100.0f;',
    'constexpr int   MAX_PWM     = 150;',
    'constexpr int   STEP_MIN    = 3;',
    'constexpr int   STEP_MAX    = 10;',
    'constexpr int   STEP_DECEL  = 15;',
    'constexpr float LOG_CURVE_K = 9.0f;',
    '',
    'struct Motor {',
    '  int   in1;',
    '  int   in2;',
    '  int   en;',
    '  bool  inverted;',
    '  int   minPwm;',
    '  float gain;',
    '',
    '  void init() {',
    '    pinMode(in1, OUTPUT);',
    '    pinMode(in2, OUTPUT);',
    '    ledcAttach(en, PWM_FREQ_HZ, PWM_RES_BITS);',
    '    coast();',
    '  }',
    '',
    '  void coast() {',
    '    digitalWrite(in1, LOW);',
    '    digitalWrite(in2, LOW);',
    '    ledcWrite(en, 0);',
    '  }',
    '',
    '  void brake() {',
    '    digitalWrite(in1, HIGH);',
    '    digitalWrite(in2, HIGH);',
    '    ledcWrite(en, 255);',
    '  }',
    '',
    '  void drive(int power) {',
    '    if (inverted) power = -power;',
    '    power = constrain(power, -MAX_PWM, MAX_PWM);',
    '    if (power > 0) {',
    '      digitalWrite(in1, HIGH);',
    '      digitalWrite(in2, LOW);',
    '      ledcWrite(en, power);',
    '    } else if (power < 0) {',
    '      digitalWrite(in1, LOW);',
    '      digitalWrite(in2, HIGH);',
    '      ledcWrite(en, -power);',
    '    } else {',
    '      coast();',
    '    }',
    '  }',
    '};',
    '',
    'static Motor MOTOR_A = {32, 33, 27, false, 20, 1.00f};',
    'static Motor MOTOR_B = {26, 25, 14, false, 20, 1.00f};',
    'static Motor MOTOR_C = {22, 21, 23, false, 20, 1.00f};',
    'static Motor MOTOR_D = {16, 17, 18, false, 20, 1.00f};',
    '',
    'int ratioToPWM(float ratio, int minPwm) {',
    '  float mag = fabsf(ratio);',
    '  if (mag < 0.01f) return 0;',
    '  int pwm = static_cast<int>(roundf(minPwm + mag * (MAX_PWM - minPwm)));',
    '  pwm = constrain(pwm, minPwm, MAX_PWM);',
    '  return (ratio > 0) ? pwm : -pwm;',
    '}',
    '',
    'int rampPWM(int current, int target, int minPwm) {',
    '  if (current == target) return target;',
    '  if ((current > 0 && target < 0) || (current < 0 && target > 0)) {',
    '    return (current > 0) ? max(current - STEP_DECEL, 0) : min(current + STEP_DECEL, 0);',
    '  }',
    '  if (current == 0 && abs(target) >= minPwm) {',
    '    return (target > 0) ? minPwm : -minPwm;',
    '  }',
    '  if (abs(target) > abs(current)) {',
    '    float norm = constrain(abs(current) / static_cast<float>(MAX_PWM), 0.0f, 1.0f);',
    '    float logFactor = logf(1.0f + LOG_CURVE_K * norm) / logf(1.0f + LOG_CURVE_K);',
    '    int step = static_cast<int>(roundf(STEP_MIN + logFactor * (STEP_MAX - STEP_MIN)));',
    '    return (target > current) ? min(current + step, target) : max(current - step, target);',
    '  }',
    '  return (target > current) ? min(current + STEP_DECEL, target) : max(current - STEP_DECEL, target);',
    '}',
    '',
    'void motorControlTask(void* pvParameters) {',
    '  TickType_t lastWakeTime = xTaskGetTickCount();',
    '  const TickType_t frequency = pdMS_TO_TICKS(20);',
    '  ControlCmd activeCmd = {0, 0, 0, 0, 0};',
    '  int curFL = 0, curFR = 0, curRL = 0, curRR = 0;',
    '',
    '  for (;;) {',
    '    ControlCmd incoming;',
    '    if (xQueueReceive(cmdQueue, &incoming, 0) == pdTRUE) activeCmd = incoming;',
    '    bool isAlive = deviceConnected.load() && (millis() - activeCmd.timestamp <= FAILSAFE_TIMEOUT_MS);',
    '',
    '    if (!isAlive) {',
    '      curFL = curFR = curRL = curRR = 0;',
    '      MOTOR_B.brake(); MOTOR_A.brake(); MOTOR_C.brake(); MOTOR_D.brake();',
    '      digitalWrite(PIN_FIRE, LOW);',
    '      digitalWrite(PIN_DEFEND, LOW);',
    '    } else {',
    '      digitalWrite(PIN_FIRE,   (activeCmd.flags & 0x01) ? HIGH : LOW);',
    '      digitalWrite(PIN_DEFEND, (activeCmd.flags & 0x02) ? HIGH : LOW);',
    '      float x = constrain(activeCmd.x / SLIDER_MAX, -1.0f, 1.0f);',
    '      float y = constrain(activeCmd.y / SLIDER_MAX, -1.0f, 1.0f);',
    '      float r = constrain(activeCmd.r / SLIDER_MAX, -1.0f, 1.0f);',
    '      int tgtFL = 0, tgtFR = 0, tgtRL = 0, tgtRR = 0;',
    '      bool isMoving = (x != 0.0f || y != 0.0f || r != 0.0f);',
    '      if (isMoving) {',
    '        float fl = (y + x + r) * MOTOR_B.gain;',
    '        float fr = (y - x - r) * MOTOR_A.gain;',
    '        float rl = (y - x + r) * MOTOR_C.gain;',
    '        float rr = (y + x - r) * MOTOR_D.gain;',
    '        float maxMag = max(max(fabsf(fl), fabsf(fr)), max(fabsf(rl), fabsf(rr)));',
    '        if (maxMag > 1.0f) { fl /= maxMag; fr /= maxMag; rl /= maxMag; rr /= maxMag; }',
    '        tgtFL = ratioToPWM(fl, MOTOR_B.minPwm);',
    '        tgtFR = ratioToPWM(fr, MOTOR_A.minPwm);',
    '        tgtRL = ratioToPWM(rl, MOTOR_C.minPwm);',
    '        tgtRR = ratioToPWM(rr, MOTOR_D.minPwm);',
    '      }',
    '      curFL = rampPWM(curFL, tgtFL, MOTOR_B.minPwm);',
    '      curFR = rampPWM(curFR, tgtFR, MOTOR_A.minPwm);',
    '      curRL = rampPWM(curRL, tgtRL, MOTOR_C.minPwm);',
    '      curRR = rampPWM(curRR, tgtRR, MOTOR_D.minPwm);',
    '      (isMoving && curFL == 0) ? MOTOR_B.brake() : MOTOR_B.drive(curFL);',
    '      (isMoving && curFR == 0) ? MOTOR_A.brake() : MOTOR_A.drive(curFR);',
    '      (isMoving && curRL == 0) ? MOTOR_C.brake() : MOTOR_C.drive(curRL);',
    '      (isMoving && curRR == 0) ? MOTOR_D.brake() : MOTOR_D.drive(curRR);',
    '      if (curFL != 0 || curFR != 0 || curRL != 0 || curRR != 0) lastMotorActiveMs.store(millis());',
    '    }',
    '    vTaskDelayUntil(&lastWakeTime, frequency);',
    '  }',
    '}',
    '',
    'void setup() {',
    '  Serial.begin(115200);',
    '  pinMode(PIN_FIRE, OUTPUT);',
    '  pinMode(PIN_DEFEND, OUTPUT);',
    '  MOTOR_A.init(); MOTOR_B.init(); MOTOR_C.init(); MOTOR_D.init();',
    '  cmdQueue = xQueueCreate(1, sizeof(ControlCmd));',
    '  initBLE();',
    '  xTaskCreatePinnedToCore(bleMonitorTask,   "BLE_Monitor", 3072, nullptr, 1, nullptr, 0);',
    '  xTaskCreatePinnedToCore(motorControlTask, "Motor_Ctrl",  4096, nullptr, 2, nullptr, 1);',
    '}',
    '',
    'void loop() {',
    '  vTaskDelay(portMAX_DELAY);',
    '}'
  ].join('\n');

  // ==================== AUTHENTIC ARDUINO IDE 2.x SYNTAX HIGHLIGHTER ====================
  function escapeHtml(str) {
    return str
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;');
  }

  function highlightArduinoLine(rawLine) {
    const escaped = escapeHtml(rawLine);
    const tokenRegex = /(\/\/.*$|#(?:include|define|undef|ifndef|ifdef|if|elif|else|endif|pragma)\b|\b(?:void|int|float|double|long|short|bool|boolean|char|byte|uint8_t|int8_t|uint16_t|int16_t|uint32_t|int32_t|size_t|TickType_t|ControlCmd|Motor|inline|static|const|constexpr|struct|class|enum|auto|unsigned|String|public|private)\b|\b(?:do|default|delay|analogWrite|digitalRead|analogRead|Serial|xTaskCreate|if|else|for|while|return|switch|case|break|continue|static_cast|constrain|map|max|min|abs|fabs|fabsf|round|roundf|floor|floorf|ceil|ceilf|sqrt|sqrtf|pow|powf|log|logf|log10|log10f|exp|expf|sin|sinf|cos|cosf|tan|tanf|atan2|atan2f|sq|radians|degrees|pinMode|digitalWrite|ledcAttach|ledcWrite|millis|vTaskDelay|vTaskDelayUntil|xQueueCreate|xQueueReceive|xTaskCreatePinnedToCore|pdMS_TO_TICKS|portMAX_DELAY|HIGH|LOW|OUTPUT|pdTRUE)\b|\b0x[0-9a-fA-F]+\b|\b\d+(?:\.\d+)?f?\b)/g;

    return escaped.replace(tokenRegex, (match) => {
      if (match.startsWith('//')) {
        return `<span class="ard-cm">${match}</span>`;
      }
      if (match.startsWith('#')) {
        return `<span class="ard-prep">${match}</span>`;
      }
      if (/^(?:void|int|float|double|long|short|bool|boolean|char|byte|uint8_t|int8_t|uint16_t|int16_t|uint32_t|int32_t|size_t|TickType_t|ControlCmd|Motor|inline|static|const|constexpr|struct|class|enum|auto|unsigned|String|public|private)$/.test(match)) {
        return `<span class="ard-type">${match}</span>`;
      }
      if (/^(?:0x|\d)/.test(match)) {
        return `<span class="ard-num">${match}</span>`;
      }
      return `<span class="ard-ctrl">${match}</span>`;
    });
  }

  window.MecanumFirmware = Object.freeze({
    DEFAULT_FULL_SKETCH,
    escapeHtml,
    highlightArduinoLine
  });
})();
