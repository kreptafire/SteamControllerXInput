"""
Lightweight Cemuhook DSU v1001 Gyro Plugin for Joystick Gremlin R13.3
----------------------------------------------------------------------
Subscribes directly to SteamControllerXInput's built-in Cemuhook DSU server
(127.0.0.1:26760 by default), runs 6-axis Player-Space gyro processing with
stationary bias auto-calibration, and drives either:
  - Mouse look (Win32 SendInput relative mouse motion with sub-pixel remainder)
  - vJoy axes velocity steering ("vjoy_rate")
  - vJoy axes tilt-and-hold headlook ("vjoy_angle")

Activation gate (configurable in Gremlin Plugins UI):
  - "hold":      Active while Activation_Button is held
  - "toggle":    Toggles active state on each Activation_Button press
  - "always_on": Active whenever Gremlin is active (and in Target_Mode)

Designed to pair cleanly with native Xinput + Aux axes/buttons without needing
the legacy UDP bus. Safe to add multiple instances (e.g. one mouse instance in
On-Foot mode, one vJoy instance in Flight mode).
"""

from __future__ import annotations

import ctypes
import inspect
import math
import socket
import struct
import sys
import threading
import time
import zlib

# Optional Joystick Gremlin imports (keep importable for CLI --selftest outside Gremlin)
HAS_GREMLIN = False
try:
    import gremlin
    import gremlin.common
    import gremlin.event_handler
    import gremlin.joystick_handling
    from gremlin.user_plugin import (
        BoolVariable,
        FloatVariable,
        IntegerVariable,
        PhysicalInputVariable,
        StringVariable,
    )

    HAS_GREMLIN = True
except Exception:
    pass


# ---------------------------------------------------------------------------
# Cemuhook DSU v1001 Constants
# ---------------------------------------------------------------------------
DSU_HOST = "127.0.0.1"
DSU_DEFAULT_PORT = 26760
DSU_VERSION = 1001
DSU_MAGIC_CLIENT = b"DSUC"
DSU_MAGIC_SERVER = b"DSUS"
DSU_MSG_VERSION = 0x100000
DSU_MSG_LIST_PORTS = 0x100001
DSU_MSG_PAD_DATA = 0x100002
DSU_CLIENT_ID = 0x4A474453  # "JGDS"
DSU_SUB_REFRESH_SEC = 2.0   # server TTL is 5.0 s
DSU_PAD_PACKET_LEN = 100

GYRO_CALIB_SAMPLES = 80
GYRO_CALIB_MAX_DPS = 3.5
GYRO_YAW_RELAX_FACTOR = 1.41421356
GYRO_GRAV_TAU_SEC = 0.25

OUTPUT_MODES = ("mouse", "vjoy_rate", "vjoy_angle")
ACTIVATION_MODES = ("hold", "toggle", "always_on")
STEERING_MODES = ("player_space", "yaw", "roll", "combined")


def _log(msg: str) -> None:
    line = "[dsu_gyro] %s" % msg
    if HAS_GREMLIN:
        try:
            gremlin.util.log(line)
            return
        except Exception:
            pass
    try:
        print(line)
    except Exception:
        pass


# ---------------------------------------------------------------------------
# Win32 SendInput Relative Mouse Helper
# ---------------------------------------------------------------------------
class _MOUSEINPUT(ctypes.Structure):
    _fields_ = [
        ("dx", ctypes.c_long),
        ("dy", ctypes.c_long),
        ("mouseData", ctypes.c_ulong),
        ("dwFlags", ctypes.c_ulong),
        ("time", ctypes.c_ulong),
        ("dwExtraInfo", ctypes.POINTER(ctypes.c_ulong)),
    ]


class _INPUT_UNION(ctypes.Union):
    _fields_ = [("mi", _MOUSEINPUT)]


class _INPUT(ctypes.Structure):
    _fields_ = [("type", ctypes.c_ulong), ("union", _INPUT_UNION)]


_INPUT_MOUSE = 0
_MOUSEEVENTF_MOVE = 0x0001


def send_mouse_delta(dx: int, dy: int) -> bool:
    """Emit a relative OS mouse move via Win32 SendInput."""
    if dx == 0 and dy == 0:
        return True
    if sys.platform != "win32":
        return False
    inp = _INPUT()
    inp.type = _INPUT_MOUSE
    inp.union.mi.dx = int(dx)
    inp.union.mi.dy = int(dy)
    inp.union.mi.mouseData = 0
    inp.union.mi.dwFlags = _MOUSEEVENTF_MOVE
    inp.union.mi.time = 0
    inp.union.mi.dwExtraInfo = None
    try:
        sent = ctypes.windll.user32.SendInput(1, ctypes.byref(inp), ctypes.sizeof(_INPUT))
        return sent == 1
    except Exception:
        return False


