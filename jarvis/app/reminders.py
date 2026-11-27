"""Rappels : « rappelle-moi de réviser dans 30 minutes ».

Ils survivent au redémarrage et sonnent à l'heure dite, à la voix et dans la
bulle. C'est l'idée de minuteur des assistants vocaux, appliquée au travail
scolaire.
"""

from __future__ import annotations

import secrets
import threading
from datetime import timedelta
from typing import Any

from .util import now, parse_dt


class Reminders:
    def __init__(self, state) -> None:
        self.state = state
        self._lock = threading.RLock()

    def _all(self) -> list[dict[str, Any]]:
        value = self.state.get("reminders", [])
        if not isinstance(value, list):
            return []
        return [item for item in value if isinstance(item, dict) and item.get("due")]

    def _save(self, items: list[dict[str, Any]]) -> None:
        self.state.set("reminders", items)

    def add(self, text: str, minutes: int) -> dict[str, Any]:
        text = (text or "").strip()
        delay = max(1, min(int(minutes or 0), 7 * 24 * 60))
        due = now() + timedelta(minutes=delay)
        item = {
            "id": secrets.token_hex(3),
            "text": text,
            "due": due.isoformat(timespec="seconds"),
            "created": now().isoformat(timespec="seconds"),
        }
        with self._lock:
            items = self._all()
            items.append(item)
            self._save(items)
        return item

    def pending(self) -> list[dict[str, Any]]:
        with self._lock:
            items = self._all()
        items.sort(key=lambda item: item.get("due") or "")
        return items

    def due(self) -> list[dict[str, Any]]:
        """Retire et renvoie les rappels arrivés à échéance."""
        moment = now()
        due: list[dict[str, Any]] = []
        with self._lock:
            items = self._all()
            keep: list[dict[str, Any]] = []
            for item in items:
                when = parse_dt(item.get("due"))
                if when is not None and when <= moment:
                    due.append(item)
                else:
                    keep.append(item)
            if due:
                self._save(keep)
        due.sort(key=lambda item: item.get("due") or "")
        return due

    def cancel(self, reminder_id: str) -> bool:
        with self._lock:
            items = self._all()
            keep = [item for item in items if item.get("id") != reminder_id]
            if len(keep) == len(items):
                return False
            self._save(keep)
            return True

    def clear(self) -> None:
        with self._lock:
            self._save([])
