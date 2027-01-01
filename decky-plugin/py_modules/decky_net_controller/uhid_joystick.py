"""Pure USB HID 8-axis, 64-button virtual flight joystick via Linux /dev/uhid.

Design goals:
- Uses Generic Desktop: Joystick (0x04) — NOT Gamepad — so SteamOS UI/SDL does not
  treat it as a navigation pad or reorder it ahead of the Deck's native controller.
- Hot-plugged ONLY when local_aux_enabled AND (in-game OR force_plug_test), so it
  literally does not exist on SteamOS Home / Library / Settings.
- Freezes axis accumulators and mutes new button presses when Steam Overlay / QAM
  is open or while STEAM / ••• buttons are held.
"""

from __future__ import annotations

import errno
import logging
import os
import struct
from typing import Any, Dict

from .protocol import (
    BTN_DPAD_DOWN,
    BTN_DPAD_LEFT,
    BTN_DPAD_RIGHT,
    BTN_DPAD_UP,
    BTN_L4,
    BTN_L5,
    BTN_LEFT_PAD_CLICK,
    BTN_LEFT_PAD_TOUCH,
    BTN_LEFT_STICK_TOUCH,
    BTN_LEFT_TRIG_CLICK,
    BTN_QAM,
    BTN_R4,
    BTN_R5,
    BTN_RIGHT_PAD_CLICK,
    BTN_RIGHT_PAD_TOUCH,
    BTN_RIGHT_STICK_TOUCH,
    BTN_RIGHT_TRIG_CLICK,
    BTN_STEAM,
    DeckState,
    clamp_i16,
)

logger = logging.getLogger("decky_net_controller.uhid")

UHID_PATH = "/dev/uhid"
UHID_DESTROY = 1
UHID_CREATE2 = 11
UHID_INPUT2 = 12
BUS_USB = 0x03

# Generic non-gamepad open-source VID/PID (pid.codes test range)
AUX_VID = 0x1209
AUX_PID = 0xDF01
AUX_NAME = b"DeckyNetController Aux"
AUX_PHYS = b"decky-net-controller/input0"
AUX_UNIQ = b"dfa-01"

# HID Report Descriptor:
#   Generic Desktop (0x01) -> Joystick (0x04) -> Collection (Application)
#     8 x 16-bit signed axes (-32767..32767): X, Y, Z, Rx, Ry, Rz, Slider, Dial
#     64 x 1-bit buttons (Button 1..64)
HID_REPORT_DESCRIPTOR = bytes([
    0x05, 0x01,        # Usage Page (Generic Desktop)
    0x09, 0x04,        # Usage (Joystick)
    0xA1, 0x01,        # Collection (Application)
    # 8 x 16-bit signed axes
    0x05, 0x01,        #   Usage Page (Generic Desktop)
    0x09, 0x30,        #   Usage (X)       -> LPad X
    0x09, 0x31,        #   Usage (Y)       -> LPad Y
    0x09, 0x32,        #   Usage (Z)       -> RPad X
    0x09, 0x33,        #   Usage (Rx)      -> RPad Y
    0x09, 0x34,        #   Usage (Ry)      -> LPad Pressure
    0x09, 0x35,        #   Usage (Rz)      -> RPad Pressure
    0x09, 0x36,        #   Usage (Slider)  -> Aux 1 (Gyro/LT)
    0x09, 0x37,        #   Usage (Dial)    -> Aux 2 (Gyro/RT)
    0x16, 0x01, 0x80,  #   Logical Minimum (-32767)
    0x26, 0xFF, 0x7F,  #   Logical Maximum (32767)
    0x75, 0x10,        #   Report Size (16)
    0x95, 0x08,        #   Report Count (8)
    0x81, 0x02,        #   Input (Data, Var, Abs)
    # 64 x 1-bit numbered buttons (Button 1..64)
    0x05, 0x09,        #   Usage Page (Button)
    0x19, 0x01,        #   Usage Minimum (Button 1)
    0x29, 0x40,        #   Usage Maximum (Button 64)
    0x15, 0x00,        #   Logical Minimum (0)
    0x25, 0x01,        #   Logical Maximum (1)
    0x75, 0x01,        #   Report Size (1)
    0x95, 0x40,        #   Report Count (64)
    0x81, 0x02,        #   Input (Data, Var, Abs)
    0xC0,              # End Collection
])

