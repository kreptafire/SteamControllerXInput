"""Non-intrusive raw reader & optional haptic trigger for Steam Deck Neptune (28DE:1205).

Safety guarantee:
- NEVER sends ID_CLEAR_DIGITAL_MAPPINGS (0x81) or Lizard Mode disable reports.
- Opens /dev/hidraw* read-only by default (upgrades to RDWR only for optional haptic pulses).
- Native Steam Input and SteamOS UI remain 100% untouched.
"""

from __future__ import annotations

import errno
import fcntl
import logging
import os
import select
import struct
import time
from typing import Optional

from .protocol import (
    BTN_A,
    BTN_B,
    BTN_DPAD_DOWN,
    BTN_DPAD_LEFT,
    BTN_DPAD_RIGHT,
    BTN_DPAD_UP,
    BTN_L1,
    BTN_L3,
    BTN_L4,
    BTN_L5,
    BTN_LEFT_PAD_CLICK,
    BTN_LEFT_PAD_TOUCH,
    BTN_LEFT_STICK_TOUCH,
    BTN_LEFT_TRIG_CLICK,
    BTN_MENU,
    BTN_QAM,
    BTN_R1,
    BTN_R3,
    BTN_R4,
    BTN_R5,
    BTN_RIGHT_PAD_CLICK,
    BTN_RIGHT_PAD_TOUCH,
    BTN_RIGHT_STICK_TOUCH,
    BTN_RIGHT_TRIG_CLICK,
    BTN_STEAM,
    BTN_VIEW,
    BTN_X,
    BTN_Y,
    DeckState,
    HAPTIC_CMD_CLICK,
    HAPTIC_SIDE_BOTH,
    HAPTIC_SIDE_LEFT,
    HAPTIC_SIDE_RIGHT,
    clamp_i16,
    clamp_u16,
)

logger = logging.getLogger("decky_net_controller.hid")

NEPTUNE_HID_ID = "000028DE:00001205"
REPORT_SIZE = 64

# Linux HIDIOCSFEATURE(65) = _IOC(_IOC_WRITE|_IOC_READ, 'H', 0x06, 65) = 0xC0414806
_HIDIOCSFEATURE_65 = 0xC0414806

_STRUCT_PADS = struct.Struct("<hhhh")
_STRUCT_IMU = struct.Struct("<hhhhhh")
_STRUCT_TRIGS = struct.Struct("<HH")
_STRUCT_STICKS = struct.Struct("<hhhh")
_STRUCT_PRESSURE = struct.Struct("<HH")
_STRUCT_SEQ = struct.Struct("<I")


def find_neptune_hidraw() -> Optional[str]:
    """Locate the Neptune vendor-defined raw input interface (input2 / usage page g0103)."""
    base = "/sys/class/hidraw"
    if not os.path.isdir(base):
        return None
    fallback: Optional[str] = None
    try:
        names = sorted(os.listdir(base))
    except OSError:
        return None
    for name in names:
        uevent_path = os.path.join(base, name, "device", "uevent")
        try:
            with open(uevent_path, "r", encoding="utf-8", errors="ignore") as fh:
                content = fh.read()
        except OSError:
            continue
        if NEPTUNE_HID_ID not in content.upper():
            continue
        dev_path = f"/dev/{name}"
        if not os.path.exists(dev_path):
            continue
        if "g0103" in content or "/input2" in content:
            return dev_path
        if "input2" in content:
            fallback = dev_path
    return fallback


