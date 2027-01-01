"""Authenticated remote PC UDP streamer (:41957) + optional local/LAN SCX server (:41955)."""

from __future__ import annotations

import logging
import os
import socket
import time
from typing import Any, Callable, Dict, List, Optional, Tuple

from .pairing import DeckPairingSession, compute_mac64
from .protocol import (
    BTN_QAM,
    BTN_STEAM,
    DeckState,
    FLAG_EXTERNAL_XINPUT_ACTIVE,
    FLAG_HAS_STATE_DATA,
    FLAG_HID_CONNECTED,
    MAGIC_DECK_BYE,
    MAGIC_DECK_DISCOVER,
    MAGIC_DECK_DISCOVER_REPLY,
    MAGIC_DECK_FRAME,
    MAGIC_DECK_FRAME_RAW,
    MAGIC_DECK_HAPTIC_RAW,
    MAGIC_DECK_PAIR_ACCEPT,
    MAGIC_DECK_UNPAIRED,
    MAGIC_HAPTIC,
    MAGIC_PING,
    MAGIC_PUSH,
    MAGIC_REPLY,
    MAGIC_SUB,
    MAGIC_UNSUB,
    PORT_LOCAL_SCX,
    PORT_PC_DECK_STREAM,
    REPLY_FLAG_EXTERNAL_X360_SUPPRESSED,
    REPLY_FLAG_IS_PAIRED,
    REPLY_FLAG_PIN_REQUIRED,
    STRUCT_HAPTIC,
    STRUCT_REPLY,
    STRUCT_SCD0,
    STRUCT_SCD1,
    STRUCT_SCD2,
    STRUCT_SCD2_BODY,
    STRUCT_SCD3,
    STRUCT_SCD3_BODY,
    STRUCT_SCD4,
    STRUCT_SCD4_BODY,
    STRUCT_SCDH,
    STRUCT_SCDU,
    STRUCT_SCR1,
    STRUCT_SUB,
    get_device_identity,
    mask_system_buttons,
    pack_fixed_utf8,
    unpack_fixed_utf8,
)

logger = logging.getLogger("decky_net_controller.udp")

HapticCallback = Callable[[int, int, int], None]
RawHapticCallback = Callable[[bytes], None]
PairPairedCallback = Callable[[str, int, str, bytes], None]
UnpairedCallback = Callable[[str, int], None]
PairStateCallback = Callable[[Dict[str, Any]], None]


def _broadcast_targets(port: int) -> List[Tuple[str, int]]:
    targets = [("255.255.255.255", port)]
    try:
        s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        s.connect(("192.168.10.1", 80))
        local_ip = s.getsockname()[0]
        s.close()
        parts = local_ip.split(".")
        if len(parts) == 4 and parts[0] != "127":
            bcast = f"{parts[0]}.{parts[1]}.{parts[2]}.255"
            if (bcast, port) not in targets:
                targets.append((bcast, port))
    except OSError:
        pass
    return targets


def discover_pcs(port: int = PORT_PC_DECK_STREAM, timeout_sec: float = 0.85) -> List[Dict[str, Any]]:
    """Broadcast SCD0 discovery and collect SCD1 replies from SteamControllerXInput PCs."""
    dev_id, dev_name = get_device_identity()
    nonce = int.from_bytes(os.urandom(4), "little")
    pkt = STRUCT_SCD0.pack(
        MAGIC_DECK_DISCOVER,
        nonce,
        dev_id,
        pack_fixed_utf8(dev_name, 32),
    )

    found: Dict[str, Dict[str, Any]] = {}
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    try:
        sock.setsockopt(socket.SOL_SOCKET, socket.SO_BROADCAST, 1)
        sock.settimeout(0.15)
        for target in _broadcast_targets(port):
            try:
                sock.sendto(pkt, target)
            except OSError:
                continue

        deadline = time.monotonic() + timeout_sec
        while time.monotonic() < deadline:
            try:
                data, addr = sock.recvfrom(128)
            except socket.timeout:
                continue
            except OSError:
                break
            if len(data) < STRUCT_SCD1.size:
                continue
            magic, r_nonce, v_plugged, v_serial, r_flags, proto_ver, host_raw = STRUCT_SCD1.unpack_from(data, 0)
            if magic != MAGIC_DECK_DISCOVER_REPLY or r_nonce != nonce:
                continue
            ip = addr[0]
            found[ip] = {
                "ip": ip,
                "port": port,
                "hostname": unpack_fixed_utf8(host_raw) or ip,
                "vigem_plugged": bool(v_plugged),
                "vigem_serial": int(v_serial),
                "pin_required": bool(r_flags & REPLY_FLAG_PIN_REQUIRED),
                "is_paired": bool(r_flags & REPLY_FLAG_IS_PAIRED),
                "external_x360_suppressed": bool(r_flags & REPLY_FLAG_EXTERNAL_X360_SUPPRESSED),
                "protocol_ver": int(proto_ver),
            }
    finally:
        sock.close()
    return sorted(found.values(), key=lambda x: x["hostname"].lower())


