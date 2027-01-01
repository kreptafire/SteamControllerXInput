# Remote Steam Deck ↔ Windows `SteamControllerXInput` Wire Protocol (v2.1 — PIN Pairing + Native Steam Input)

This specification defines the coordinated UDP protocol between the **DeckyNetController** Decky Loader plugin (`decky-plugin/`) on SteamOS and the Windows **`SteamControllerXInput`** daemon (`src/sc_xinput_bridge.cs`, `src/deck_pairing.cs`, `src/virtual_steam_deck_usbip.cs`).

All multi-byte integers are **little-endian (`<`)**.

---

## 1. Port Map

| Port | Bind | Transport | Purpose |
|------|------|-----------|---------|
| `41957` | `0.0.0.0` (PC) | UDP | Remote Steam Deck discovery, 2048-bit DH PIN pairing (`SCDP`/`SCDA`/`SCDC`/`SCDR`/`SCDU`), authenticated 250 Hz frames (`SCD2`/`SCD3`/`SCD4`), and PC→Deck haptic feedback (`SCX3`/`SCDH`). |
| `41955` | `127.0.0.1` (PC) | UDP | Primary local consumer bus (`SCX0`–`SCX4` + `SCR1` 54-byte push). **When a paired remote Deck is streaming to the PC, its `TritonState` is automatically exposed here identically to a local Steam Controller** (plus secondary port `127.0.0.1:41958` when multiple devices are active). |
| `41956` | `127.0.0.1` (PC) | TCP | Web Configurator HTTP UI (`WebUiServer`). Unchanged. |
| `41955` | `127.0.0.1` or `0.0.0.0` (Deck) | UDP | Optional local/LAN `SCX0`–`SCX4` + `SCR1` UDP server directly on the Steam Deck. |

---

## 2. Magic Constants (`uint32` packed `<I`)

```text
MAGIC_PING                 = 0x53435830  // "SCX0" — local bus ping
MAGIC_REPLY                = 0x53435831  // "SCX1" — local bus ping reply
MAGIC_SUB                  = 0x53435832  // "SCX2" — local bus subscribe
MAGIC_HAPTIC               = 0x53435833  // "SCX3" — haptic command (local & PC->Deck)
MAGIC_UNSUB                = 0x53435834  // "SCX4" — local bus unsubscribe
MAGIC_PUSH                 = 0x52435331  // "SCR1" — local bus 54-byte state push

MAGIC_DECK_DISCOVER        = 0x53434430  // "SCD0" — Deck -> PC discovery/hello
MAGIC_DECK_DISCOVER_REPLY  = 0x53434431  // "SCD1" — PC -> Deck discovery/pair ack
MAGIC_DECK_FRAME           = 0x53434432  // "SCD2" — Deck -> PC authenticated state frame (68 B)
MAGIC_DECK_FRAME_RAW       = 0x53434433  // "SCD3" — Deck -> PC authenticated state + raw 64B Neptune HID frame (132 B)
MAGIC_DECK_BYE             = 0x53434434  // "SCD4" — Deck -> PC authenticated disconnect (20 B)
MAGIC_DECK_HAPTIC_RAW      = 0x53434448  // "SCDH" — PC -> Deck raw 64B Valve haptic/rumble feature report (68 B)

MAGIC_DECK_PAIR_REQ        = 0x53434450  // "SCDP" — Deck -> PC pair request (312 B)
MAGIC_DECK_PAIR_ACCEPT     = 0x53434441  // "SCDA" — PC -> Deck DH challenge + PIN proof (344 B)
MAGIC_DECK_PAIR_CONFIRM    = 0x53434443  // "SCDC" — Deck -> PC pair confirm (52 B)
MAGIC_DECK_PAIR_REJECT     = 0x53434452  // "SCDR" — Deck -> PC wrong PIN feedback (24 B)
MAGIC_DECK_UNPAIRED        = 0x53434455  // "SCDU" — PC -> Deck unpaired/auth failed (12 B)
```

