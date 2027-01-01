"""Detect active game-streaming clients on SteamOS (Moonlight / Artemis / Steam Link).

Used to automatically suppress duplicate ViGEm Xbox 360 creation on the Windows PC
when Apollo/Sunshine/Steam Remote Play is already providing an Xbox 360 gamepad.
"""

from __future__ import annotations

import os
import time

# Lowercase substring patterns mapped to friendly labels
_STREAMER_PATTERNS: tuple[tuple[str, str], ...] = (
    ("artemis", "Artemis"),
    ("moonlight-qt", "Moonlight"),
    ("moonlight", "Moonlight"),
    ("vibemis", "Vibemis"),
    ("streaming_client", "Steam Remote Play"),
    ("steamlink", "Steam Link"),
)


def scan_streamers() -> tuple[bool, str]:
    """Scan /proc once and return (active, friendly_name)."""
    proc_dir = "/proc"
    try:
        entries = os.listdir(proc_dir)
    except OSError:
        return False, ""

    for entry in entries:
        if not entry.isdigit():
            continue
        base = os.path.join(proc_dir, entry)
        comm = ""
        try:
            with open(os.path.join(base, "comm"), "r", encoding="utf-8", errors="ignore") as fh:
                comm = fh.read().strip().lower()
        except OSError:
            continue

        # Fast path on comm
        for pat, label in _STREAMER_PATTERNS:
            if pat in comm:
                return True, label

        # Check cmdline only for flatpak/wrapper processes likely launching a streamer
        if comm in ("bwrap", "flatpak", "python", "python3", "sh", "bash", "steamwebhelper"):
            try:
                with open(os.path.join(base, "cmdline"), "rb") as fh:
                    cmd = fh.read(512).replace(b"\x00", b" ").decode("utf-8", errors="ignore").lower()
            except OSError:
                continue
            for pat, label in _STREAMER_PATTERNS:
                if pat in cmd:
                    # Exclude our own plugin or unrelated grep/editor strings
                    if (
                        "deckynetcontroller" in cmd
                        or "decky_net_controller" in cmd
                        or "deck-flight-aux" in cmd
                        or "deck_flight_aux" in cmd
                        or "streamer_detect" in cmd
                    ):
                        continue
                    return True, label
    return False, ""


class StreamerMonitor:
    """Rate-limited wrapper around scan_streamers()."""

    def __init__(self, interval_sec: float = 1.0) -> None:
        self._interval = interval_sec
        self._last_scan: float = 0.0
        self.active: bool = False
        self.name: str = ""

    def poll(self, force: bool = False) -> tuple[bool, str]:
        now = time.monotonic()
        if force or (now - self._last_scan) >= self._interval:
            self._last_scan = now
            self.active, self.name = scan_streamers()
        return self.active, self.name