# ---------------------------------------------------------------------------
# Cemuhook DSU v1001 Packet Helpers & UDP Client
# ---------------------------------------------------------------------------
def dsu_crc32(pkt: bytes) -> int:
    """Compute standard ISO 3309 CRC-32 with bytes 8..11 treated as zero."""
    if len(pkt) < 12:
        return 0
    buf = bytearray(pkt)
    buf[8:12] = b"\x00\x00\x00\x00"
    return zlib.crc32(buf) & 0xFFFFFFFF


def _finalize_packet(buf: bytearray) -> bytes:
    crc = zlib.crc32(buf) & 0xFFFFFFFF
    struct.pack_into("<I", buf, 8, crc)
    return bytes(buf)


def build_version_req(client_id: int = DSU_CLIENT_ID) -> bytes:
    buf = bytearray(20)
    struct.pack_into("<4sHIII", buf, 0, DSU_MAGIC_CLIENT, DSU_VERSION, 4, 0, client_id)
    struct.pack_into("<I", buf, 16, DSU_MSG_VERSION)
    return _finalize_packet(buf)


def build_list_ports_req(slots=(0, 1, 2, 3), client_id: int = DSU_CLIENT_ID) -> bytes:
    n = min(4, len(slots))
    buf = bytearray(24 + n)
    struct.pack_into("<4sHIII", buf, 0, DSU_MAGIC_CLIENT, DSU_VERSION, 8 + n, 0, client_id)
    struct.pack_into("<Ii", buf, 16, DSU_MSG_LIST_PORTS, n)
    for i in range(n):
        buf[24 + i] = int(slots[i]) & 0xFF
    return _finalize_packet(buf)


def build_pad_subscribe_req(slot: int = -1, client_id: int = DSU_CLIENT_ID) -> bytes:
    """Build 28-byte DSUC MsgPadData subscription packet. slot=-1 subscribes to all slots."""
    buf = bytearray(28)
    struct.pack_into("<4sHIII", buf, 0, DSU_MAGIC_CLIENT, DSU_VERSION, 12, 0, client_id)
    if 0 <= slot <= 3:
        flags = 0x01
        slot_b = slot
    else:
        flags = 0x00
        slot_b = 0
    struct.pack_into("<IBB6s", buf, 16, DSU_MSG_PAD_DATA, flags, slot_b, b"\x00" * 6)
    return _finalize_packet(buf)


def parse_version_reply(pkt: bytes):
    """Return protocol version int if valid DSUS MsgVersion reply, else None."""
    if len(pkt) < 22 or pkt[:4] != DSU_MAGIC_SERVER:
        return None
    got_crc = struct.unpack_from("<I", pkt, 8)[0]
    if got_crc != dsu_crc32(pkt):
        return None
    msg_type = struct.unpack_from("<I", pkt, 16)[0]
    if msg_type != DSU_MSG_VERSION:
        return None
    return struct.unpack_from("<H", pkt, 20)[0]


def parse_pad_data_packet(pkt: bytes):
    """Parse 100-byte DSUS MsgPadData packet matching SteamControllerXInput src/dsu_server.cs.

    Returns dict or None if invalid/disconnected/CRC mismatch:
      slot, connected, seq, ts_us, ax, ay, az (g), pitch_dps, yaw_dps, roll_dps (deg/s)
    """
    if len(pkt) < DSU_PAD_PACKET_LEN or pkt[:4] != DSU_MAGIC_SERVER:
        return None
    got_crc = struct.unpack_from("<I", pkt, 8)[0]
    if got_crc != dsu_crc32(pkt):
        return None
    msg_type = struct.unpack_from("<I", pkt, 16)[0]
    if msg_type != DSU_MSG_PAD_DATA:
        return None
    slot = pkt[20]
    is_connected = pkt[31]
    if is_connected == 0:
        return None
    seq = struct.unpack_from("<I", pkt, 32)[0]
    # Matches dsu_server.cs L439-450:
    #   68: u64 ts_us
    #   76: f32 ax (-Ax/16384)
    #   80: f32 az (-Az/16384)
    #   84: f32 ay (-Ay/16384)
    #   88: f32 pitch_dps (+Gx/16.4)
    #   92: f32 yaw_dps   (-Gz/16.4)
    #   96: f32 roll_dps  (+Gy/16.4)
    ts_us, ax_g, az_g, ay_g, pitch_dps, yaw_dps, roll_dps = struct.unpack_from("<Q6f", pkt, 68)
    return {
        "slot": slot,
        "connected": True,
        "seq": seq,
        "ts_us": ts_us,
        "ax": ax_g,
        "ay": ay_g,
        "az": az_g,
        "pitch_dps": pitch_dps,
        "yaw_dps": yaw_dps,
        "roll_dps": roll_dps,
    }


