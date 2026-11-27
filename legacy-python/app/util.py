"""Petits utilitaires partagés : texte, dates françaises, JSON atomique."""

from __future__ import annotations

import html
import json
import os
import re
import tempfile
import unicodedata
from datetime import datetime, timedelta, timezone
from pathlib import Path
from typing import Any

PARIS = timezone(timedelta(hours=1), "Europe/Paris")

WEEKDAYS = ["lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi", "dimanche"]
MONTHS = [
    "janvier",
    "février",
    "mars",
    "avril",
    "mai",
    "juin",
    "juillet",
    "août",
    "septembre",
    "octobre",
    "novembre",
    "décembre",
]

_TAG_RE = re.compile(r"<[^>]+>")
_SPACE_RE = re.compile(r"[ \t\r\f\v]+")
_BREAK_RE = re.compile(r"<\s*(br|/p|/div|/li)\s*/?>", re.I)


def now() -> datetime:
    """Heure locale (naïve, comme le reste de l'interface)."""
    return datetime.now()


def strip_html(value: str | None) -> str:
    """Transforme un fragment HTML de l'ENT en texte lisible."""
    if not value:
        return ""
    text = _BREAK_RE.sub("\n", value)
    text = re.sub(r"<\s*li[^>]*>", "• ", text, flags=re.I)
    text = _TAG_RE.sub("", text)
    text = html.unescape(text)
    text = _SPACE_RE.sub(" ", text)
    text = re.sub(r"\n\s*\n+", "\n", text)
    return text.strip()


def truncate(text: str, limit: int, suffix: str = "…") -> str:
    text = (text or "").strip()
    if len(text) <= limit:
        return text
    cut = text[: max(0, limit - 1)].rstrip()
    return cut + suffix


def fold(text: str) -> str:
    """Minuscules sans accents, pour la recherche."""
    decomposed = unicodedata.normalize("NFKD", text or "")
    without = "".join(ch for ch in decomposed if not unicodedata.combining(ch))
    return without.casefold()


def first_words(text: str, words: int = 12) -> str:
    parts = (text or "").split()
    return " ".join(parts[:words]) + ("…" if len(parts) > words else "")


def parse_dt(value: str | None) -> datetime | None:
    """Analyse une date ISO de l'ENT, en la ramenant à l'heure de Paris."""
    if not value:
        return None
    raw = value.strip()
    if raw.endswith("Z"):
        raw = raw[:-1] + "+00:00"
    try:
        dt = datetime.fromisoformat(raw)
    except ValueError:
        for fmt in ("%Y-%m-%dT%H:%M:%S", "%Y-%m-%d %H:%M:%S", "%Y-%m-%d"):
            try:
                dt = datetime.strptime(raw, fmt)
                break
            except ValueError:
                continue
        else:
            return None
    if dt.tzinfo is not None:
        dt = dt.astimezone().replace(tzinfo=None)
    return dt


def fmt_time(value: str | datetime | None) -> str:
    dt = value if isinstance(value, datetime) else parse_dt(value)
    if not dt:
        return ""
    if dt.minute:
        return f"{dt.hour} h {dt.minute:02d}"
    return f"{dt.hour} h"


def fmt_day(value: str | datetime | None, *, with_year: bool = False) -> str:
    dt = value if isinstance(value, datetime) else parse_dt(value)
    if not dt:
        return ""
    label = f"{WEEKDAYS[dt.weekday()]} {dt.day} {MONTHS[dt.month - 1]}"
    return f"{label} {dt.year}" if with_year else label


def fmt_dt(value: str | datetime | None) -> str:
    dt = value if isinstance(value, datetime) else parse_dt(value)
    if not dt:
        return ""
    return f"{fmt_day(dt)} à {fmt_time(dt)}"


def fmt_short_day(value: str | datetime | None) -> str:
    dt = value if isinstance(value, datetime) else parse_dt(value)
    if not dt:
        return ""
    return f"{WEEKDAYS[dt.weekday()][:3]}. {dt.day:02d}/{dt.month:02d}"


def human_delta(value: str | datetime | None) -> str:
    dt = value if isinstance(value, datetime) else parse_dt(value)
    if not dt:
        return ""
    minutes = int((dt - now()).total_seconds() // 60)
    if minutes < -1440:
        return f"il y a {-minutes // 1440} j"
    if minutes < -60:
        return f"il y a {-minutes // 60} h"
    if minutes < 0:
        return f"il y a {-minutes} min"
    if minutes < 60:
        return f"dans {minutes} min"
    if minutes < 1440:
        return f"dans {minutes // 60} h"
    return f"dans {minutes // 1440} j"


def iso_day(value: datetime | None = None) -> str:
    return (value or now()).strftime("%Y-%m-%d")


def read_json(path: Path, default: Any = None) -> Any:
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return default


def atomic_write_json(path: Path, payload: Any) -> None:
    """Écrit un JSON sans jamais laisser un fichier à moitié écrit."""
    path.parent.mkdir(parents=True, exist_ok=True)
    handle, tmp_name = tempfile.mkstemp(dir=str(path.parent), prefix=".tmp-", suffix=".json")
    try:
        with os.fdopen(handle, "w", encoding="utf-8") as stream:
            json.dump(payload, stream, ensure_ascii=False, indent=2)
            stream.flush()
            os.fsync(stream.fileno())
        os.replace(tmp_name, path)
    except BaseException:
        try:
            os.unlink(tmp_name)
        except OSError:
            pass
        raise


def atomic_write_bytes(path: Path, payload: bytes) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    handle, tmp_name = tempfile.mkstemp(dir=str(path.parent), prefix=".tmp-")
    try:
        with os.fdopen(handle, "wb") as stream:
            stream.write(payload)
            stream.flush()
            os.fsync(stream.fileno())
        os.replace(tmp_name, path)
    except BaseException:
        try:
            os.unlink(tmp_name)
        except OSError:
            pass
        raise
