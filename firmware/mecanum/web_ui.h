#pragma once

/**
 * @file    web_ui.h
 * @brief   Built-in Wi-Fi HTTP Web Controller (http://<ESP32_IP>/).
 */

#include "config.h"
#include "robot_state.h"
#include "command_parser.h"

#if ENABLE_WEB_UI

#include <WebServer.h>
#include <stdio.h>

WebServer webServer(80);
bool      webServerStarted = false;

const char WEB_UI_HTML[] PROGMEM = R"rawliteral(<!DOCTYPE html>
<html lang="zh-Hant">
<head>
<meta charset="UTF-8">
<meta name="viewport" content="width=device-width,initial-scale=1,maximum-scale=1,user-scalable=no">
<title>Mecanum Robot Web Control</title>
<style>
*{box-sizing:border-box;user-select:none;-webkit-user-select:none;touch-action:manipulation}
body{margin:0;background:#000;color:#fff;font-family:-apple-system,BlinkMacSystemFont,"Segoe UI",sans-serif;display:flex;flex-direction:column;min-height:100dvh;padding:10px;gap:10px}
.bar{display:flex;flex-wrap:wrap;gap:6px;align-items:center;justify-content:space-between;background:#111;border:1px solid #333;border-radius:10px;padding:8px}
.pill{font-size:12px;font-weight:700;padding:4px 8px;border:1px solid #444;border-radius:7px;font-variant-numeric:tabular-nums}
.wrap{flex:1;display:grid;grid-template-columns:1fr auto;gap:12px;align-items:center;max-width:760px;width:100%;margin:0 auto}
@media(max-width:560px){.wrap{grid-template-columns:1fr}}
.pad{display:grid;grid-template-columns:repeat(3,1fr);gap:8px}
.side{display:flex;flex-direction:column;gap:8px;min-width:136px}
.row{display:flex;gap:6px}
button{background:#111;color:#fff;border:1.5px solid #3a3a3a;border-radius:10px;padding:14px 10px;font-size:14px;font-weight:800;cursor:pointer}
button:active,button.on{background:#fff;color:#000;border-color:#fff}
button.stop{border-color:#888;color:#ccc}
button.estop{border-color:#ef4444;color:#ef4444;background:#1a0505}
button.estop:active,button.estop.on{background:#ef4444;color:#fff;border-color:#ef4444}
.pwm-row button{padding:8px 6px;font-size:12px;flex:1}
</style>
</head>
<body>
<div class="bar">
  <span id="net" class="pill">WEB · MQTT:-- · BLE:--</span>
  <span id="pwm" class="pill">PWM: 150</span>
</div>
<div class="wrap">
  <div class="pad">
    <button data-hold="FL">&#8598; FL</button>
    <button data-hold="F">&#8593; F</button>
    <button data-hold="FR">&#8599; FR</button>
    <button data-hold="L">&#8592; L</button>
    <button class="stop" onclick="send('STOP')">STOP</button>
    <button data-hold="R">&#8594; R</button>
    <button data-hold="BL">&#8601; BL</button>
    <button data-hold="B">&#8595; B</button>
    <button data-hold="BR">&#8600; BR</button>
    <button data-hold="CCW">&#8634; CCW</button>
    <button id="estopBtn" class="estop" onclick="doEstop()">E-STOP</button>
    <button data-hold="CW">&#8635; CW</button>
  </div>
  <div class="side">
    <button id="fireBtn" onclick="send('FIRE')">FIRE: OFF</button>
    <button id="defBtn" onclick="send('DEFEND')">DEFEND: OFF</button>
    <div class="row pwm-row">
      <button onclick="send('PWM 100')">100</button>
      <button onclick="send('PWM 150')">150</button>
      <button onclick="send('PWM 180')">180</button>
      <button onclick="send('PWM 200')">200</button>
    </div>
  </div>
</div>
<script>
let curHold=null;
function send(c){return fetch('/api/cmd?c='+encodeURIComponent(c)).then(r=>r.json()).then(render).catch(()=>{});}
function doEstop(){curHold=null;document.querySelectorAll('[data-hold].on').forEach(b=>b.classList.remove('on'));send('ESTOP');}
document.querySelectorAll('[data-hold]').forEach(b=>{
  const c=b.dataset.hold;
  const go=e=>{e.preventDefault();if(curHold===c)return;curHold=c;try{b.setPointerCapture(e.pointerId);}catch{}b.classList.add('on');send(c);};
  const end=e=>{if(curHold!==c)return;curHold=null;b.classList.remove('on');send('STOP');};
  b.addEventListener('pointerdown',go);
  b.addEventListener('pointerup',end);
  b.addEventListener('pointercancel',end);
  b.addEventListener('lostpointercapture',end);
});
window.addEventListener('blur',()=>{if(curHold){curHold=null;document.querySelectorAll('[data-hold].on').forEach(b=>b.classList.remove('on'));send('STOP');}});
function render(s){
  if(!s)return;
  document.getElementById('net').textContent='WEB · MQTT:'+(s.mqtt?'ON':'OFF')+' · BLE:'+(s.ble?'ON':'OFF')+(s.estop?' · E-STOP':'');
  document.getElementById('pwm').textContent='PWM: '+s.pwm;
  const fb=document.getElementById('fireBtn');fb.classList.toggle('on',!!s.fire);fb.textContent=s.fire?'FIRE: ON':'FIRE: OFF';
  const db=document.getElementById('defBtn');db.classList.toggle('on',!!s.defend);db.textContent=s.defend?'DEFEND: ON':'DEFEND: OFF';
  document.getElementById('estopBtn').classList.toggle('on',!!s.estop);
}
setInterval(()=>fetch('/api/status').then(r=>r.json()).then(render).catch(()=>{}),600);
</script>
</body>
</html>)rawliteral";

inline void sendStatusJson() {
  RobotControlState snap;
  portENTER_CRITICAL(&stateMux);
  snap = sharedState;
  portEXIT_CRITICAL(&stateMux);

  char json[160];
  snprintf(
    json,
    sizeof(json),
    "{\"pwm\":%d,\"fire\":%d,\"defend\":%d,\"estop\":%d,\"ble\":%d,\"mqtt\":%d,\"x\":%d,\"y\":%d,\"r\":%d}",
    snap.maxPwm,
    snap.fireOn ? 1 : 0,
    snap.isDefendOn() ? 1 : 0,
    estopActive.load() ? 1 : 0,
    deviceConnected.load() ? 1 : 0,
    mqttConnected.load() ? 1 : 0,
    static_cast<int>(snap.x),
    static_cast<int>(snap.y),
    static_cast<int>(snap.r)
  );
  webServer.sendHeader("Cache-Control", "no-store");
  webServer.send(200, "application/json", json);
}

inline void setupWebServer() {
  webServer.on("/", HTTP_GET, []() {
    webServer.send_P(200, "text/html; charset=utf-8", WEB_UI_HTML);
  });

  webServer.on("/api/status", HTTP_GET, []() {
    sendStatusJson();
  });

  webServer.on("/api/cmd", HTTP_ANY, []() {
    if (!webServer.hasArg("c")) {
      webServer.send(400, "application/json", "{\"ok\":false,\"err\":\"missing c\"}");
      return;
    }
    String arg = webServer.arg("c");
    bool   ok  = executeTextCommand(arg.c_str(), CmdSource::HTTP);
    printCleanState("WEB     ", nullptr, arg.c_str(), ok);
    sendStatusJson();
  });
}

inline void startWebServer() {
  if (!webServerStarted) {
    webServer.begin();
    webServerStarted = true;
  }
}

inline void stopWebServer() {
  if (webServerStarted) {
    webServer.stop();
    webServerStarted = false;
  }
}

inline void handleWebServer() {
  if (webServerStarted) {
    webServer.handleClient();
  }
}

#else

inline void setupWebServer()  {}
inline void startWebServer()  {}
inline void stopWebServer()   {}
inline void handleWebServer() {}

#endif // ENABLE_WEB_UI