class DsuClient:
    """Non-blocking Cemuhook DSU v1001 UDP subscriber."""

    def __init__(self, host: str = DSU_HOST, port: int = DSU_DEFAULT_PORT, slot: int = -1) -> None:
        self.host = host
        self.port = int(port)
        self.slot = int(slot)
        self._sock = None
        self._last_sub_t = 0.0

    def open(self) -> None:
        if self._sock is not None:
            return
        sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        sock.setblocking(False)
        try:
            sock.bind(("127.0.0.1", 0))
        except OSError:
            pass
        self._sock = sock
        self._last_sub_t = 0.0

    def close(self) -> None:
        if self._sock is not None:
            try:
                self._sock.close()
            except OSError:
                pass
            self._sock = None

    def refresh_subscription(self, now: float) -> None:
        if self._sock is None:
            self.open()
        if (now - self._last_sub_t) >= DSU_SUB_REFRESH_SEC:
            self._last_sub_t = now
            pkt = build_pad_subscribe_req(self.slot)
            try:
                self._sock.sendto(pkt, (self.host, self.port))
            except OSError:
                pass

    def drain_packets(self, max_packets: int = 32):
        """Read all pending DSUS pad data packets (non-blocking)."""
        out = []
        if self._sock is None:
            return out
        for _ in range(max_packets):
            try:
                data, _addr = self._sock.recvfrom(256)
            except BlockingIOError:
                break
            except OSError:
                break
            sample = parse_pad_data_packet(data)
            if sample is not None:
                if self.slot < 0 or sample["slot"] == self.slot:
                    out.append(sample)
        return out


# ---------------------------------------------------------------------------
# 6-Axis Player-Space Gyro Processor
# ---------------------------------------------------------------------------
class DsuPlayerSpaceGyro:
    """Processes DSU accel/gyro streams into (yaw_dps, pitch_dps) + tilt angle."""

    def __init__(self) -> None:
        self._bias_sum = [0.0, 0.0, 0.0]
        self._bias_count = 0
        self._bias = [0.0, 0.0, 0.0]
        # World-UP unit vector in DSU frame (defaults to +Z = controller flat face-up)
        self._up = [0.0, 0.0, 1.0]
        self.angle_yaw_deg = 0.0
        self.angle_pitch_deg = 0.0

    @property
    def calibrated(self) -> bool:
        return self._bias_count >= GYRO_CALIB_SAMPLES

    def reset_calibration(self) -> None:
        self._bias_sum = [0.0, 0.0, 0.0]
        self._bias_count = 0
        self._bias = [0.0, 0.0, 0.0]

    def reset_angles(self) -> None:
        self.angle_yaw_deg = 0.0
        self.angle_pitch_deg = 0.0

    def update(
        self,
        ax_g: float,
        ay_g: float,
        az_g: float,
        pitch_dps: float,
        yaw_dps: float,
        roll_dps: float,
        dt: float,
        mode: str = "player_space",
        deadzone_dps: float = 0.7,
        sensitivity: float = 1.0,
        invert_yaw: bool = False,
        invert_pitch: bool = False,
    ):
        """Return (out_yaw_dps, out_pitch_dps) after bias removal, projection & deadzone."""
        if not math.isfinite(dt) or dt <= 0.0 or dt > 0.2:
            dt = 0.004

        # Auto-calibrate stationary gyro bias
        if self._bias_count < GYRO_CALIB_SAMPLES:
            if (
                abs(pitch_dps) < GYRO_CALIB_MAX_DPS
                and abs(yaw_dps) < GYRO_CALIB_MAX_DPS
                and abs(roll_dps) < GYRO_CALIB_MAX_DPS
            ):
                self._bias_sum[0] += pitch_dps
                self._bias_sum[1] += yaw_dps
                self._bias_sum[2] += roll_dps
                self._bias_count += 1
                if self._bias_count == GYRO_CALIB_SAMPLES:
                    inv = 1.0 / float(GYRO_CALIB_SAMPLES)
                    self._bias = [
                        self._bias_sum[0] * inv,
                        self._bias_sum[1] * inv,
                        self._bias_sum[2] * inv,
                    ]

        gp = pitch_dps - self._bias[0]
        gy = yaw_dps - self._bias[1]
        gr = roll_dps - self._bias[2]

        # Track world-UP unit vector from gravity vector (DSU: ax, ay, az in g)
        amag = math.sqrt(ax_g * ax_g + ay_g * ay_g + az_g * az_g)
        if 0.65 <= amag <= 1.35:
            inv_a = 1.0 / amag
            gx_u = -ax_g * inv_a
            gy_u = -ay_g * inv_a
            gz_u = -az_g * inv_a
            alpha = min(1.0, dt / max(0.01, GYRO_GRAV_TAU_SEC))
            ux = self._up[0] + alpha * (gx_u - self._up[0])
            uy = self._up[1] + alpha * (gy_u - self._up[1])
            uz = self._up[2] + alpha * (gz_u - self._up[2])
            umag = math.sqrt(ux * ux + uy * uy + uz * uz)
            if umag > 1e-4:
                self._up = [ux / umag, uy / umag, uz / umag]

        # Steering mode mapping (DSU right-handed: pitch=+X, yaw=+Z, roll=+Y)
        smode = (mode or "player_space").strip().lower()
        if smode == "yaw":
            out_y = gy
        elif smode == "roll":
            out_y = -gr
        elif smode == "combined":
            mag = math.sqrt(gy * gy + gr * gr)
            raw_sum = gy - gr
            if abs(raw_sum) > 1e-6:
                out_y = math.copysign(min(mag * GYRO_YAW_RELAX_FACTOR, abs(raw_sum)), raw_sum)
            else:
                out_y = 0.0
        else:
            # Player-space projection: project angular velocity onto world-UP vector
            # (pitch, roll, yaw) aligned with (X, Y, Z)
            proj = gp * self._up[0] + gr * self._up[1] + gy * self._up[2]
            plane_mag = math.sqrt(gy * gy + gr * gr)
            if abs(proj) > 1e-6:
                relaxed = min(plane_mag * GYRO_YAW_RELAX_FACTOR, abs(proj) * GYRO_YAW_RELAX_FACTOR)
                out_y = math.copysign(max(abs(proj), relaxed) if abs(proj) >= plane_mag else relaxed, proj)
            else:
                out_y = 0.0

        out_p = gp

        # Deadzone noise floor
        dz = max(0.0, float(deadzone_dps))
        if abs(out_y) < dz:
            out_y = 0.0
        if abs(out_p) < dz:
            out_p = 0.0

        out_y *= float(sensitivity)
        out_p *= float(sensitivity)
        if invert_yaw:
            out_y = -out_y
        if invert_pitch:
            out_p = -out_p

        return out_y, out_p


