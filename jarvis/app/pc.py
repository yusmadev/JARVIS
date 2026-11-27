"""Contrôle du PC, volontairement limité.

Rien ne s'exécute si l'élève n'a pas activé l'option, et seules les
applications de la liste blanche peuvent être lancées.
"""

from __future__ import annotations

import ctypes
import os
import shutil
import subprocess
import webbrowser

from .util import fold

_VK = {
    "volume_up": 0xAF,
    "volume_down": 0xAE,
    "mute": 0xAD,
    "play_pause": 0xB3,
    "next": 0xB0,
    "prev": 0xB1,
}


class PCControl:
    def __init__(self, cfg) -> None:
        self.cfg = cfg

    @property
    def enabled(self) -> bool:
        return bool(self.cfg.get("pc.enabled", False))

    def _tap(self, name: str, times: int = 1) -> None:
        code = _VK.get(name)
        if not code:
            raise ValueError(f"Touche inconnue : {name}")
        user32 = ctypes.WinDLL("user32")
        for _ in range(times):
            user32.keybd_event(code, 0, 0, 0)
            user32.keybd_event(code, 0, 2, 0)

    def volume(self, direction: str, steps: int = 3) -> str:
        key = {"up": "volume_up", "down": "volume_down", "mute": "mute"}.get(direction)
        if not key:
            return "Je ne connais que « monte », « baisse » ou « coupe » le son."
        self._tap(key, 1 if key == "mute" else max(1, min(10, steps)))
        return {"up": "Son monté.", "down": "Son baissé.", "mute": "Son coupé."}[direction]

    def media(self, action: str) -> str:
        key = {"play": "play_pause", "pause": "play_pause", "next": "next", "prev": "prev"}.get(action)
        if not key:
            return "Action multimédia inconnue."
        self._tap(key)
        return "C'est fait."

    def lock(self) -> str:
        ctypes.windll.user32.LockWorkStation()
        return "PC verrouillé."

    def open_app(self, name: str) -> str:
        if not self.enabled:
            return (
                "Le contrôle du PC est désactivé. Tu peux l'activer dans les réglages "
                "si tu veux que je puisse ouvrir des applications."
            )
        apps: dict[str, str] = self.cfg.get("pc.apps", {}) or {}
        target = fold(name)
        command = ""
        for label, value in apps.items():
            if fold(label) == target or target in fold(label):
                command = value
                break
        if not command:
            allowed = ", ".join(apps.keys())
            return f"Je n'ai pas le droit d'ouvrir « {name} ». Autorisé : {allowed}."

        if "://" in command:
            os.startfile(command)  # type: ignore[attr-defined]
            return f"J'ouvre {name}."
        resolved = shutil.which(command) or command
        try:
            subprocess.Popen([resolved], close_fds=True)
        except OSError as error:
            return f"Je n'ai pas réussi à ouvrir {name} ({error})."
        return f"J'ouvre {name}."

    def open_url(self, url: str) -> None:
        webbrowser.open(url)
