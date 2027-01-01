"""Persistent JSON configuration, saved paired PC hosts, & per-game profiles."""

from __future__ import annotations

import copy
import json
import logging
import os
import time
from typing import Any, Dict, List, Optional

logger = logging.getLogger("decky_net_controller.settings")

DEFAULT_PROFILE: Dict[str, Any] = {
    "left_pad_mode": "HoldRelative",    # Off | HoldRelative | HoldAbsolute | SpringCenter | ClickGrid3x3 | TouchGrid3x3
    "right_pad_mode": "Off",
    "left_pad_sensitivity": 1.0,
    "right_pad_sensitivity": 1.0,
    "invert_lx": False,
    "invert_ly": False,
    "invert_rx": False,
    "invert_ry": False,
    "pad_click_centers_relative": True,
    "pressure_axes_enabled": True,      # Ry = Left Pad pressure, Rz = Right Pad pressure
    "aux_axes_mode": "Off",             # Off | GyroPitchRoll | GyroPitchYaw | TriggersLR
    "gyro_sensitivity": 1.0,
    "back_grips_enabled": True,         # L4/L5/R4/R5 -> Buttons 1..4
    "pad_buttons_enabled": True,        # LP/RP clicks & touches -> Buttons 5..8
    "force_detents_enabled": True,      # LP/RP soft & hard press -> Buttons 9..12
    "force_soft_threshold": 0.25,
    "force_hard_threshold": 0.72,
    "extra_buttons_enabled": False,     # D-pad / stick touches / trigger clicks -> Buttons 31..40
    "shift_grip": "None",               # None | L5 | R5 | L4 | R4 (shifts buttons 1..24 -> 41..64)
}

DEFAULT_SETTINGS: Dict[str, Any] = {
    # Local SteamOS extra joystick (/dev/uhid)
    "local_aux_enabled": True,
    "only_plug_in_game": True,
    "force_plug_test": False,
    "enable_haptics": True,
    "use_per_game_profile": True,
    # PC Link (SteamControllerXInput UDP :41957)
    "stream_to_pc_enabled": False,
    "auto_stream_with_moonlight": True,
    "pc_host": "",
    "draft_pc_host": "",
    "pc_port": 41957,
    "stream_hz": 250,
    "pc_xinput_mode": "auto",           # auto | udp_only | always_x360
    "stream_steam_button": False,       # Default OFF: keep STEAM button local
    "stream_qam_button": False,         # Default OFF: keep QAM (•••) button local
    # Local Deck UDP server (:41955)
    "local_udp_enabled": False,
    "expose_local_udp_lan": False,
}

VALID_PAD_MODES = {
    "Off",
    "HoldRelative",
    "HoldAbsolute",
    "SpringCenter",
    "ClickGrid3x3",
    "TouchGrid3x3",
}
VALID_AUX_MODES = {"Off", "GyroPitchRoll", "GyroPitchYaw", "TriggersLR"}
VALID_SHIFT_GRIPS = {"None", "L4", "L5", "R4", "R5"}
VALID_XINPUT_MODES = {"auto", "udp_only", "always_x360"}


def _clamp_float(val: Any, lo: float, hi: float, fallback: float) -> float:
    try:
        f = float(val)
    except (TypeError, ValueError):
        return fallback
    return max(lo, min(hi, f))


def _sanitize_profile(raw: Dict[str, Any]) -> Dict[str, Any]:
    p = copy.deepcopy(DEFAULT_PROFILE)
    if not isinstance(raw, dict):
        return p
    if raw.get("left_pad_mode") in VALID_PAD_MODES:
        p["left_pad_mode"] = raw["left_pad_mode"]
    if raw.get("right_pad_mode") in VALID_PAD_MODES:
        p["right_pad_mode"] = raw["right_pad_mode"]
    p["left_pad_sensitivity"] = _clamp_float(raw.get("left_pad_sensitivity"), 0.1, 4.0, 1.0)
    p["right_pad_sensitivity"] = _clamp_float(raw.get("right_pad_sensitivity"), 0.1, 4.0, 1.0)
    for k in (
        "invert_lx",
        "invert_ly",
        "invert_rx",
        "invert_ry",
        "pad_click_centers_relative",
        "pressure_axes_enabled",
        "back_grips_enabled",
        "pad_buttons_enabled",
        "force_detents_enabled",
        "extra_buttons_enabled",
    ):
        if k in raw:
            p[k] = bool(raw[k])
    if raw.get("aux_axes_mode") in VALID_AUX_MODES:
        p["aux_axes_mode"] = raw["aux_axes_mode"]
    p["gyro_sensitivity"] = _clamp_float(raw.get("gyro_sensitivity"), 0.1, 4.0, 1.0)
    p["force_soft_threshold"] = _clamp_float(raw.get("force_soft_threshold"), 0.05, 0.85, 0.25)
    p["force_hard_threshold"] = _clamp_float(raw.get("force_hard_threshold"), 0.15, 0.99, 0.72)
    if p["force_hard_threshold"] <= p["force_soft_threshold"] + 0.05:
        p["force_hard_threshold"] = min(0.99, p["force_soft_threshold"] + 0.1)
    if raw.get("shift_grip") in VALID_SHIFT_GRIPS:
        p["shift_grip"] = raw["shift_grip"]
    return p