# <linux/uhid.h> packed structs
_STRUCT_CREATE2 = struct.Struct("<I128s64s64sHHIIII4096s")  # 4376 bytes
_STRUCT_DESTROY = struct.Struct("<I")
_STRUCT_REPORT = struct.Struct("<hhhhhhhhQ")  # 24 bytes: 8x i16 + u64 buttons

_SHIFT_BIT = {
    "L4": BTN_L4,
    "L5": BTN_L5,
    "R4": BTN_R4,
    "R5": BTN_R5,
}


def _pad_bytes(data: bytes, size: int) -> bytes:
    return data[: size - 1] + b"\x00" * max(0, size - min(len(data), size - 1))


def _grid_cell(x: int, y: int) -> int:
    """Map (-32767..32767, +Y=Up) onto a 3x3 index 0..8 (top-left=0, bottom-right=8)."""
    if x < -10922:
        col = 0
    elif x > 10922:
        col = 2
    else:
        col = 1
    if y > 10922:
        row = 0
    elif y < -10922:
        row = 2
    else:
        row = 1
    return row * 3 + col


class _TrackpadAxisState:
    __slots__ = ("was_touched", "prev_x", "prev_y", "acc_x", "acc_y", "out_x", "out_y")

    def __init__(self) -> None:
        self.was_touched = False
        self.prev_x = 0
        self.prev_y = 0
        self.acc_x = 0.0
        self.acc_y = 0.0
        self.out_x = 0
        self.out_y = 0

    def reset(self) -> None:
        self.was_touched = False
        self.prev_x = 0
        self.prev_y = 0
        self.acc_x = 0.0
        self.acc_y = 0.0
        self.out_x = 0
        self.out_y = 0