def parse_neptune_report(data: bytes, out: Optional[DeckState] = None) -> Optional[DeckState]:
    """Parse a 64-byte Steam Deck Neptune input report (0x01 0x00 0x09 0x40)."""
    if len(data) < 60:
        return None
    if data[0] != 0x01 or data[2] != 0x09:
        return None

    st = out if out is not None else DeckState()
    st.report_id = data[2]
    st.seq_u32 = _STRUCT_SEQ.unpack_from(data, 4)[0]

    b8 = data[8]
    b9 = data[9]
    b10 = data[10]
    b13 = data[13]
    b14 = data[14]

    btns = 0
    if b8 & 0x01:
        btns |= BTN_RIGHT_TRIG_CLICK
    if b8 & 0x02:
        btns |= BTN_LEFT_TRIG_CLICK
    if b8 & 0x04:
        btns |= BTN_R1
    if b8 & 0x08:
        btns |= BTN_L1
    if b8 & 0x10:
        btns |= BTN_Y
    if b8 & 0x20:
        btns |= BTN_B
    if b8 & 0x40:
        btns |= BTN_X
    if b8 & 0x80:
        btns |= BTN_A

    if b9 & 0x01:
        btns |= BTN_DPAD_UP
    if b9 & 0x02:
        btns |= BTN_DPAD_RIGHT
    if b9 & 0x04:
        btns |= BTN_DPAD_LEFT
    if b9 & 0x08:
        btns |= BTN_DPAD_DOWN
    # Critical View/Menu parity with sc_xinput_bridge.cs:
    # b9 0x10 = left two-squares (⧉ / Xbox BACK) -> BTN_MENU (0x4000)
    # b9 0x40 = right hamburger (☰ / Xbox START) -> BTN_VIEW (0x0040)
    if b9 & 0x10:
        btns |= BTN_MENU
    if b9 & 0x20:
        btns |= BTN_STEAM
    if b9 & 0x40:
        btns |= BTN_VIEW
    if b9 & 0x80:
        btns |= BTN_L5

    if b10 & 0x01:
        btns |= BTN_R5
    if b10 & 0x02:
        btns |= BTN_LEFT_PAD_CLICK
    if b10 & 0x04:
        btns |= BTN_RIGHT_PAD_CLICK
    if b10 & 0x08:
        btns |= BTN_LEFT_PAD_TOUCH
    if b10 & 0x10:
        btns |= BTN_RIGHT_PAD_TOUCH
    if b10 & 0x20:
        btns |= BTN_L3
    if b10 & 0x40:
        btns |= BTN_R3

    if b13 & 0x02:
        btns |= BTN_L4
    if b13 & 0x04:
        btns |= BTN_R4
    if b13 & 0x40:
        btns |= BTN_LEFT_STICK_TOUCH
    if b13 & 0x80:
        btns |= BTN_RIGHT_STICK_TOUCH

    if b14 & 0x04:
        btns |= BTN_QAM

    st.buttons = btns

    lpx, lpy, rpx, rpy = _STRUCT_PADS.unpack_from(data, 16)
    st.lpx = clamp_i16(lpx)
    st.lpy = clamp_i16(lpy)
    st.rpx = clamp_i16(rpx)
    st.rpy = clamp_i16(rpy)

    ax, ay, az, gx, gy, gz = _STRUCT_IMU.unpack_from(data, 24)
    st.ax = ax
    st.ay = ay
    st.az = az
    st.gx = gx
    st.gy = gy
    st.gz = gz

    trig_l, trig_r = _STRUCT_TRIGS.unpack_from(data, 44)
    st.trig_l = clamp_u16(trig_l)
    st.trig_r = clamp_u16(trig_r)

    lsx, lsy, rsx, rsy = _STRUCT_STICKS.unpack_from(data, 48)
    st.lsx = clamp_i16(lsx)
    st.lsy = clamp_i16(lsy)
    st.rsx = clamp_i16(rsx)
    st.rsy = clamp_i16(rsy)

    lpp, rpp = _STRUCT_PRESSURE.unpack_from(data, 56)
    st.lpp = clamp_u16(lpp)
    st.rpp = clamp_u16(rpp)
    return st


def read_battery_pct() -> int:
    for dev in ("BAT1", "BAT0"):
        path = f"/sys/class/power_supply/{dev}/capacity"
        try:
            with open(path, "r", encoding="utf-8") as fh:
                val = int(fh.read().strip())
                if 0 <= val <= 100:
                    return val
        except (OSError, ValueError):
            continue
    return 255


