"""Lecture (et petites écritures) dans Mon Bureau Numérique.

Les réponses sont normalisées en dictionnaires simples pour que le reste de
Jarvis ne dépende pas du format JSON:API.
"""

from __future__ import annotations

import threading
import time
import urllib.parse
from typing import Any

from ..http import HttpError
from ..jsonapi import deserialize
from ..util import iso_day, now, strip_html, truncate
from .auth import API_BASE, AuthRequired, EntAuth

AGENDA_TTL = 10 * 60
HOMEWORK_TTL = 10 * 60
MAIL_TTL = 3 * 60
LESSON_TTL = 30 * 60


class EntError(Exception):
    """Erreur côté ENT, avec un message affichable."""


def _person_name(person: Any) -> str:
    if not person:
        return ""
    if isinstance(person, dict):
        person = person.get("person") or person
        parts = [person.get("firstName"), person.get("lastName")]
        label = " ".join(str(part) for part in parts if part)
        return label or str(person.get("name") or person.get("label") or "")
    return str(person)


class EntClient:
    def __init__(self, cfg, auth: EntAuth) -> None:
        self.cfg = cfg
        self.auth = auth
        self._lock = threading.RLock()
        self._cache: dict[str, tuple[float, Any]] = {}

    # ------------------------------------------------------------------ HTTP
    def _request(
        self,
        method: str,
        path: str,
        params: list[tuple[str, Any]] | None = None,
        json_body: Any = None,
    ) -> Any:
        url = API_BASE + path
        if params:
            url += "?" + urllib.parse.urlencode(params, doseq=True)
        with self._lock:
            for attempt in (0, 1):
                headers = self.auth.api_headers()
                response = self.auth.session.request(
                    method, url, json_body=json_body, headers=headers
                )
                if response.status == 401 and attempt == 0:
                    self.auth.refresh()
                    continue
                break
        if response.status >= 400:
            detail = ""
            try:
                payload = response.json()
                errors = payload.get("errors") or []
                if errors:
                    detail = str(errors[0].get("detail") or errors[0].get("title") or "")
            except (HttpError, AttributeError):
                detail = response.text[:200]
            if response.status == 403:
                raise EntError("L'ENT refuse l'accès à cette donnée pour ton compte.")
            raise EntError(detail or f"L'ENT a répondu {response.status}.")
        if not response.body:
            return None
        try:
            return response.json()
        except HttpError as error:
            raise EntError(str(error)) from error

    def _cached(self, key: str, ttl: int, producer):
        with self._lock:
            hit = self._cache.get(key)
            if hit and hit[0] > time.time():
                return hit[1]
        value = producer()
        with self._lock:
            self._cache[key] = (time.time() + ttl, value)
        return value

    def invalidate(self) -> None:
        with self._lock:
            self._cache.clear()

    # ------------------------------------------------------------------ identité
    def user_info(self) -> dict[str, Any]:
        sub = self.auth.sub
        if not sub:
            raise AuthRequired("Identité ENT indisponible : reconnecte-toi.")
        self.auth.ensure_school()
        payload = self._request(
            "GET",
            f"/users-info/{sub}",
            [("include", "school,students,students.school")],
        )
        data = deserialize(payload) or {}
        students = data.get("students") or []
        student = students[0] if isinstance(students, list) and students else {}
        school = data.get("prioritySchool") or data.get("school") or {}
        info = {
            "first_name": data.get("firstName") or student.get("firstName") or "",
            "last_name": data.get("lastName") or student.get("lastName") or "",
            "class_name": student.get("className") or "",
            "school_name": school.get("name") or self.cfg.get("identity.school_name", ""),
            "student_id": student.get("id") or sub,
        }
        if info["first_name"]:
            self.cfg.set("identity.first_name", str(info["first_name"]))
        if info["class_name"]:
            self.cfg.set("identity.class_name", str(info["class_name"]))
        if info["school_name"]:
            self.cfg.set("identity.school_name", str(info["school_name"]))
        return info

    def student_id(self) -> str:
        cached = self.cfg.get("identity.student_id")
        if cached:
            return str(cached)
        info = self.user_info()
        if info["student_id"]:
            self.cfg.set("identity.student_id", str(info["student_id"]))
        return str(info["student_id"])

    # ------------------------------------------------------------------ agenda
    def agenda(self, start: str | None = None, end: str | None = None, limit: int = 100):
        from datetime import timedelta

        student = self.student_id()
        today = now().replace(hour=0, minute=0, second=0, microsecond=0)
        start = start or iso_day(today)
        end = end or iso_day(today + timedelta(days=7))
        key = f"agenda:{student}:{start}:{end}:{limit}"

        def load():
            payload = self._request(
                "GET",
                "/agendas",
                [
                    (
                        "include",
                        "lessons,lessons.subject,lessons.teachers,"
                        "homeworkAssignments,homeworkAssignments.subject",
                    ),
                    ("filter[student.id]", student),
                    ("filter[date][GE]", start),
                    ("filter[date][LE]", end),
                    ("page[limit]", limit),
                    ("page[offset]", 0),
                ],
            )
            days = deserialize(payload) or []
            if isinstance(days, dict):
                days = [days]
            out = []
            for day in days:
                if not isinstance(day, dict):
                    continue
                lessons = []
                for lesson in day.get("lessons") or []:
                    if not isinstance(lesson, dict):
                        continue
                    lessons.append(
                        {
                            "id": lesson.get("id"),
                            "subject": (lesson.get("subject") or {}).get("label", ""),
                            "title": strip_html(lesson.get("title") or ""),
                            "start": lesson.get("startDateTime"),
                            "end": lesson.get("endDateTime"),
                            "room": lesson.get("location") or "",
                            "canceled": bool(lesson.get("canceled")),
                            "teachers": [
                                _person_name(teacher) for teacher in (lesson.get("teachers") or [])
                            ],
                            "has_content": bool(lesson.get("anyContent")),
                        }
                    )
                lessons.sort(key=lambda item: item.get("start") or "")
                out.append({"date": day.get("date") or day.get("id"), "lessons": lessons})
            out.sort(key=lambda item: str(item.get("date") or ""))
            return out

        return self._cached(key, AGENDA_TTL, load)

    # ------------------------------------------------------------------ devoirs
    def homework(self, days: int = 14, include_done: bool = True):
        from datetime import timedelta

        student = self.student_id()
        today = now().replace(hour=0, minute=0, second=0, microsecond=0)
        start = iso_day(today)
        end = iso_day(today + timedelta(days=max(1, days)))
        key = f"homework:{student}:{start}:{end}"

        def load():
            payload = self._request(
                "GET",
                "/homework-assignments",
                [
                    ("include", "subject,teacher,teacher.person"),
                    ("filter[student.id]", student),
                    ("filter[dueDate][GE]", start),
                    ("filter[dueDate][LE]", end),
                    ("page[limit]", 100),
                    ("page[offset]", 0),
                    ("fields[homework]", "title,done,dueDateTime,html"),
                    ("fields[subject]", "label,color"),
                ],
            )
            items = deserialize(payload) or []
            if isinstance(items, dict):
                items = [items]
            out = []
            for item in items:
                if not isinstance(item, dict):
                    continue
                out.append(
                    {
                        "id": item.get("id"),
                        "subject": (item.get("subject") or {}).get("label", ""),
                        "title": strip_html(item.get("title") or "") or "(sans titre)",
                        "due": item.get("dueDateTime"),
                        "done": bool(item.get("done")),
                        "text": truncate(strip_html(item.get("html") or ""), 1200),
                        "deliver_online": bool(item.get("deliverWorkOnline")),
                    }
                )
            out.sort(key=lambda item: item.get("due") or "")
            return [item for item in out if include_done or not item["done"]]

        return self._cached(key, HOMEWORK_TTL, load)

    def mark_homework(self, homework_id: str, done: bool = True) -> dict[str, Any]:
        student = self.student_id()
        payload = self._request(
            "PATCH",
            f"/homework-assignments/{homework_id}",
            [("include", "subject"), ("filter[student.id]", student)],
            json_body={
                "data": {
                    "type": "homework",
                    "id": homework_id,
                    "attributes": {"done": bool(done)},
                }
            },
        )
        self.invalidate()
        return deserialize(payload) or {}

    # ------------------------------------------------------------------ messages
    def mail_settings(self) -> dict[str, Any]:
        sub = self.auth.sub
        payload = self._request(
            "GET",
            f"/users-mail-settings/{sub}",
            [("include", "signature,folders,folders.parent")],
        )
        return deserialize(payload) or {}

    def inbox_id(self) -> str:
        folders = self.mail_settings().get("folders") or []
        inbox = next(
            (folder for folder in folders if str(folder.get("type", "")).upper() == "INBOX"),
            None,
        )
        folder = inbox or (folders[0] if folders else None)
        if not folder:
            raise EntError("Aucun dossier de messagerie accessible dans l'ENT.")
        return str(folder.get("id", ""))

    def messages(self, limit: int = 10):
        folder = self.inbox_id()
        key = f"mail:{folder}:{limit}"

        def load():
            payload = self._request(
                "GET",
                "/communications",
                [
                    (
                        "include",
                        "lastParticipation,lastParticipation.sender,"
                        "lastParticipation.sender.person,lastParticipation.sender.technicalUser",
                    ),
                    ("filter[folders.id]", folder),
                    ("page[limit]", limit),
                    ("page[offset]", 0),
                ],
            )
            items = deserialize(payload) or []
            if isinstance(items, dict):
                items = [items]
            out = []
            for item in items:
                if not isinstance(item, dict):
                    continue
                last = item.get("lastParticipation") or {}
                sender = last.get("sender") or {}
                preview = last.get("contentWithoutHtml") or last.get("content") or ""
                unread = bool(item.get("unread")) or not bool(item.get("read", True))
                out.append(
                    {
                        "id": item.get("id"),
                        "subject": item.get("subject") or "(sans objet)",
                        "sender": _person_name(sender) or "—",
                        "date": last.get("dateTime"),
                        "read": not unread,
                        "preview": truncate(strip_html(preview), 160),
                        "replies": int(item.get("participationsNumber") or 1),
                    }
                )
            return out

        return self._cached(key, MAIL_TTL, load)

    def read_message(self, message_id: str) -> dict[str, Any]:
        header = deserialize(
            self._request("GET", f"/communications/{message_id}", [("include", "folder")])
        ) or {}
        participations = deserialize(
            self._request(
                "GET",
                f"/communications/{message_id}/participations",
                [("include", "sender,sender.person,sender.technicalUser,attachments")],
            )
        ) or []
        if isinstance(participations, dict):
            participations = [participations]
        entries = []
        for item in participations:
            if not isinstance(item, dict):
                continue
            entries.append(
                {
                    "from": _person_name(item.get("sender")) or "—",
                    "date": item.get("dateTime"),
                    "text": strip_html(item.get("contentWithoutHtml") or item.get("content") or ""),
                }
            )
        self.invalidate()
        return {
            "id": message_id,
            "subject": header.get("subject") or "(sans objet)",
            "participants": sorted({entry["from"] for entry in entries}),
            "messages": entries,
        }

    # ------------------------------------------------------------------ cours
    def lesson_detail(self, lesson_id: str) -> dict[str, Any]:
        student = self.student_id()
        key = f"lesson:{lesson_id}"

        def load():
            payload = self._request(
                "GET",
                f"/lessons/{lesson_id}",
                [
                    (
                        "include",
                        "teachers,contents,contents.attachments,subject,"
                        "toDoForTheLesson,toDoForTheLesson.subject,"
                        "toDoAfterTheLesson,toDoAfterTheLesson.subject",
                    ),
                    ("filter[student.id]", student),
                ],
            )
            data = deserialize(payload) or {}
            contents = []
            for content in data.get("contents") or []:
                if not isinstance(content, dict):
                    continue
                contents.append(
                    {
                        "title": strip_html(content.get("title") or ""),
                        "text": truncate(strip_html(content.get("html") or ""), 6000),
                        "url": content.get("url") or "",
                        "attachments": [
                            {
                                "id": item.get("id"),
                                "name": item.get("name") or "",
                                "url": item.get("url") or "",
                            }
                            for item in (content.get("attachments") or [])
                            if isinstance(item, dict)
                        ],
                    }
                )
            return {
                "id": data.get("id"),
                "subject": (data.get("subject") or {}).get("label", ""),
                "title": strip_html(data.get("title") or ""),
                "start": data.get("startDateTime"),
                "contents": contents,
            }

        return self._cached(key, LESSON_TTL, load)

    def recent_contents(self, days_back: int = 14, max_lessons: int = 8):
        from datetime import timedelta

        end = now()
        start = end - timedelta(days=max(1, days_back))
        days = self.agenda(iso_day(start), iso_day(end), limit=200)
        candidates = []
        for day in days:
            for lesson in day.get("lessons") or []:
                if lesson.get("has_content") or lesson.get("title"):
                    candidates.append(lesson)
        candidates.sort(key=lambda item: item.get("start") or "", reverse=True)
        out = []
        for lesson in candidates[:max_lessons]:
            try:
                detail = self.lesson_detail(str(lesson["id"]))
            except EntError:
                continue
            if detail.get("contents"):
                out.append(detail)
        return out

    def absences(self, limit: int = 10):
        student = self.student_id()
        payload = self._request(
            "GET",
            "/absence-files",
            [
                ("include", "currentState,currentState.absenceReason"),
                ("filter[student.id]", student),
                ("page[limit]", limit),
                ("page[offset]", 0),
            ],
        )
        items = deserialize(payload) or []
        if isinstance(items, dict):
            items = [items]
        out = []
        for item in items:
            if not isinstance(item, dict):
                continue
            state = item.get("currentState") or {}
            reason = (state.get("absenceReason") or {}).get("longLabel") or ""
            out.append(
                {
                    "id": item.get("id"),
                    "start": item.get("startDateTime"),
                    "end": item.get("endDateTime"),
                    "reason": reason,
                    "justified": bool(state.get("justified")),
                }
            )
        return out

    # ------------------------------------------------------------------ pièces jointes
    def download(self, url: str) -> bytes:
        if not url:
            raise EntError("Lien de pièce jointe vide.")
        target = url if url.startswith("http") else API_BASE + url
        response = self.auth.session.get(target, headers=self.auth.api_headers())
        if response.status >= 400:
            raise EntError(f"Téléchargement impossible ({response.status}).")
        return response.body
