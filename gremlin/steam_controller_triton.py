# -*- coding: utf-8; -*-
"""
Generic Steam Controller (2026 "Triton" / "Ibex") & Steam Deck Native Input
Bus Plugin for Joystick Gremlin R13.3+ (32-bit & 64-bit, Python 3.6+ compatible).

Connects to Steam Controller (Xinput) v1.5.12+ using native interfaces (zero
legacy UDP :41955/:41958 dependency):
  - Cemuhook DSU v1001 (127.0.0.1:26760) for 6-axis IMU gyro/accel, sticks,
    triggers, standard buttons, and zero-deadzone trackpad coordinates.
  - Native Windows Aux HID (VID_1209 PID_DF02 SC / PID_DF01 Deck via winmm.dll)
    for rear paddles (L4/R4/L5/R5), pad clicks/touches, stick/grip touches,
    STEAM/QAM, full-pull trigger clicks, and pad pressure axes.
  - Async SCX localhost HTTP control (127.0.0.1:41956) for `/api/state` slot
    metadata, `/api/action-set` switching, and `/api/haptic-test` feedback.

Publishes the shared in-process buses:
    bus = sys.modules["__sc_triton_bus__"]
    deck_bus = sys.modules["__sc_deck_bus__"]

Game-specific profiles simply subscribe to `bus` without owning raw HID:
  - Low-level: `token = bus["subscribe"](on_packet, on_idle, on_disconnect)`
  - Decorator: `btn = bus["button"]; @btn("L4")`  (signature: `fn(pressed, pkt)`)
  - Haptics:   `bus["send_haptic"](side, cmd, gain_db)`  (0=L, 1=R, 2=Both)
  - Focus:     `bus["set_app_state"](focused, mode_id)`
"""

import ctypes
import ctypes.wintypes as wintypes
import json
import logging
import math
import select
import socket
import struct
import sys
import threading
import time
import traceback
import urllib.request
import zlib

try:
    import gremlin
    import gremlin.event_handler
    from gremlin.user_plugin import BoolVariable, FloatVariable, StringVariable
    HAS_GREMLIN = True
except Exception:
    gremlin = None
    HAS_GREMLIN = False

_logger = logging.getLogger("SteamControllerTriton")


def _log(msg):
    try:
        _logger.info("[SteamControllerTriton] %s", msg)
    except Exception:
        pass


# ---------------------------------------------------------------------------
# Native Interface Constants (DSU v1001, WinMM Aux HID, SCX HTTP Control)
# ---------------------------------------------------------------------------
DRIVER_HOST = "127.0.0.1"
DRIVER_PORT = 41955          # kept for backwards-compat imports
DECK_DRIVER_PORT = 41958     # kept for backwards-compat imports
DRIVER_SUB_REFRESH_SEC = 0.15

DSU_HOST = "127.0.0.1"
DSU_PORT = 26760
DSU_VERSION = 1001
DSU_MSG_VERSION = 0x00100000
DSU_MSG_INFO = 0x00100001
DSU_MSG_DATA = 0x00100002
DSU_CLIENT_ID = 0x54524954   # "TRIT"
DSU_SUB_REFRESH_SEC = 1.5

SCX_HTTP_BASE = "http://127.0.0.1:41956"
SCX_HTTP_TIMEOUT_SEC = 0.35
SCX_STATE_POLL_SEC = 2.0
SCX_ACTION_SET_KEEPALIVE_SEC = 20.0
SCX_PROFILE_ID = "star_citizen"

AUX_VID = 0x1209
AUX_PID_DECK = 0xDF01
AUX_PID_SC = 0xDF02
AUX_RESCAN_SEC = 1.0
JOY_RETURNALL = 0x000000FF
JOYERR_NOERROR = 0

try:
    import dsu_gyro as _dsu_gyro_mod
    if hasattr(_dsu_gyro_mod, "DSU_PORT"):
        DSU_PORT = int(_dsu_gyro_mod.DSU_PORT)
except Exception:
    _dsu_gyro_mod = None

MAGIC_PING = 0x53435830    # "SCX0"
MAGIC_REPLY = 0x53435831   # "SCX1"
MAGIC_SUB = 0x53435832     # "SCX2"
MAGIC_HAPTIC = 0x53435833  # "SCX3"
MAGIC_UNSUB = 0x53435834   # "SCX4"
MAGIC_PUSH = 0x52435331    # "SCR1"

FLAG_HID_CONNECTED = 0x01
FLAG_STEAM_YIELDED = 0x02
FLAG_VIGEM_PLUGGED = 0x08
FLAG_HAS_STATE = 0x10

SUB_FLAG_APP_FOCUSED = 0x0001

# Valve Triton 0x82 MsgHapticCommand side byte (verified against SDL3 controller_structs.h)
HAPTIC_SIDE_LEFT = 0
HAPTIC_SIDE_RIGHT = 1
HAPTIC_SIDE_BOTH = 2
HAPTIC_CMD_TICK = 1
HAPTIC_CMD_CLICK = 2

# 32-bit physical button bitmask
BTN_A                 = 0x00000001
BTN_B                 = 0x00000002
BTN_X                 = 0x00000004
BTN_Y                 = 0x00000008
BTN_QAM               = 0x00000010
BTN_R3                = 0x00000020
BTN_VIEW              = 0x00000040  # Physical hamburger (= Xbox START)
BTN_R4                = 0x00000080
BTN_R5                = 0x00000100
BTN_R1                = 0x00000200
BTN_DPAD_DOWN         = 0x00000400
BTN_DPAD_RIGHT        = 0x00000800
BTN_DPAD_LEFT         = 0x00001000
BTN_DPAD_UP           = 0x00002000
BTN_MENU              = 0x00004000  # Physical two-squares (= Xbox BACK)
BTN_L3                = 0x00008000
BTN_STEAM             = 0x00010000
BTN_L4                = 0x00020000
BTN_L5                = 0x00040000
BTN_L1                = 0x00080000
BTN_RIGHT_STICK_TOUCH = 0x00100000
BTN_RIGHT_PAD_TOUCH   = 0x00200000
BTN_RIGHT_PAD_CLICK   = 0x00400000
BTN_RIGHT_TRIG_CLICK  = 0x00800000
BTN_LEFT_STICK_TOUCH  = 0x01000000
BTN_LEFT_PAD_TOUCH    = 0x02000000
BTN_LEFT_PAD_CLICK    = 0x04000000
BTN_LEFT_TRIG_CLICK   = 0x08000000
BTN_RIGHT_GRIP_TOUCH  = 0x10000000
BTN_LEFT_GRIP_TOUCH   = 0x20000000

PHYSICAL_BTN_MASK = (
    BTN_A | BTN_B | BTN_X | BTN_Y | BTN_QAM | BTN_R3 | BTN_VIEW | BTN_R4 |
    BTN_R5 | BTN_R1 | BTN_DPAD_DOWN | BTN_DPAD_RIGHT | BTN_DPAD_LEFT |
    BTN_DPAD_UP | BTN_MENU | BTN_L3 | BTN_STEAM | BTN_L4 | BTN_L5 | BTN_L1 |
    BTN_RIGHT_PAD_CLICK | BTN_RIGHT_TRIG_CLICK |
    BTN_LEFT_PAD_CLICK | BTN_LEFT_TRIG_CLICK
)
GRIP_TOUCH_MASK = BTN_LEFT_GRIP_TOUCH | BTN_RIGHT_GRIP_TOUCH
STICK_TOUCH_MASK = BTN_LEFT_STICK_TOUCH | BTN_RIGHT_STICK_TOUCH

BTN_BY_NAME = {
    "A": BTN_A, "B": BTN_B, "X": BTN_X, "Y": BTN_Y,
    "QAM": BTN_QAM, "R3": BTN_R3, "VIEW": BTN_VIEW, "HAMBURGER": BTN_VIEW,
    "R4": BTN_R4, "R5": BTN_R5, "R1": BTN_R1,
    "DPAD_DOWN": BTN_DPAD_DOWN, "DPAD_RIGHT": BTN_DPAD_RIGHT,
    "DPAD_LEFT": BTN_DPAD_LEFT, "DPAD_UP": BTN_DPAD_UP,
    "MENU": BTN_MENU, "L3": BTN_L3, "STEAM": BTN_STEAM,
    "L4": BTN_L4, "L5": BTN_L5, "L1": BTN_L1,
    "RIGHT_STICK_TOUCH": BTN_RIGHT_STICK_TOUCH,
    "RIGHT_PAD_TOUCH": BTN_RIGHT_PAD_TOUCH,
    "RIGHT_PAD_CLICK": BTN_RIGHT_PAD_CLICK,
    "RIGHT_TRIG_CLICK": BTN_RIGHT_TRIG_CLICK,
    "LEFT_STICK_TOUCH": BTN_LEFT_STICK_TOUCH,
    "LEFT_PAD_TOUCH": BTN_LEFT_PAD_TOUCH,
    "LEFT_PAD_CLICK": BTN_LEFT_PAD_CLICK,
    "LEFT_TRIG_CLICK": BTN_LEFT_TRIG_CLICK,
    "RIGHT_GRIP_TOUCH": BTN_RIGHT_GRIP_TOUCH,
    "LEFT_GRIP_TOUCH": BTN_LEFT_GRIP_TOUCH,
}

