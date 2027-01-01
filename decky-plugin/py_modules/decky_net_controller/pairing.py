"""RFC 3526 Group 14 (2048-bit MODP) DH + HMAC-SHA256 PIN pairing for DeckyNetController.

Matches Windows SteamControllerXInput (src/deck_pairing.cs) byte-for-byte.
"""

from __future__ import annotations

import hashlib
import hmac
import secrets
import struct
import time
from typing import Any, Dict, Optional, Tuple

from .protocol import (
    MAGIC_DECK_PAIR_ACCEPT,
    MAGIC_DECK_PAIR_CONFIRM,
    MAGIC_DECK_PAIR_REJECT,
    MAGIC_DECK_PAIR_REQ,
    STRUCT_SCDA,
    STRUCT_SCDC,
    STRUCT_SCDP,
    STRUCT_SCDR,
    pack_fixed_utf8,
    unpack_fixed_utf8,
)

# RFC 3526 Group 14 (2048-bit MODP) prime
DH_PRIME_HEX = (
    "FFFFFFFFFFFFFFFFC90FDAA22168C234C4C6628B80DC1CD1"
    "29024E088A67CC74020BBEA63B139B22514A08798E3404DD"
    "EF9519B3CD3A431B302B0A6DF25F14374FE1356D6D51C245"
    "E485B576625E7EC6F44C42E9A637ED6B0BFF5CB6F406B7ED"
    "EE386BFB5A899FA5AE9F24117C4B1FE649286651ECE45B3D"
    "C2007CB8A163BF0598DA48361C55D39A69163FA8FD24CF5F"
    "83655D23DCA3AD961C62F356208552BB9ED529077096966D"
    "670C354E4ABC9804F1746C08CA18217C32905E462E36CE3B"
    "E39E772C180E86039B2783A2EC07A28FB5C55DF06F4C52C9"
    "DE2BCBF6955817183995497CEA956AE515D2261898FA0510"
    "15728E5A8AACAA68FFFFFFFFFFFFFFFF"
)
DH_P = int(DH_PRIME_HEX, 16)
DH_G = 2
DH_BYTES = 256
PIN_TTL_SEC = 120.0
MAX_PIN_ATTEMPTS = 3


def int_to_le256(val: int) -> bytes:
    return val.to_bytes(DH_BYTES, "little")


def le256_to_int(raw: bytes) -> int:
    return int.from_bytes(raw, "little")


def derive_dh_key(session_id: bytes, shared_secret_le: bytes) -> bytes:
    return hashlib.sha256(b"SCX-DH-V1|" + session_id + shared_secret_le).digest()


def derive_pc_proof(dh_key: bytes, pin_str: str, device_id: int) -> bytes:
    msg = b"PC-PIN-PROOF|" + pin_str.encode("ascii") + struct.pack("<I", device_id & 0xFFFFFFFF)
    return hmac.new(dh_key, msg, hashlib.sha256).digest()


def derive_pair_key(dh_key: bytes, pin_str: str, device_id: int) -> bytes:
    msg = b"SCX-PAIR-KEY-V1|" + pin_str.encode("ascii") + struct.pack("<I", device_id & 0xFFFFFFFF)
    return hmac.new(dh_key, msg, hashlib.sha256).digest()


def derive_deck_confirm(pair_key: bytes, session_id: bytes) -> bytes:
    return hmac.new(pair_key, b"DECK-CONFIRM|" + session_id, hashlib.sha256).digest()


def compute_mac64(pair_key: bytes, prefix: bytes) -> int:
    digest = hmac.new(pair_key, prefix, hashlib.sha256).digest()
    return int.from_bytes(digest[:8], "little")


