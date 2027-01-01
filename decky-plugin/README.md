# Deck Flight Aux (Decky Loader Plugin)

Non-intrusive companion plugin for Steam Deck OLED/LCD that adds:

1. **Local Extra HID Flight Joystick (`/dev/uhid`):** Exposes `"Deck Flight Aux"` (`VID 0x1209 / PID 0xDF01`, pure `Generic Desktop: Joystick`) with **8 × 16-bit signed axes** and **64 generic numbered buttons (`Button 1..64`)** alongside native Steam Input without modifying SteamOS rootfs, `udev` rules, or controller firmware. Hot-plugged only while a game is running so SteamOS Home/Library stays clean.
2. **Low-Latency UDP Bridge to Windows `SteamControllerXInput` (`:41957`):**
   - Auto-discovers your PC on LAN (`SCD0`/`SCD1`).
   - Automatically detects **Moonlight / Artemis / Vibemis / Steam Remote Play** on the Deck and sets `FLAG_EXTERNAL_XINPUT_ACTIVE` so Apollo/Sunshine's Xbox 360 controller is **never duplicated**.
   - Optional toggles to **send `STEAM` and `•••` (QAM) buttons to PC** or leave them local (both default **Off — Keep Local**).
   - Optional full-screen **Capture Local Deck Inputs** overlay (exit via touchscreen button or `STEAM + •••` chord).
3. **Optional Local/LAN `SCX` UDP Server (`:41955`):** Exposes normalized 54-byte `SCR1` packets on `127.0.0.1:41955` (or `0.0.0.0:41955` when LAN exposure is enabled).

## Install
1. Copy `out/DeckyFlightAux.zip` to the Steam Deck (e.g. `/home/deck/Downloads/DeckyFlightAux.zip`).
2. Open the **QAM (`•••`) → Decky → Settings (gear) → Developer → Install Plugin from ZIP**.
3. Select `/home/deck/Downloads/DeckyFlightAux.zip` and confirm.

## Build from Source
```powershell
.\build_plugin.ps1
```