STICK_DEADZONE = 0.12
TRACKBALL_ENABLED = True
TRACKBALL_FRICTION = 4.2
TRACKBALL_LINEAR_DECEL = 240.0
TRACKBALL_MIN_LAUNCH_VEL = 220.0
TRACKBALL_MAX_VEL = 3400.0
TRACKBALL_STOP_VEL = 25.0
TRACKBALL_HAPTIC_STEP_PX = 72.0
TRACKBALL_HAPTIC_MIN_INTERVAL = 0.055
TRACKBALL_LPF_CUTOFF_HZ = 22.0
TRACKBALL_JITTER_DEADZONE_PX = 0.55

GYRO_NOISE_FLOOR_DPS = 0.65
GYRO_CALIB_SAMPLES = 120
GYRO_CALIB_MAX_DPS = 3.5
GYRO_YAW_RELAX_FACTOR = 1.41421356
GYRO_COMBINED_ROLL_WEIGHT = 1.0
GYRO_GRAV_LPF_HZ = 2.0

_STRUCT_SCR1 = struct.Struct("<IBBBBIhhhhhhhhHhhHIhhhhhhH")

# ---------------------------------------------------------------------------
# Generic Gremlin User Plugin UI Variables (5 game-agnostic settings)
# ---------------------------------------------------------------------------
if HAS_GREMLIN:
    var_enable_gyro = BoolVariable(
        "Enable Gyro Aim",
        "Enable 6-axis gyro aim helper",
        True,
    )
    var_enable_haptics = BoolVariable(
        "Haptic Feedback",
        "Enable tactile haptic clicks via driver",
        True,
    )
    var_trackpad_sens = FloatVariable(
        "Trackpad Mouse Sensitivity",
        "Right trackpad sensitivity multiplier",
        1.2,
        0.2,
        4.0,
    )
    var_gyro_sens = FloatVariable(
        "Gyro Sensitivity",
        "6-axis gyro sensitivity multiplier",
        1.0,
        0.1,
        4.0,
    )
    var_gyro_mode = StringVariable(
        "Gyro Steering Mode",
        "player_space | combined | yaw | roll",
        "player_space",
    )


def _read_config():
    if not HAS_GREMLIN:
        return {
            "enable_gyro": True,
            "enable_haptics": True,
            "trackpad_sens": 1.2,
            "gyro_sens": 1.0,
            "gyro_mode": "player_space",
        }
    gmode = str(var_gyro_mode.value or "player_space").strip().lower()
    if gmode not in ("player_space", "combined", "yaw", "roll"):
        gmode = "player_space"
    return {
        "enable_gyro": bool(var_enable_gyro.value),
        "enable_haptics": bool(var_enable_haptics.value),
        "trackpad_sens": float(var_trackpad_sens.value),
        "gyro_sens": float(var_gyro_sens.value),
        "gyro_mode": gmode,
    }


# ---------------------------------------------------------------------------
# Generic Math, Trackball Physics, and Player-Space Gyro Helpers
# ---------------------------------------------------------------------------
def clamp(val, lo=-1.0, hi=1.0):
    if val < lo:
        return lo
    if val > hi:
        return hi
    return val


def apply_radial_deadzone(x, y, dz=STICK_DEADZONE):
    mag = math.hypot(x, y)
    if mag <= dz or mag <= 0.0:
        return 0.0, 0.0
    scaled = min(1.0, (mag - dz) / (1.0 - dz))
    k = scaled / mag
    return x * k, y * k


def stick_curve(val):
    return val * (0.35 + 0.65 * abs(val))


class TrackballMouse(object):
    """Emulates Steam Input's trackball inertia & tactile haptic ticks."""

    def __init__(self):
        self.vx = 0.0
        self.vy = 0.0
        self.filt_vx = 0.0
        self.filt_vy = 0.0
        self.touch_down = False
        self.samples = []
        self.dist_accum = 0.0
        self.last_haptic_t = 0.0
        self.last_t = None

    def reset(self):
        self.vx = 0.0
        self.vy = 0.0
        self.filt_vx = 0.0
        self.filt_vy = 0.0
        self.touch_down = False
        self.samples = []
        self.dist_accum = 0.0
        self.last_t = None

    def stop_spin(self):
        self.vx = 0.0
        self.vy = 0.0
        self.samples = []

    def update(self, now, touching, dx_px, dy_px, haptics_enabled):
        dt = 0.004 if self.last_t is None else clamp(now - self.last_t, 0.001, 0.03)
        self.last_t = now
        haptic_event = None

        if touching:
            if not self.touch_down:
                if math.hypot(self.vx, self.vy) > 250.0 and haptics_enabled:
                    haptic_event = (HAPTIC_SIDE_RIGHT, HAPTIC_CMD_TICK, -10)
                    self.last_haptic_t = now
                self.vx = 0.0
                self.vy = 0.0
                self.filt_vx = 0.0
                self.filt_vy = 0.0
                self.samples = []
                self.dist_accum = 0.0
                self.touch_down = True
                return 0.0, 0.0, haptic_event

            raw_vx = dx_px / dt
            raw_vy = dy_px / dt
            alpha = 1.0 - math.exp(-2.0 * math.pi * TRACKBALL_LPF_CUTOFF_HZ * dt)
            self.filt_vx += alpha * (raw_vx - self.filt_vx)
            self.filt_vy += alpha * (raw_vy - self.filt_vy)
            out_dx = self.filt_vx * dt
            out_dy = self.filt_vy * dt
            if math.hypot(out_dx, out_dy) < TRACKBALL_JITTER_DEADZONE_PX:
                out_dx = 0.0
                out_dy = 0.0

            self.samples.append((now, out_dx, out_dy))
            cutoff = now - 0.060
            if len(self.samples) > 32 or (self.samples and self.samples[0][0] < cutoff):
                self.samples = [s for s in self.samples if s[0] >= cutoff]

            self.dist_accum += math.hypot(out_dx, out_dy)
            if self.dist_accum >= TRACKBALL_HAPTIC_STEP_PX:
                self.dist_accum = self.dist_accum % TRACKBALL_HAPTIC_STEP_PX
                if haptics_enabled and (now - self.last_haptic_t >= TRACKBALL_HAPTIC_MIN_INTERVAL):
                    haptic_event = (HAPTIC_SIDE_RIGHT, HAPTIC_CMD_TICK, -12)
                    self.last_haptic_t = now
            return out_dx, out_dy, haptic_event

        if self.touch_down:
            self.touch_down = False
            if TRACKBALL_ENABLED and self.samples:
                win_start = now - 0.050
                win_end = now - 0.006
                win = [s for s in self.samples if win_start <= s[0] <= win_end]
                if len(win) < 2:
                    win = [s for s in self.samples if s[0] >= win_start]
                if len(win) >= 2:
                    sum_dx = 0.0
                    sum_dy = 0.0
                    for _t, sx, sy in win:
                        sum_dx += sx
                        sum_dy += sy
                    span = max(0.012, win[-1][0] - win[0][0])
                    lvx = sum_dx / span
                    lvy = sum_dy / span
                    speed = math.hypot(lvx, lvy)
                    if speed >= TRACKBALL_MIN_LAUNCH_VEL:
                        if speed > TRACKBALL_MAX_VEL:
                            sc = TRACKBALL_MAX_VEL / speed
                            lvx *= sc
                            lvy *= sc
                        self.vx = lvx
                        self.vy = lvy
                    else:
                        self.vx = 0.0
                        self.vy = 0.0
                else:
                    self.vx = 0.0
                    self.vy = 0.0
            else:
                self.vx = 0.0
                self.vy = 0.0
            self.samples = []
            return 0.0, 0.0, None

        speed = math.hypot(self.vx, self.vy)
        if speed > 0.0:
            step_x = self.vx * dt
            step_y = self.vy * dt
            new_speed = speed * math.exp(-TRACKBALL_FRICTION * dt) - TRACKBALL_LINEAR_DECEL * dt
            if new_speed <= TRACKBALL_STOP_VEL:
                self.vx = 0.0
                self.vy = 0.0
            else:
                sc = new_speed / speed
                self.vx *= sc
                self.vy *= sc
            self.dist_accum += math.hypot(step_x, step_y)
            if self.dist_accum >= TRACKBALL_HAPTIC_STEP_PX:
                self.dist_accum = self.dist_accum % TRACKBALL_HAPTIC_STEP_PX
                if haptics_enabled and (now - self.last_haptic_t >= TRACKBALL_HAPTIC_MIN_INTERVAL):
                    frac = min(1.0, speed / 1200.0)
                    gain_db = int(round(-15 + 3.0 * frac))
                    haptic_event = (HAPTIC_SIDE_RIGHT, HAPTIC_CMD_TICK, gain_db)
                    self.last_haptic_t = now
            return step_x, step_y, haptic_event

        return 0.0, 0.0, None