# ---------------------------------------------------------------------------
# Activation Gate & Output Accumulators
# ---------------------------------------------------------------------------
class ActivationGate:
    """Thread-safe hold / toggle / always_on activation gate."""

    def __init__(self) -> None:
        self._lock = threading.Lock()
        self._held = False
        self._toggled = False

    def on_button(self, is_pressed: bool, activation_mode: str) -> None:
        mode = (activation_mode or "hold").strip().lower()
        with self._lock:
            if mode == "toggle":
                if is_pressed and not self._held:
                    self._toggled = not self._toggled
            self._held = bool(is_pressed)

    def reset(self) -> None:
        with self._lock:
            self._held = False
            self._toggled = False

    def is_active(self, activation_mode: str, invert: bool = False) -> bool:
        mode = (activation_mode or "hold").strip().lower()
        with self._lock:
            if mode == "always_on":
                active = True
            elif mode == "toggle":
                active = self._toggled
            else:
                active = self._held
        return (not active) if invert else active


class MouseAccumulator:
    """Accumulates fractional mouse deltas across frames so slow gyro glides stay smooth."""

    def __init__(self) -> None:
        self._rem_x = 0.0
        self._rem_y = 0.0

    def reset(self) -> None:
        self._rem_x = 0.0
        self._rem_y = 0.0

    def step(self, yaw_dps: float, pitch_dps: float, dt: float, px_per_deg: float):
        # Rightward yaw -> +X mouse; upward pitch -> -Y mouse
        self._rem_x += yaw_dps * dt * px_per_deg
        self._rem_y += -pitch_dps * dt * px_per_deg
        ix = int(math.trunc(self._rem_x))
        iy = int(math.trunc(self._rem_y))
        self._rem_x -= ix
        self._rem_y -= iy
        return ix, iy


def map_vjoy_rate(yaw_dps: float, pitch_dps: float, max_dps: float):
    """Map deg/s rates to clamped [-1.0, +1.0] vJoy axis values."""
    denom = max(1.0, float(max_dps))
    vx = max(-1.0, min(1.0, yaw_dps / denom))
    vy = max(-1.0, min(1.0, pitch_dps / denom))
    return vx, vy


def map_vjoy_angle(gyro: DsuPlayerSpaceGyro, yaw_dps: float, pitch_dps: float, dt: float, max_dps: float):
    """Integrate tilt angle clamped to +/-(max_dps/3.0) degrees -> [-1.0, +1.0] vJoy axes."""
    max_deg = max(5.0, float(max_dps) / 3.0)
    gyro.angle_yaw_deg = max(-max_deg, min(max_deg, gyro.angle_yaw_deg + yaw_dps * dt))
    gyro.angle_pitch_deg = max(-max_deg, min(max_deg, gyro.angle_pitch_deg + pitch_dps * dt))
    return gyro.angle_yaw_deg / max_deg, gyro.angle_pitch_deg / max_deg


# ---------------------------------------------------------------------------
# Gremlin R13.3 Plugin Variables & Safe Optional Support
# ---------------------------------------------------------------------------
def _make_optional_button_var(name: str, description: str):
    kwargs = {}
    try:
        sig = inspect.signature(PhysicalInputVariable.__init__)
        if "is_optional" in sig.parameters:
            kwargs["is_optional"] = True
    except Exception:
        pass
    return PhysicalInputVariable(
        name,
        description,
        [gremlin.common.InputType.JoystickButton],
        **kwargs,
    )


