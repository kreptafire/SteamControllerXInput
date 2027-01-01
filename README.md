# Steam Controller (Xinput)

Lightweight Windows **Xbox 360 ViGEmBus driver emulator**, **Steam Desktop Mode** (trackball inertia + circular scroll + haptics), **Steam-Deck-style Hardware Tester**, and **generic Joystick Gremlin UDP interpreter** for the **Valve Steam Controller (Triton)**.

## Features
- **Native Xbox 360 Emulation (ViGEmBus):** Presents as **`Steam Controller (Xinput)`** (`VID 0x045E / PID 0x028E`) with standard Xbox `ABXY` prompts in games and zero DirectInput stick-latch issues.
- **Sleep / Off Depopulation:** Automatically unplugs the virtual Xbox 360 gamepad when the controller sleeps or disconnects (after 2s of packet silence) so Windows Game Controllers stays clean until it wakes.
- **Controller-First Startup & Mode Toasts:** Always boots and wakes into **Controller Mode**, shows non-focus-stealing bottom-right HUD **Mode Toasts** (toggleable in tray/UI), and ships with a multi-resolution Steam Controller + XInput app icon (including a matching status-tinted system tray icon).
- **Steam-Style Controller Configurator & Profiles:** Full desktop configurator UI mirroring Steam Input categories (Buttons, Back Grips `L4/L5/R4/R5`, D-Pad, Dual-Stage Triggers w/ Soft/Full pull & Hip-Fire/Exclusive, Joysticks w/ deadzone shapes/curves/outer-ring, Trackpads w/ trackball/rotation/scroll/double-tap, Gyroscope w/ Yaw/Roll/Player-Space & trigger dampening, Activators w/ Regular/Long/Double/Start/Release/Toggle/Turbo, Action Sets, and per-app `.exe` auto-switching) — every control also includes a **`UDP (Plugin)`** option to forward straight to Joystick Gremlin or custom UDP plugins.
- **Copy / Import Profiles from Steam (`.vdf`):** Native Valve VDF parser auto-discovers your Steam `userdata` configs, Valve `neptune`/`triton` templates, and Workshop layouts (plus `Browse .vdf...`) and copies them as editable local profiles.
- **Standalone Steam Desktop Mode:** Lifted from Valve's `desktop_neptune.vdf` with full trackball inertia, configurable friction/sensitivity/haptics, circular/vertical left-pad scroll, triggers as RMB/LMB, right stick mouse, left stick/D-pad arrows, and back grips (`L4`=Shift, `L5`=Win, `R4`=PgUp, `R5`=PgDn).
  - **Customizable Mode Switch:** Flip **Desktop Mode ↔ Controller Mode** with double haptic click using a configurable hold trigger (`☰`, `⧉`, `STEAM`, `•••`, with `0.50s / 0.85s / 1.20s` hold time), instant chord (`STEAM+☰`, `QAM+☰`, `Back+Start`, `L4+R4`), or tray-only.
- **Yield to Steam:** Automatically pauses and releases HID when `steam.exe` is running (good for firmware updates and Steam Input games).
- **Controller Hardware Tester (Tray):** 60 Hz visual tester for both sticks (with cap-touch + 12% DZ ring), both trackpads (touch + force + click), triggers + full-pull clicks, all buttons & capacitive grips, 6-axis IMU tilt/gyro, and **`L / R / Both` haptic tests** with input isolation.
- **Generic Joystick Gremlin Interpreter:** [gremlin/steam_controller_triton.py](gremlin/steam_controller_triton.py) reads extra hardware over localhost UDP (`127.0.0.1:41955`) and exposes `sys.modules["__sc_triton_bus__"]` (`subscribe`, `btn = bus["button"]; @btn("L4")`, `send_haptic`, `TrackballMouse`, `PlayerSpaceGyro`) so any game profile can consume extra paddles, pads, and gyro cleanly.

## Install
Requires [Nefarius ViGEmBus](https://github.com/nefarius/ViGEmBus/releases/latest).

Download `SteamControllerXInput-Setup.exe` from **Releases** and choose:
- **All Users (Machine Install):** `C:\Program Files\Steam Controller XInput\`
- **Current User Only (Local Install):** `%LOCALAPPDATA%\Programs\Steam Controller XInput\`

Per-user settings persist to `%APPDATA%\SteamControllerXInput\settings.ini`.

CLI flags: `/install-machine`, `/install-user`, `/uninstall`, `/silent`, `/no-autostart`, `/no-launch`, `/gremlin-dir=<path>`.

## Build from Source
Zero external dependencies — builds with the .NET Framework 4.0 `csc.exe` included with Windows:
```powershell
.\build.ps1
```

## License
MIT