class UdpBridge:
    """Handles authenticated remote Deck->PC streaming (:41957), PIN pairing, and local SCX (:41955)."""

    def __init__(
        self,
        on_haptic: Optional[HapticCallback] = None,
        on_raw_haptic: Optional[RawHapticCallback] = None,
        on_paired: Optional[PairPairedCallback] = None,
        on_unpaired_by_pc: Optional[UnpairedCallback] = None,
        on_pair_update: Optional[PairStateCallback] = None,
    ) -> None:
        self._on_haptic = on_haptic
        self._on_raw_haptic = on_raw_haptic
        self._on_paired = on_paired
        self._on_unpaired_by_pc = on_unpaired_by_pc
        self._on_pair_update = on_pair_update
        self.device_id, self.device_name = get_device_identity()

        # Remote PC streamer state
        self._pc_sock: Optional[socket.socket] = None
        self._pc_active: bool = False
        self._pc_host: str = ""
        self._pc_port: int = PORT_PC_DECK_STREAM
        self._pc_pair_key: Optional[bytes] = None
        self._frame_seq32: int = (int(time.time()) << 8) & 0x7FFFFFFF
        self._last_pc_tx: float = 0.0
        self._last_pc_ping: float = 0.0
        self._last_pc_reply: float = 0.0
        self._pc_nonce: int = 0

        # Active first-time pairing session
        self._pairing: Optional[DeckPairingSession] = None

        # Live status reported to Decky QAM
        self.pc_connected: bool = False
        self.pc_hostname: str = ""
        self.pc_vigem_plugged: bool = False
        self.pc_vigem_serial: int = 0
        self.pc_external_x360_suppressed: bool = False
        self.pc_pin_required: bool = True
        self.pc_is_paired: bool = False
        self.needs_pairing: bool = False
        self.external_flag_sent: bool = False
        self.auto_forwarding_active: bool = False
        self.tx_pps: int = 0
        self._tx_window_cnt: int = 0
        self._tx_window_t: float = time.monotonic()

        # Optional local/LAN SCX server (:41955)
        self._scx_sock: Optional[socket.socket] = None
        self._scx_bind_ip: str = ""
        self._scx_sub_ep: Optional[Tuple[str, int]] = None
        self._scx_sub_last: float = 0.0
        self._scx_last_echo: int = 0

    def _ensure_pc_sock(self) -> Optional[socket.socket]:
        if self._pc_sock is None:
            try:
                s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
                s.setblocking(False)
                self._pc_sock = s
            except OSError as exc:
                logger.error("Failed to create PC UDP socket: %s", exc)
                return None
        return self._pc_sock

    def start_pairing(self, host: str, port: int) -> Dict[str, Any]:
        h = (host or "").strip()
        self._pairing = DeckPairingSession(h, port, self.device_id, self.device_name)
        self._pc_host = h
        self._pc_port = int(port)
        self.needs_pairing = True
        st = self._pairing.to_status_dict()
        # Fire first SCDP immediately
        sock = self._ensure_pc_sock()
        if sock is not None and h:
            try:
                sock.sendto(self._pairing.build_scdp(), (h, int(port)))
                self._pairing.last_tx = time.monotonic()
            except OSError as exc:
                self._pairing.message = f"Send failed: {exc}"
                st = self._pairing.to_status_dict()
        return st

    def cancel_pairing(self) -> Dict[str, Any]:
        if self._pairing is not None:
            self._pairing.state = "cancelled"
            self._pairing.message = "Cancelled."
            self._pairing = None
        return self.get_pairing_status()

    def get_pairing_status(self) -> Dict[str, Any]:
        if self._pairing is None:
            return {
                "state": "idle",
                "host": self._pc_host,
                "port": self._pc_port,
                "pin": "",
                "attempts_remaining": 3,
                "seconds_left": 0,
                "pc_hostname": self.pc_hostname,
                "message": "",
            }
        self._pairing.is_expired()
        return self._pairing.to_status_dict()

    def stop_pc_stream(self) -> None:
        if self._pc_sock is not None and self._pc_active and self._pc_host and self._pc_pair_key:
            try:
                self._frame_seq32 = (self._frame_seq32 + 1) & 0xFFFFFFFF
                body = STRUCT_SCD4_BODY.pack(MAGIC_DECK_BYE, self.device_id, self._frame_seq32)
                tag = compute_mac64(self._pc_pair_key, body)
                bye = STRUCT_SCD4.pack(MAGIC_DECK_BYE, self.device_id, self._frame_seq32, tag)
                self._pc_sock.sendto(bye, (self._pc_host, self._pc_port))
            except OSError:
                pass
        self._pc_active = False
        self.pc_connected = False
        self.pc_vigem_plugged = False
        self.pc_vigem_serial = 0
        self.pc_external_x360_suppressed = False
        self.external_flag_sent = False
        self.auto_forwarding_active = False
        self.tx_pps = 0

    def _sync_local_scx(self, enabled: bool, expose_lan: bool) -> None:
        desired_ip = "0.0.0.0" if expose_lan else "127.0.0.1"
        if not enabled:
            if self._scx_sock is not None:
                try:
                    self._scx_sock.close()
                except OSError:
                    pass
                self._scx_sock = None
                self._scx_bind_ip = ""
                self._scx_sub_ep = None
            return
        if self._scx_sock is not None and self._scx_bind_ip == desired_ip:
            return
        if self._scx_sock is not None:
            try:
                self._scx_sock.close()
            except OSError:
                pass
            self._scx_sock = None
        try:
            s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
            s.setblocking(False)
            s.bind((desired_ip, PORT_LOCAL_SCX))
            self._scx_sock = s
            self._scx_bind_ip = desired_ip
            self._scx_sub_ep = None
            logger.info("Local SCX UDP server bound to %s:%d", desired_ip, PORT_LOCAL_SCX)
        except OSError as exc:
            logger.warning("Could not bind local SCX UDP %s:%d: %s", desired_ip, PORT_LOCAL_SCX, exc)
            self._scx_sock = None
            self._scx_bind_ip = ""

    def _poll_pc_rx(self, now: float) -> None:
        if self._pc_sock is None:
            return
        for _ in range(16):
            try:
                data, addr = self._pc_sock.recvfrom(512)
            except BlockingIOError:
                break
            except OSError:
                break
            if len(data) < 4:
                continue
            magic = int.from_bytes(data[:4], "little")
            if magic == MAGIC_DECK_DISCOVER_REPLY and len(data) >= STRUCT_SCD1.size:
                _, r_nonce, v_plug, v_ser, r_flags, _, host_raw = STRUCT_SCD1.unpack_from(data, 0)
                if r_nonce == self._pc_nonce or r_nonce == 0:
                    self._last_pc_reply = now
                    self.pc_connected = True
                    self.pc_hostname = unpack_fixed_utf8(host_raw) or self._pc_host
                    self.pc_vigem_plugged = bool(v_plug)
                    self.pc_vigem_serial = int(v_ser)
                    self.pc_pin_required = bool(r_flags & REPLY_FLAG_PIN_REQUIRED)
                    self.pc_is_paired = bool(r_flags & REPLY_FLAG_IS_PAIRED)
                    self.pc_external_x360_suppressed = bool(r_flags & REPLY_FLAG_EXTERNAL_X360_SUPPRESSED)
            elif magic == MAGIC_DECK_PAIR_ACCEPT and self._pairing is not None:
                ok, pair_key, reply_pkt, pc_hostname = self._pairing.handle_scda(data)
                if reply_pkt is not None:
                    try:
                        self._pc_sock.sendto(reply_pkt, (self._pairing.host, self._pairing.port))
                    except OSError:
                        pass
                if ok and pair_key is not None:
                    self._pc_pair_key = pair_key
                    self.pc_is_paired = True
                    self.needs_pairing = False
                    self.pc_hostname = pc_hostname
                    if self._on_paired is not None:
                        self._on_paired(self._pairing.host, self._pairing.port, pc_hostname, pair_key)
                if self._on_pair_update is not None:
                    self._on_pair_update(self._pairing.to_status_dict())
            elif magic == MAGIC_DECK_UNPAIRED and len(data) >= STRUCT_SCDU.size:
                _, dev_id, reason = STRUCT_SCDU.unpack_from(data, 0)
                if dev_id == self.device_id:
                    logger.info("PC rejected stream (SCDU reason=%d) — re-pairing required", reason)
                    self._pc_pair_key = None
                    self.pc_is_paired = False
                    self.needs_pairing = True
                    self.pc_vigem_plugged = False
                    self.pc_vigem_serial = 0
                    if self._on_unpaired_by_pc is not None:
                        self._on_unpaired_by_pc(addr[0] or self._pc_host, reason)
            elif magic == MAGIC_HAPTIC and len(data) >= STRUCT_HAPTIC.size:
                if self._on_haptic is not None:
                    _, side, cmd, gain_db, _ = STRUCT_HAPTIC.unpack_from(data, 0)
                    self._on_haptic(side, cmd, gain_db)
            elif magic == MAGIC_DECK_HAPTIC_RAW and len(data) >= STRUCT_SCDH.size:
                if self._on_raw_haptic is not None:
                    _, raw64 = STRUCT_SCDH.unpack_from(data, 0)
                    if len(raw64) == 64 and raw64[0] in (0x8F, 0xEA, 0xEB):
                        self._on_raw_haptic(raw64)

    def _poll_scx_rx(self, now: float, hid_connected: bool) -> None:
        if self._scx_sock is None:
            return
        flags = FLAG_HID_CONNECTED if hid_connected else 0
        for _ in range(16):
            try:
                data, addr = self._scx_sock.recvfrom(128)
            except BlockingIOError:
                break
            except OSError:
                break
            if len(data) < 4:
                continue
            magic = int.from_bytes(data[:4], "little")
            if magic == MAGIC_PING and len(data) == 4:
                try:
                    self._scx_sock.sendto(STRUCT_REPLY.pack(MAGIC_REPLY, 1, flags, 0, 0), addr)
                except OSError:
                    pass
            elif magic == MAGIC_SUB and len(data) >= STRUCT_SUB.size:
                _, _sub_flags, _res, _mode, seq, _pad = STRUCT_SUB.unpack_from(data, 0)
                self._scx_sub_ep = addr
                self._scx_sub_last = now
                self._scx_last_echo = seq
            elif magic == MAGIC_UNSUB:
                if self._scx_sub_ep == addr:
                    self._scx_sub_ep = None
            elif magic == MAGIC_HAPTIC and len(data) >= STRUCT_HAPTIC.size:
                if self._on_haptic is not None:
                    _, side, cmd, gain_db, _ = STRUCT_HAPTIC.unpack_from(data, 0)
                    self._on_haptic(side, cmd, gain_db)
            elif magic == MAGIC_DECK_HAPTIC_RAW and len(data) >= STRUCT_SCDH.size:
                if self._on_raw_haptic is not None:
                    _, raw64 = STRUCT_SCDH.unpack_from(data, 0)
                    if len(raw64) == 64 and raw64[0] in (0x8F, 0xEA, 0xEB):
                        self._on_raw_haptic(raw64)

    def tick(
        self,
        st: Optional[DeckState],
        settings: Dict[str, Any],
        pair_key: Optional[bytes],
        streamer_active: bool,
        hid_connected: bool,
    ) -> None:
        now = time.monotonic()

        # 1. Local/LAN SCX server (:41955)
        self._sync_local_scx(
            bool(settings.get("local_udp_enabled", False)),
            bool(settings.get("expose_local_udp_lan", False)),
        )
        self._poll_scx_rx(now, hid_connected)

        send_steam = bool(settings.get("stream_steam_button", False))
        send_qam = bool(settings.get("stream_qam_button", False))
        expose_lan = bool(settings.get("expose_local_udp_lan", False))

        if (
            st is not None
            and self._scx_sock is not None
            and self._scx_sub_ep is not None
            and (now - self._scx_sub_last) <= 2.5
        ):
            scx_btns = mask_system_buttons(st.buttons, send_steam, send_qam) if expose_lan else st.buttons
            pkt = STRUCT_SCR1.pack(
                MAGIC_PUSH,
                FLAG_HID_CONNECTED | FLAG_HAS_STATE_DATA,
                st.report_id & 0xFF,
                st.seq_u32 & 0xFF,
                st.battery_pct & 0xFF,
                scx_btns & 0xFFFFFFFF,
                st.trig_l,
                st.trig_r,
                st.lsx,
                st.lsy,
                st.rsx,
                st.rsy,
                st.lpx,
                st.lpy,
                st.lpp,
                st.rpx,
                st.rpy,
                st.rpp,
                (st.seq_u32 * 4000) & 0xFFFFFFFF,
                st.ax,
                st.ay,
                st.az,
                st.gx,
                st.gy,
                st.gz,
                self._scx_last_echo & 0xFFFF,
            )
            try:
                self._scx_sock.sendto(pkt, self._scx_sub_ep)
            except OSError:
                pass

        # 2. Active first-time PIN pairing pump (runs even before stream_to_pc_enabled)
        if self._pairing is not None and not self._pairing.is_expired():
            if self._pairing.state in ("waiting_pin", "wrong_pin"):
                sock = self._ensure_pc_sock()
                if sock is not None:
                    if (now - self._pairing.last_tx) >= 1.0:
                        self._pairing.last_tx = now
                        try:
                            sock.sendto(self._pairing.build_scdp(), (self._pairing.host, self._pairing.port))
                        except OSError:
                            pass
                    self._poll_pc_rx(now)

        # 3. Authenticated remote Deck -> PC streamer (:41957)
        pc_host = str(settings.get("pc_host", "")).strip()
        pc_port = int(settings.get("pc_port", PORT_PC_DECK_STREAM))
        manual_stream = bool(settings.get("stream_to_pc_enabled", False))
        auto_stream = bool(settings.get("auto_stream_with_moonlight", True)) and streamer_active
        want_stream = bool(pc_host) and (manual_stream or auto_stream)

        if not want_stream:
            if self._pc_active:
                self.stop_pc_stream()
            return

        if pc_host != self._pc_host or pc_port != self._pc_port:
            self._pc_host = pc_host
            self._pc_port = pc_port
            self.pc_connected = False
            self.pc_hostname = ""
            self._last_pc_ping = 0.0

        self._pc_pair_key = pair_key
        if not pair_key:
            self.needs_pairing = True
            self.pc_is_paired = False
            self._pc_active = False
            self.auto_forwarding_active = False
            self.tx_pps = 0
            return

        self.needs_pairing = False
        self._pc_active = True
        self.auto_forwarding_active = bool(auto_stream and not manual_stream)

        sock = self._ensure_pc_sock()
        if sock is None:
            return
        self._poll_pc_rx(now)

        # Periodic SCD0 keepalive/hello to get live PC ViGEm slot + suppression status
        if (now - self._last_pc_ping) >= 1.5:
            self._last_pc_ping = now
            self._pc_nonce = (self._pc_nonce + 1) & 0xFFFFFFFF
            hello = STRUCT_SCD0.pack(
                MAGIC_DECK_DISCOVER,
                self._pc_nonce,
                self.device_id,
                pack_fixed_utf8(self.device_name, 32),
            )
            try:
                sock.sendto(hello, (self._pc_host, self._pc_port))
            except OSError:
                pass

        if self.pc_connected and (now - self._last_pc_reply) > 4.5:
            self.pc_connected = False
            self.pc_vigem_plugged = False
            self.pc_vigem_serial = 0

        # Stream rate limiter (125 Hz or 250 Hz)
        target_hz = 125 if int(settings.get("stream_hz", 250)) <= 160 else 250
        min_dt = 1.0 / target_hz
        if st is not None and (now - self._last_pc_tx) >= min_dt:
            self._last_pc_tx = now
            # Manual Connect toggle (stream_to_pc_enabled=True) => Full Controller Emulation (suppress_x360=False).
            # Automatic background forwarding (stream_to_pc_enabled=False, streamer_active=True) => UDP-Only extras (suppress_x360=True).
            suppress_x360 = not manual_stream
            self.external_flag_sent = suppress_x360

            flags = FLAG_HID_CONNECTED | FLAG_HAS_STATE_DATA
            if suppress_x360:
                flags |= FLAG_EXTERNAL_XINPUT_ACTIVE

            out_btns = mask_system_buttons(st.buttons, send_steam, send_qam)
            self._frame_seq32 = (self._frame_seq32 + 1) & 0xFFFFFFFF
            if st.raw_report and len(st.raw_report) == 64:
                raw_copy = bytearray(st.raw_report)
                if not send_steam:
                    raw_copy[9] &= ~0x20
                if not send_qam:
                    raw_copy[14] &= ~0x04
                body = STRUCT_SCD3_BODY.pack(
                    MAGIC_DECK_FRAME_RAW,
                    flags,
                    st.report_id & 0xFF,
                    st.seq_u32 & 0xFF,
                    st.battery_pct & 0xFF,
                    out_btns & 0xFFFFFFFF,
                    st.trig_l,
                    st.trig_r,
                    st.lsx,
                    st.lsy,
                    st.rsx,
                    st.rsy,
                    st.lpx,
                    st.lpy,
                    st.lpp,
                    st.rpx,
                    st.rpy,
                    st.rpp,
                    (st.seq_u32 * 4000) & 0xFFFFFFFF,
                    st.ax,
                    st.ay,
                    st.az,
                    st.gx,
                    st.gy,
                    st.gz,
                    bytes(raw_copy),
                    self._frame_seq32,
                    self.device_id & 0xFFFFFFFF,
                )
            else:
                body = STRUCT_SCD2_BODY.pack(
                    MAGIC_DECK_FRAME,
                    flags,
                    st.report_id & 0xFF,
                    st.seq_u32 & 0xFF,
                    st.battery_pct & 0xFF,
                    out_btns & 0xFFFFFFFF,
                    st.trig_l,
                    st.trig_r,
                    st.lsx,
                    st.lsy,
                    st.rsx,
                    st.rsy,
                    st.lpx,
                    st.lpy,
                    st.lpp,
                    st.rpx,
                    st.rpy,
                    st.rpp,
                    (st.seq_u32 * 4000) & 0xFFFFFFFF,
                    st.ax,
                    st.ay,
                    st.az,
                    st.gx,
                    st.gy,
                    st.gz,
                    self._frame_seq32,
                    self.device_id & 0xFFFFFFFF,
                )
            tag = compute_mac64(pair_key, body)
            frame = body + tag.to_bytes(8, "little")
            try:
                sock.sendto(frame, (self._pc_host, self._pc_port))
                self._tx_window_cnt += 1
            except OSError:
                pass

        if (now - self._tx_window_t) >= 1.0:
            self.tx_pps = int(round(self._tx_window_cnt / (now - self._tx_window_t)))
            self._tx_window_cnt = 0
            self._tx_window_t = now

    def close(self) -> None:
        self.stop_pc_stream()
        if self._pc_sock is not None:
            try:
                self._pc_sock.close()
            except OSError:
                pass
            self._pc_sock = None
        self._sync_local_scx(False, False)


def is_exit_capture_chord(raw_buttons: int) -> bool:
    """Evaluate STEAM + ••• exit chord BEFORE system-button masking."""
    return (raw_buttons & (BTN_STEAM | BTN_QAM)) == (BTN_STEAM | BTN_QAM)