if HAS_GREMLIN:
    var_target_mode = StringVariable(
        "Target_Mode",
        "Gremlin mode(s) where gyro runs (comma-separated; blank = all modes)",
        "",
    )
    var_output_mode = StringVariable(
        "Output_Mode",
        "Output type: mouse, vjoy_rate, or vjoy_angle",
        "mouse",
    )
    var_activation_mode = StringVariable(
        "Activation_Mode",
        "Activation gate: hold, toggle, or always_on",
        "hold",
    )
    var_activation_button = _make_optional_button_var(
        "Activation_Button",
        "Button/touch to activate gyro (Xinput or Aux button; ignored in always_on)",
    )
    var_invert_activation = BoolVariable(
        "Invert_Activation",
        "Invert activation gate (e.g. hold button to suppress gyro)",
        False,
    )
    var_steering_mode = StringVariable(
        "Steering_Mode",
        "Gyro math: player_space, yaw, roll, or combined",
        "player_space",
    )
    var_sensitivity = FloatVariable(
        "Sensitivity",
        "Overall gyro sensitivity multiplier",
        1.0,
        0.1,
        5.0,
    )
    var_deadzone_dps = FloatVariable(
        "Deadzone_DPS",
        "Noise floor in deg/s",
        0.7,
        0.0,
        10.0,
    )
    var_mouse_px_per_deg = FloatVariable(
        "Mouse_Px_Per_Deg",
        "Pixels per degree for mouse output mode",
        12.0,
        1.0,
        60.0,
    )
    var_vjoy_device = IntegerVariable(
        "vJoy_Device",
        "Target vJoy device number (1..16) for vjoy_rate / vjoy_angle",
        1,
        1,
        16,
    )
    var_vjoy_yaw_axis = IntegerVariable(
        "vJoy_Yaw_Axis",
        "Target vJoy axis (1..8) for Yaw / X",
        4,
        1,
        8,
    )
    var_vjoy_pitch_axis = IntegerVariable(
        "vJoy_Pitch_Axis",
        "Target vJoy axis (1..8) for Pitch / Y",
        5,
        1,
        8,
    )
    var_vjoy_max_dps = FloatVariable(
        "vJoy_Max_DPS",
        "Full-deflection rate (deg/s) for vjoy_rate (or /3 deg range for vjoy_angle)",
        120.0,
        15.0,
        500.0,
    )
    var_invert_yaw = BoolVariable(
        "Invert_Yaw",
        "Invert Yaw / X axis output",
        False,
    )
    var_invert_pitch = BoolVariable(
        "Invert_Pitch",
        "Invert Pitch / Y axis output",
        False,
    )
    var_dsu_slot = IntegerVariable(
        "DSU_Slot",
        "Cemuhook DSU slot (-1 = auto any connected controller, 0..3 = specific slot)",
        -1,
        -1,
        3,
    )
    var_dsu_port = IntegerVariable(
        "DSU_Port",
        "Cemuhook DSU UDP port on 127.0.0.1",
        DSU_DEFAULT_PORT,
        1024,
        65535,
    )


def _read_config():
    def _val(v, default):
        try:
            r = v.value
            return default if r is None else r
        except Exception:
            return default

    raw_modes = str(_val(var_target_mode, "") or "").strip()
    allowed_modes = [m.strip() for m in raw_modes.split(",") if m.strip()]

    out_mode = str(_val(var_output_mode, "mouse") or "mouse").strip().lower()
    if out_mode not in OUTPUT_MODES:
        out_mode = "mouse"

    act_mode = str(_val(var_activation_mode, "hold") or "hold").strip().lower()
    if act_mode not in ACTIVATION_MODES:
        act_mode = "hold"

    steer_mode = str(_val(var_steering_mode, "player_space") or "player_space").strip().lower()
    if steer_mode not in STEERING_MODES:
        steer_mode = "player_space"

    return {
        "allowed_modes": allowed_modes,
        "output_mode": out_mode,
        "activation_mode": act_mode,
        "invert_activation": bool(_val(var_invert_activation, False)),
        "steering_mode": steer_mode,
        "sensitivity": float(_val(var_sensitivity, 1.0)),
        "deadzone_dps": float(_val(var_deadzone_dps, 0.7)),
        "mouse_px_per_deg": float(_val(var_mouse_px_per_deg, 12.0)),
        "vjoy_device": int(_val(var_vjoy_device, 1)),
        "vjoy_yaw_axis": int(_val(var_vjoy_yaw_axis, 4)),
        "vjoy_pitch_axis": int(_val(var_vjoy_pitch_axis, 5)),
        "vjoy_max_dps": float(_val(var_vjoy_max_dps, 120.0)),
        "invert_yaw": bool(_val(var_invert_yaw, False)),
        "invert_pitch": bool(_val(var_invert_pitch, False)),
        "dsu_slot": int(_val(var_dsu_slot, -1)),
        "dsu_port": int(_val(var_dsu_port, DSU_DEFAULT_PORT)),
    }