---

## 3. First-Time PIN Pairing (RFC 3526 Group 14, 2048-bit MODP, `g = 2`)

**Prime `P` (256-byte big-endian hex; wire public keys `A`, `B` and shared secret `S` are 256-byte unsigned little-endian):**
```text
FFFFFFFFFFFFFFFFC90FDAA22168C234C4C6628B80DC1CD1
29024E088A67CC74020BBEA63B139B22514A08798E3404DD
EF9519B3CD3A431B302B0A6DF25F14374FE1356D6D51C245
E485B576625E7EC6F44C42E9A637ED6B0BFF5CB6F406B7ED
EE386BFB5A899FA5AE9F24117C4B1FE649286651ECE45B3D
C2007CB8A163BF0598DA48361C55D39A69163FA8FD24CF5F
83655D23DCA3AD961C62F356208552BB9ED529077096966D
670C354E4ABC9804F1746C08CA18217C32905E462E36CE3B
E39E772C180E86039B2783A2EC07A28FB5C55DF06F4C52C9
DE2BCBF6955817183995497CEA956AE515D2261898FA0510
15728E5A8AACAA68FFFFFFFFFFFFFFFF
```

### Flow
1. User taps **Pair & Connect (Show PIN)** on the Steam Deck. Deck generates a random 4-digit PIN (`"0000"`–`"9999"`, 120 s TTL, 3-attempt max), random 16-byte `pair_session_id`, and ephemeral DH keypair `(a, A = 2^a mod P)`. Deck displays the PIN modal and sends **`SCDP`** every `1.0 s`.
2. PC caches the pending session and displays a toast + updates the system tray menu to **`Enter PIN (<DeckName>)...`**.
3. User clicks **`Enter PIN...`** in the PC system tray and enters the 4-digit PIN. PC generates ephemeral DH keypair `(b, B = 2^b mod P)`, computes `S = A^b mod P`, derives:
   - `dh_key = SHA256(b"SCX-DH-V1|" + pair_session_id + S_le)`
   - `pc_proof = HMAC_SHA256(dh_key, b"PC-PIN-PROOF|" + pin_ascii + struct.pack("<I", device_id))`
   and sends **`SCDA`** to the Deck.
4. Deck validates `1 < B < P - 1`, computes `S = B^a mod P`, derives `dh_key`, and compares `pc_proof` in constant time:
   - **Mismatch:** Sends **`SCDR`** (`attempts_remaining`). After 3 failed attempts, rotates a fresh PIN and `pair_session_id`.
   - **Match:** Both sides derive persistent 256-bit key:
     - `pair_key = HMAC_SHA256(dh_key, b"SCX-PAIR-KEY-V1|" + pin_ascii + struct.pack("<I", device_id))`
     Deck persists `pair_key` in `config.json` (`saved_hosts`), sends **`SCDC`** (`deck_confirm = HMAC_SHA256(pair_key, b"DECK-CONFIRM|" + pair_session_id)`), and starts streaming authenticated `SCD2`.
5. PC verifies `deck_confirm` in constant time, persists `pair_key` in `%APPDATA%\SteamControllerXInput\paired_decks.ini`, replies with `SCD1` (`nonce = 0`, `reply_flags |= 0x04`), and formalizes the connection!

---

## 4. Packet Layouts

### 4.1 `SCD0` — Discovery / Hello (Deck → PC, 44 B `<III32s`)
`magic`, `nonce`, `device_id`, `device_name[32]`.

### 4.2 `SCD1` — Discovery / Pair Ack Reply (PC → Deck, 44 B `<IIBBBB32s`)
`magic`, `nonce`, `vigem_plugged`, `vigem_serial`, `reply_flags`, `protocol_ver (1)`, `pc_hostname[32]`.
- `reply_flags`:
  - `0x01` = `REPLY_FLAG_PIN_REQUIRED`
  - `0x02` = `REPLY_FLAG_EXTERNAL_X360_SUPPRESSED`
  - `0x04` = `REPLY_FLAG_IS_PAIRED`

