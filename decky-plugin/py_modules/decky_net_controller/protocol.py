"""Shared wire protocol constants, bitmasks, and packet builders.

Matches REMOTE_DECK_PROTOCOL.md (v2 — PIN Pairing) and Windows SteamControllerXInput.
"""

from __future__ import annotations

import socket
import struct
from dataclasses import dataclass

# Ports
PORT_LOCAL_SCX = 41955
PORT_PC_DECK_STREAM = 41957

# Local SCX protocol magics (matches sc_xinput_bridge.cs)
MAGIC_PING = 0x53435830    # "SCX0"
MAGIC_REPLY = 0x53435831   # "SCX1"
MAGIC_SUB = 0x53435832     # "SCX2"
MAGIC_HAPTIC = 0x53435833  # "SCX3"
MAGIC_UNSUB = 0x53435834   # "SCX4"
MAGIC_PUSH = 0x52435331    # "SCR1"

# Remote Deck <-> PC magics (UDP 41957)
MAGIC_DECK_DISCOVER = 0x53434430        # "SCD0"
MAGIC_DECK_DISCOVER_REPLY = 0x53434431  # "SCD1"
MAGIC_DECK_FRAME = 0x53434432           # "SCD2" (68 bytes, HMAC-SHA256 authenticated)
MAGIC_DECK_FRAME_RAW = 0x53434433       # "SCD3" (132 bytes, state + raw 64B Neptune HID, HMAC-SHA256)
MAGIC_DECK_BYE = 0x53434434             # "SCD4" (20 bytes, HMAC-SHA256 authenticated)
MAGIC_DECK_HAPTIC_RAW = 0x53434448      # "SCDH" (68 bytes, PC->Deck raw 64B Valve haptic/rumble)

MAGIC_DECK_PAIR_REQ = 0x53434450        # "SCDP" (312 bytes)
MAGIC_DECK_PAIR_ACCEPT = 0x53434441     # "SCDA" (344 bytes)
MAGIC_DECK_PAIR_CONFIRM = 0x53434443    # "SCDC" (52 bytes)
MAGIC_DECK_PAIR_REJECT = 0x53434452     # "SCDR" (24 bytes)
MAGIC_DECK_UNPAIRED = 0x53434455        # "SCDU" (12 bytes)

PROTOCOL_VERSION = 2

# State flags (shared between SCR1 and SCD2)
FLAG_HID_CONNECTED = 0x01
FLAG_STEAM_YIELDED = 0x02
FLAG_VIGEM_PLUGGED = 0x08
FLAG_HAS_STATE_DATA = 0x10
FLAG_EXTERNAL_XINPUT_ACTIVE = 0x20  # Apollo/Sunshine/Moonlight active or UDP-only mode

# SCD1 reply_flags
REPLY_FLAG_PIN_REQUIRED = 0x01
REPLY_FLAG_EXTERNAL_X360_SUPPRESSED = 0x02
REPLY_FLAG_IS_PAIRED = 0x04

# SCDU reasons
UNPAIRED_REASON_NOT_PAIRED = 1
UNPAIRED_REASON_INVALID_MAC = 2

# Haptic constants
HAPTIC_SIDE_LEFT = 0
HAPTIC_SIDE_RIGHT = 1
HAPTIC_SIDE_BOTH = 2
HAPTIC_CMD_TICK = 1
HAPTIC_CMD_CLICK = 2

# 32-bit Protocol.Btn* bitmask (exact parity with sc_xinput_bridge.cs)
BTN_A = 0x00000001
BTN_B = 0x00000002
BTN_X = 0x00000004
BTN_Y = 0x00000008
BTN_QAM = 0x00000010
BTN_R3 = 0x00000020
BTN_VIEW = 0x00000040   # Physical right hamburger (☰ = Xbox START)
BTN_R4 = 0x00000080
BTN_R5 = 0x00000100
BTN_R1 = 0x00000200
BTN_DPAD_DOWN = 0x00000400
BTN_DPAD_RIGHT = 0x00000800
BTN_DPAD_LEFT = 0x00001000
BTN_DPAD_UP = 0x00002000
BTN_MENU = 0x00004000   # Physical left two-squares (⧉ = Xbox BACK)
BTN_L3 = 0x00008000
BTN_STEAM = 0x00010000
BTN_L4 = 0x00020000
BTN_L5 = 0x00040000
BTN_L1 = 0x00080000
BTN_RIGHT_STICK_TOUCH = 0x00100000
BTN_RIGHT_PAD_TOUCH = 0x00200000
BTN_RIGHT_PAD_CLICK = 0x00400000
BTN_RIGHT_TRIG_CLICK = 0x00800000
BTN_LEFT_STICK_TOUCH = 0x01000000
BTN_LEFT_PAD_TOUCH = 0x02000000
BTN_LEFT_PAD_CLICK = 0x04000000
BTN_LEFT_TRIG_CLICK = 0x08000000
BTN_RIGHT_GRIP_TOUCH = 0x10000000
BTN_LEFT_GRIP_TOUCH = 0x20000000