# ---------------------------------------------------------------------------
# Background Runner (Multi-Instance Safe)
# ---------------------------------------------------------------------------
class _DsuGyroRunner:
    def __init__(self, instance_id: str, gate: ActivationGate) -> None:
        self.instance_id = instance_id
        self.gate = gate
        self._stop_event = threading.Event()
        self._thread = None
        self._gyro = DsuPlayerSpaceGyro()
        self._mouse = MouseAccumulator()
        self._vjoy_active_pair = None  # (dev, yaw_ax, pitch_ax)

    def start(self) -> None:
        if self._thread is not None and self._thread.is_alive():
            return
        self._stop_event.clear()
        self._thread = threading.Thread(
            target=self._run,
            name="DsuGyro-%s" % str(self.instance_id)[:12],
            daemon=True,
        )
        self._thread.start()

    def stop(self, join_timeout: float = 1.0) -> None:
        self._stop_event.set()
        if self._thread is not None and self._thread.is_alive():
            self._thread.join(timeout=join_timeout)
        self._zero_vjoy()

    def _set_vjoy_axes(self, dev_id: int, yaw_ax: int, pitch_ax: int, vx: float, vy: float) -> None:
        if not HAS_GREMLIN:
            return
        try:
            proxy = gremlin.joystick_handling.VJoyProxy()
            vj = proxy[dev_id]
            vj.axis(yaw_ax).value = max(-1.0, min(1.0, float(vx)))
            vj.axis(pitch_ax).value = max(-1.0, min(1.0, float(vy)))
            self._vjoy_active_pair = (dev_id, yaw_ax, pitch_ax)
        except Exception:
            pass

    def _zero_vjoy(self) -> None:
        pair = self._vjoy_active_pair
        self._vjoy_active_pair = None
        if pair is None or not HAS_GREMLIN:
            return
        dev_id, yaw_ax, pitch_ax = pair
        try:
            proxy = gremlin.joystick_handling.VJoyProxy()
            vj = proxy[dev_id]
            vj.axis(yaw_ax).value = 0.0
            vj.axis(pitch_ax).value = 0.0
        except Exception:
            pass

    def _in_allowed_mode(self, eh, allowed_modes) -> bool:
        if not allowed_modes:
            return True
        try:
            cur = eh.active_mode
        except Exception:
            return True
        return cur in allowed_modes

    def _run(self) -> None:
        cfg = _read_config()
        client = DsuClient(DSU_HOST, cfg["dsu_port"], cfg["dsu_slot"])
        last_cfg_t = time.monotonic()
        last_sample_ts_us = 0
        last_sample_t = time.monotonic()
        was_active = False
        saw_callbacks = False
        _log("Started DSU gyro runner (port=%d, slot=%d, out=%s, act=%s)" % (
            cfg["dsu_port"], cfg["dsu_slot"], cfg["output_mode"], cfg["activation_mode"],
        ))
        try:
            client.open()
            while not self._stop_event.is_set():
                now = time.monotonic()
                if (now - last_cfg_t) >= 0.5:
                    last_cfg_t = now
                    new_cfg = _read_config()
                    if new_cfg["dsu_port"] != cfg["dsu_port"]:
                        client.close()
                        client = DsuClient(DSU_HOST, new_cfg["dsu_port"], new_cfg["dsu_slot"])
                        client.open()
                    elif new_cfg["dsu_slot"] != cfg["dsu_slot"]:
                        client.slot = new_cfg["dsu_slot"]
                        client._last_sub_t = 0.0
                    cfg = new_cfg

                eh = gremlin.event_handler.EventHandler() if HAS_GREMLIN else None
                if eh is not None:
                    if len(eh.callbacks) > 0:
                        saw_callbacks = True
                    elif saw_callbacks:
                        _log("Profile deactivated — stopping DSU gyro runner")
                        break
                    if not eh.process_callbacks or not self._in_allowed_mode(eh, cfg["allowed_modes"]):
                        if was_active:
                            was_active = False
                            self._mouse.reset()
                            self._gyro.reset_angles()
                            self._zero_vjoy()
                        time.sleep(0.025)
                        continue

                client.refresh_subscription(now)
                samples = client.drain_packets()
                if not samples:
                    time.sleep(0.004)
                    continue

                active = self.gate.is_active(cfg["activation_mode"], cfg["invert_activation"])
                if not active and was_active:
                    was_active = False
                    self._mouse.reset()
                    self._gyro.reset_angles()
                    self._zero_vjoy()
                elif active and not was_active:
                    was_active = True
                    self._mouse.reset()
                    self._gyro.reset_angles()

                for s in samples:
                    ts_us = s["ts_us"]
                    if last_sample_ts_us > 0 and ts_us > last_sample_ts_us:
                        dt = (ts_us - last_sample_ts_us) / 1000000.0
                    else:
                        dt = now - last_sample_t
                    last_sample_ts_us = ts_us
                    last_sample_t = now
                    if dt <= 0.0 or dt > 0.2:
                        dt = 0.004

                    yaw_dps, pitch_dps = self._gyro.update(
                        s["ax"], s["ay"], s["az"],
                        s["pitch_dps"], s["yaw_dps"], s["roll_dps"],
                        dt,
                        mode=cfg["steering_mode"],
                        deadzone_dps=cfg["deadzone_dps"],
                        sensitivity=cfg["sensitivity"],
                        invert_yaw=cfg["invert_yaw"],
                        invert_pitch=cfg["invert_pitch"],
                    )
                    if not active:
                        continue

                    out_mode = cfg["output_mode"]
                    if out_mode == "mouse":
                        dx, dy = self._mouse.step(yaw_dps, pitch_dps, dt, cfg["mouse_px_per_deg"])
                        if dx != 0 or dy != 0:
                            send_mouse_delta(dx, dy)
                    elif out_mode == "vjoy_rate":
                        vx, vy = map_vjoy_rate(yaw_dps, pitch_dps, cfg["vjoy_max_dps"])
                        self._set_vjoy_axes(cfg["vjoy_device"], cfg["vjoy_yaw_axis"], cfg["vjoy_pitch_axis"], vx, vy)
                    elif out_mode == "vjoy_angle":
                        vx, vy = map_vjoy_angle(self._gyro, yaw_dps, pitch_dps, dt, cfg["vjoy_max_dps"])
                        self._set_vjoy_axes(cfg["vjoy_device"], cfg["vjoy_yaw_axis"], cfg["vjoy_pitch_axis"], vx, vy)
        except Exception as exc:
            _log("DSU gyro runner error: %s" % exc)
        finally:
            self._mouse.reset()
            self._gyro.reset_angles()
            self._zero_vjoy()
            client.close()
            _log("DSU gyro runner stopped")


