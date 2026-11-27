"""Configuration de Jarvis.

Le fichier `config.json` est lisible et modifiable à la main. Les secrets
(mot de passe ÉduConnect, clés d'API, jetons) sont chiffrés séparément dans
`secrets.dat` avec DPAPI.
"""

from __future__ import annotations

import copy
import json
import threading
from typing import Any

from . import dpapi, paths
from .util import atomic_write_json, read_json

DEFAULTS: dict[str, Any] = {
    "version": 1,
    "first_run": True,
    "identity": {
        "first_name": "",
        "class_name": "",
        "school_name": "",
        "school_id": "",
        "ems_code": "gdest",
        "well_known": "https://sso.monbureaunumerique.fr/oidc/.well-known/openid-configuration",
        "city": "",
    },
    "ent": {"username": ""},
    "moodle": {"host": "https://"},
    "ui": {
        "orb_size": 108,
        "bottom_margin": 24,
        "offset_x": 0,
        "bubble_seconds": 8,
    },
    "voice": {
        "enabled": True,
        "tts": True,
        "rate": 0,
        "voice": "",
        "neural_voice": "fr-FR-DeniseNeural",
    },
    "wake": {
        "enabled": False,
        "threshold": 0.55,
    },
    "llm": {
        "order": ["groq", "gemini", "openrouter"],
        "temperature": 0.3,
        "max_steps": 6,
        "vision": True,
        "screen_vision": False,
        "tone": "direct",
        "daily_caps": {"groq": 900, "gemini": 250, "openrouter": 50},
    },
    "proactive": {
        "enabled": True,
        "quiet_start": "22:00",
        "quiet_end": "06:30",
        "min_gap_minutes": 90,
        "morning_from": "07:00",
        "horizon_hours": 72,
    },
    "pc": {
        "enabled": False,
        "apps": {
            "bloc-notes": "notepad.exe",
            "calculatrice": "calc.exe",
            "explorateur": "explorer.exe",
            "navigateur": "msedge.exe",
            "paramètres": "ms-settings:",
        },
    },
    "autostart": False,
}

SECRET_NAMES = (
    "educonnect_password",
    "groq_api_key",
    "gemini_api_key",
    "openrouter_api_key",
    "ent_tokens",
    "moodle_cookies",
)


def _merge(base: dict[str, Any], override: dict[str, Any]) -> dict[str, Any]:
    out = copy.deepcopy(base)
    for key, value in (override or {}).items():
        if isinstance(value, dict) and isinstance(out.get(key), dict):
            out[key] = _merge(out[key], value)
        else:
            out[key] = value
    return out


class Config:
    """Accès thread-safe à la configuration et aux secrets."""

    def __init__(self) -> None:
        paths.ensure_dirs()
        self._lock = threading.RLock()
        stored = read_json(paths.CONFIG_PATH, {}) or {}
        self.data = _merge(DEFAULTS, stored if isinstance(stored, dict) else {})
        self._secrets: dict[str, str] = {}
        self._load_secrets()

    # ------------------------------------------------------------------ config
    def get(self, dotted: str, default: Any = None) -> Any:
        with self._lock:
            node: Any = self.data
            for part in dotted.split("."):
                if not isinstance(node, dict) or part not in node:
                    return default
                node = node[part]
            return node

    def set(self, dotted: str, value: Any) -> None:
        with self._lock:
            node = self.data
            parts = dotted.split(".")
            for part in parts[:-1]:
                node = node.setdefault(part, {})
            node[parts[-1]] = value
            self.save()

    def save(self) -> None:
        with self._lock:
            atomic_write_json(paths.CONFIG_PATH, self.data)

    # ------------------------------------------------------------------ secrets
    def _load_secrets(self) -> None:
        blob = b""
        try:
            blob = paths.SECRETS_PATH.read_bytes()
        except OSError:
            return
        if not blob:
            return
        try:
            raw = dpapi.unprotect(blob)
            payload = json.loads(raw.decode("utf-8"))
            if isinstance(payload, dict):
                self._secrets = {str(k): str(v) for k, v in payload.items() if v is not None}
        except (OSError, ValueError):
            # Secrets illisibles (autre compte Windows) : on repart de zéro.
            self._secrets = {}

    def _save_secrets(self) -> None:
        payload = json.dumps(self._secrets, ensure_ascii=False).encode("utf-8")
        paths.ensure_dirs()
        paths.SECRETS_PATH.write_bytes(dpapi.protect(payload))

    def secret(self, name: str) -> str:
        with self._lock:
            return self._secrets.get(name, "")

    def set_secret(self, name: str, value: str) -> None:
        with self._lock:
            if value:
                self._secrets[name] = value
            else:
                self._secrets.pop(name, None)
            self._save_secrets()

    def has_secret(self, name: str) -> bool:
        return bool(self.secret(name))

    # ------------------------------------------------------------------ divers
    def llm_order(self) -> list[str]:
        order = self.get("llm.order", ["groq", "gemini", "openrouter"])
        return [str(item) for item in order if isinstance(item, str)]

    def mark_started(self) -> None:
        if self.get("first_run", True):
            self.set("first_run", False)

    def snapshot(self) -> dict[str, Any]:
        with self._lock:
            return copy.deepcopy(self.data)


CONFIG = Config()
