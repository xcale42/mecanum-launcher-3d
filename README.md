# Mecanum Robotics Suite

Unified monorepo combining the **Web Bluetooth BLE Controller**, **2D Mecanum Simulator & Live Firmware Studio**, **3D Unity 6 Ping-Pong Launcher Simulator**, and **ESP32 Arduino Firmware** for an omnidirectional Mecanum robot.

## Live Apps (GitHub Pages)

- **Unified Suite Hub**: https://xcale42.github.io/mecanum-launcher-3d/
- **BLE Hardware Controller**: https://xcale42.github.io/mecanum-launcher-3d/controller/
- **2D Simulator & Firmware Studio**: https://xcale42.github.io/mecanum-launcher-3d/simulator/
- **3D Ping-Pong Launcher Simulator**: https://xcale42.github.io/mecanum-launcher-3d/launcher-3d/

---

## Repository Structure

```text
mecanum-launcher-3d/
├── Assets/                     # Unity 6 (URP) 3D Ping-Pong Launcher source assets & scripts
├── Packages/                   # Unity package manifest
├── ProjectSettings/            # Unity project & WebGL/WebGPU build settings
├── firmware/
│   └── mecanum/                # ESP32 Arduino firmware (mecanum.ino + modular headers)
│       ├── mecanum.ino
│       ├── config.h            # Wi-Fi/MQTT/BLE config, pinout, motor constants (placeholders)
│       ├── ble_ctrl.h          # Nordic UART Service BLE server (0xCC / 0xCD / 0xBB / 0xBC)
│       ├── calibration.h       # Per-wheel gain & minPwm NVS Flash persistence
│       ├── command_parser.h    # Binary, ASCII, Serial, HTTP, & MQTT command unification
│       ├── motor_driver.h      # L298N 1.5 kHz LEDC driver & dynamic braking
│       ├── motor_task.h        # FreeRTOS motor control loop, ramping, LDR auto-fire
│       ├── mqtt_defense.h      # Defense-only MQTT subscriber & Wi-Fi backoff reconnect
│       ├── robot_state.h       # Shared atomic robot state
│       └── web_ui.h            # Built-in ESP32 HTTP Web UI
├── docs/                       # GitHub Pages publishing root
│   ├── .nojekyll
│   ├── index.html              # Unified Suite Hub landing page
│   ├── controller/             # Web Bluetooth (BLE) hardware controller
│   ├── simulator/              # 2D Mecanum kinematics simulator & Arduino C++ IDE
│   └── launcher-3d/            # Unity 6 WebGPU / WebGL 2.0 build
├── LICENSE                     # MIT License
└── README.md
```

---

## Components

### 1. BLE Hardware Controller (`docs/controller/`)
Zero-dependency Web Bluetooth controller for driving the physical ESP32 robot over the Nordic UART Service (`6e400001-b5a3-f393-e0a9-e50e24dcca9e`):
- **Dual Layouts & Desktop Keyboard**: Slider Mode, 360° Joystick Mode, Gyroscope tilt steering (`ZERO` recalibration), plus desktop `WASD`/`Arrows`, `Q`/`E`, `F` (`FIRE`), `Shift` (`DEFEND`), `Space`/`Esc` (`E-STOP`), and `1`–`4` / `-`/`=` PWM limit controls.
- **Dynamic PWM Limit (`80–200`) & 4-Wheel Calibration (`TUNE`)**: Live per-wheel `gain` (`50%–130%`) and `minPwm` (`0–120`) tuning with ESP32 NVS Flash persistence.
- **Built-in Failsafes**: Dedicated hard-brake `E-STOP`, `100 ms` heartbeat keep-alive (`500 ms` ESP32 failsafe), Screen Wake Lock, and automatic stop on tab switch or disconnect.
- *Browser Requirement*: Chromium-based browser (Chrome, Edge, Opera, or Bluefy on iOS) over HTTPS or `localhost`.