class SettingsStore:
    def __init__(self, settings_dir: str) -> None:
        self._dir = settings_dir
        self._path = os.path.join(settings_dir, "config.json")
        self.settings: Dict[str, Any] = copy.deepcopy(DEFAULT_SETTINGS)
        self.profiles: Dict[str, Dict[str, Any]] = {"default": copy.deepcopy(DEFAULT_PROFILE)}
        # key = host.lower() -> {host, port, hostname, pair_key_hex, paired_at}
        self.saved_hosts: Dict[str, Dict[str, Any]] = {}
        self.load()

    def load(self) -> None:
        if not os.path.exists(self._path):
            for legacy in (
                "/home/deck/homebrew/settings/deck-flight-aux/config.json",
                "/home/deck/homebrew/settings/Deck Flight Aux/config.json",
            ):
                if legacy != self._path and os.path.exists(legacy):
                    try:
                        os.makedirs(self._dir, exist_ok=True)
                        with open(legacy, "r", encoding="utf-8") as src_fh:
                            legacy_txt = src_fh.read()
                        with open(self._path, "w", encoding="utf-8") as dst_fh:
                            dst_fh.write(legacy_txt)
                        logger.info("Migrated legacy settings from %s to %s", legacy, self._path)
                        break
                    except OSError as exc:
                        logger.warning("Failed to migrate legacy settings from %s: %s", legacy, exc)
        try:
            with open(self._path, "r", encoding="utf-8") as fh:
                data = json.load(fh)
        except OSError:
            return
        except (ValueError, TypeError) as exc:
            logger.warning("Failed to parse %s: %s", self._path, exc)
            return

        if isinstance(data, dict):
            self.apply_settings(data.get("settings", {}), save=False)
            if not self.settings.get("draft_pc_host") and self.settings.get("pc_host"):
                self.settings["draft_pc_host"] = self.settings["pc_host"]
            raw_profiles = data.get("profiles", {})
            if isinstance(raw_profiles, dict):
                self.profiles = {}
                for k, v in raw_profiles.items():
                    if isinstance(k, str) and k:
                        self.profiles[k] = _sanitize_profile(v)
                if "default" not in self.profiles:
                    self.profiles["default"] = copy.deepcopy(DEFAULT_PROFILE)
            raw_hosts = data.get("saved_hosts", {})
            if isinstance(raw_hosts, dict):
                self.saved_hosts = {}
                for k, v in raw_hosts.items():
                    if not isinstance(k, str) or not isinstance(v, dict):
                        continue
                    host = str(v.get("host", k)).strip()
                    if not host:
                        continue
                    key_hex = str(v.get("pair_key_hex", "")).strip().lower()
                    if len(key_hex) != 64:
                        key_hex = ""
                    self.saved_hosts[host.lower()] = {
                        "host": host,
                        "port": int(v.get("port", 41957)) if str(v.get("port", "")).isdigit() else 41957,
                        "hostname": str(v.get("hostname", "")).strip(),
                        "pair_key_hex": key_hex,
                        "paired_at": int(v.get("paired_at", 0) or 0),
                    }

    def save(self) -> None:
        try:
            os.makedirs(self._dir, exist_ok=True)
            tmp = self._path + ".tmp"
            payload = {
                "settings": self.settings,
                "profiles": self.profiles,
                "saved_hosts": self.saved_hosts,
            }
            with open(tmp, "w", encoding="utf-8") as fh:
                json.dump(payload, fh, indent=2)
            os.replace(tmp, self._path)
        except OSError as exc:
            logger.error("Failed to save %s: %s", self._path, exc)

    def apply_settings(self, patch: Dict[str, Any], save: bool = True) -> Dict[str, Any]:
        if not isinstance(patch, dict):
            return copy.deepcopy(self.settings)
        s = self.settings
        for k in (
            "local_aux_enabled",
            "only_plug_in_game",
            "force_plug_test",
            "enable_haptics",
            "use_per_game_profile",
            "stream_to_pc_enabled",
            "auto_stream_with_moonlight",
            "stream_steam_button",
            "stream_qam_button",
            "local_udp_enabled",
            "expose_local_udp_lan",
        ):
            if k in patch:
                s[k] = bool(patch[k])
        if "draft_pc_host" in patch and isinstance(patch["draft_pc_host"], str):
            s["draft_pc_host"] = patch["draft_pc_host"].strip()
        if "pc_host" in patch and isinstance(patch["pc_host"], str):
            s["pc_host"] = patch["pc_host"].strip()
            if "draft_pc_host" not in patch and s["pc_host"]:
                s["draft_pc_host"] = s["pc_host"]
        if "pc_port" in patch:
            try:
                p = int(patch["pc_port"])
                if 1024 <= p <= 65535:
                    s["pc_port"] = p
            except (TypeError, ValueError):
                pass
        if "stream_hz" in patch:
            try:
                hz = int(patch["stream_hz"])
                s["stream_hz"] = 125 if hz <= 160 else 250
            except (TypeError, ValueError):
                pass
        if patch.get("pc_xinput_mode") in VALID_XINPUT_MODES:
            s["pc_xinput_mode"] = patch["pc_xinput_mode"]
        if save:
            self.save()
        return copy.deepcopy(s)

    # ---- Saved Host / Pairing Key Management ----
    def get_host_pair_key(self, host: str) -> Optional[bytes]:
        entry = self.saved_hosts.get((host or "").strip().lower())
        if not entry:
            return None
        hx = entry.get("pair_key_hex", "")
        if len(hx) != 64:
            return None
        try:
            return bytes.fromhex(hx)
        except ValueError:
            return None

    def set_paired_host(self, host: str, port: int, hostname: str, pair_key: bytes) -> None:
        h = (host or "").strip()
        if not h or len(pair_key) != 32:
            return
        self.saved_hosts[h.lower()] = {
            "host": h,
            "port": int(port),
            "hostname": (hostname or h).strip(),
            "pair_key_hex": pair_key.hex(),
            "paired_at": int(time.time()),
        }
        self.save()

    def clear_host_pair_key(self, host: str) -> None:
        k = (host or "").strip().lower()
        if k in self.saved_hosts and self.saved_hosts[k].get("pair_key_hex"):
            self.saved_hosts[k]["pair_key_hex"] = ""
            self.save()

    def forget_host(self, host: str) -> None:
        k = (host or "").strip().lower()
        if k in self.saved_hosts:
            del self.saved_hosts[k]
            self.save()

    def list_public_hosts(self) -> List[Dict[str, Any]]:
        out: List[Dict[str, Any]] = []
        for entry in sorted(self.saved_hosts.values(), key=lambda x: (x.get("hostname") or x["host"]).lower()):
            out.append({
                "host": entry["host"],
                "port": int(entry.get("port", 41957)),
                "hostname": entry.get("hostname") or entry["host"],
                "paired": len(entry.get("pair_key_hex", "")) == 64,
                "paired_at": int(entry.get("paired_at", 0) or 0),
            })
        return out

    # ---- Per-Game Profile Management ----
    def get_profile_key(self, app_id: str) -> str:
        if self.settings.get("use_per_game_profile") and app_id and app_id in self.profiles:
            return app_id
        return "default"

    def get_profile(self, app_id: str) -> Dict[str, Any]:
        return copy.deepcopy(self.profiles.get(self.get_profile_key(app_id), self.profiles["default"]))

    def update_profile(self, app_id: str, patch: Dict[str, Any]) -> Dict[str, Any]:
        key = app_id if (app_id and self.settings.get("use_per_game_profile")) else "default"
        base = self.profiles.get(key) or self.profiles.get("default") or DEFAULT_PROFILE
        merged = copy.deepcopy(base)
        if isinstance(patch, dict):
            merged.update(patch)
        sanitized = _sanitize_profile(merged)
        self.profiles[key] = sanitized
        self.save()
        return copy.deepcopy(sanitized)

    def reset_profile(self, app_id: str) -> Dict[str, Any]:
        if app_id and app_id != "default" and app_id in self.profiles:
            del self.profiles[app_id]
        else:
            self.profiles["default"] = copy.deepcopy(DEFAULT_PROFILE)
        self.save()
        return self.get_profile(app_id)
