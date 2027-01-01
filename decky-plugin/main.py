"""DeckyNetController — Decky Loader plugin backend entrypoint."""

from __future__ import annotations

import asyncio
import logging
import os
import sys
import threading
import time
from typing import Any, Dict, List

_PLUGIN_DIR = os.path.dirname(os.path.abspath(__file__))
_PY_MODULES = os.path.join(_PLUGIN_DIR, "py_modules")
if _PY_MODULES not in sys.path:
    sys.path.insert(0, _PY_MODULES)

import decky  # type: ignore

from decky_net_controller.neptune_hid import NeptuneHidReader
from decky_net_controller.settings_store import SettingsStore
from decky_net_controller.streamer_detect import StreamerMonitor
from decky_net_controller.udp_bridge import UdpBridge, discover_pcs, is_exit_capture_chord
from decky_net_controller.uhid_joystick import UhidFlightJoystick

logger = logging.getLogger("decky_net_controller")


class Plugin:
    def __init__(self) -> None:
        settings_dir = getattr(decky, "DECKY_PLUGIN_SETTINGS_DIR", "/home/deck/homebrew/settings/DeckyNetController")
        self._store = SettingsStore(settings_dir)
        self._hid = NeptuneHidReader(allow_haptics=bool(self._store.settings.get("enable_haptics", True)))
        self._uhid = UhidFlightJoystick()
        self._streamers = StreamerMonitor(interval_sec=1.0)
        self._udp = UdpBridge(
            on_haptic=self._on_remote_haptic,
            on_raw_haptic=self._on_remote_raw_haptic,
            on_paired=self._on_paired,
            on_unpaired_by_pc=self._on_unpaired_by_pc,
            on_pair_update=self._emit_pair_update,
        )

        self._lock = threading.Lock()
        self._stop_event = threading.Event()
        self._worker: threading.Thread | None = None
        self._loop: asyncio.AbstractEventLoop | None = None

        self._running_app_id: str = ""
        self._running_app_name: str = ""
        self._overlay_open: bool = False
        self._capture_open: bool = False
        self._exit_chord_latched: bool = False
        self._remote_play_active: bool = False
        self._discovered_pcs: List[Dict[str, Any]] = []

        self._hid_hz: int = 0
        self._hid_win_cnt: int = 0
        self._hid_win_t: float = time.monotonic()
        self._battery_pct: int = 255

    def _on_remote_haptic(self, side: int, cmd: int, gain_db: int) -> None:
        if self._store.settings.get("enable_haptics", True):
            self._hid.send_haptic(side, cmd, gain_db)

    def _on_remote_raw_haptic(self, raw64: bytes) -> None:
        if self._store.settings.get("enable_haptics", True):
            self._hid.send_raw_haptic_feature(raw64)

    def _on_paired(self, host: str, port: int, pc_hostname: str, pair_key: bytes) -> None:
        with self._lock:
            self._store.set_paired_host(host, port, pc_hostname, pair_key)
            self._store.apply_settings({"pc_host": host, "pc_port": port, "stream_to_pc_enabled": True})
        logger.info("Paired & connected to %s (%s:%d)", pc_hostname, host, port)

    def _on_unpaired_by_pc(self, host: str, _reason: int) -> None:
        with self._lock:
            self._store.clear_host_pair_key(host)
            cur = str(self._store.settings.get("pc_host", "")).strip()
            if cur:
                self._store.clear_host_pair_key(cur)
            self._store.apply_settings({"stream_to_pc_enabled": False})
        self._emit_pair_update({
            "state": "unpaired_by_pc",
            "host": host,
            "pin": "",
            "message": "PC requires re-pairing — tap Pair & Connect.",
        })

    def _emit_event(self, event_name: str, payload: Any = None) -> None:
        loop = self._loop
        if loop is None:
            return
        try:
            if payload is None:
                asyncio.run_coroutine_threadsafe(decky.emit(event_name), loop)
            else:
                asyncio.run_coroutine_threadsafe(decky.emit(event_name, payload), loop)
        except Exception as exc:
            logger.debug("Failed to emit %s: %s", event_name, exc)

    def _emit_pair_update(self, pair_status: Dict[str, Any]) -> None:
        self._emit_event("dnc_pair_update", pair_status)

    def _run_loop(self) -> None:
        logger.info("DeckyNetController worker started")
        try:
            while not self._stop_event.is_set():
                with self._lock:
                    settings = dict(self._store.settings)
                    app_id = self._running_app_id
                    overlay_open = self._overlay_open
                    capture_open = self._capture_open
                    remote_play_active = self._remote_play_active
                    manual_connect = bool(settings.get("stream_to_pc_enabled", False))
                    profile = self._store.get_profile(app_id)
                    pair_key = self._store.get_host_pair_key(str(settings.get("pc_host", "")))

                self._hid.set_allow_haptics(bool(settings.get("enable_haptics", True)))
                proc_active, _ = self._streamers.poll()
                streamer_active = proc_active or remote_play_active

                want_uhid = bool(settings.get("local_aux_enabled", True)) and (
                    not bool(settings.get("only_plug_in_game", True))
                    or bool(app_id)
                    or bool(settings.get("force_plug_test", False))
                )
                if want_uhid and not self._uhid.is_plugged:
                    self._uhid.plug()
                elif not want_uhid and self._uhid.is_plugged:
                    self._uhid.unplug()

                st = self._hid.read_latest(timeout_sec=0.02)
                now = time.monotonic()
                if st is not None:
                    self._hid_win_cnt += 1
                    self._battery_pct = st.battery_pct

                    if manual_connect or capture_open:
                        chord = is_exit_capture_chord(st.buttons)
                        if chord and not self._exit_chord_latched:
                            self._exit_chord_latched = True
                            with self._lock:
                                self._capture_open = False
                                self._store.apply_settings({"stream_to_pc_enabled": False})
                            settings["stream_to_pc_enabled"] = False
                            manual_connect = False
                            self._udp.stop_pc_stream()
                            if bool(settings.get("enable_haptics", True)):
                                self._hid.send_haptic(2, 2, 0)
                            self._emit_event("dnc_exit_capture")
                            logger.info("Disconnected full controller mode via STEAM + QAM chord")
                        elif not chord:
                            self._exit_chord_latched = False
                    else:
                        self._exit_chord_latched = False

                    if self._uhid.is_plugged:
                        self._uhid.update(st, profile, muted=(overlay_open or capture_open or manual_connect))

                if (now - self._hid_win_t) >= 1.0:
                    self._hid_hz = int(round(self._hid_win_cnt / (now - self._hid_win_t)))
                    self._hid_win_cnt = 0
                    self._hid_win_t = now

                self._udp.tick(st, settings, pair_key, streamer_active, self._hid.is_open)
        except Exception:
            logger.exception("Unhandled error in DeckyNetController worker loop")
        finally:
            self._udp.close()
            self._uhid.unplug()
            self._hid.close()
            logger.info("DeckyNetController worker stopped")

    # ---- Decky Lifecycle ----
    async def _main(self) -> None:
        self._loop = asyncio.get_running_loop()
        self._stop_event.clear()
        self._worker = threading.Thread(target=self._run_loop, name="DeckyNetControllerWorker", daemon=True)
        self._worker.start()

    async def _unload(self) -> None:
        self._stop_event.set()
        if self._worker is not None and self._worker.is_alive():
            self._worker.join(timeout=2.0)
        self._udp.close()
        self._uhid.unplug()
        self._hid.close()

    async def _uninstall(self) -> None:
        await self._unload()

    # ---- Callable API for Decky QAM Frontend ----
    async def get_status(self) -> Dict[str, Any]:
        with self._lock:
            app_id = self._running_app_id
            app_name = self._running_app_name
            settings = dict(self._store.settings)
            profile_key = self._store.get_profile_key(app_id)
            profile = self._store.get_profile(app_id)
            saved_hosts = self._store.list_public_hosts()
            capture_open = self._capture_open
            remote_play_active = self._remote_play_active
            discovered_pcs = [
                dict(d, is_paired=(self._store.get_host_pair_key(str(d.get("ip", ""))) is not None))
                for d in self._discovered_pcs
            ]
        proc_active, proc_name = self._streamers.poll()
        streamer_active = proc_active or remote_play_active
        streamer_name = proc_name if proc_active else ("Steam Remote Play" if remote_play_active else "")
        return {
            "hid_open": self._hid.is_open,
            "hid_path": self._hid.device_path or "",
            "hid_hz": self._hid_hz,
            "battery_pct": self._battery_pct,
            "uhid_plugged": self._uhid.is_plugged,
            "uhid_error": self._uhid.last_error,
            "axes": list(self._uhid.last_axes),
            "buttons_lo": int(self._uhid.last_buttons & 0xFFFFFFFF),
            "buttons_hi": int((self._uhid.last_buttons >> 32) & 0xFFFFFFFF),
            "running_app_id": app_id,
            "running_app_name": app_name,
            "active_profile_key": profile_key,
            "streamer_active": streamer_active,
            "streamer_name": streamer_name,
            "pc_connected": self._udp.pc_connected,
            "pc_hostname": self._udp.pc_hostname,
            "pc_vigem_plugged": self._udp.pc_vigem_plugged,
            "pc_vigem_serial": self._udp.pc_vigem_serial,
            "pc_external_x360_suppressed": self._udp.pc_external_x360_suppressed or self._udp.external_flag_sent,
            "pc_pin_required": self._udp.pc_pin_required,
            "pc_is_paired": self._udp.pc_is_paired,
            "needs_pairing": self._udp.needs_pairing,
            "tx_pps": self._udp.tx_pps,
            "auto_forwarding_active": bool(self._udp.auto_forwarding_active),
            "capture_open": capture_open,
            "device_id": f"{self._udp.device_id:08X}",
            "device_name": self._udp.device_name,
            "saved_hosts": saved_hosts,
            "discovered_pcs": discovered_pcs,
            "pairing": self._udp.get_pairing_status(),
            "settings": settings,
            "profile": profile,
        }

    async def update_settings(self, patch: Dict[str, Any]) -> Dict[str, Any]:
        with self._lock:
            self._store.apply_settings(patch)
        return await self.get_status()

    async def update_profile(self, app_id: str, patch: Dict[str, Any]) -> Dict[str, Any]:
        with self._lock:
            self._store.update_profile(app_id, patch)
        return await self.get_status()

    async def reset_profile(self, app_id: str) -> Dict[str, Any]:
        with self._lock:
            self._store.reset_profile(app_id)
        return await self.get_status()

    async def set_app_state(
        self,
        app_id: str,
        app_name: str,
        overlay_open: bool,
        remote_play_active: bool = False,
    ) -> bool:
        with self._lock:
            self._running_app_id = str(app_id or "")
            self._running_app_name = str(app_name or "")
            self._overlay_open = bool(overlay_open)
            self._remote_play_active = bool(remote_play_active)
        return True

    async def set_capture_overlay_open(self, is_open: bool) -> bool:
        with self._lock:
            self._capture_open = bool(is_open)
            self._exit_chord_latched = False
        return True

    async def discover_pcs(self) -> Dict[str, Any]:
        port = int(self._store.settings.get("pc_port", 41957))
        loop = asyncio.get_running_loop()
        pcs = await loop.run_in_executor(None, discover_pcs, port, 0.9)
        with self._lock:
            pcs = [
                dict(d, is_paired=(self._store.get_host_pair_key(str(d.get("ip", ""))) is not None))
                for d in pcs
            ]
            self._discovered_pcs = list(pcs)
        return {"pcs": pcs, "status": await self.get_status()}

    async def connect_host(self, host: str, port: int = 41957) -> Dict[str, Any]:
        h = str(host or "").strip()
        p = int(port or 41957)
        if not h:
            return {"ok": False, "error": "Enter a PC IP address or hostname."}
        with self._lock:
            self._store.apply_settings({"pc_host": h, "pc_port": p})
            pair_key = self._store.get_host_pair_key(h)
            if pair_key is not None:
                self._store.apply_settings({"stream_to_pc_enabled": True})
                needs_pin = False
            else:
                self._store.apply_settings({"stream_to_pc_enabled": False})
                needs_pin = True
        if not needs_pin:
            return {"ok": True, "needs_pin": False, "status": await self.get_status()}
        pair_info = self._udp.start_pairing(h, p)
        return {"ok": True, "needs_pin": True, "pairing": pair_info, "status": await self.get_status()}

    async def disconnect_host(self) -> Dict[str, Any]:
        with self._lock:
            self._store.apply_settings({"stream_to_pc_enabled": False})
        self._udp.stop_pc_stream()
        return await self.get_status()

    async def start_pairing(self, host: str, port: int = 41957) -> Dict[str, Any]:
        h = str(host or "").strip() or str(self._store.settings.get("pc_host", "")).strip()
        p = int(port or self._store.settings.get("pc_port", 41957))
        if not h:
            return {"ok": False, "error": "Enter a PC IP address or hostname."}
        with self._lock:
            self._store.apply_settings({"pc_host": h, "pc_port": p, "stream_to_pc_enabled": False})
        pair_info = self._udp.start_pairing(h, p)
        return {"ok": True, "pairing": pair_info}

    async def cancel_pairing(self) -> Dict[str, Any]:
        return self._udp.cancel_pairing()

    async def forget_host(self, host: str) -> Dict[str, Any]:
        h = str(host or "").strip()
        with self._lock:
            self._store.forget_host(h)
            if str(self._store.settings.get("pc_host", "")).strip().lower() == h.lower():
                self._store.apply_settings({"stream_to_pc_enabled": False})
                self._udp.stop_pc_stream()
        return await self.get_status()

    async def test_haptic(self, side: int = 2) -> bool:
        return self._hid.send_haptic(int(side), 2, 0)