class DeckPairingSession:
    """Manages a single first-time PIN pairing session initiated from the Steam Deck."""

    def __init__(self, host: str, port: int, device_id: int, device_name: str) -> None:
        self.host = host.strip()
        self.port = int(port)
        self.device_id = device_id & 0xFFFFFFFF
        self.device_name = device_name
        self.state: str = "idle"  # idle | waiting_pin | wrong_pin | paired | expired | cancelled
        self.pin: str = ""
        self.session_id: bytes = b""
        self._priv: int = 0
        self._pub_le: bytes = b""
        self.created_at: float = 0.0
        self.expires_at: float = 0.0
        self.attempts_remaining: int = MAX_PIN_ATTEMPTS
        self.pc_hostname: str = ""
        self.message: str = ""
        self.last_tx: float = 0.0
        self.start()

    def start(self) -> None:
        self.pin = f"{secrets.randbelow(10000):04d}"
        self.session_id = secrets.token_bytes(16)
        self._priv = int.from_bytes(secrets.token_bytes(32), "little") | 1
        pub = pow(DH_G, self._priv, DH_P)
        self._pub_le = int_to_le256(pub)
        now = time.monotonic()
        self.created_at = now
        self.expires_at = now + PIN_TTL_SEC
        self.attempts_remaining = MAX_PIN_ATTEMPTS
        self.pc_hostname = ""
        self.state = "waiting_pin"
        self.message = "Enter this PIN in the PC system tray."
        self.last_tx = 0.0

    def is_expired(self) -> bool:
        if self.state in ("waiting_pin", "wrong_pin") and time.monotonic() >= self.expires_at:
            self.state = "expired"
            self.message = "PIN expired — tap New PIN to try again."
            return True
        return self.state == "expired"

    def build_scdp(self) -> bytes:
        return STRUCT_SCDP.pack(
            MAGIC_DECK_PAIR_REQ,
            self.session_id,
            self.device_id,
            pack_fixed_utf8(self.device_name, 32),
            self._pub_le,
        )

    def handle_scda(self, data: bytes) -> Tuple[bool, Optional[bytes], Optional[bytes], str]:
        """Process incoming SCDA challenge from PC.

        Returns (paired_ok, pair_key_or_none, reply_packet_scdc_or_scdr, pc_hostname).
        """
        if self.is_expired() or self.state not in ("waiting_pin", "wrong_pin"):
            return False, None, None, ""
        if len(data) < STRUCT_SCDA.size:
            return False, None, None, ""

        magic, sess_id, dev_id, pc_host_raw, pc_pub_le, pc_proof = STRUCT_SCDA.unpack_from(data, 0)
        if magic != MAGIC_DECK_PAIR_ACCEPT:
            return False, None, None, ""
        if not hmac.compare_digest(sess_id, self.session_id) or dev_id != self.device_id:
            return False, None, None, ""

        pc_pub = le256_to_int(pc_pub_le)
        if pc_pub <= 1 or pc_pub >= DH_P - 1:
            return False, None, None, ""

        shared_le = int_to_le256(pow(pc_pub, self._priv, DH_P))
        dh_key = derive_dh_key(self.session_id, shared_le)
        expected_proof = derive_pc_proof(dh_key, self.pin, self.device_id)
        pc_hostname = unpack_fixed_utf8(pc_host_raw) or self.host

        if not hmac.compare_digest(expected_proof, pc_proof):
            self.attempts_remaining = max(0, self.attempts_remaining - 1)
            old_sess = self.session_id
            reject_pkt = STRUCT_SCDR.pack(MAGIC_DECK_PAIR_REJECT, old_sess, self.attempts_remaining)
            if self.attempts_remaining <= 0:
                self.start()
                self.state = "wrong_pin"
                self.message = "3 wrong tries — rotated to a new PIN."
            else:
                self.state = "wrong_pin"
                self.message = f"Wrong PIN entered on PC ({self.attempts_remaining} tries left)."
            return False, None, reject_pkt, pc_hostname

        pair_key = derive_pair_key(dh_key, self.pin, self.device_id)
        confirm = derive_deck_confirm(pair_key, self.session_id)
        confirm_pkt = STRUCT_SCDC.pack(MAGIC_DECK_PAIR_CONFIRM, self.session_id, confirm)

        self.pc_hostname = pc_hostname
        self.state = "paired"
        self.message = f"Paired with {pc_hostname}!"
        return True, pair_key, confirm_pkt, pc_hostname

    def to_status_dict(self) -> Dict[str, Any]:
        rem = 0
        if self.state in ("waiting_pin", "wrong_pin"):
            rem = max(0, int(round(self.expires_at - time.monotonic())))
        return {
            "state": self.state,
            "host": self.host,
            "port": self.port,
            "pin": self.pin if self.state in ("waiting_pin", "wrong_pin") else "",
            "attempts_remaining": self.attempts_remaining,
            "seconds_left": rem,
            "pc_hostname": self.pc_hostname,
            "message": self.message,
        }
