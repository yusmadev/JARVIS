"""Moodle du lycée.

Moodle et Mon Bureau Numérique utilisent le même compte ÉduConnect, donc la
même session CAS : une fois connecté à l'ENT, Moodle s'ouvre sans redemander
de mot de passe. Les données passent par les points d'entrée AJAX de Moodle ;
si l'établissement les bloque, on retombe sur les pages HTML.
"""

from __future__ import annotations

import json
import re
import time
from typing import Any

from ..ent.auth import cas_login
from ..http import HttpError, HttpSession
from ..util import strip_html, truncate


class MoodleError(Exception):
    """Moodle injoignable ou session expirée."""


_SESSKEY_RE = re.compile(r'"(?:sesskey|sesskeyencoded)"\s*:\s*"([^"]+)"')
_SESSKEY_INPUT_RE = re.compile(r'name="sesskey"\s+value="([^"]+)"')


class MoodleClient:
    def __init__(self, cfg, session: HttpSession) -> None:
        self.cfg = cfg
        self.session = session
        self.host = str(cfg.get("moodle.host", "")).rstrip("/")
        self._sesskey = ""
        self._restore_cookies()

    # ------------------------------------------------------------------ session
    def _restore_cookies(self) -> None:
        raw = self.cfg.secret("moodle_cookies")
        if not raw:
            return
        try:
            cookies = json.loads(raw)
        except ValueError:
            return
        if isinstance(cookies, list):
            self.session.import_cookies(cookies)

    def _save_cookies(self) -> None:
        cookies = [
            cookie
            for cookie in self.session.export_cookies()
            if "moodle" in str(cookie.get("domain", "")).lower()
        ]
        self.cfg.set_secret("moodle_cookies", json.dumps(cookies))

    def connect(self, username: str, password: str) -> bool:
        """Ouvre une session Moodle (CAS silencieux si la session ENT est vivante)."""
        if not self.host:
            raise MoodleError("Adresse Moodle absente de la configuration.")
        login_url = f"{self.host}/login/index.php?authCAS=CAS"
        try:
            cas_login(self.session, login_url, username, password)
        except Exception as error:  # noqa: BLE001 - remonté tel quel
            raise MoodleError(str(error)) from error
        page = self.session.follow(f"{self.host}/my/")
        if self._is_login_page(page.text):
            raise MoodleError(
                "Moodle n'a pas accepté la session ÉduConnect. Réessaie depuis les réglages."
            )
        self._sesskey = self._extract_sesskey(page.text)
        self._save_cookies()
        return True

    def _is_login_page(self, html: str) -> bool:
        lowered = (html or "").lower()
        return "logout.php" not in lowered

    def _extract_sesskey(self, html: str) -> str:
        match = _SESSKEY_RE.search(html or "") or _SESSKEY_INPUT_RE.search(html or "")
        return match.group(1) if match else ""

    def ensure_session(self) -> str:
        if self._sesskey:
            return self._sesskey
        page = self.session.follow(f"{self.host}/my/")
        if self._is_login_page(page.text):
            raise MoodleError("Session Moodle expirée : reconnecte-toi dans les réglages.")
        self._sesskey = self._extract_sesskey(page.text)
        if not self._sesskey:
            raise MoodleError("Impossible de lire la clé de session Moodle.")
        return self._sesskey

    # ------------------------------------------------------------------ AJAX
    def _ajax(self, method: str, args: dict[str, Any] | None = None) -> Any:
        sesskey = self.ensure_session()
        url = f"{self.host}/lib/ajax/service.php?sesskey={sesskey}"
        body = [{"index": 0, "methodname": method, "args": args or {}}]
        response = self.session.post(url, json_body=body, headers={"x-requested-with": "XMLHttpRequest"})
        if response.status >= 400:
            raise MoodleError(f"Moodle a répondu {response.status}.")
        try:
            payload = response.json()
        except HttpError as error:
            raise MoodleError("Réponse Moodle illisible.") from error
        if not isinstance(payload, list) or not payload:
            raise MoodleError("Réponse Moodle inattendue.")
        first = payload[0]
        if first.get("error"):
            detail = first.get("exception") or {}
            message = detail.get("message") or "fonction indisponible"
            raise MoodleError(f"Moodle refuse la requête : {message}")
        return first.get("data")

    # ------------------------------------------------------------------ données
    def courses(self) -> list[dict[str, Any]]:
        try:
            data = self._ajax(
                "core_course_get_enrolled_courses_by_timeline_classification",
                {"offset": 0, "limit": 0, "classification": "all", "sort": "fullname"},
            )
            raw = (data or {}).get("courses") or []
        except MoodleError:
            raw = self._scrape_courses()
        out = []
        for course in raw:
            if not isinstance(course, dict):
                continue
            out.append(
                {
                    "id": course.get("id"),
                    "name": strip_html(course.get("fullname") or course.get("shortname") or ""),
                    "short": course.get("shortname") or "",
                    "url": course.get("viewurl") or f"{self.host}/course/view.php?id={course.get('id')}",
                    "progress": course.get("progress"),
                    "end": course.get("enddate"),
                }
            )
        return out

    def _scrape_courses(self) -> list[dict[str, Any]]:
        page = self.session.follow(f"{self.host}/my/courses.php")
        pattern = re.compile(
            r'href="([^"]*course/view\.php\?id=(\d+)[^"]*)"[^>]*>(.*?)</a>', re.S | re.I
        )
        seen: dict[str, dict[str, Any]] = {}
        for match in pattern.finditer(page.text):
            course_id = match.group(2)
            name = strip_html(match.group(3))
            if name and course_id not in seen:
                seen[course_id] = {"id": course_id, "fullname": name}
        return list(seen.values())

    def upcoming(self, days: int = 14) -> list[dict[str, Any]]:
        from_time = int(time.time()) - 3600
        to_time = int(time.time()) + max(1, days) * 86400
        try:
            data = self._ajax(
                "core_calendar_get_action_events_by_timesort",
                {
                    "limitnum": 50,
                    "timesortfrom": from_time,
                    "timesortto": to_time,
                    "limittononsuspendedevents": True,
                },
            )
            events = (data or {}).get("events") or []
        except MoodleError:
            return []
        out = []
        for event in events:
            if not isinstance(event, dict):
                continue
            course = event.get("course") or {}
            due = event.get("timedue") or event.get("timesort") or event.get("timestart")
            out.append(
                {
                    "id": event.get("id"),
                    "name": strip_html(event.get("name") or ""),
                    "course": strip_html(course.get("fullname") or course.get("shortname") or ""),
                    "due": int(due) if due else None,
                    "url": event.get("url") or event.get("action", {}).get("url") or "",
                    "type": event.get("modulename") or "event",
                    "description": truncate(strip_html(event.get("description") or ""), 400),
                }
            )
        out.sort(key=lambda item: item.get("due") or 0)
        return out

    def contents(self, course_id: int | str) -> list[dict[str, Any]]:
        try:
            sections = self._ajax("core_course_get_contents", {"courseid": int(course_id)})
        except (MoodleError, ValueError):
            return []
        out = []
        for section in sections or []:
            if not isinstance(section, dict):
                continue
            modules = []
            for module in section.get("modules") or []:
                if not isinstance(module, dict):
                    continue
                modules.append(
                    {
                        "name": strip_html(module.get("name") or ""),
                        "type": module.get("modname") or "",
                        "url": module.get("url") or "",
                        "description": truncate(strip_html(module.get("description") or ""), 500),
                    }
                )
            out.append({"name": strip_html(section.get("name") or ""), "modules": modules})
        return out

    def assignment_events(self, days: int = 14) -> list[dict[str, Any]]:
        """Les devoirs Moodle remontent comme événements de calendrier."""
        return [event for event in self.upcoming(days) if event.get("type") in {"assign", "quiz", "workshop"}]