### 4.3 `SCDP` — Pair Request (Deck → PC, 312 B `<I16sI32s256s`)
`magic`, `pair_session_id[16]`, `device_id`, `device_name[32]`, `deck_dh_pub_le[256]`.

### 4.4 `SCDA` — Pair Challenge Accept (PC → Deck, 344 B `<I16sI32s256s32s`)
`magic`, `pair_session_id[16]`, `device_id`, `pc_hostname[32]`, `pc_dh_pub_le[256]`, `pc_proof[32]`.

### 4.5 `SCDC` — Pair Confirm (Deck → PC, 52 B `<I16s32s`)
`magic`, `pair_session_id[16]`, `deck_confirm[32]`.

### 4.6 `SCDR` — Pair Reject / Wrong PIN (Deck → PC, 24 B `<I16sI`)
`magic`, `pair_session_id[16]`, `attempts_remaining`.

### 4.7 `SCDU` — Unpaired / Auth Required (PC → Deck, 12 B `<III`)
`magic`, `device_id`, `reason` (`1` = not paired, `2` = invalid MAC). Rate-limited to 1/s per endpoint.

### 4.8 Authenticated `SCD2` — State Frame (Deck → PC, 68 B `<IBBBBIhhhhhhhhHhhHIhhhhhhIIQ`)
- `0..51`: Matches `SCR1` offsets 1-to-1 (`magic`, `flags`, `report_id`, `seq`, `battery_pct`, `buttons`, `trig_l`, `trig_r`, `lsx..rpp`, `imu_ts_us`, `ax..gz`).
- `52..55`: `uint32` `frame_seq32` (monotonic replay-protection counter seeded at `(unix_time << 8) & 0x7FFFFFFF`, incremented `+1` per frame).
- `56..59`: `uint32` `device_id`.
- `60..67`: `uint64` `auth_tag64` = `uint64_le(HMAC_SHA256(pair_key, pkt[0:60])[:8])`.

### 4.8b Authenticated `SCD3` — State + Raw 64B Neptune HID Frame (Deck → PC, 132 B `<IBBBBIhhhhhhhhHhhHIhhhhhh64sIIQ`)
- `0..51`: Identical `SCR1`/`SCD2` parsed header and state fields (`magic = 0x53434433`).
- `52..115`: **Verbatim 64-byte `/dev/hidraw2` Neptune `0x09` HID input report** (preserving onboard DSP IMU quaternions `bytes 36..43`, hardware sequence `4..7`, stick cap-touch, `L4/L5/R4/R5`, trackpad X/Y/force, triggers), with local-only masking applied before transmission & HMAC:
  - If `stream_steam_button == false`: `raw[9] &= ~0x20` (`STEAM`).
  - If `stream_qam_button == false`: `raw[14] &= ~0x04` (`•••` QAM).
- `116..119`: `uint32` `frame_seq32` (`len - 16`).
- `120..123`: `uint32` `device_id` (`len - 12`).
- `124..131`: `uint64` `auth_tag64` = `uint64_le(HMAC_SHA256(pair_key, pkt[0:124])[:8])` (`len - 8`).

Shared auth invariant for `SCD2` (68 B) and `SCD3` (132 B): `frame_seq32` is at `len - 16`, `device_id` is at `len - 12`, `auth_tag64` is at `len - 8`, HMAC covers `pkt[0 : len - 8]`.

### 4.9 Authenticated `SCD4` — Disconnect (Deck → PC, 20 B `<IIIQ`)
- `0..3`: `magic` (`0x53434434`)
- `4..7`: `uint32` `device_id`
- `8..11`: `uint32` `frame_seq32`
- `12..19`: `uint64` `auth_tag64` = `uint64_le(HMAC_SHA256(pair_key, pkt[0:12])[:8])`.