class PlayerSpaceGyro(object):
    """Auto-calibrating 6-axis gyro with World-UP Player Space projection."""

    def __init__(self):
        self.reset()

    def reset(self):
        self._bias_samples = 0
        self._bias_sum = [0.0, 0.0, 0.0]
        self._bias = [0.0, 0.0, 0.0]
        self._grav_up = [0.0, 0.70710678, 0.70710678]
        self._grav_init = False
        self._last_imu_t = None

    def update(self, pkt, now):
        gx = pkt.get("gx", 0.0)
        gy = pkt.get("gy", 0.0)
        gz = pkt.get("gz", 0.0)
        if self._bias_samples < GYRO_CALIB_SAMPLES:
            if abs(gx) < GYRO_CALIB_MAX_DPS and abs(gy) < GYRO_CALIB_MAX_DPS and abs(gz) < GYRO_CALIB_MAX_DPS:
                self._bias_sum[0] += gx
                self._bias_sum[1] += gy
                self._bias_sum[2] += gz
                self._bias_samples += 1
                n = float(self._bias_samples)
                self._bias = [
                    self._bias_sum[0] / n,
                    self._bias_sum[1] / n,
                    self._bias_sum[2] / n,
                ]

        ax = pkt.get("ax", 0.0)
        ay = pkt.get("ay", 0.0)
        az = pkt.get("az", 0.0)
        amag = math.sqrt(ax * ax + ay * ay + az * az)
        if 0.65 <= amag <= 1.35:
            nx, ny, nz = ax / amag, ay / amag, az / amag
            if not self._grav_init:
                self._grav_up = [nx, ny, nz]
                self._grav_init = True
                self._last_imu_t = now
            else:
                dt = 0.004 if self._last_imu_t is None else clamp(now - self._last_imu_t, 0.001, 0.05)
                self._last_imu_t = now
                alpha = 1.0 - math.exp(-2.0 * math.pi * GYRO_GRAV_LPF_HZ * dt)
                ux = self._grav_up[0] + alpha * (nx - self._grav_up[0])
                uy = self._grav_up[1] + alpha * (ny - self._grav_up[1])
                uz = self._grav_up[2] + alpha * (nz - self._grav_up[2])
                umag = math.sqrt(ux * ux + uy * uy + uz * uz)
                if umag > 1e-4:
                    self._grav_up = [ux / umag, uy / umag, uz / umag]

    def get_rates(self, pkt, cfg, require_stick_touch=True):
        if not cfg.get("enable_gyro", True):
            return 0.0, 0.0
        if require_stick_touch and not (pkt.get("buttons", 0) & STICK_TOUCH_MASK):
            return 0.0, 0.0
        gx_dps = pkt.get("gx", 0.0) - self._bias[0]
        gy_dps = pkt.get("gy", 0.0) - self._bias[1]
        gz_dps = pkt.get("gz", 0.0) - self._bias[2]
        pitch_dps = gx_dps
        mode = cfg.get("gyro_mode", "player_space")

        if mode == "yaw":
            yaw_dps = gz_dps
        elif mode == "roll":
            yaw_dps = -gy_dps
        elif mode == "combined":
            roll_dps = -gy_dps * GYRO_COMBINED_ROLL_WEIGHT
            yr_mag = math.hypot(gz_dps, roll_dps)
            yaw_dps = clamp(gz_dps + roll_dps, -yr_mag, yr_mag)
        else:
            _ux, uy, uz = self._grav_up
            world_yaw = gy_dps * uy + gz_dps * uz
            combined_mag = math.hypot(gy_dps, gz_dps)
            if world_yaw != 0.0:
                signed_comb = math.copysign(combined_mag, world_yaw)
                max_yaw = abs(world_yaw) * GYRO_YAW_RELAX_FACTOR
                yaw_dps = clamp(signed_comb, -max_yaw, max_yaw)
            else:
                yaw_dps = 0.0

        if abs(pitch_dps) < GYRO_NOISE_FLOOR_DPS:
            pitch_dps = 0.0
        if abs(yaw_dps) < GYRO_NOISE_FLOOR_DPS:
            yaw_dps = 0.0
        sens = float(cfg.get("gyro_sens", 1.0))
        return pitch_dps * sens, yaw_dps * sens


# ---------------------------------------------------------------------------
# Cemuhook DSU v1001 Client + WinMM Aux HID Reader + SCX HTTP Control Worker
# ---------------------------------------------------------------------------
_DSU_BATTERY_PCT = {0: 0, 1: 15, 2: 35, 3: 55, 4: 75, 5: 95}

_AUX_BTN_BITS = (
    (0x0001, BTN_L4),
    (0x0002, BTN_R4),
    (0x0004, BTN_L5),
    (0x0008, BTN_R5),
    (0x0010, BTN_LEFT_PAD_CLICK),
    (0x0020, BTN_RIGHT_PAD_CLICK),
    (0x0040, BTN_LEFT_PAD_TOUCH),
    (0x0080, BTN_RIGHT_PAD_TOUCH),
    (0x0100, BTN_LEFT_STICK_TOUCH),
    (0x0200, BTN_RIGHT_STICK_TOUCH),
    (0x0400, BTN_LEFT_GRIP_TOUCH),
    (0x0800, BTN_RIGHT_GRIP_TOUCH),
    (0x1000, BTN_STEAM),
    (0x2000, BTN_QAM),
    (0x4000, BTN_LEFT_TRIG_CLICK),
    (0x8000, BTN_RIGHT_TRIG_CLICK),
)


def _dsu_build_packet(msg_type, payload=b"", client_id=DSU_CLIENT_ID):
    body = struct.pack("<I", msg_type) + payload
    hdr = struct.pack("<4sHHII", b"DSUC", DSU_VERSION, len(body), 0, client_id)
    raw = bytearray(hdr + body)
    crc = zlib.crc32(raw) & 0xFFFFFFFF
    struct.pack_into("<I", raw, 8, crc)
    return bytes(raw)


def aux_buttons_to_triton_mask(aux_btns):
    """Map the 16-bit Steam Controller/Deck (Aux) button word to Triton bitmask."""
    out = 0
    ab = int(aux_btns) & 0xFFFF
    if ab == 0:
        return 0
    for src_bit, dst_mask in _AUX_BTN_BITS:
        if ab & src_bit:
            out |= dst_mask
    return out


