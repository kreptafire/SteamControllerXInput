# -*- coding: utf-8; -*-
"""
Generic Steam Controller (2026 "Triton" / "Ibex") UDP Interpreter Plugin
for Joystick Gremlin R13.3+ (32-bit & 64-bit, Python 3.6+ compatible).

Connects to the standalone Steam Controller (Xinput) driver daemon over
localhost UDP (127.0.0.1:41955) and exposes ALL extra controller hardware
(rear paddles L4/L5/R4/R5, dual trackpads, 6-axis IMU gyro/accel, QAM,
STEAM, capacitive touches, haptics) via a shared in-process bus:

    bus = sys.modules["__sc_triton_bus__"]

Game-specific profiles simply subscribe to `bus` without owning raw HID:
  - Low-level: `token = bus["subscribe"](on_packet, on_idle, on_disconnect)`
  - Decorator: `btn = bus["button"]; @btn("L4")`  (signature: `fn(pressed, pkt)`)
  - Haptics:   `bus["send_haptic"](side, cmd, gain_db)`  (0=L, 1=R, 2=Both)
  - Focus:     `bus["set_app_state"](focused, mode_id)`
"""

import logging
import math
import select
import socket
import struct
import sys
import threading
import time
import traceback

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
# Protocol Constants (127.0.0.1:41955, matches sc_xinput_bridge.exe)
# ---------------------------------------------------------------------------
DRIVER_HOST = "127.0.0.1"
DRIVER_PORT = 41955
DECK_DRIVER_PORT = 41958
DRIVER_SUB_REFRESH_SEC = 0.15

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
# Localhost UDP Client for Steam Controller (Xinput) Daemon
# ---------------------------------------------------------------------------
class _TritonUDPClient(object):
    def __init__(self, host=DRIVER_HOST, port=DRIVER_PORT):
        self._addr = (host, port)
        self._sock = None
        self._seq = 0
        try:
            s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            s.setblocking(False)
            self._sock = s
        except Exception:
            self._sock = None

    def ping(self, timeout_ms=100):
        if self._sock is None:
            return None
        try:
            while True:
                r, _, _ = select.select([self._sock], [], [], 0.0)
                if not r:
                    break
                self._sock.recvfrom(128)
        except Exception:
            pass
        try:
            self._sock.sendto(struct.pack("<I", MAGIC_PING), self._addr)
            deadline = time.monotonic() + (timeout_ms / 1000.0)
            while True:
                rem = deadline - time.monotonic()
                if rem <= 0.0:
                    return None
                r, _, _ = select.select([self._sock], [], [], rem)
                if not r:
                    return None
                data, _ = self._sock.recvfrom(128)
                if len(data) >= 6:
                    magic = struct.unpack_from("<I", data, 0)[0]
                    if magic == MAGIC_REPLY:
                        return (data[4], data[5])
        except Exception:
            return None

    def send_sub(self, app_focused, app_mode=5):
        if self._sock is None:
            return
        self._seq = (self._seq + 1) & 0xFFFF
        sub_flags = SUB_FLAG_APP_FOCUSED if app_focused else 0
        try:
            pkt = struct.pack(
                "<IHBBHH",
                MAGIC_SUB,
                sub_flags,
                0,
                int(app_mode) & 0xFF,
                self._seq,
                0,
            )
            self._sock.sendto(pkt, self._addr)
        except Exception:
            pass

    def send_haptic(self, side, cmd, gain_db=-6):
        if self._sock is None:
            return
        try:
            pkt = struct.pack(
                "<IBBBB",
                MAGIC_HAPTIC,
                int(side) & 0xFF,
                int(cmd) & 0xFF,
                int(gain_db) & 0xFF,
                0,
            )
            self._sock.sendto(pkt, self._addr)
        except Exception:
            pass

    def unsubscribe(self):
        if self._sock is None:
            return
        try:
            self._sock.sendto(struct.pack("<I", MAGIC_UNSUB), self._addr)
        except Exception:
            pass

    def parse_scr1(self, data):
        if not data or len(data) < 54:
            return None
        vals = _STRUCT_SCR1.unpack_from(data, 0)
        (magic, flags, rid, seq, battery_pct, btns, trig_l, trig_r,
         lsx, lsy, rsx, rsy, lpx, lpy, lpp, rpx, rpy, rpp,
         imu_ts, ax, ay, az, gx, gy, gz, _echo) = vals
        if magic != MAGIC_PUSH:
            return None
        return {
            "id": rid,
            "seq": seq,
            "buttons": btns,
            "trig_l": clamp(trig_l / 32767.0, 0.0, 1.0),
            "trig_r": clamp(trig_r / 32767.0, 0.0, 1.0),
            "lsx": clamp(lsx / 32768.0),
            "lsy": clamp(lsy / 32768.0),
            "rsx": clamp(rsx / 32768.0),
            "rsy": clamp(rsy / 32768.0),
            "lpx": clamp(lpx / 32768.0),
            "lpy": clamp(lpy / 32768.0),
            "lpp": clamp(lpp / 32767.0, 0.0, 1.0),
            "rpx": clamp(rpx / 32768.0),
            "rpy": clamp(rpy / 32768.0),
            "rpp": clamp(rpp / 32767.0, 0.0, 1.0),
            "imu_ts": imu_ts,
            "ax": ax / 32768.0 * 2.0,
            "ay": ay / 32768.0 * 2.0,
            "az": az / 32768.0 * 2.0,
            "gx": gx / 32768.0 * 2000.0,
            "gy": gy / 32768.0 * 2000.0,
            "gz": gz / 32768.0 * 2000.0,
            "_driver_flags": flags,
            "_battery_pct": battery_pct,
            "_has_state": bool(flags & FLAG_HAS_STATE),
        }

    def read_packet(self, timeout_ms=40):
        if self._sock is None:
            return None
        try:
            r, _, _ = select.select([self._sock], [], [], max(0.0, timeout_ms / 1000.0))
            if not r:
                return None
            data, _ = self._sock.recvfrom(128)
            return self.parse_scr1(data)
        except Exception:
            return None

    def close(self):
        if self._sock is not None:
            self.unsubscribe()
            try:
                self._sock.close()
            except Exception:
                pass
            self._sock = None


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
# Background Interpreter Runner
# ---------------------------------------------------------------------------
class _TritonInterpreterRunner(object):
    def __init__(self, bus_fn=get_triton_bus, port=DRIVER_PORT, thread_name="TritonUDPInterpreter"):
        self._stop_event = threading.Event()
        self._thread = None
        self._prev_btns = 0
        self._bus_fn = bus_fn
        self._port = port
        self._thread_name = thread_name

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

    def _flush_haptics(self, bus, client, now):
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
        for side, cmd, gain_db in to_send:
            client.send_haptic(side, cmd, gain_db)

    def _run(self):
        _log("Generic UDP interpreter starting on %s:%d..." % (DRIVER_HOST, self._port))
        if self._stop_event.wait(0.25):
            return
        bus = self._bus_fn()
        client = _TritonUDPClient(host=DRIVER_HOST, port=self._port)
        connected = False
        hid_ok = False
        steam_y = False
        last_probe = -5.0
        last_sub = None
        last_sub_t = 0.0
        last_rx_t = 0.0
        saw_callbacks = False
        paused_unsub = False

        try:
            while not self._stop_event.is_set():
                if HAS_GREMLIN:
                    eh = gremlin.event_handler.EventHandler()
                    if len(eh.callbacks) > 0:
                        saw_callbacks = True
                    elif saw_callbacks:
                        _log("Deactivated - shutting down generic Triton interpreter")
                        break
                    if not eh.process_callbacks:
                        if connected and not paused_unsub:
                            client.unsubscribe()
                            paused_unsub = True
                            _dispatch_disconnect(bus, "paused")
                        time.sleep(0.05)
                        continue
                    elif paused_unsub:
                        paused_unsub = False
                        last_sub = None

                now = time.monotonic()
                if not connected:
                    if (now - last_probe) >= 1.5:
                        last_probe = now
                        res = client.ping(timeout_ms=100)
                        if res is not None:
                            ser, dflags = res
                            connected = True
                            last_rx_t = now
                            hid_ok = bool(dflags & FLAG_HID_CONNECTED)
                            steam_y = bool(dflags & FLAG_STEAM_YIELDED)
                            self._prev_btns = 0
                            with bus["lock"]:
                                bus["state"]["driver_connected"] = True
                                bus["state"]["hid_connected"] = hid_ok
                                bus["state"]["steam_yielded"] = steam_y
                            _log("Connected to Steam Controller (Xinput) daemon (serial=%d)" % ser)
                            last_sub = None
                    if not connected:
                        time.sleep(0.1)
                        continue

                with bus["lock"]:
                    sub_key = (bool(bus["app_focused"]), int(bus["app_mode"]) & 0xFF)
                if sub_key != last_sub or (now - last_sub_t) >= DRIVER_SUB_REFRESH_SEC:
                    client.send_sub(sub_key[0], sub_key[1])
                    last_sub = sub_key
                    last_sub_t = now

                pkt = client.read_packet(timeout_ms=40)
                now = time.monotonic()
                self._flush_haptics(bus, client, now)

                if pkt is None:
                    if (now - last_rx_t) >= 1.5:
                        _log("Driver heartbeat timeout - reconnecting")
                        connected = False
                        hid_ok = False
                        steam_y = False
                        with bus["lock"]:
                            bus["state"]["driver_connected"] = False
                            bus["state"]["hid_connected"] = False
                        _dispatch_disconnect(bus, "timeout")
                    else:
                        _dispatch_idle(bus, now, _read_config())
                    continue

                last_rx_t = now
                dflags = pkt.get("_driver_flags", 0)
                new_hid = bool(dflags & FLAG_HID_CONNECTED)
                new_yield = bool(dflags & FLAG_STEAM_YIELDED)

                with bus["lock"]:
                    bus["state"]["hid_connected"] = new_hid
                    bus["state"]["steam_yielded"] = new_yield
                    bus["state"]["battery_pct"] = pkt.get("_battery_pct", 255)
                    if pkt.get("_has_state"):
                        bus["state"]["last_pkt"] = pkt

                if new_yield:
                    if not steam_y:
                        steam_y = True
                        self._prev_btns = 0
                        _log("Driver yielded to Steam - pausing dispatch")
                        _dispatch_disconnect(bus, "steam_yield")
                    hid_ok = False
                    continue
                elif steam_y:
                    steam_y = False
                    _log("Steam closed - resuming dispatch")

                if not new_hid:
                    if hid_ok:
                        hid_ok = False
                        self._prev_btns = 0
                        _dispatch_disconnect(bus, "hid_disconnect")
                    continue
                hid_ok = True

                cfg = _read_config()
                if not pkt.get("_has_state"):
                    _dispatch_idle(bus, now, cfg)
                    continue

                btns = pkt["buttons"]
                prev = self._prev_btns
                pressed = btns & ~prev
                released = prev & ~btns
                self._prev_btns = btns
                _dispatch_packet(bus, pkt, btns, pressed, released, now, cfg)
        except Exception as exc:
            _log("Unhandled exception: %s\n%s" % (exc, traceback.format_exc()))
        finally:
            self._stop_event.set()
            _dispatch_disconnect(bus, "shutdown")
            with bus["lock"]:
                bus["state"]["driver_connected"] = False
                bus["state"]["hid_connected"] = False
            client.close()
            _log("Generic Triton UDP interpreter stopped cleanly")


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
    _RUNNER = _TritonInterpreterRunner(bus_fn=get_triton_bus, port=DRIVER_PORT, thread_name="TritonUDPInterpreter")
    _DECK_RUNNER = _TritonInterpreterRunner(bus_fn=get_deck_bus, port=DECK_DRIVER_PORT, thread_name="DeckUDPInterpreter")
    sys.modules["__sc_triton_interp__"] = _RUNNER
    sys.modules["__sc_deck_interp__"] = _DECK_RUNNER
    _RUNNER.start()
    _DECK_RUNNER.start()


def _selftest():
    cli = _TritonUDPClient()
    res = cli.ping(timeout_ms=250)
    print("Ping %s:%d -> %r" % (DRIVER_HOST, DRIVER_PORT, res))
    if res is None:
        print("Daemon not running.")
        return 1
    cli.send_sub(False, 5)
    got = 0
    deadline = time.monotonic() + 2.0
    try:
        while got < 3 and time.monotonic() < deadline:
            p = cli.read_packet(timeout_ms=250)
            if p and p.get("_has_state"):
                print("  seq=%3d btns=0x%08X LS=(%+.2f,%+.2f) RS=(%+.2f,%+.2f) T=(%.2f,%.2f)" % (
                    p["seq"], p["buttons"], p["lsx"], p["lsy"], p["rsx"], p["rsy"], p["trig_l"], p["trig_r"]
                ))
                got += 1
    finally:
        cli.close()
    print("Received %d packet(s)." % got)
    return 0


if __name__ == "__main__":
    sys.exit(_selftest())
