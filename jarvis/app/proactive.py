"""L'initiative de Jarvis.

Toutes les quelques minutes, on regarde s'il y a un signal qui mérite sa
parole : un contrôle dans l'emploi du temps, un devoir à rendre, un message
non lu, une échéance Moodle. Si oui, le modèle rédige une phrase utile ; sinon
Jarvis se tait. Le déclenchement est local, donc pas de quota gaspillé.
"""

from __future__ import annotations

import hashlib
import re
from datetime import datetime, time, timedelta
from typing import Callable

from .ent.client import EntError
from .moodle.client import MoodleError
from .util import fmt_day, fmt_dt, fmt_time, iso_day, now, parse_dt

CONTROL_RE = re.compile(
    r"contr[oô]le|évaluation|interrogation|interro|\bD\.?S\.?\b|devoir surveillé|test|examen",
    re.I,
)

QUIET_HASH_TTL = 6 * 3600


def _parse_clock(value: str) -> time:
    try:
        hour, minute = str(value).split(":")
        return time(int(hour), int(minute))
    except (ValueError, TypeError):
        return time(23, 59)


class Proactive:
    def __init__(self, cfg, state, ent, moodle, agent, emit: Callable[[str], None]) -> None:
        self.cfg = cfg
        self.state = state
        self.ent = ent
        self.moodle = moodle
        self.agent = agent
        self.emit = emit

    # ------------------------------------------------------------------ cadence
    def _quiet(self) -> bool:
        current = now().time()
        start = _parse_clock(self.cfg.get("proactive.quiet_start", "22:00"))
        end = _parse_clock(self.cfg.get("proactive.quiet_end", "06:30"))
        if start <= end:
            return start <= current <= end
        return current >= start or current <= end

    def _too_soon(self) -> bool:
        gap = int(self.cfg.get("proactive.min_gap_minutes", 90) or 90) * 60
        return (now().timestamp() - self.state.ts("last_proactive_at")) < gap

    # ------------------------------------------------------------------ collecte
    def collect(self) -> tuple[list[str], str]:
        """Renvoie (signaux, relevé lisible)."""
        signals: list[str] = []
        lines: list[str] = [f"Maintenant : {fmt_dt(now())}."]
        horizon = int(self.cfg.get("proactive.horizon_hours", 72) or 72)
        limit = now() + timedelta(hours=horizon)

        try:
            agenda = self.ent.agenda(iso_day(), iso_day(limit))
        except (EntError, Exception):  # noqa: BLE001 - l'ENT peut être indisponible
            agenda = []

        course_lines: list[str] = []
        for day in agenda:
            for lesson in day.get("lessons") or []:
                start = parse_dt(lesson.get("start"))
                if not start or start > limit or start + timedelta(minutes=45) < now():
                    continue
                if lesson.get("canceled"):
                    continue
                text = f"{fmt_dt(start)} · {lesson.get('subject') or 'Cours'}"
                if lesson.get("title"):
                    text += f" — {lesson['title']}"
                if lesson.get("room"):
                    text += f" (salle {lesson['room']})"
                course_lines.append(text)
                if CONTROL_RE.search(f"{lesson.get('title') or ''} {lesson.get('subject') or ''}"):
                    signals.append(f"controle:{lesson.get('id')}")
        if course_lines:
            lines.append("Prochains cours :")
            lines.extend(f"- {item}" for item in course_lines[:12])

        try:
            homework = self.ent.homework(7, include_done=False)
        except (EntError, Exception):  # noqa: BLE001
            homework = []
        overlay = self.state.homework_done()
        hw_lines: list[str] = []
        for item in homework:
            if item.get("done") or item.get("id") in overlay:
                continue
            due = parse_dt(item.get("due"))
            if due and due > limit + timedelta(days=2):
                continue
            label = f"{fmt_dt(due) if due else 'sans échéance'} · {item.get('subject') or '?'} : {item.get('title')}"
            if due and due < now():
                label += " (EN RETARD)"
            elif due and due <= now() + timedelta(hours=48):
                signals.append(f"devoir:{item.get('id')}")
            hw_lines.append(f"- {label} (id {item.get('id')})")
        if hw_lines:
            lines.append("Devoirs à faire :")
            lines.extend(hw_lines[:10])

        try:
            messages = self.ent.messages(8)
        except (EntError, Exception):  # noqa: BLE001
            messages = []
        unread = [item for item in messages if not item.get("read")]
        if unread:
            lines.append("Messages non lus :")
            for item in unread[:5]:
                lines.append(f"- {item.get('sender')} : {item.get('subject')}")
                sent = parse_dt(item.get("date"))
                if sent and sent >= now() - timedelta(hours=72):
                    signals.append(f"mail:{item.get('id')}")
        elif messages:
            lines.append(f"Aucun message non lu ({len(messages)} fils récents).")

        try:
            moodle_events = self.moodle.assignment_events(5)
        except (MoodleError, Exception):  # noqa: BLE001
            moodle_events = []
        if moodle_events:
            lines.append("Échéances Moodle :")
            for event in moodle_events[:5]:
                when = datetime.fromtimestamp(event["due"]) if event.get("due") else None
                lines.append(f"- {event.get('course')} : {event.get('name')} — {fmt_dt(when) if when else 'sans date'}")
                if when and when <= now() + timedelta(hours=48):
                    signals.append(f"moodle:{event.get('id')}")

        facts = self.state.facts()
        if facts:
            lines.append("À retenir : " + " ; ".join(facts[-5:]))

        return signals, "\n".join(lines)

    # ------------------------------------------------------------------ décision
    def tick(self, *, morning: bool = False, force: bool = False) -> None:
        if not self.cfg.get("proactive.enabled", True) and not force:
            return
        if self._quiet() and not force:
            return
        if not force and self._too_soon():
            return

        today = iso_day()
        if morning:
            if self.state.get("last_brief") == today and not force:
                return
            start_hour = str(self.cfg.get("proactive.morning_from", "07:00"))
            if now().strftime("%H:%M") < start_hour and not force:
                return

        signals, digest = self.collect()
        if not signals and not morning:
            return

        fingerprint = hashlib.sha1(("|".join(sorted(signals)) + today).encode()).hexdigest()[:16]
        if not force and self.state.seen(f"brief:{fingerprint}"):
            return
        if not force and now().timestamp() - self.state.ts(f"brief_at:{fingerprint}") < QUIET_HASH_TTL:
            return

        text = self.agent.brief(digest, morning=morning)
        if not text:
            self.state.touch(f"brief_at:{fingerprint}")
            return

        self.state.touch("last_proactive_at")
        self.state.mark_seen(f"brief:{fingerprint}")
        self.state.touch(f"brief_at:{fingerprint}")
        if morning:
            self.state.set("last_brief", today)
        self.emit(text)

    # ------------------------------------------------------------------ résumé local
    def snapshot(self) -> dict:
        """Données pour le panneau, sans passer par le modèle."""
        signals, _digest = self.collect()
        return {"signals": signals, "at": now().isoformat(timespec="seconds")}


def local_greeting(first_name: str = "") -> str:
    hour = now().hour
    if hour < 6:
        moment = "Il est tard"
    elif hour < 12:
        moment = "Bonjour"
    elif hour < 18:
        moment = "Bon après-midi"
    else:
        moment = "Bonsoir"
    if first_name:
        return f"{moment}, {first_name}."
    return f"{moment}."


def day_label() -> str:
    return fmt_day(now())


def time_label() -> str:
    return fmt_time(now())