### 2. 2D Simulator & Live Firmware Studio (`docs/simulator/`)
Interactive browser-based 2D Mecanum kinematics simulator with an in-browser ESP32 Arduino C++ subset compiler and cooperative FreeRTOS scheduler:
- **Live Compilation & Tracing**: Edit `.ino` sketches (`Ctrl+S` hot-reload) with real-time execution highlighting, per-line variable badges, `AUTO`/`FULL`/`SPLIT` IDE layouts, and Serial Monitor.
- **Wireless Phone Pairing**: Docked `SPLIT VIEW` (`BroadcastChannel`) or standalone mobile `CONTROLLER` over PeerJS WebRTC DataChannel with dynamic QR code pairing and 3-mode access control (`OPEN`, `CLOSED`, `HOST` 4-digit PIN).

### 3. 3D Ping-Pong Launcher Simulator (`docs/launcher-3d/` + Unity Root)
Interactive 3D Unity 6 (URP) physics and mechanical simulator targeting **WebGPU primary + WebGL 2.0 automatic fallback** — featuring a **26 × 18 cm** low-profile recessed-wheel chassis (**Ø 6 cm** Mecanum wheels), untouched 5-stage eccentric 40T cam striker launcher, horizontal low-slung defense drivetrain, and 4-ball L-shaped side-feed hopper keeping overall robot height strictly **≤ 20 cm** (`18.75 cm` loaded Attack / `19.46 cm` peak Defense oscillation):
- **Drive Mecanum Chassis**: `W / A / S / D` (or Arrow keys) to translate/strafe, `Q / E` to rotate
- **Attack Launcher**: `Space` single shot, `F` toggle continuous fire, `R` refill hopper, `L` toggle LDR auto-fire
- **Defense Mechanism**: `V` toggle 4-bar parallelogram shield oscillation
- **Manual Motor Jog**: Hold `1` (attack motor) / `2` (defense motor)
- **Inspection Views**: Mouse drag to orbit, scroll wheel to zoom, `F1–F5` camera presets, `X` hopper X-ray cutaway, `T` slow-motion cycle, `B` chassis lock, `G` reset pose, `F11` fullscreen

> **Note for Unity WebGL Rebuilds**: When rebuilding the 3D simulator from Unity, set the output folder to `docs/launcher-3d/` (preserving the top-left Suite navigation bar in `docs/launcher-3d/index.html`) so the root Hub, `/controller/`, and `/simulator/` stay intact.

### 4. ESP32 Arduino Firmware (`firmware/mecanum/`)
Modular ESP32 firmware supporting simultaneous BLE control, defense-only MQTT, built-in HTTP Web UI, LDR auto-fire, and NVS wheel calibration.
- **Before Flashing**: Update `WIFI_SSID`, `WIFI_PASSWORD`, `MQTT_SERVER`, and `MQTT_PORT` in `firmware/mecanum/config.h`.
- **Arduino IDE Requirements**: Partition Scheme `"Huge APP (3MB No OTA/1MB SPIFFS)"` (or `"Minimal SPIFFS"`) and the `PubSubClient` library.

---

## BLE Binary Protocol Summary

| Packet | Header | Direction | Format |
| :--- | :---: | :--- | :--- |
| Control Frame | `0xCC` | Host → ESP32 (5 B) | `[0xCC, X(-100..100), Y(-100..100), R(-100..100), flags(bit0=FIRE, bit1=DEFEND, bits2..7=maxPwm)]` |
| Emergency Stop | `ESTOP` | Host → ESP32 (5 B) | ASCII `ESTOP` — bypasses ramp, 500 ms hard brake, kills `FIRE` & `DEFEND` |
| Status Telemetry | `0xBB` | ESP32 → Host (2 B) | `[0xBB, stateFlags(bit0=WiFi, bit1=MQTT, bit2=DEFEND, bit3=FIRE, bit4=ESTOP)]` |
| Calibration Write | `0xCD` | Host → ESP32 (10 B) | `[0xCD, action(0=live,1=save,2=reset,3=sync), gainFL..RR, minPwmFL..RR]` |
| Calibration Sync | `0xBC` | ESP32 → Host (10 B) | `[0xBC, flags(bit0=inFlash,bit1=savedAck), gainFL..RR, minPwmFL..RR]` |

---

## License

MIT License — see [LICENSE](./LICENSE) for details.