# Packet structs (all little-endian)
STRUCT_PING = struct.Struct("<I")
STRUCT_REPLY = struct.Struct("<IBBBB")
STRUCT_SUB = struct.Struct("<IHBBHH")
STRUCT_HAPTIC = struct.Struct("<IBBbB")
STRUCT_SCR1 = struct.Struct("<IBBBBIhhhhhhhhHhhHIhhhhhhH")          # 54 bytes
STRUCT_SCD0 = struct.Struct("<III32s")                                # 44 bytes
STRUCT_SCD1 = struct.Struct("<IIBBBB32s")                             # 44 bytes
STRUCT_SCD2_BODY = struct.Struct("<IBBBBIhhhhhhhhHhhHIhhhhhhII")      # 60 bytes (MAC input)
STRUCT_SCD2 = struct.Struct("<IBBBBIhhhhhhhhHhhHIhhhhhhIIQ")         # 68 bytes
STRUCT_SCD3_BODY = struct.Struct("<IBBBBIhhhhhhhhHhhHIhhhhhh64sII")   # 124 bytes (MAC input)
STRUCT_SCD3 = struct.Struct("<IBBBBIhhhhhhhhHhhHIhhhhhh64sIIQ")       # 132 bytes
STRUCT_SCD4_BODY = struct.Struct("<III")                              # 12 bytes (MAC input)
STRUCT_SCD4 = struct.Struct("<IIIQ")                                  # 20 bytes
STRUCT_SCDH = struct.Struct("<I64s")                                  # 68 bytes

STRUCT_SCDP = struct.Struct("<I16sI32s256s")                          # 312 bytes
STRUCT_SCDA = struct.Struct("<I16sI32s256s32s")                       # 344 bytes
STRUCT_SCDC = struct.Struct("<I16s32s")                               # 52 bytes
STRUCT_SCDR = struct.Struct("<I16sI")                                 # 24 bytes
STRUCT_SCDU = struct.Struct("<III")                                   # 12 bytes

assert STRUCT_SCR1.size == 54
assert STRUCT_SCD0.size == 44
assert STRUCT_SCD1.size == 44
assert STRUCT_SCD2_BODY.size == 60
assert STRUCT_SCD2.size == 68
assert STRUCT_SCD3_BODY.size == 124
assert STRUCT_SCD3.size == 132
assert STRUCT_SCD4_BODY.size == 12
assert STRUCT_SCD4.size == 20
assert STRUCT_SCDH.size == 68
assert STRUCT_SCDP.size == 312
assert STRUCT_SCDA.size == 344
assert STRUCT_SCDC.size == 52
assert STRUCT_SCDR.size == 24
assert STRUCT_SCDU.size == 12
assert STRUCT_HAPTIC.size == 8


def fnv1a_32(data: bytes) -> int:
    h = 0x811C9DC5
    for b in data:
        h ^= b
        h = (h * 0x01000193) & 0xFFFFFFFF
    return h


def get_device_identity() -> tuple[int, str]:
    """Return stable (device_id, device_name) for this Steam Deck."""
    hostname = (socket.gethostname() or "SteamDeck").strip()
    machine_id = ""
    for path in ("/etc/machine-id", "/var/lib/dbus/machine-id"):
        try:
            with open(path, "r", encoding="utf-8") as fh:
                machine_id = fh.read().strip()
                if machine_id:
                    break
        except OSError:
            continue
    seed = (machine_id or hostname).encode("utf-8")
    dev_id = fnv1a_32(seed)
    if dev_id == 0:
        dev_id = 1
    return dev_id, hostname[:31]


def pack_fixed_utf8(text: str, size: int) -> bytes:
    raw = text.encode("utf-8")[: size - 1]
    return raw + b"\x00" * (size - len(raw))


def unpack_fixed_utf8(raw: bytes) -> str:
    nul = raw.find(b"\x00")
    if nul >= 0:
        raw = raw[:nul]
    return raw.decode("utf-8", errors="replace").strip()


def mask_system_buttons(buttons: int, send_steam: bool, send_qam: bool) -> int:
    """Filter STEAM and QAM bits before emitting to remote/LAN consumers."""
    out = buttons
    if not send_steam:
        out &= ~BTN_STEAM
    if not send_qam:
        out &= ~BTN_QAM
    return out


def clamp_i16(v: int) -> int:
    if v < -32767:
        return -32767
    if v > 32767:
        return 32767
    return int(v)


def clamp_u16(v: int) -> int:
    if v < 0:
        return 0
    if v > 32767:
        return 32767
    return int(v)


@dataclass(slots=True)
class DeckState:
    report_id: int = 0x09
    seq_u32: int = 0
    buttons: int = 0
    trig_l: int = 0
    trig_r: int = 0
    lsx: int = 0
    lsy: int = 0
    rsx: int = 0
    rsy: int = 0
    lpx: int = 0
    lpy: int = 0
    lpp: int = 0
    rpx: int = 0
    rpy: int = 0
    rpp: int = 0
    ax: int = 0
    ay: int = 0
    az: int = 0
    gx: int = 0
    gy: int = 0
    gz: int = 0
    battery_pct: int = 255
    raw_report: bytes = b""