# ---------------------------------------------------------------------------
# Gremlin Activation Hook (Multi-Instance Safe, No Threads at Import Time)
# ---------------------------------------------------------------------------
def _get_gremlin_instance_id():
    if "_CodeRunner__gremlin_identifier" in globals():
        return str(globals()["_CodeRunner__gremlin_identifier"])
    if "__gremlin_identifier" in globals():
        return str(globals()["__gremlin_identifier"])
    try:
        for frame_info in inspect.stack():
            loc = frame_info.frame.f_locals
            if "_CodeRunner__gremlin_identifier" in loc:
                return str(loc["_CodeRunner__gremlin_identifier"])
    except Exception:
        pass
    return None


def _register_activation_hooks(gate: ActivationGate) -> None:
    try:
        if var_activation_button.value is None:
            return
    except Exception:
        return

    modes = []
    try:
        raw_modes = str(var_target_mode.value or "").strip()
        modes = [m.strip() for m in raw_modes.split(",") if m.strip()]
    except Exception:
        modes = []

    if not modes:
        try:
            eh = gremlin.event_handler.EventHandler()
            # Prefer profile modes if exposed, fallback to "Default"
            if hasattr(eh, "active_mode") and eh.active_mode:
                modes = [eh.active_mode]
            else:
                modes = ["Default"]
        except Exception:
            modes = ["Default"]

    for mode_name in modes:
        try:
            dec = var_activation_button.create_decorator(mode_name)

            @dec.button(var_activation_button.input_id)
            def _on_act_btn(event, _gate=gate):
                cfg = _read_config()
                _gate.on_button(bool(event.is_pressed), cfg["activation_mode"])
        except Exception as exc:
            _log("Could not attach activation button in mode '%s': %s" % (mode_name, exc))


if HAS_GREMLIN:
    _inst_id = _get_gremlin_instance_id()
    if _inst_id is not None:
        _registry = sys.modules.setdefault("__dsu_gyro_runners__", {})
        _prev = _registry.get(_inst_id)
        if _prev is not None:
            try:
                _prev.stop(join_timeout=1.0)
            except Exception:
                pass
        _gate = ActivationGate()
        _register_activation_hooks(_gate)
        _runner = _DsuGyroRunner(_inst_id, _gate)
        _registry[_inst_id] = _runner
        _runner.start()