def parse_dsu_pad_packet(data, aux_btns=0, aux_lpp=0.0, aux_rpp=0.0, steam_yielded=False):
    """Parse a 100-byte Cemuhook DSU v1001 MSG_DATA packet into (slot, pkt).

    Exact inverse of SteamControllerXInput src/dsu_server.cs (L368-L450):
      - Sticks: LS/RS Y inverted via (255 - b)
      - Triggers: offset 54 = RT, offset 55 = LT
      - Trackpads: 1920x942, Y inverted
      - Accel (g): DSU stores (-Ax, -Az, -Ay) at offsets 76, 80, 84
      - Gyro (deg/s): DSU stores (+Gx, -Gz, +Gy) at offsets 88, 92, 96
    """
    if not data or len(data) < 100:
        return None
    if data[0:4] != b"DSUS":
        return None
    msg_type = struct.unpack_from("<I", data, 16)[0]
    if msg_type != DSU_MSG_DATA:
        return None
    if data[31] == 0:
        return None

    slot = int(data[20])
    if slot < 0 or slot >= 4:
        return None
    battery_pct = _DSU_BATTERY_PCT.get(int(data[30]), 255)
    seq = struct.unpack_from("<I", data, 32)[0] & 0xFF

    b1 = data[36]
    b2 = data[37]
    home = data[38]
    btns = 0
    if b1 & 0x01:
        btns |= BTN_MENU
    if b1 & 0x02:
        btns |= BTN_L3
    if b1 & 0x04:
        btns |= BTN_R3
    if b1 & 0x08:
        btns |= BTN_VIEW
    if b1 & 0x10:
        btns |= BTN_DPAD_UP
    if b1 & 0x20:
        btns |= BTN_DPAD_RIGHT
    if b1 & 0x40:
        btns |= BTN_DPAD_DOWN
    if b1 & 0x80:
        btns |= BTN_DPAD_LEFT
    if b2 & 0x01:
        btns |= BTN_LEFT_TRIG_CLICK
    if b2 & 0x02:
        btns |= BTN_RIGHT_TRIG_CLICK
    if b2 & 0x04:
        btns |= BTN_L1
    if b2 & 0x08:
        btns |= BTN_R1
    if b2 & 0x10:
        btns |= BTN_Y
    if b2 & 0x20:
        btns |= BTN_B
    if b2 & 0x40:
        btns |= BTN_A
    if b2 & 0x80:
        btns |= BTN_X
    if home:
        btns |= BTN_STEAM

    # Merge 16-bit Aux HID buttons (paddles, pad clicks/touches, stick/grip touches, STEAM/QAM, trigger clicks)
    if aux_btns:
        btns |= aux_buttons_to_triton_mask(aux_btns)

    # Sticks (exact inverse of dsu_server.cs AxisToByte)
    lsx = clamp((data[40] - 128.0) / 127.0)
    lsy = clamp(((255 - data[41]) - 128.0) / 127.0)
    rsx = clamp((data[42] - 128.0) / 127.0)
    rsy = clamp(((255 - data[43]) - 128.0) / 127.0)

    # Triggers (dsu_server.cs L420-421: byte 54 = RT, byte 55 = LT)
    trig_r = clamp(data[54] / 255.0, 0.0, 1.0)
    trig_l = clamp(data[55] / 255.0, 0.0, 1.0)

    # Trackpad touches (DS4 1920x942 space, dsu_server.cs L424-436)
    t1_active = (data[56] != 0)
    if t1_active:
        btns |= BTN_LEFT_PAD_TOUCH
        t1_x, t1_y = struct.unpack_from("<HH", data, 58)
        lpx = clamp((t1_x / 1919.0) * 2.0 - 1.0)
        lpy = clamp(1.0 - (t1_y / 941.0) * 2.0)
        lpp = clamp(float(aux_lpp), 0.0, 1.0)
    else:
        lpx = 0.0
        lpy = 0.0
        lpp = 0.0

    t2_active = (data[62] != 0)
    if t2_active:
        btns |= BTN_RIGHT_PAD_TOUCH
        t2_x, t2_y = struct.unpack_from("<HH", data, 64)
        rpx = clamp((t2_x / 1919.0) * 2.0 - 1.0)
        rpy = clamp(1.0 - (t2_y / 941.0) * 2.0)
        rpp = clamp(float(aux_rpp), 0.0, 1.0)
    else:
        rpx = 0.0
        rpy = 0.0
        rpp = 0.0

    imu_ts = struct.unpack_from("<Q", data, 68)[0] & 0xFFFFFFFF

    # 6-axis IMU (exact inverse of dsu_server.cs L443-450 back to Triton body frame)
    dsu_ax, dsu_ay, dsu_az, dsu_pitch, dsu_yaw, dsu_roll = struct.unpack_from("<ffffff", data, 76)
    ax = -dsu_ax
    ay = -dsu_az
    az = -dsu_ay
    gx = dsu_pitch
    gy = dsu_roll
    gz = -dsu_yaw

    dflags = FLAG_HID_CONNECTED | FLAG_HAS_STATE | (FLAG_STEAM_YIELDED if steam_yielded else 0)
    return slot, {
        "id": slot,
        "seq": seq,
        "buttons": btns,
        "trig_l": trig_l,
        "trig_r": trig_r,
        "lsx": lsx,
        "lsy": lsy,
        "rsx": rsx,
        "rsy": rsy,
        "lpx": lpx,
        "lpy": lpy,
        "lpp": lpp,
        "rpx": rpx,
        "rpy": rpy,
        "rpp": rpp,
        "imu_ts": imu_ts,
        "ax": ax,
        "ay": ay,
        "az": az,
        "gx": gx,
        "gy": gy,
        "gz": gz,
        "_driver_flags": dflags,
        "_battery_pct": battery_pct,
        "_has_state": True,
        "_mac": bytes(data[24:30]),
    }


class _DsuClient(object):
    """Lightweight Cemuhook DSU v1001 UDP client (single socket, all 4 slots)."""

    def __init__(self, host=DSU_HOST, port=DSU_PORT):
        self._addr = (host, int(port))
        self._sock = None
        try:
            s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            s.setblocking(False)
            self._sock = s
        except Exception:
            self._sock = None

    def query_version(self, timeout_ms=250):
        if self._sock is None:
            return None
        try:
            while True:
                r, _, _ = select.select([self._sock], [], [], 0.0)
                if not r:
                    break
                self._sock.recvfrom(256)
        except Exception:
            pass
        try:
            self._sock.sendto(_dsu_build_packet(DSU_MSG_VERSION), self._addr)
            deadline = time.monotonic() + (timeout_ms / 1000.0)
            while True:
                rem = deadline - time.monotonic()
                if rem <= 0.0:
                    return None
                r, _, _ = select.select([self._sock], [], [], rem)
                if not r:
                    return None
                data, _ = self._sock.recvfrom(256)
                if len(data) >= 22 and data[0:4] == b"DSUS":
                    mtype = struct.unpack_from("<I", data, 16)[0]
                    if mtype == DSU_MSG_VERSION:
                        return struct.unpack_from("<H", data, 20)[0]
        except Exception:
            return None

    def subscribe_all(self):
        """Subscribe to all 4 DSU slots (reg_flags=0 matches every slot)."""
        if self._sock is None:
            return
        try:
            payload = struct.pack("<BB6s", 0, 0, b"\x00" * 6)
            self._sock.sendto(_dsu_build_packet(DSU_MSG_DATA, payload), self._addr)
        except Exception:
            pass

    def read_raw(self, timeout_ms=40):
        if self._sock is None:
            return None
        try:
            r, _, _ = select.select([self._sock], [], [], max(0.0, timeout_ms / 1000.0))
            if not r:
                return None
            data, _ = self._sock.recvfrom(256)
            return data
        except Exception:
            return None

    def close(self):
        if self._sock is not None:
            try:
                self._sock.close()
            except Exception:
                pass
            self._sock = None


class _JOYCAPSW(ctypes.Structure):
    _fields_ = [
        ("wMid", wintypes.WORD),
        ("wPid", wintypes.WORD),
        ("szPname", ctypes.c_wchar * 32),
        ("wXmin", wintypes.UINT),
        ("wXmax", wintypes.UINT),
        ("wYmin", wintypes.UINT),
        ("wYmax", wintypes.UINT),
        ("wZmin", wintypes.UINT),
        ("wZmax", wintypes.UINT),
        ("wNumButtons", wintypes.UINT),
        ("wPeriodMin", wintypes.UINT),
        ("wPeriodMax", wintypes.UINT),
        ("wRmin", wintypes.UINT),
        ("wRmax", wintypes.UINT),
        ("wUmin", wintypes.UINT),
        ("wUmax", wintypes.UINT),
        ("wVmin", wintypes.UINT),
        ("wVmax", wintypes.UINT),
        ("wCaps", wintypes.UINT),
        ("wMaxAxes", wintypes.UINT),
        ("wNumAxes", wintypes.UINT),
        ("wMaxButtons", wintypes.UINT),
        ("szRegKey", ctypes.c_wchar * 32),
        ("szOEMVxD", ctypes.c_wchar * 260),
    ]


class _JOYINFOEX(ctypes.Structure):
    _fields_ = [
        ("dwSize", wintypes.DWORD),
        ("dwFlags", wintypes.DWORD),
        ("dwXpos", wintypes.DWORD),
        ("dwYpos", wintypes.DWORD),
        ("dwZpos", wintypes.DWORD),
        ("dwRpos", wintypes.DWORD),
        ("dwUpos", wintypes.DWORD),
        ("dwVpos", wintypes.DWORD),
        ("dwButtons", wintypes.DWORD),
        ("dwButtonNumber", wintypes.DWORD),
        ("dwPOV", wintypes.DWORD),
        ("dwReserved1", wintypes.DWORD),
        ("dwReserved2", wintypes.DWORD),
    ]


