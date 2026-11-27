"""État local persistant (JSON) : historique, cases cochées, mémoire."""

from __future__ import annotations

import secrets
import threading
import time
from typing import Any

from . import paths
from .util import atomic_write_json, fold, read_json, now


class State:
    def __init__(self) -> None:
        self._lock = threading.RLock()
        self.data: dict[str, Any] = read_json(paths.STATE_PATH, {}) or {}
        if not isinstance(self.data, dict):
            self.data = {}

    def _save(self) -> None:
        atomic_write_json(paths.STATE_PATH, self.data)

    # ------------------------------------------------------------------ accès
    def get(self, key: str, default: Any = None) -> Any:
        with self._lock:
            return self.data.get(key, default)

    def set(self, key: str, value: Any) -> None:
        with self._lock:
            self.data[key] = value
            self._save()

    # ------------------------------------------------------------------ devoirs
    def homework_done(self) -> dict[str, str]:
        value = self.get("homework_done", {})
        return value if isinstance(value, dict) else {}

    def mark_homework(self, homework_id: str, done: bool) -> None:
        with self._lock:
            overlay = dict(self.homework_done())
            if done:
                overlay[homework_id] = now().isoformat(timespec="seconds")
            else:
                overlay.pop(homework_id, None)
            self.data["homework_done"] = overlay
            self._save()

    # ------------------------------------------------------------------ mémoire
    def facts(self) -> list[str]:
        value = self.get("facts", [])
        return [str(item) for item in value] if isinstance(value, list) else []

    def remember(self, fact: str) -> None:
        fact = (fact or "").strip()
        if not fact:
            return
        with self._lock:
            facts = self.facts()
            if fact not in facts:
                facts.append(fact)
            self.data["facts"] = facts[-80:]
            self._save()

    def forget(self, fact: str) -> int:
        needle = fold(fact or "")
        if not needle:
            return 0
        with self._lock:
            facts = self.facts()
            keep = [item for item in facts if needle not in fold(item)]
            removed = len(facts) - len(keep)
            if removed:
                self.data["facts"] = keep
                self._save()
            return removed

    # ------------------------------------------------------------------ notes
    def notes(self) -> list[dict]:
        value = self.get("notes", [])
        return [item for item in value if isinstance(item, dict)] if isinstance(value, list) else []

    def add_note(self, text: str) -> dict:
        text = (text or "").strip()
        if not text:
            return {}
        note = {
            "id": secrets.token_hex(3),
            "text": text[:2000],
            "at": now().isoformat(timespec="seconds"),
        }
        with self._lock:
            notes = self.notes()
            notes.append(note)
            self.data["notes"] = notes[-300:]
            self._save()
        return note

    def find_notes(self, query: str = "", limit: int = 10) -> list[dict]:
        needle = fold(query or "")
        notes = self.notes()
        if needle:
            notes = [note for note in notes if needle in fold(str(note.get("text") or ""))]
        return notes[-limit:][::-1]

    def remove_note(self, note_id: str) -> bool:
        with self._lock:
            notes = self.notes()
            keep = [note for note in notes if note.get("id") != note_id]
            if len(keep) == len(notes):
                return False
            self.data["notes"] = keep
            self._save()
            return True

    # ------------------------------------------------------------------ quota
    def usage(self) -> dict[str, int]:
        day = now().date().isoformat()
        value = self.get("llm_usage", {})
        if not isinstance(value, dict):
            return {}
        counts = value.get(day)
        return counts if isinstance(counts, dict) else {}

    def used_today(self, provider: str) -> int:
        try:
            return int(self.usage().get(provider, 0) or 0)
        except (TypeError, ValueError):
            return 0

    def bump_usage(self, provider: str) -> None:
        day = now().date().isoformat()
        with self._lock:
            value = self.get("llm_usage", {})
            if not isinstance(value, dict):
                value = {}
            counts = value.get(day) if isinstance(value.get(day), dict) else {}
            counts[provider] = int(counts.get(provider, 0) or 0) + 1
            # On ne garde que la journée en cours et la veille.
            self.data["llm_usage"] = {day: counts}
            self._save()

    # ------------------------------------------------------------------ historique
    def history(self, limit: int = 24) -> list[dict[str, str]]:
        value = self.get("history", [])
        if not isinstance(value, list):
            return []
        return [
            {"role": str(item.get("role")), "content": str(item.get("content"))}
            for item in value[-limit:]
            if isinstance(item, dict) and item.get("content")
        ]

    def add_history(self, role: str, content: str) -> None:
        content = (content or "").strip()
        if not content:
            return
        with self._lock:
            value = self.get("history", [])
            if not isinstance(value, list):
                value = []
            value.append({"role": role, "content": content[:4000], "at": now().isoformat(timespec="seconds")})
            self.data["history"] = value[-80:]
            self._save()

    def clear_history(self) -> None:
        with self._lock:
            self.data["history"] = []
            self._save()

    # ------------------------------------------------------------------ minuteries
    def ts(self, key: str) -> float:
        try:
            return float(self.get(key, 0) or 0)
        except (TypeError, ValueError):
            return 0.0

    def touch(self, key: str, value: float | None = None) -> None:
        self.set(key, float(value if value is not None else time.time()))

    def seen(self, key: str) -> bool:
        seen = self.get("seen", {})
        return isinstance(seen, dict) and key in seen

    def mark_seen(self, key: str) -> None:
        with self._lock:
            seen = self.get("seen", {})
            if not isinstance(seen, dict):
                seen = {}
            seen[key] = now().isoformat(timespec="seconds")
            # On ne garde que les 200 dernières clés.
            if len(seen) > 200:
                for stale in sorted(seen, key=lambda item: str(seen[item]))[: len(seen) - 200]:
                    seen.pop(stale, None)
            self.data["seen"] = seen
            self._save()