# ---------------------------------------------------------------------------
# Pure-Python Self-Test & Optional Live Probe
# ---------------------------------------------------------------------------
def _selftest() -> int:
    # 1. CRC32 & DSUC build round-trip
    ver_req = build_version_req()
    assert len(ver_req) == 20 and ver_req[:4] == b"DSUC"
    assert struct.unpack_from("<I", ver_req, 8)[0] == dsu_crc32(ver_req)
    assert struct.unpack_from("<I", ver_req, 16)[0] == DSU_MSG_VERSION

    sub_auto = build_pad_subscribe_req(-1)
    assert len(sub_auto) == 28 and sub_auto[20] == 0x00
    sub_s1 = build_pad_subscribe_req(1)
    assert len(sub_s1) == 28 and sub_s1[20] == 0x01 and sub_s1[21] == 1

    # 2. Construct & parse synthetic 100-byte DSUS pad packet
    buf = bytearray(DSU_PAD_PACKET_LEN)
    struct.pack_into("<4sHIII", buf, 0, DSU_MAGIC_SERVER, DSU_VERSION, 84, 0, 0x53435831)
    struct.pack_into("<I", buf, 16, DSU_MSG_PAD_DATA)
    buf[20] = 0       # slot
    buf[21] = 2       # connected
    buf[22] = 2       # full gyro
    buf[31] = 1       # isConnected
    struct.pack_into("<I", buf, 32, 42)
    struct.pack_into("<Q6f", buf, 68, 123456, 0.0, -1.0, 0.0, 15.0, -20.0, 5.0)
    pkt = _finalize_packet(buf)
    parsed = parse_pad_data_packet(pkt)
    assert parsed is not None
    assert parsed["slot"] == 0 and parsed["seq"] == 42 and parsed["ts_us"] == 123456
    assert abs(parsed["pitch_dps"] - 15.0) < 1e-4
    assert abs(parsed["yaw_dps"] + 20.0) < 1e-4
    assert abs(parsed["roll_dps"] - 5.0) < 1e-4
    # Corrupted CRC must be rejected
    bad = bytearray(pkt)
    bad[99] ^= 0xFF
    assert parse_pad_data_packet(bytes(bad)) is None

    # 3. Gyro calibration + player-space projection + deadzone
    g = DsuPlayerSpaceGyro()
    for _ in range(GYRO_CALIB_SAMPLES):
        g.update(0.0, 0.0, -1.0, 0.5, -0.5, 0.25, 0.004)
    assert g.calibrated
    # Quiet noise after calibration -> zeroed by deadzone
    y0, p0 = g.update(0.0, 0.0, -1.0, 0.5, -0.5, 0.25, 0.004, deadzone_dps=0.7)
    assert y0 == 0.0 and p0 == 0.0
    # Real motion around world-UP (flat face-up: accel=-1g on Z => _up=(0,0,+1)) -> non-zero yaw/pitch
    y1, p1 = g.update(0.0, 0.0, -1.0, 20.5, 30.0, 0.25, 0.004, mode="player_space", deadzone_dps=0.7)
    assert y1 > 20.0 and p1 > 15.0, "got y1=%.2f p1=%.2f" % (y1, p1)

    # 4. Mouse remainder accumulation
    m = MouseAccumulator()
    dx1, dy1 = m.step(10.0, 5.0, 0.004, 12.0)  # +0.48 px, -0.24 px
    assert (dx1, dy1) == (0, 0)
    dx2, dy2 = m.step(10.0, 5.0, 0.004, 12.0)  # +0.96 px, -0.48 px
    dx3, dy3 = m.step(10.0, 5.0, 0.004, 12.0)  # +1.44 px -> emits +1
    assert (dx1 + dx2 + dx3) == 1

    # 5. vJoy rate & angle mapping
    vx, vy = map_vjoy_rate(60.0, -180.0, 120.0)
    assert abs(vx - 0.5) < 1e-6 and vy == -1.0
    g.reset_angles()
    ax, ay = map_vjoy_angle(g, 20.0, -10.0, 1.0, 120.0)  # max_deg=40 -> 0.5, -0.25
    assert abs(ax - 0.5) < 1e-6 and abs(ay + 0.25) < 1e-6

    # 6. Activation gate modes
    gate = ActivationGate()
    assert not gate.is_active("hold", False)
    assert gate.is_active("hold", True)
    gate.on_button(True, "hold")
    assert gate.is_active("hold", False)
    gate.on_button(False, "hold")
    assert not gate.is_active("hold", False)

    gate.on_button(True, "toggle")
    gate.on_button(True, "toggle")  # repeated held event must not re-toggle
    assert gate.is_active("toggle", False)
    gate.on_button(False, "toggle")
    assert gate.is_active("toggle", False)
    gate.on_button(True, "toggle")
    assert not gate.is_active("toggle", False)
    assert gate.is_active("always_on", False)
    assert not gate.is_active("always_on", True)

    print("DSU_GYRO_SELFTEST_PASS=True")

    # Optional live probe against 127.0.0.1:26760
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.settimeout(0.35)
    try:
        sock.sendto(build_version_req(), (DSU_HOST, DSU_DEFAULT_PORT))
        try:
            rep, _ = sock.recvfrom(128)
            ver = parse_version_reply(rep)
            print("LIVE_DSU_VERSION=%r" % (ver,))
        except socket.timeout:
            print("LIVE_DSU_VERSION=TIMEOUT")
    finally:
        sock.close()
    return 0


if __name__ == "__main__":
    if "--selftest" in sys.argv:
        raise SystemExit(_selftest())