class _WinMmAuxReader(object):
    """Non-exclusive WinMM reader for Steam Controller/Deck (Aux) HID joysticks."""

    def __init__(self):
        self._winmm = None
        if sys.platform == "win32":
            try:
                self._winmm = ctypes.WinDLL("winmm")
            except Exception:
                self._winmm = None
        self._sc_id = None
        self._deck_id = None
        self._ranges = {}       # joy_id -> (umin, umax, vmin, vmax)
        self._last_scan = -10.0

    def scan(self, now, force=False):
        if self._winmm is None:
            return
        if (not force) and (now - self._last_scan) < AUX_RESCAN_SEC:
            return
        self._last_scan = now
        sc_id = None
        deck_id = None
        ranges = {}
        caps = _JOYCAPSW()
        caps_sz = ctypes.sizeof(caps)
        for jid in range(16):
            try:
                rc = self._winmm.joyGetDevCapsW(jid, ctypes.byref(caps), caps_sz)
            except Exception:
                break
            if rc != JOYERR_NOERROR:
                continue
            if caps.wMid == AUX_VID and caps.wPid == AUX_PID_SC:
                sc_id = jid
                ranges[jid] = (caps.wUmin, caps.wUmax, caps.wVmin, caps.wVmax)
            elif caps.wMid == AUX_VID and caps.wPid == AUX_PID_DECK:
                deck_id = jid
                ranges[jid] = (caps.wUmin, caps.wUmax, caps.wVmin, caps.wVmax)
        self._sc_id = sc_id
        self._deck_id = deck_id
        self._ranges = ranges

    def get_detected_ids(self):
        return (self._sc_id, self._deck_id)

    def _norm(self, val, lo, hi):
        span = float(hi - lo)
        if span <= 0.0:
            span = 65535.0
            lo = 0
        return clamp((float(val) - float(lo)) / span, 0.0, 1.0)

    def read_for_kind(self, kind, now):
        """Return (aux_btns_16, lpp_0_1, rpp_0_1, found_kind_or_none)."""
        if self._winmm is None:
            return 0, 0.0, 0.0, None
        self.scan(now, force=False)
        if kind == "steam_deck":
            jid = self._deck_id if self._deck_id is not None else self._sc_id
        else:
            jid = self._sc_id if self._sc_id is not None else self._deck_id
        if jid is None:
            return 0, 0.0, 0.0, None

        info = _JOYINFOEX()
        info.dwSize = ctypes.sizeof(info)
        info.dwFlags = JOY_RETURNALL
        try:
            rc = self._winmm.joyGetPosEx(jid, ctypes.byref(info))
        except Exception:
            rc = -1
        if rc != JOYERR_NOERROR:
            if jid == self._sc_id:
                self._sc_id = None
            if jid == self._deck_id:
                self._deck_id = None
            self._last_scan = -10.0
            return 0, 0.0, 0.0, None

        umin, umax, vmin, vmax = self._ranges.get(jid, (0, 65535, 0, 65535))
        lpp = self._norm(info.dwUpos, umin, umax)
        rpp = self._norm(info.dwVpos, vmin, vmax)
        pid_kind = "steam_deck" if jid == self._deck_id else "steam_controller"
        return int(info.dwButtons) & 0xFFFF, lpp, rpp, pid_kind


def _http_get_json(url, timeout=SCX_HTTP_TIMEOUT_SEC):
    req = urllib.request.Request(url, method="GET")
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        return json.loads(resp.read().decode("utf-8"))