### 4.10 `SCX3` — Haptic Command (PC → Deck and Local Bus → PC, 8 B `<IBBbB`)
`magic`, `side` (`0`=L, `1`=R, `2`=Both), `cmd` (`1`=Tick, `2`=Click), `int8 gain_db`, `reserved (0)`.

### 4.11 `SCDH` — Raw Valve Haptic/Rumble Feature Report (PC → Deck, 68 B `<I64s`)
- `0..3`: `magic` (`0x53434448`)
- `4..67`: Raw 64-byte Valve HID Feature Report received from Windows `steam.exe`.
- Strictly whitelisted on **both** sender and receiver to tactile feedback opcodes only: `0x8F` (`ID_TRIGGER_HAPTIC_PULSE`), `0xEA` (`ID_TRIGGER_HAPTIC_CMD`), `0xEB` (`ID_TRIGGER_RUMBLE_CMD`). Configuration opcodes (`0x81`, `0x85`, `0x87`, `0x8E`, etc.) are never forwarded or written to `/dev/hidraw2`.

### 4.12 Authenticated `SCDT` — 10-Slot Multi-Touch Snapshot (Deck → PC, 104 B `<IBBBB80sIIQ`)
Sent **only** during active streaming (Moonlight / Artemis / Vibemis / Steam Remote Play / Steam Link) when `stream_touchscreen` is enabled.
- `0..3`: `magic` (`0x53434454` = `"SCDT"`)
- `4`: `uint8` `version` (`1`)
- `5`: `uint8` `flags` (`0x01` = `TOUCH_FLAG_GRABBED`, `0x02` = `TOUCH_FLAG_CLEAR_ALL`)
- `6`: `uint8` `active_count` (`0..10`)
- `7`: `uint8` `reserved` (`0`)
- `8..87`: 10 × 8-byte contact slots (`<BBHHBB`: `slot_id`, `active (0/1)`, `x_u16 [0..65535]`, `y_u16 [0..65535]`, `pressure_u8`, `major_u8`), normalized to **landscape 16:10** (`FTS3528` portrait `800×1280` auto-rotated `[0 1 0; -1 0 1]`).
- `88..91`: `uint32` `frame_seq32` (`len - 16`)
- `92..95`: `uint32` `device_id` (`len - 12`)
- `96..103`: `uint64` `auth_tag64` = `uint64_le(HMAC_SHA256(pair_key, pkt[0:96])[:8])` (`len - 8`).

---

## 5. Flags, Apollo/Sunshine Suppression, Native Steam Input, & System Button Filtering

```text
FLAG_HID_CONNECTED          = 0x01
FLAG_STEAM_YIELDED          = 0x02
FLAG_VIGEM_PLUGGED          = 0x08
FLAG_HAS_STATE_DATA         = 0x10
FLAG_EXTERNAL_XINPUT_ACTIVE = 0x20  // Apollo/Sunshine/Moonlight active or UDP-only mode
```

- When `0x20` is set (or PC detects an external Xbox 360 pad from Apollo/Sunshine/Steam Remote Play), PC does **NOT** plug a duplicate `Steam Deck (Xinput)` ViGEm controller; it only exposes augmented UDP features on `127.0.0.1:41955` / `127.0.0.1:41958`.
- When Windows `steam.exe` is running (Yield to Steam enabled) and the remote Steam Deck is in Controller Mode, `SteamControllerXInput` exposes the remote Deck via localhost USB/IP (`usbip-win2` `usbip2_ude.sys`) as a native Valve Steam Deck HID device (`VID 0x28DE / PID 0x1205`) so Steam Input receives dual trackpads, `L4/L5/R4/R5`, capacitive stick touches, dual-stage triggers, gyro/quaternions, and haptics/rumble (`SCDH`). The ViGEm Xbox 360 target is unplugged while native Steam Input owns the device.
- `BtnSteam (0x00010000)` and `BtnQam (0x00000010)` are masked out on outgoing remote/LAN UDP by default unless the user explicitly enables them in Decky plugin settings.
