# Steam Controller (Xinput)

Lightweight Windows **multi-device Xbox 360 ViGEmBus driver emulator**, **Steam Desktop Mode** (trackball inertia + circular scroll + haptics), **Steam-Deck-style Hardware Tester**, and **generic Joystick Gremlin UDP interpreter** for **Valve Steam Controller (Triton)** and **Steam Deck (Neptune)** — local USB/Wireless or remote over LAN.

## Features
- **Simultaneous Multi-Device Xbox 360 Emulation (ViGEmBus):** Run any combination of Steam Controllers and Steam Decks at the same time — each with its own independent ViGEmBus slot, Desktop/Controller mode, active profile, and per-app auto-switch:
  - Steam Controller (Triton) → **`Steam Controller (Xinput)`** (`VID 0x045E / PID 0x028E`)
  - Steam Deck (Neptune / Remote UDP) → **`Steam Deck (Xinput)`** (`VID 0x045E / PID 0x02A1`)
- **Built-In Always-On Aux HID Flight Joystick (`v1.5.2`, zero vJoy) + Cemuhook DSU Motion Server:** While any Steam Controller or Steam Deck is connected, automatically attaches a clean USB/IP generic HID Joystick (`VID 0x1209 / PID 0xDF02` `"Steam Controller (Aux)"` or `PID 0xDF01` `"Steam Deck (Aux)"`, **6 × 16-bit unsigned axes + 16 canonical buttons**, no Report ID): `X/Y` = Left Pad, `Z/Rx` = Right Pad, `Slider` = Left Pad Force (`0%→100%`), `Dial` = Right Pad Force (`0%→100%`). Unbound extra controls drive Aux automatically; controls bound to Keyboard/Mouse/Gamepad stay silent. When `steam.exe` is open, `SteamActiveProfileMonitor` reads the active Steam `.vdf` (including non-Steam overlay matches and Workshop `*_legacy.bin`) so inputs claimed by Steam are **never duplicated** on Aux. **6-axis Gyro (deg/s) + Accelerometer (g)** motion telemetry streams plug-and-play via the built-in **Cemuhook DSU v1001 UDP server** on `127.0.0.1:26760` (compatible with Dolphin, Cemu, Ryujinx, Yuzu, RPCS3, OpenTrack; toggleable in tray). Localhost legacy UDP consumer servers (`:41955`/`:41958`) remain **disabled by default**.
- **Remote Steam Deck Streaming, Native Multi-Touch, Native Steam Input & Apollo/Sunshine Coexistence:** Listens on UDP `0.0.0.0:41957` (`REMOTE_DECK_PROTOCOL.md`, 2048-bit DH + 4-digit PIN pairing, DSCP `EF` QoS `IP_TOS=0xB8`, dynamic compact 68 B `SCD2` / on-demand 132 B `SCD3`) for the standalone **DeckyNetController** Decky plugin repository (`D:\Users\mithun\Documents\DeckyNetController` / `Y:\Git\DeckyNetController.git`). Supports streaming-only 10-finger native Windows multi-touch injection (`SCDT`, `InjectTouchInput`, auto-calibrated with fit-aspect-ratio onto Apollo Virtual Display or primary monitor under `PER_MONITOR_AWARE_V2` DPI). When `Connect` is toggled **ON** on the Deck and `steam.exe` is running, exposes the remote Steam Deck via localhost USB/IP (`usbip-win2`) as a native Valve Steam Input controller (`VID 0x28DE / PID 0x1205`) with dual trackpads, `L4/L5/R4/R5`, stick cap-touch, triggers, gyro/quaternions, and `SCDH` haptics/rumble; when Steam is closed, exposes a `Steam Deck (Xinput)` ViGEm 360 gamepad. During Steam Play / Moonlight / Apollo sessions (`Connect` **OFF**), suppresses duplicate virtual controllers and strictly forwards augmented extras.
- **Per-Controller-Type Profiles & Cross-Type Copy/Duplicate:** Profiles are tagged per controller type (`steam_controller` / `steam_deck`) with separate live-synced Steam Desktop defaults. Filter layouts by type, **Duplicate for Steam Deck / Steam Controller** in one click (automatically stripping Triton-only capacitive grip-touch slots for Deck), or Copy/Paste full layouts and individual Action Sets across types.
- **System Tray Multi-Controller Selector:** Right-click the tray icon to see all connected controllers with battery/transport/mode status and jump straight to configuring, switching profiles, changing Desktop/Controller mode, or launching the Hardware Tester for any individual device.
- **Sleep / Off Depopulation:** Automatically unplugs a controller's virtual Xbox 360 gamepad when it sleeps or disconnects (after 2s of packet silence) so Windows Game Controllers stays clean until it wakes.
- **Controller-First Startup & Mode Toasts:** Always boots and wakes into **Controller Mode**, shows non-focus-stealing bottom-right HUD **Mode Toasts** (toggleable in tray/UI), and ships with a multi-resolution Steam Controller + XInput app icon (including a matching status-tinted system tray icon).
- **SteamOS-Style Controller Configurator & Profiles:** Dedicated frameless Chromium app window (`127.0.0.1:41956`) modeled directly after Valve's SteamOS / GamepadUI Configurator — using your local Steam installation's real Triton SVG and dark-mode button glyphs (with clean built-in fallbacks). Includes Summary, Edit Layout, full-bleed interactive View Layout schematic, slide-over Trigger/Joystick/Trackpad/Activators drawers with live SVG Deadzone/Curve/Rotation visualizers, full interactive QWERTY/Gamepad/Mouse/ActionSet/**`UDP (Plugin)`** Command Picker modal, Action Sets, and per-app `.exe` auto-switching.
- **Default Live-Synced Steam Desktop Configuration:** Automatically loads and stays synced with your actual Steam Desktop layout (`Steam Controller Configs\<uid>\config\413080\controller_*.vdf`), including both **Desktop** and **Gamepad** Action Sets (with a one-click **Reload from Steam** button).
- **Copy / Import Profiles from Steam (`.vdf`):** Native Valve VDF parser auto-discovers **Steam Game Configs** (`Steam Controller Configs`), Cloud configs (`userdata\...\241100`), Valve `neptune`/`triton` templates, and Workshop layouts (plus `Browse .vdf...`), supporting `switch`, `actions` titles, `CHANGE_PRESET`, `soft_press_sytle`, triggers, trackpads, sticks, and gyro.
- **Standalone Steam Desktop Mode:** Lifted from Valve's `desktop_neptune.vdf` with full trackball inertia, configurable friction/sensitivity/haptics, circular/vertical left-pad scroll, triggers as RMB/LMB, right stick mouse, left stick/D-pad arrows, and back grips (`L4`=Shift, `L5`=Win, `R4`=PgUp, `R5`=PgDn).
  - **Customizable Mode Switch:** Flip **Desktop Mode ↔ Controller Mode** with double haptic click using a configurable hold trigger (`☰`, `⧉`, `STEAM`, `•••`, with `0.50s / 0.85s / 1.20s` hold time), instant chord (`STEAM+☰`, `QAM+☰`, `Back+Start`, `L4+R4`), or tray-only.
- **Yield to Steam:** Automatically pauses and releases HID when `steam.exe` is running (good for firmware updates and Steam Input games).
- **Controller Hardware Tester (Tray):** 60 Hz visual tester for both sticks (with cap-touch + 12% DZ ring), both trackpads (touch + force + click), triggers + full-pull clicks, all buttons & capacitive grips, 6-axis IMU tilt/gyro, and **`L / R / Both` haptic tests** with input isolation.
- **Generic Joystick Gremlin Interpreter:** [gremlin/steam_controller_triton.py](gremlin/steam_controller_triton.py) connects to localhost UDP `127.0.0.1:41955` (`sys.modules["__sc_triton_bus__"]`, automatically receiving a remote Deck if no local Steam Controller is awake) **and** dedicated Deck bus `127.0.0.1:41958` (`sys.modules["__sc_deck_bus__"]` / `bus["deck"]`) for simultaneous multi-controller Gremlin profiles.

## Install
Requires [Nefarius ViGEmBus](https://github.com/nefarius/ViGEmBus/releases/latest) — if it is missing, the Setup Wizard offers a pre-checked option to **automatically download, SHA-256 verify, and install signed ViGEmBus v1.22.0**.

Download `SteamControllerXInput-Setup.exe` from **Releases** and choose:
- **All Users (Machine Install):** `C:\Program Files\Steam Controller XInput\`
- **Current User Only (Local Install):** `%LOCALAPPDATA%\Programs\Steam Controller XInput\`

Per-user settings persist to `%APPDATA%\SteamControllerXInput\settings.ini`.

CLI flags: `/install-machine`, `/install-user`, `/uninstall`, `/silent`, `/install-vigem`, `/no-vigem`, `/no-autostart`, `/no-launch`, `/gremlin-dir=<path>`.

## Build from Source
Zero external dependencies — builds with the .NET Framework 4.0 `csc.exe` included with Windows:
```powershell
.\build.ps1
```

## License
MIT