def _http_post_json(url, payload, timeout=SCX_HTTP_TIMEOUT_SEC):
    raw = json.dumps(payload).encode("utf-8")
    req = urllib.request.Request(
        url,
        data=raw,
        headers={"Content-Type": "application/json"},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        body = resp.read().decode("utf-8")
        return json.loads(body) if body else {}


class _ScxHttpControlWorker(object):
    """Async localhost HTTP worker for SCX /api/state, /api/action-set, /api/haptic-test."""

    def __init__(self, primary_bus_fn, deck_bus_fn):
        self._primary_bus_fn = primary_bus_fn
        self._deck_bus_fn = deck_bus_fn
        self._stop_event = threading.Event()
        self._thread = None
        self._lock = threading.Lock()
        self._slot_meta = {}          # slot_idx -> {"deviceId": str, "kind": str, "batteryPct": int}
        self._global_steam_yielded = False
        self._http_ok = False
        self._last_sent_set = None
        self._last_sent_set_t = 0.0
        self._poll_now_event = threading.Event()

    def start(self):
        if self._thread is None or not self._thread.is_alive():
            self._stop_event.clear()
            self._thread = threading.Thread(
                target=self._run, name="ScxHttpControlWorker", daemon=True
            )
            self._thread.start()

    def stop(self, join_timeout=1.0):
        self._stop_event.set()
        self._poll_now_event.set()
        if self._thread is not None and self._thread.is_alive():
            self._thread.join(join_timeout)

    def request_state_refresh(self):
        self._poll_now_event.set()

    def get_slot_meta(self, slot):
        with self._lock:
            m = self._slot_meta.get(slot)
            return dict(m) if m else None, bool(self._global_steam_yielded), bool(self._http_ok)

    def _poll_state(self):
        try:
            st = _http_get_json(SCX_HTTP_BASE + "/api/state")
            devs = st.get("devices") or []
            meta = {}
            for i, dv in enumerate(devs[:4]):
                meta[i] = {
                    "deviceId": str(dv.get("deviceId") or ""),
                    "kind": str(dv.get("kind") or "steam_controller"),
                    "batteryPct": int(dv.get("batteryPct", 255)),
                }
            with self._lock:
                self._slot_meta = meta
                self._global_steam_yielded = bool(st.get("steamYielded", False))
                self._http_ok = True
        except Exception:
            with self._lock:
                self._http_ok = False

    def _drain_bus_haptics(self, bus, preferred_kind, now):
        to_send = []
        with bus["lock"]:
            if not bus["haptic_queue"]:
                return
            keep = []
            for fire_t, side, cmd, gain_db in bus["haptic_queue"]:
                if now >= fire_t:
                    to_send.append((side, cmd, gain_db))
                else:
                    keep.append((fire_t, side, cmd, gain_db))
            bus["haptic_queue"] = keep
        if not to_send:
            return
        dev_id = ""
        with self._lock:
            for i in range(4):
                m = self._slot_meta.get(i)
                if m and (preferred_kind is None or m.get("kind") == preferred_kind):
                    dev_id = m.get("deviceId") or ""
                    if dev_id:
                        break
        for side, cmd, gain_db in to_send:
            try:
                _http_post_json(
                    SCX_HTTP_BASE + "/api/haptic-test",
                    {
                        "side": int(side),
                        "cmd": int(cmd),
                        "gainDb": int(gain_db),
                        "deviceId": dev_id,
                    },
                )
            except Exception:
                pass

    def _sync_action_set(self, primary_bus, now):
        with primary_bus["lock"]:
            focused = bool(primary_bus.get("app_focused", False))
            mode_id = int(primary_bus.get("app_mode", 5))
        set_idx = mode_id if (focused and 0 <= mode_id <= 3) else -1
        want = (focused, set_idx)
        need_keepalive = focused and ((now - self._last_sent_set_t) >= SCX_ACTION_SET_KEEPALIVE_SEC)
        if want != self._last_sent_set or need_keepalive:
            try:
                _http_post_json(
                    SCX_HTTP_BASE + "/api/action-set",
                    {
                        "profileId": SCX_PROFILE_ID,
                        "setIndex": set_idx,
                        "focused": focused,
                    },
                )
                self._last_sent_set = want
                self._last_sent_set_t = now
            except Exception:
                pass

    def _run(self):
        last_poll = -10.0
        try:
            while not self._stop_event.is_set():
                now = time.monotonic()
                if self._poll_now_event.is_set() or (now - last_poll) >= SCX_STATE_POLL_SEC:
                    self._poll_now_event.clear()
                    last_poll = now
                    self._poll_state()

                pbus = self._primary_bus_fn()
                dbus = self._deck_bus_fn()
                self._sync_action_set(pbus, now)
                self._drain_bus_haptics(pbus, None, now)
                self._drain_bus_haptics(dbus, "steam_deck", now)
                self._stop_event.wait(0.025)
        finally:
            if self._last_sent_set and self._last_sent_set[0]:
                try:
                    _http_post_json(
                        SCX_HTTP_BASE + "/api/action-set",
                        {"profileId": SCX_PROFILE_ID, "setIndex": -1, "focused": False},
                    )
                except Exception:
                    pass


# ---------------------------------------------------------------------------
# Shared In-Process Bus (__sc_triton_bus__ & __sc_deck_bus__, load-order independent)
# ---------------------------------------------------------------------------
def _get_or_create_bus(module_key):
    bus = sys.modules.get(module_key)
    if bus is None:
        bus = {
            "lock": threading.Lock(),
            "subscribers": [],       # list of (token, on_packet, on_idle, on_disconnect)
            "next_token": 1,
            "haptic_queue": [],      # list of (fire_t, side, cmd, gain_db)
            "app_focused": False,
            "app_mode": 5,
            "state": {
                "driver_connected": False,
                "hid_connected": False,
                "steam_yielded": False,
                "battery_pct": 255,
                "last_pkt": None,
            },
            "config_fn": _read_config,
            "TrackballMouse": TrackballMouse,
            "PlayerSpaceGyro": PlayerSpaceGyro,
            "apply_radial_deadzone": apply_radial_deadzone,
            "stick_curve": stick_curve,
            "clamp": clamp,
            "constants": dict(BTN_BY_NAME),
        }
        bus["constants"].update({
            "HAPTIC_SIDE_LEFT": HAPTIC_SIDE_LEFT,
            "HAPTIC_SIDE_RIGHT": HAPTIC_SIDE_RIGHT,
            "HAPTIC_SIDE_BOTH": HAPTIC_SIDE_BOTH,
            "HAPTIC_CMD_TICK": HAPTIC_CMD_TICK,
            "HAPTIC_CMD_CLICK": HAPTIC_CMD_CLICK,
            "GRIP_TOUCH_MASK": GRIP_TOUCH_MASK,
            "STICK_TOUCH_MASK": STICK_TOUCH_MASK,
            "PHYSICAL_BTN_MASK": PHYSICAL_BTN_MASK,
        })

        def _subscribe(on_packet=None, on_idle=None, on_disconnect=None):
            with bus["lock"]:
                tok = bus["next_token"]
                bus["next_token"] = tok + 1
                bus["subscribers"].append((tok, on_packet, on_idle, on_disconnect))
                return tok

        def _unsubscribe(token):
            with bus["lock"]:
                bus["subscribers"] = [s for s in bus["subscribers"] if s[0] != token]

        def _button(name):
            mask = BTN_BY_NAME.get(str(name).upper())
            if mask is None:
                raise ValueError("Unknown Triton button name: %r" % (name,))
            def _decorator(fn):
                def _on_pkt(pkt, btns, pressed, released, now, cfg):
                    if pressed & mask:
                        fn(True, pkt)
                    elif released & mask:
                        fn(False, pkt)
                _subscribe(on_packet=_on_pkt)
                return fn
            return _decorator

        def _send_haptic(side=HAPTIC_SIDE_BOTH, cmd=HAPTIC_CMD_CLICK, gain_db=0, delay_sec=0.0):
            fire_t = time.monotonic() + max(0.0, float(delay_sec))
            with bus["lock"]:
                bus["haptic_queue"].append((fire_t, int(side), int(cmd), int(gain_db)))

        def _set_app_state(focused, mode_id=5):
            with bus["lock"]:
                bus["app_focused"] = bool(focused)
                bus["app_mode"] = int(mode_id)

        bus["subscribe"] = _subscribe
        bus["unsubscribe"] = _unsubscribe
        bus["button"] = _button
        bus["send_haptic"] = _send_haptic
        bus["set_app_state"] = _set_app_state
        sys.modules[module_key] = bus
    return bus


def get_deck_bus():
    return _get_or_create_bus("__sc_deck_bus__")


def get_triton_bus():
    bus = sys.modules.get("__sc_triton_bus__")
    if bus is None:
        bus = {
            "lock": threading.Lock(),
            "subscribers": [],       # list of (token, on_packet, on_idle, on_disconnect)
            "next_token": 1,
            "haptic_queue": [],      # list of (fire_t, side, cmd, gain_db)
            "app_focused": False,
            "app_mode": 5,
            "state": {
                "driver_connected": False,
                "hid_connected": False,
                "steam_yielded": False,
                "battery_pct": 255,
                "last_pkt": None,
            },
            "config_fn": _read_config,
            "TrackballMouse": TrackballMouse,
            "PlayerSpaceGyro": PlayerSpaceGyro,
            "apply_radial_deadzone": apply_radial_deadzone,
            "stick_curve": stick_curve,
            "clamp": clamp,
            "constants": dict(BTN_BY_NAME),
        }
        bus["constants"].update({
            "HAPTIC_SIDE_LEFT": HAPTIC_SIDE_LEFT,
            "HAPTIC_SIDE_RIGHT": HAPTIC_SIDE_RIGHT,
            "HAPTIC_SIDE_BOTH": HAPTIC_SIDE_BOTH,
            "HAPTIC_CMD_TICK": HAPTIC_CMD_TICK,
            "HAPTIC_CMD_CLICK": HAPTIC_CMD_CLICK,
            "GRIP_TOUCH_MASK": GRIP_TOUCH_MASK,
            "STICK_TOUCH_MASK": STICK_TOUCH_MASK,
            "PHYSICAL_BTN_MASK": PHYSICAL_BTN_MASK,
        })

        def _subscribe(on_packet=None, on_idle=None, on_disconnect=None):
            with bus["lock"]:
                tok = bus["next_token"]
                bus["next_token"] = tok + 1
                bus["subscribers"].append((tok, on_packet, on_idle, on_disconnect))
                return tok

        def _unsubscribe(token):
            with bus["lock"]:
                bus["subscribers"] = [s for s in bus["subscribers"] if s[0] != token]

        def _button(name):
            bit = BTN_BY_NAME.get(str(name).upper())
            if bit is None:
                raise ValueError("Unknown Steam Controller button name: %r" % (name,))

            def _decorator(fn):
                def _on_pkt(pkt, _btns, pressed, released, _now, _cfg):
                    if pressed & bit:
                        fn(True, pkt)
                    elif released & bit:
                        fn(False, pkt)
                _subscribe(on_packet=_on_pkt)
                return fn
            return _decorator

        def _send_haptic(side, cmd=HAPTIC_CMD_CLICK, gain_db=-6):
            cfg = bus["config_fn"]()
            if not cfg.get("enable_haptics", True):
                return
            with bus["lock"]:
                if len(bus["haptic_queue"]) >= 6:
                    return
                bus["haptic_queue"].append((time.monotonic(), side, cmd, gain_db))

        def _queue_haptics(count, side=HAPTIC_SIDE_BOTH, cmd=HAPTIC_CMD_CLICK, gain_db=-6, spacing=0.09):
            cfg = bus["config_fn"]()
            if not cfg.get("enable_haptics", True):
                return
            now_t = time.monotonic()
            with bus["lock"]:
                for i in range(int(count)):
                    bus["haptic_queue"].append((now_t + i * spacing, side, cmd, gain_db))

        def _set_app_state(focused, mode_id=5):
            with bus["lock"]:
                bus["app_focused"] = bool(focused)
                bus["app_mode"] = int(mode_id) & 0xFF

        def _get_config():
            return bus["config_fn"]()

        def _get_state():
            with bus["lock"]:
                return dict(bus["state"])

        bus["subscribe"] = _subscribe
        bus["unsubscribe"] = _unsubscribe
        bus["button"] = _button
        bus["send_haptic"] = _send_haptic
        bus["queue_haptics"] = _queue_haptics
        bus["set_app_state"] = _set_app_state
        bus["get_config"] = _get_config
        bus["get_state"] = _get_state
        sys.modules["__sc_triton_bus__"] = bus
    else:
        # Refresh generic plugin config hook if reloaded
        bus["config_fn"] = _read_config
        bus["TrackballMouse"] = TrackballMouse
        bus["PlayerSpaceGyro"] = PlayerSpaceGyro
        bus["apply_radial_deadzone"] = apply_radial_deadzone
        bus["stick_curve"] = stick_curve
        bus["clamp"] = clamp
    return bus


def _dispatch_packet(bus, pkt, btns, pressed, released, now, cfg):
    with bus["lock"]:
        subs = list(bus["subscribers"])
    for _tok, on_packet, _on_idle, _on_disc in subs:
        if on_packet is not None:
            try:
                on_packet(pkt, btns, pressed, released, now, cfg)
            except Exception as exc:
                _log("Subscriber on_packet error: %s\n%s" % (exc, traceback.format_exc()))


def _dispatch_idle(bus, now, cfg):
    with bus["lock"]:
        subs = list(bus["subscribers"])
    for _tok, _on_packet, on_idle, _on_disc in subs:
        if on_idle is not None:
            try:
                on_idle(now, cfg)
            except Exception as exc:
                _log("Subscriber on_idle error: %s" % exc)


def _dispatch_disconnect(bus, reason):
    with bus["lock"]:
        subs = list(bus["subscribers"])
    for _tok, _on_packet, _on_idle, on_disc in subs:
        if on_disc is not None:
            try:
                on_disc(reason)
            except Exception as exc:
                _log("Subscriber on_disconnect error: %s" % exc)


# ---------------------------------------------------------------------------
# Background Native DSU + Aux HID Runner (drives both primary & deck buses)
# ---------------------------------------------------------------------------
def _pkt_has_activity(pkt):
    if pkt["buttons"] & (PHYSICAL_BTN_MASK | BTN_LEFT_PAD_TOUCH | BTN_RIGHT_PAD_TOUCH):
        return True
    if abs(pkt["lsx"]) > 0.18 or abs(pkt["lsy"]) > 0.18:
        return True
    if abs(pkt["rsx"]) > 0.18 or abs(pkt["rsy"]) > 0.18:
        return True
    if pkt["trig_l"] > 0.15 or pkt["trig_r"] > 0.15:
        return True
    return False


class _NativeDsuAuxRunner(object):
    def __init__(self, primary_bus_fn=get_triton_bus, deck_bus_fn=get_deck_bus, thread_name="NativeDsuAuxInterpreter"):
        self._stop_event = threading.Event()
        self._thread = None
        self._primary_bus_fn = primary_bus_fn
        self._deck_bus_fn = deck_bus_fn
        self._thread_name = thread_name
        self._primary_prev_btns = 0
        self._deck_prev_btns = 0
        self._active_primary_slot = None
        self._primary_active_hold_until = 0.0
        self._seen_slots = set()

    def is_alive(self):
        return bool(self._thread is not None and self._thread.is_alive())

    def start(self):
        if self._thread is None or not self._thread.is_alive():
            self._stop_event.clear()
            self._thread = threading.Thread(
                target=self._run, name=self._thread_name, daemon=True
            )
            self._thread.start()

    def stop(self, join_timeout=1.5):
        self._stop_event.set()
        if self._thread is not None and self._thread.is_alive():
            self._thread.join(join_timeout)

    def _run(self):
        _log("Native DSU+Aux interpreter starting (%s:%d + WinMM Aux HID + HTTP %s)..." % (
            DSU_HOST, DSU_PORT, SCX_HTTP_BASE
        ))
        if self._stop_event.wait(0.25):
            return

        pbus = self._primary_bus_fn()
        dbus = self._deck_bus_fn()
        dsu = _DsuClient(host=DSU_HOST, port=DSU_PORT)
        aux = _WinMmAuxReader()
        ctrl = _ScxHttpControlWorker(self._primary_bus_fn, self._deck_bus_fn)
        ctrl.start()

        dsu_ok = False
        last_probe = -5.0
        last_sub_t = -5.0
        last_primary_rx = 0.0
        last_deck_rx = 0.0
        primary_connected = False
        deck_connected = False
        saw_callbacks = False
        paused = False

        try:
            while not self._stop_event.is_set():
                if HAS_GREMLIN:
                    eh = gremlin.event_handler.EventHandler()
                    if len(eh.callbacks) > 0:
                        saw_callbacks = True
                    elif saw_callbacks:
                        _log("Deactivated - shutting down native DSU+Aux interpreter")
                        break
                    if not eh.process_callbacks:
                        if not paused:
                            paused = True
                            if primary_connected:
                                primary_connected = False
                                self._primary_prev_btns = 0
                                _dispatch_disconnect(pbus, "paused")
                            if deck_connected:
                                deck_connected = False
                                self._deck_prev_btns = 0
                                _dispatch_disconnect(dbus, "paused")
                        time.sleep(0.05)
                        continue
                    elif paused:
                        paused = False
                        last_sub_t = -5.0

                now = time.monotonic()
                if not dsu_ok:
                    if (now - last_probe) >= 1.5:
                        last_probe = now
                        ver = dsu.query_version(timeout_ms=150)
                        if ver is not None:
                            dsu_ok = True
                            last_sub_t = -5.0
                            ctrl.request_state_refresh()
                            with pbus["lock"]:
                                pbus["state"]["driver_connected"] = True
                            with dbus["lock"]:
                                dbus["state"]["driver_connected"] = True
                            _log("Connected to Cemuhook DSU v%d on %s:%d" % (ver, DSU_HOST, DSU_PORT))
                    if not dsu_ok:
                        time.sleep(0.1)
                        continue

                if (now - last_sub_t) >= DSU_SUB_REFRESH_SEC:
                    dsu.subscribe_all()
                    last_sub_t = now

                raw = dsu.read_raw(timeout_ms=40)
                now = time.monotonic()

                if raw is None:
                    cfg = _read_config()
                    if primary_connected and (now - last_primary_rx) >= 1.5:
                        primary_connected = False
                        self._active_primary_slot = None
                        self._primary_prev_btns = 0
                        with pbus["lock"]:
                            pbus["state"]["hid_connected"] = False
                        _dispatch_disconnect(pbus, "timeout")
                    elif primary_connected:
                        _dispatch_idle(pbus, now, cfg)

                    if deck_connected and (now - last_deck_rx) >= 1.5:
                        deck_connected = False
                        self._deck_prev_btns = 0
                        with dbus["lock"]:
                            dbus["state"]["hid_connected"] = False
                        _dispatch_disconnect(dbus, "timeout")
                    elif deck_connected:
                        _dispatch_idle(dbus, now, cfg)
                    continue

                res = parse_dsu_pad_packet(raw)
                if res is None:
                    continue
                slot, _base = res
                if slot not in self._seen_slots:
                    self._seen_slots.add(slot)
                    ctrl.request_state_refresh()

                meta, global_yield, _http_ok = ctrl.get_slot_meta(slot)
                kind = meta["kind"] if meta else None
                if kind is None:
                    aux.scan(now, force=False)
                    sc_id, dk_id = aux.get_detected_ids()
                    if dk_id is not None and sc_id is None:
                        kind = "steam_deck"
                    else:
                        kind = "steam_controller"

                aux_btns, aux_lpp, aux_rpp, _pid_kind = aux.read_for_kind(kind, now)
                # Do NOT mark remote Steam Deck as steam_yielded when Steam is open (native Steam Input)
                slot_yield = bool(global_yield and kind != "steam_deck")
                parsed = parse_dsu_pad_packet(raw, aux_btns, aux_lpp, aux_rpp, steam_yielded=slot_yield)
                if parsed is None:
                    continue
                slot, pkt = parsed
                cfg = _read_config()

                # Route Steam Deck slots to __sc_deck_bus__
                if kind == "steam_deck":
                    last_deck_rx = now
                    deck_connected = True
                    with dbus["lock"]:
                        dbus["state"]["hid_connected"] = True
                        dbus["state"]["steam_yielded"] = False
                        dbus["state"]["battery_pct"] = pkt["_battery_pct"]
                        dbus["state"]["last_pkt"] = pkt
                    btns = pkt["buttons"]
                    pressed = btns & ~self._deck_prev_btns
                    released = self._deck_prev_btns & ~btns
                    self._deck_prev_btns = btns
                    _dispatch_packet(dbus, pkt, btns, pressed, released, now, cfg)

                # Primary slot selection for __sc_triton_bus__ (supports SC or Deck cleanly)
                take_primary = False
                if self._active_primary_slot is None or self._active_primary_slot == slot:
                    take_primary = True
                elif (now - last_primary_rx) >= 0.75:
                    take_primary = True
                elif now >= self._primary_active_hold_until and _pkt_has_activity(pkt):
                    take_primary = True

                if take_primary:
                    if self._active_primary_slot != slot:
                        self._active_primary_slot = slot
                        self._primary_prev_btns = 0
                    if _pkt_has_activity(pkt):
                        self._primary_active_hold_until = now + 2.0
                    last_primary_rx = now
                    primary_connected = True
                    with pbus["lock"]:
                        pbus["state"]["hid_connected"] = True
                        pbus["state"]["steam_yielded"] = slot_yield
                        pbus["state"]["battery_pct"] = pkt["_battery_pct"]
                        pbus["state"]["last_pkt"] = pkt
                    btns = pkt["buttons"]
                    pressed = btns & ~self._primary_prev_btns
                    released = self._primary_prev_btns & ~btns
                    self._primary_prev_btns = btns
                    _dispatch_packet(pbus, pkt, btns, pressed, released, now, cfg)
        except Exception as exc:
            _log("Unhandled exception: %s\n%s" % (exc, traceback.format_exc()))
        finally:
            self._stop_event.set()
            ctrl.stop(join_timeout=1.0)
            dsu.close()
            _dispatch_disconnect(pbus, "shutdown")
            _dispatch_disconnect(dbus, "shutdown")
            with pbus["lock"]:
                pbus["state"]["driver_connected"] = False
                pbus["state"]["hid_connected"] = False
            with dbus["lock"]:
                dbus["state"]["driver_connected"] = False
                dbus["state"]["hid_connected"] = False
            _log("Native DSU+Aux interpreter stopped cleanly")


def _is_gremlin_activating():
    if not HAS_GREMLIN:
        return False
    if "_CodeRunner__gremlin_identifier" in globals() or "__gremlin_identifier" in globals():
        return True
    try:
        import inspect
        for frame_info in inspect.stack():
            if "_CodeRunner__gremlin_identifier" in frame_info.frame.f_locals:
                return True
    except Exception:
        pass
    return False


if IS_ACTIVATING if "IS_ACTIVATING" in globals() else _is_gremlin_activating():
    for _mod_key in ("__sc_triton_interp__", "__sc_deck_interp__"):
        _prev = sys.modules.get(_mod_key)
        if _prev is not None:
            try:
                _prev.stop(join_timeout=1.0)
            except Exception:
                pass
    _BUS = get_triton_bus()
    _DECK_BUS = get_deck_bus()
    _BUS["deck"] = _DECK_BUS
    _RUNNER = _NativeDsuAuxRunner(primary_bus_fn=get_triton_bus, deck_bus_fn=get_deck_bus)
    sys.modules["__sc_triton_interp__"] = _RUNNER
    sys.modules["__sc_deck_interp__"] = None
    _RUNNER.start()


def _make_synthetic_dsu_packet(slot=0, btn1=0, btn2=0, home=0,
                               lsx=0.0, lsy=0.0, rsx=0.0, rsy=0.0,
                               trig_l=0.0, trig_r=0.0,
                               lpx=0.0, lpy=0.0, lp_touch=False,
                               rpx=0.0, rpy=0.0, rp_touch=False,
                               ax=0.0, ay=0.0, az=-1.0,
                               gx=0.0, gy=0.0, gz=0.0):
    """Build a synthetic 100-byte DSUS v1001 packet matching dsu_server.cs exactly."""
    p = bytearray(100)
    p[0:4] = b"DSUS"
    struct.pack_into("<HHII", p, 4, DSU_VERSION, 84, 0, 0x53435831)
    struct.pack_into("<I", p, 16, DSU_MSG_DATA)
    p[20] = slot & 0xFF
    p[21] = 2
    p[22] = 2
    p[23] = 1
    p[24:30] = b"\x02SC\x01\x02\x03"
    p[30] = 5
    p[31] = 1
    struct.pack_into("<I", p, 32, 42)
    p[36] = btn1 & 0xFF
    p[37] = btn2 & 0xFF
    p[38] = 1 if home else 0

    def _ax(v, inv):
        b = int(round(v * 127.0)) + 128
        b = max(0, min(255, b))
        return (255 - b) if inv else b

    p[40] = _ax(lsx, False)
    p[41] = _ax(lsy, True)
    p[42] = _ax(rsx, False)
    p[43] = _ax(rsy, True)
    p[54] = max(0, min(255, int(round(trig_r * 255.0))))
    p[55] = max(0, min(255, int(round(trig_l * 255.0))))
    if lp_touch:
        p[56] = 1
        p[57] = 1
        tx = max(0, min(1919, int(round((lpx + 1.0) * 0.5 * 1919.0))))
        ty = max(0, min(941, int(round((1.0 - lpy) * 0.5 * 941.0))))
        struct.pack_into("<HH", p, 58, tx, ty)
    if rp_touch:
        p[62] = 1
        p[63] = 2
        tx = max(0, min(1919, int(round((rpx + 1.0) * 0.5 * 1919.0))))
        ty = max(0, min(941, int(round((1.0 - rpy) * 0.5 * 941.0))))
        struct.pack_into("<HH", p, 64, tx, ty)
    struct.pack_into("<Q", p, 68, 123456)
    # Match dsu_server.cs L443-450 exact layout: (-Ax, -Az, -Ay), (+Gx, -Gz, +Gy)
    struct.pack_into("<ffffff", p, 76, -ax, -az, -ay, gx, -gz, gy)
    crc = zlib.crc32(p) & 0xFFFFFFFF
    struct.pack_into("<I", p, 8, crc)
    return bytes(p)


def _selftest():
    # 1. Synthetic DSU roundtrip + exact IMU/stick/trigger/pad inverse math
    raw = _make_synthetic_dsu_packet(
        slot=1, btn1=0x11, btn2=0x44, home=1,
        lsx=0.5, lsy=-0.5, rsx=-0.75, rsy=0.8,
        trig_l=0.25, trig_r=0.90,
        lpx=-0.5, lpy=0.5, lp_touch=True,
        rpx=0.75, rpy=-0.25, rp_touch=True,
        ax=0.1, ay=0.2, az=-0.95,
        gx=12.5, gy=-30.0, gz=45.0,
    )
    res = parse_dsu_pad_packet(raw, aux_btns=0xFFFF, aux_lpp=0.4, aux_rpp=0.8)
    assert res is not None, "parse_dsu_pad_packet returned None"
    slot, pkt = res
    assert slot == 1
    assert abs(pkt["lsx"] - 0.5) < 0.02 and abs(pkt["lsy"] - (-0.5)) < 0.02
    assert abs(pkt["rsx"] - (-0.75)) < 0.02 and abs(pkt["rsy"] - 0.8) < 0.02
    assert abs(pkt["trig_l"] - 0.25) < 0.01 and abs(pkt["trig_r"] - 0.90) < 0.01
    assert abs(pkt["lpx"] - (-0.5)) < 0.01 and abs(pkt["lpy"] - 0.5) < 0.01
    assert abs(pkt["rpx"] - 0.75) < 0.01 and abs(pkt["rpy"] - (-0.25)) < 0.01
    assert abs(pkt["lpp"] - 0.4) < 1e-4 and abs(pkt["rpp"] - 0.8) < 1e-4
    assert abs(pkt["ax"] - 0.1) < 1e-4 and abs(pkt["ay"] - 0.2) < 1e-4 and abs(pkt["az"] - (-0.95)) < 1e-4
    assert abs(pkt["gx"] - 12.5) < 1e-4 and abs(pkt["gy"] - (-30.0)) < 1e-4 and abs(pkt["gz"] - 45.0) < 1e-4
    # All 16 Aux buttons mapped
    expected_aux = (
        BTN_L4 | BTN_R4 | BTN_L5 | BTN_R5 |
        BTN_LEFT_PAD_CLICK | BTN_RIGHT_PAD_CLICK |
        BTN_LEFT_PAD_TOUCH | BTN_RIGHT_PAD_TOUCH |
        BTN_LEFT_STICK_TOUCH | BTN_RIGHT_STICK_TOUCH |
        BTN_LEFT_GRIP_TOUCH | BTN_RIGHT_GRIP_TOUCH |
        BTN_STEAM | BTN_QAM | BTN_LEFT_TRIG_CLICK | BTN_RIGHT_TRIG_CLICK
    )
    assert aux_buttons_to_triton_mask(0xFFFF) == expected_aux
    assert (pkt["buttons"] & expected_aux) == expected_aux
    assert (pkt["buttons"] & (BTN_MENU | BTN_DPAD_UP | BTN_L1 | BTN_A)) == (BTN_MENU | BTN_DPAD_UP | BTN_L1 | BTN_A)
    print("JOYCAPSW_SIZE=%d" % ctypes.sizeof(_JOYCAPSW))
    print("JOYINFOEX_SIZE=%d" % ctypes.sizeof(_JOYINFOEX))
    print("TRITON_NATIVE_SELFTEST_PASS=True")

    # 2. Live WinMM scan (verifies JOYCAPSW works on real Windows joysticks)
    aux = _WinMmAuxReader()
    aux.scan(time.monotonic(), force=True)
    print("AUX_DETECTED_IDS=%r" % (aux.get_detected_ids(),))

    # 3. Live DSU probe
    dsu = _DsuClient()
    ver = dsu.query_version(timeout_ms=300)
    dsu.close()
    print("LIVE_DSU_VERSION=%r" % (ver,))

    # 4. Live SCX HTTP /api/state + /api/action-set roundtrip
    http_pass = False
    try:
        st0 = _http_get_json(SCX_HTTP_BASE + "/api/state")
        print("LIVE_SCX_HTTP_STATE_OK=True extSet=%r" % (st0.get("extActionSetIndex"),))
        _http_post_json(SCX_HTTP_BASE + "/api/action-set", {"profileId": SCX_PROFILE_ID, "setIndex": 2, "focused": True})
        st1 = _http_get_json(SCX_HTTP_BASE + "/api/state")
        _http_post_json(SCX_HTTP_BASE + "/api/action-set", {"profileId": SCX_PROFILE_ID, "setIndex": -1, "focused": False})
        st2 = _http_get_json(SCX_HTTP_BASE + "/api/state")
        http_pass = (
            st1.get("extActionSetProfileId") == SCX_PROFILE_ID and
            st1.get("extActionSetIndex") == 2 and
            st2.get("extActionSetIndex") == -1
        )
    except Exception as exc:
        print("LIVE_SCX_HTTP_ERR=%s" % exc)
    print("LIVE_SCX_ACTION_SET_PASS=%s" % http_pass)
    return 0 if (ver == DSU_VERSION and http_pass) else 1


if __name__ == "__main__":
    sys.exit(_selftest())
