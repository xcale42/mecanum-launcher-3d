# Mecanum Ping-Pong Launcher 3D (WebGPU / WebGL)

Interactive 3D Unity 6 physics and mechanical simulator for an omnidirectional Mecanum ping-pong launcher, featuring a single-layer inverted-U Mecanum chassis, a 5-stage eccentric 40T cam striker mechanism, a 4-bar parallelogram defense shield and ball hopper, a target goal, and an automatic stationary subsystem callout overlay.

## Live Demo (GitHub Pages)
- **Play in Browser**: https://xcale42.github.io/mecanum-launcher-3d/
- Built with **Unity 6 (URP)** targeting **WebGPU primary + WebGL 2.0 automatic fallback**, optimized for low overhead (no audio subsystem, no post-processing passes, capped HiDPI scaling).

## Controls
- **Drive Mecanum Chassis**: `W / A / S / D` (or Arrow keys) to translate/strafe, `Q / E` to rotate
- **Attack Launcher**: `Space` single shot, `F` toggle continuous fire, `R` refill hopper, `L` toggle LDR auto-fire
- **Defense Mechanism**: `V` toggle 4-bar shield oscillation
- **Manual Motor Jog**: Hold `1` (attack motor) / `2` (defense motor)
- **Inspection Views**: Mouse drag to orbit, scroll wheel to zoom, `F1-F5` camera presets, `X` hopper X-ray cutaway, `T` slow-motion cycle, `B` chassis lock, `G` reset pose, `F11` fullscreen