class NeptuneHidReader:
    """Manages non-intrusive Neptune hidraw reading and optional haptic pulses."""

    def __init__(self, allow_haptics: bool = True) -> None:
        self._allow_haptics = allow_haptics
        self._fd: int = -1
        self._rdwr: bool = False
        self.device_path: Optional[str] = None
        self._last_open_attempt: float = 0.0
        self._last_batt_read: float = 0.0
        self._battery_pct: int = 255
        self._state = DeckState()

    @property
    def is_open(self) -> bool:
        return self._fd >= 0

    def set_allow_haptics(self, allow: bool) -> None:
        if allow != self._allow_haptics:
            self._allow_haptics = allow
            # Only reopen if we currently lack write access and caller wants haptics
            if allow and self._fd >= 0 and not self._rdwr:
                self.close()

    def open_if_needed(self) -> bool:
        if self._fd >= 0:
            return True
        now = time.monotonic()
        if (now - self._last_open_attempt) < 1.0:
            return False
        self._last_open_attempt = now

        path = find_neptune_hidraw()
        if not path:
            return False
        flags = (os.O_RDWR if self._allow_haptics else os.O_RDONLY) | os.O_NONBLOCK
        rdwr = self._allow_haptics
        try:
            fd = os.open(path, flags)
        except OSError:
            if not rdwr:
                return False
            # Graceful fallback to read-only if write permission is unavailable
            try:
                fd = os.open(path, os.O_RDONLY | os.O_NONBLOCK)
                rdwr = False
            except OSError as exc:
                logger.debug("Failed to open %s: %s", path, exc)
                return False

        self._fd = fd
        self._rdwr = rdwr
        self.device_path = path
        self._battery_pct = read_battery_pct()
        self._last_batt_read = now
        logger.info("Opened Neptune HID %s (mode=%s)", path, "rw" if rdwr else "ro")
        return True

    def close(self) -> None:
        if self._fd >= 0:
            try:
                os.close(self._fd)
            except OSError:
                pass
        self._fd = -1
        self._rdwr = False
        self.device_path = None

    def read_latest(self, timeout_sec: float = 0.02) -> Optional[DeckState]:
        """Wait for and read the latest Neptune report, draining any stale buffered frames."""
        if not self.open_if_needed():
            time.sleep(min(timeout_sec, 0.05))
            return None

        try:
            readable, _, _ = select.select([self._fd], [], [], timeout_sec)
        except (OSError, ValueError):
            self.close()
            return None
        if not readable:
            return None

        last_raw: Optional[bytes] = None
        for _ in range(16):
            try:
                chunk = os.read(self._fd, REPORT_SIZE)
            except BlockingIOError:
                break
            except OSError as exc:
                if exc.errno in (errno.EAGAIN, errno.EWOULDBLOCK):
                    break
                logger.info("Neptune HID read error (%s), reopening", exc)
                self.close()
                return None
            if not chunk:
                break
            if len(chunk) >= 60 and chunk[0] == 0x01 and chunk[2] == 0x09:
                last_raw = chunk

        if last_raw is None:
            return None

        st = parse_neptune_report(last_raw, self._state)
        if st is None:
            return None
        if len(last_raw) >= 64:
            st.raw_report = bytes(last_raw[:64])
        else:
            st.raw_report = bytes(last_raw) + bytes(64 - len(last_raw))

        now = time.monotonic()
        if (now - self._last_batt_read) >= 30.0:
            self._battery_pct = read_battery_pct()
            self._last_batt_read = now
        st.battery_pct = self._battery_pct
        return st

    def send_haptic(self, side: int, cmd: int = HAPTIC_CMD_CLICK, gain_db: int = 0) -> bool:
        """Send a safe non-persistent haptic pulse (report 0x8F) if opened RDWR."""
        if not self._allow_haptics or not self._rdwr or self._fd < 0:
            return False
        # Clamp intensity safely
        gain = max(-24, min(6, int(gain_db)))
        amp_hi = max(80, min(255, int(200 + gain * 8)))
        pulse_us = 220 if cmd == HAPTIC_CMD_CLICK else 90
        count = 1
        sides = (
            (HAPTIC_SIDE_LEFT, HAPTIC_SIDE_RIGHT)
            if side == HAPTIC_SIDE_BOTH
            else (HAPTIC_SIDE_LEFT if side == HAPTIC_SIDE_LEFT else HAPTIC_SIDE_RIGHT,)
        )
        ok = True
        for s in sides:
            buf = bytearray(65)
            buf[0] = 0x00  # HID report ID prefix for HIDIOCSFEATURE
            buf[1] = 0x8F  # ID_TRIGGER_HAPTIC_PULSE
            buf[2] = 0x07  # payload length
            buf[3] = 0x00 if s == HAPTIC_SIDE_RIGHT else 0x01  # Neptune side: 0=R, 1=L
            struct.pack_into("<HHH", buf, 4, pulse_us, amp_hi, count)
            try:
                fcntl.ioctl(self._fd, _HIDIOCSFEATURE_65, buf, False)
            except OSError:
                ok = False
        return ok

    def send_raw_haptic_feature(self, raw64: bytes) -> bool:
        """Forward a strictly whitelisted 64-byte Valve haptic/rumble feature report (0x8F/0xEA/0xEB)."""
        if not self._allow_haptics or not self._rdwr or self._fd < 0:
            return False
        if not raw64 or len(raw64) != 64:
            return False
        if raw64[0] not in (0x8F, 0xEA, 0xEB):
            return False
        buf = bytearray(65)
        buf[0] = 0x00  # HID report ID prefix for HIDIOCSFEATURE
        buf[1:65] = raw64
        try:
            fcntl.ioctl(self._fd, _HIDIOCSFEATURE_65, buf, False)
            return True
        except OSError:
            return False