class UhidFlightJoystick:
    """Manages virtual /dev/uhid flight joystick creation, mapping, and cleanup."""

    def __init__(self) -> None:
        self._fd: int = -1
        self._lpad = _TrackpadAxisState()
        self._rpad = _TrackpadAxisState()
        self._last_report: bytes = b""
        self.last_error: str = ""
        self.last_axes: tuple[int, ...] = (0, 0, 0, 0, 0, 0, 0, 0)
        self.last_buttons: int = 0

    @property
    def is_plugged(self) -> bool:
        return self._fd >= 0

    def plug(self) -> bool:
        if self._fd >= 0:
            return True
        try:
            fd = os.open(UHID_PATH, os.O_RDWR | os.O_NONBLOCK)
        except OSError as exc:
            self.last_error = f"Cannot open {UHID_PATH}: {exc}"
            logger.error("%s", self.last_error)
            return False

        ev = _STRUCT_CREATE2.pack(
            UHID_CREATE2,
            _pad_bytes(AUX_NAME, 128),
            _pad_bytes(AUX_PHYS, 64),
            _pad_bytes(AUX_UNIQ, 64),
            len(HID_REPORT_DESCRIPTOR),
            BUS_USB,
            AUX_VID,
            AUX_PID,
            0x0100,
            0,
            HID_REPORT_DESCRIPTOR + b"\x00" * (4096 - len(HID_REPORT_DESCRIPTOR)),
        )
        try:
            os.write(fd, ev)
        except OSError as exc:
            self.last_error = f"UHID_CREATE2 failed: {exc}"
            logger.error("%s", self.last_error)
            try:
                os.close(fd)
            except OSError:
                pass
            return False

        self._fd = fd
        self._last_report = b""
        self._lpad.reset()
        self._rpad.reset()
        self.last_error = ""
        logger.info("Plugged virtual /dev/uhid joystick 'DeckyNetController Aux' (8 axes, 64 buttons)")
        return True

    def unplug(self) -> None:
        if self._fd < 0:
            return
        fd = self._fd
        self._fd = -1
        try:
            os.write(fd, _STRUCT_DESTROY.pack(UHID_DESTROY))
        except OSError:
            pass
        try:
            os.close(fd)
        except OSError:
            pass
        self._last_report = b""
        self.last_axes = (0, 0, 0, 0, 0, 0, 0, 0)
        self.last_buttons = 0
        logger.info("Unplugged virtual /dev/uhid joystick")

    def _drain_events(self) -> None:
        if self._fd < 0:
            return
        for _ in range(8):
            try:
                data = os.read(self._fd, 4376)
                if not data:
                    break
            except BlockingIOError:
                break
            except OSError as exc:
                if exc.errno in (errno.EAGAIN, errno.EWOULDBLOCK):
                    break
                logger.warning("UHID read error: %s", exc)
                break

    def _update_pad(
        self,
        pad: _TrackpadAxisState,
        mode: str,
        touched: bool,
        clicked: bool,
        raw_x: int,
        raw_y: int,
        sens: float,
        inv_x: bool,
        inv_y: bool,
        click_centers: bool,
    ) -> tuple[int, int]:
        x = -raw_x if inv_x else raw_x
        y = -raw_y if inv_y else raw_y

        if mode == "HoldRelative":
            if clicked and click_centers:
                pad.acc_x = 0.0
                pad.acc_y = 0.0
            elif touched:
                if pad.was_touched:
                    dx = (x - pad.prev_x) * sens
                    dy = (y - pad.prev_y) * sens
                    pad.acc_x = max(-32767.0, min(32767.0, pad.acc_x + dx))
                    pad.acc_y = max(-32767.0, min(32767.0, pad.acc_y + dy))
                pad.prev_x = x
                pad.prev_y = y
            pad.was_touched = touched
            pad.out_x = int(pad.acc_x)
            pad.out_y = int(pad.acc_y)
            return pad.out_x, pad.out_y

        if mode == "HoldAbsolute":
            if touched:
                pad.out_x = clamp_i16(int(x * sens))
                pad.out_y = clamp_i16(int(y * sens))
            pad.was_touched = touched
            return pad.out_x, pad.out_y

        if mode == "SpringCenter":
            if touched:
                pad.out_x = clamp_i16(int(x * sens))
                pad.out_y = clamp_i16(int(y * sens))
            else:
                pad.out_x = 0
                pad.out_y = 0
            pad.was_touched = touched
            return pad.out_x, pad.out_y

        pad.was_touched = touched
        pad.out_x = 0
        pad.out_y = 0
        return 0, 0

    def update(self, st: DeckState, profile: Dict[str, Any], muted: bool = False) -> None:
        if self._fd < 0:
            return
        self._drain_events()

        # Mute outputs while Steam Overlay / QAM is open or STEAM / ••• is held
        if muted or bool(st.buttons & (BTN_STEAM | BTN_QAM)):
            # Preserve HoldRelative accumulators, release all buttons
            self._lpad.was_touched = False
            self._rpad.was_touched = False
            self._emit(
                (
                    self._lpad.out_x,
                    self._lpad.out_y,
                    self._rpad.out_x,
                    self._rpad.out_y,
                    0,
                    0,
                    0,
                    0,
                ),
                0,
            )
            return

        lp_mode = profile.get("left_pad_mode", "Off")
        rp_mode = profile.get("right_pad_mode", "Off")
        lp_touch = bool(st.buttons & BTN_LEFT_PAD_TOUCH)
        rp_touch = bool(st.buttons & BTN_RIGHT_PAD_TOUCH)
        lp_click = bool(st.buttons & BTN_LEFT_PAD_CLICK)
        rp_click = bool(st.buttons & BTN_RIGHT_PAD_CLICK)
        click_centers = bool(profile.get("pad_click_centers_relative", True))

        ax0, ax1 = self._update_pad(
            self._lpad,
            lp_mode,
            lp_touch,
            lp_click,
            st.lpx,
            st.lpy,
            float(profile.get("left_pad_sensitivity", 1.0)),
            bool(profile.get("invert_lx", False)),
            bool(profile.get("invert_ly", False)),
            click_centers,
        )
        ax2, ax3 = self._update_pad(
            self._rpad,
            rp_mode,
            rp_touch,
            rp_click,
            st.rpx,
            st.rpy,
            float(profile.get("right_pad_sensitivity", 1.0)),
            bool(profile.get("invert_rx", False)),
            bool(profile.get("invert_ry", False)),
            click_centers,
        )

        # Axes 4..5: Trackpad force pressure (0..32767 scaled to -32767..32767)
        if profile.get("pressure_axes_enabled", True):
            ax4 = clamp_i16(st.lpp * 2 - 32767)
            ax5 = clamp_i16(st.rpp * 2 - 32767)
        else:
            ax4 = 0
            ax5 = 0

        # Axes 6..7: Aux axes (Gyro / Triggers)
        aux_mode = profile.get("aux_axes_mode", "Off")
        gsens = float(profile.get("gyro_sensitivity", 1.0))
        if aux_mode == "GyroPitchRoll":
            ax6 = clamp_i16(int(st.gx * 2.0 * gsens))
            ax7 = clamp_i16(int(st.gy * 2.0 * gsens))
        elif aux_mode == "GyroPitchYaw":
            ax6 = clamp_i16(int(st.gx * 2.0 * gsens))
            ax7 = clamp_i16(int(st.gz * 2.0 * gsens))
        elif aux_mode == "TriggersLR":
            ax6 = clamp_i16(st.trig_l * 2 - 32767)
            ax7 = clamp_i16(st.trig_r * 2 - 32767)
        else:
            ax6 = 0
            ax7 = 0

        # Generic numbered buttons (0-indexed bits -> Button 1..64)
        btn_mask = 0
        raw = st.buttons

        if profile.get("back_grips_enabled", True):
            if raw & BTN_L4:
                btn_mask |= 1 << 0   # Button 1
            if raw & BTN_L5:
                btn_mask |= 1 << 1   # Button 2
            if raw & BTN_R4:
                btn_mask |= 1 << 2   # Button 3
            if raw & BTN_R5:
                btn_mask |= 1 << 3   # Button 4

        if profile.get("pad_buttons_enabled", True):
            if lp_click:
                btn_mask |= 1 << 4   # Button 5
            if rp_click:
                btn_mask |= 1 << 5   # Button 6
            if lp_touch:
                btn_mask |= 1 << 6   # Button 7
            if rp_touch:
                btn_mask |= 1 << 7   # Button 8

        if profile.get("force_detents_enabled", True):
            soft = float(profile.get("force_soft_threshold", 0.25)) * 32767.0
            hard = float(profile.get("force_hard_threshold", 0.72)) * 32767.0
            if st.lpp >= soft:
                btn_mask |= 1 << 8   # Button 9
            if st.lpp >= hard:
                btn_mask |= 1 << 9   # Button 10
            if st.rpp >= soft:
                btn_mask |= 1 << 10  # Button 11
            if st.rpp >= hard:
                btn_mask |= 1 << 11  # Button 12

        # 3x3 Trackpad Grids (LPad: Buttons 13..21, RPad: Buttons 22..30)
        if lp_mode == "ClickGrid3x3" and lp_click:
            btn_mask |= 1 << (12 + _grid_cell(st.lpx, st.lpy))
        elif lp_mode == "TouchGrid3x3" and lp_touch:
            btn_mask |= 1 << (12 + _grid_cell(st.lpx, st.lpy))

        if rp_mode == "ClickGrid3x3" and rp_click:
            btn_mask |= 1 << (21 + _grid_cell(st.rpx, st.rpy))
        elif rp_mode == "TouchGrid3x3" and rp_touch:
            btn_mask |= 1 << (21 + _grid_cell(st.rpx, st.rpy))

        if profile.get("extra_buttons_enabled", False):
            extras = (
                (BTN_DPAD_UP, 30),
                (BTN_DPAD_DOWN, 31),
                (BTN_DPAD_LEFT, 32),
                (BTN_DPAD_RIGHT, 33),
                (BTN_LEFT_STICK_TOUCH, 34),
                (BTN_RIGHT_STICK_TOUCH, 35),
                (BTN_LEFT_TRIG_CLICK, 36),
                (BTN_RIGHT_TRIG_CLICK, 37),
            )
            for bbit, idx in extras:
                if raw & bbit:
                    btn_mask |= 1 << idx

        # Optional Shift Layer grip: shifts Buttons 1..24 -> Buttons 41..64
        shift_bit = _SHIFT_BIT.get(profile.get("shift_grip", "None"), 0)
        if shift_bit and (raw & shift_bit):
            low24 = btn_mask & 0xFFFFFF
            # Keep shift button itself released on unshifted layer so bindings stay clean
            btn_mask = (btn_mask & ~0xFFFFFF) | (low24 << 40)

        axes = (ax0, ax1, ax2, ax3, ax4, ax5, ax6, ax7)
        self._emit(axes, btn_mask)

    def _emit(self, axes: tuple[int, ...], btn_mask: int) -> None:
        if self._fd < 0:
            return
        payload = _STRUCT_REPORT.pack(*axes, btn_mask & 0xFFFFFFFFFFFFFFFF)
        if payload == self._last_report:
            return
        # UHID_INPUT2 = <IH + report bytes (total 30 bytes, <= sizeof(struct uhid_event))
        ev = struct.pack("<IH", UHID_INPUT2, len(payload)) + payload
        try:
            os.write(self._fd, ev)
            self._last_report = payload
            self.last_axes = axes
            self.last_buttons = btn_mask
        except BlockingIOError:
            pass
        except OSError as exc:
            if exc.errno not in (errno.EAGAIN, errno.EWOULDBLOCK):
                logger.warning("UHID_INPUT2 write failed: %s", exc)
                self.unplug()
