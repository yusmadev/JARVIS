"""Jarvis : assemblage de la boule, du panneau, de l'ENT et du modèle."""

from __future__ import annotations

import ctypes
import logging
import sys
import webbrowser
from datetime import timedelta
from logging.handlers import RotatingFileHandler
from pathlib import Path

from PyQt6.QtCore import QMetaObject, QObject, Qt, QThread, QTimer, pyqtSignal, pyqtSlot
from PyQt6.QtGui import QAction, QGuiApplication
from PyQt6.QtWidgets import QApplication, QFileDialog, QMenu, QSystemTrayIcon

from . import ecoute, paths
from .agent import Agent
from .config import CONFIG, SECRET_NAMES
from .courses import IMAGE_SUFFIXES, TEXT_SUFFIXES, CourseStore
from .ent.auth import AuthError, AuthRequired, EntAuth
from .ent.client import EntClient, EntError
from .hotkey import HotkeyThread
from .llm import LLM
from .moodle.client import MoodleClient
from .pc import PCControl
from .proactive import Proactive, local_greeting
from .reminders import Reminders
from .state import State
from .tools import ToolContext
from .ui.bubble import Bubble
from .ui.orb import OrbWidget
from .ui.tray import TrayIcon
from .ui.window import MainWindow
from .ui.workspace import Workspace
from .util import fmt_day, fmt_short_day, fmt_time, iso_day, now, parse_dt, truncate
from .voice import Recorder, Speaker, Transcriber, VoiceError
from .websearch import WebSearch

LOG = logging.getLogger("jarvis")


# ---------------------------------------------------------------- tâches
class Task(QThread):
    done = pyqtSignal(object)
    failed = pyqtSignal(str)

    def __init__(self, function, *args, **kwargs) -> None:
        super().__init__()
        self._function = function
        self._args = args
        self._kwargs = kwargs

    def run(self) -> None:  # noqa: D102
        try:
            value = self._function(*self._args, **self._kwargs)
        except Exception as error:  # noqa: BLE001 - remonté à l'interface
            LOG.exception("Tâche en échec (%s)", getattr(self._function, "__name__", "?"))
            self.failed.emit(str(error) or error.__class__.__name__)
            return
        self.done.emit(value)


class ScreenCapture(QObject):
    """Capture l'écran sur le fil graphique, même demandée par un outil de fond."""

    def __init__(self, parent=None) -> None:
        super().__init__(parent)
        self._path = ""

    @pyqtSlot()
    def _grab(self) -> None:
        screen = QGuiApplication.primaryScreen()
        if screen is None:
            return
        paths.ensure_dirs()
        target = paths.APP_DIR / "ecran.png"
        if screen.grabWindow(0).save(str(target), "PNG"):
            self._path = str(target)

    def capture(self) -> str | None:
        if QThread.currentThread() is self.thread():
            self._grab()
        else:
            QMetaObject.invokeMethod(self, "_grab", Qt.ConnectionType.BlockingQueuedConnection)
        return self._path or None


# ---------------------------------------------------------------- contrôleur
class Jarvis(QObject):
    proactive_message = pyqtSignal(str)
    draft_ready = pyqtSignal(object)

    def __init__(self, app: QApplication) -> None:
        super().__init__()
        self.app = app
        self.cfg = CONFIG
        self.state = State()
        self.auth = EntAuth(self.cfg)
        self.ent = EntClient(self.cfg, self.auth)
        self.moodle = MoodleClient(self.cfg, self.auth.session)
        self.courses = CourseStore(self.cfg)
        self.llm = LLM(self.cfg, self.state)
        self.web = WebSearch(self.cfg)
        self.pc = PCControl(self.cfg)
        self.reminders = Reminders(self.state)
        self._capture = ScreenCapture(self)
        self.ctx = ToolContext(
            self.cfg,
            self.state,
            self.auth,
            self.ent,
            self.moodle,
            self.courses,
            self.pc,
            llm=self.llm,
            reminders=self.reminders,
            capture_screen=self._capture.capture,
            web=self.web,
        )
        self.agent = Agent(self.cfg, self.state, self.llm, self.ctx)
        self.speaker = Speaker(self.cfg)
        self._hands_free = False
        self._wake: ecoute.WakeListener | None = None
        self._retired_wake: list[ecoute.WakeListener] = []
        self._install_running = False
        self._turns = 0
        self.recorder = Recorder()
        self.transcriber = Transcriber(self.cfg)
        self.proactive = Proactive(
            self.cfg, self.state, self.ent, self.moodle, self.agent, self.proactive_message.emit
        )

        self._tasks: list[Task] = []
        self._busy = False
        self._refreshing = False
        self._proactive_running = False
        self._pending_password = ""
        self._last_advice = ""
        self._hotkey: HotkeyThread | None = None

        self.orb = OrbWidget(int(self.cfg.get("ui.orb_size", 108)))
        self.bubble = Bubble()
        self.panel = Workspace()
        self.window = MainWindow(self.panel)
        self.tray = TrayIcon(self)
        self.speaker.talking.connect(self._on_talking)
        self.ctx.on_draft = self.draft_ready.emit

        self.proactive_message.connect(self._on_proactive)
        self.draft_ready.connect(self._on_draft)

        self._wire()
        for entry in self.state.history(4):
            role = "user" if entry.get("role") == "user" else "jarvis"
            self.panel.add_message(role, str(entry.get("content") or ""))
        self._restore_position()
        self._load_settings()
        self.orb.show()
        self.tray.show()
        self._start_hotkey()
        self._start_timers()

        QTimer.singleShot(700, self._welcome)
        QTimer.singleShot(1600, lambda: self._refresh(force=True))
        QTimer.singleShot(2500, self._maybe_wake)

    # ------------------------------------------------------------------ câblage
    def _wire(self) -> None:
        self.orb.clicked.connect(self._toggle_window)
        self.orb.menu_requested.connect(self._show_menu)
        self.orb.files_dropped.connect(self._add_courses)
        self.orb.drag_finished.connect(self._save_position)
        self.bubble.clicked.connect(lambda: self._open_panel(self.panel.stack.currentIndex()))

        self.window.hidden_to_orb.connect(self._on_window_hidden)
        self.tray.open_requested.connect(lambda: self._open_panel(self.panel.stack.currentIndex()))
        self.tray.talk_requested.connect(self._toggle_mic)
        self.tray.settings_requested.connect(lambda: self._open_panel(3))
        self.tray.quit_requested.connect(self._quit)

        self.panel.submitted.connect(self._ask)
        self.panel.mic_clicked.connect(self._toggle_mic)
        self.panel.closed.connect(self._hide_window)
        self.panel.homework_toggled.connect(self._toggle_homework)
        self.panel.add_courses.connect(self._pick_courses)
        self.panel.search_courses.connect(self._search_courses)
        self.panel.open_ent.connect(self._open_ent)

        self.panel.settings.connect_ent.connect(self._connect_ent)
        self.panel.settings.manual_connect.connect(self._manual_connect)
        self.panel.settings.connect_moodle.connect(self._connect_moodle)
        self.panel.settings.recenter.connect(self._recenter)
        self.panel.settings.clear_history.connect(self._clear_history)
        self.panel.settings.saved.connect(self._save_settings)
        self.panel.settings.preview_voice.connect(self._preview_voice)
        self.panel.settings.wake_toggled.connect(self._toggle_wake)
        self.panel.settings.install_wake.connect(self._install_wake)
        self.panel.settings.remove_wake.connect(self._remove_wake)
        self.panel.page_changed.connect(self._on_page_changed)

    # ------------------------------------------------------------------ démarrage
    def _restore_position(self) -> None:
        x = self.cfg.get("ui.x")
        y = self.cfg.get("ui.y")
        if isinstance(x, int) and isinstance(y, int):
            screen = QGuiApplication.primaryScreen()
            if screen and screen.availableGeometry().contains(x, y):
                self.orb.move(x, y)
                return
        self.orb.place_bottom_center(int(self.cfg.get("ui.bottom_margin", 24) or 24))

    def _save_position(self, _pos) -> None:
        self.cfg.set("ui.x", int(self.orb.x()))
        self.cfg.set("ui.y", int(self.orb.y()))

    def _load_settings(self) -> None:
        secrets = {name: self.cfg.secret(name) for name in SECRET_NAMES}
        self.panel.load_settings(self.cfg.snapshot(), secrets)
        self._wake_refresh()

    def _welcome(self) -> None:
        first = str(self.cfg.get("identity.first_name") or "").strip()
        if not self.auth.connected:
            text = (
                f"{local_greeting(first)} Moi, c'est Jarvis. Clique sur la boule pour m'ouvrir, "
                "clic droit pour me connecter à ton ENT."
            )
            self._show_bubble(text, 10)
        else:
            text = f"{local_greeting(first)} Je veille sur ton emploi du temps."
            if self._last_advice:
                text = self._last_advice
            self._show_bubble(text, 8)

    def _start_hotkey(self) -> None:
        if not self.cfg.get("voice.enabled", True):
            return
        self._hotkey = HotkeyThread(self)
        self._hotkey.talk_started.connect(self._start_recording)
        self._hotkey.talk_stopped.connect(self._stop_recording)
        self._hotkey.emergency.connect(self._emergency)
        self._hotkey.failed.connect(lambda message: self._show_bubble(message, 10))
        self._hotkey.start()

    def _check_silence(self) -> None:
        """Ferme le micro d'une écoute « Hey Jarvis » après un silence."""
        if not self._hands_free or not self.recorder.recording:
            self._listen_timer.stop()
            return
        long_enough = self.recorder.duration() > 1.2 and self.recorder.silence_seconds() > 1.6
        if long_enough or self.recorder.duration() > 15:
            self._stop_recording()

    def _start_timers(self) -> None:
        self._proactive_timer = QTimer(self)
        self._proactive_timer.setInterval(5 * 60 * 1000)
        self._proactive_timer.timeout.connect(lambda: self._run_proactive())
        self._proactive_timer.start()

        self._refresh_timer = QTimer(self)
        self._refresh_timer.setInterval(10 * 60 * 1000)
        self._refresh_timer.timeout.connect(lambda: self._refresh())
        self._refresh_timer.start()

        self._reminder_timer = QTimer(self)
        self._reminder_timer.setInterval(15 * 1000)
        self._reminder_timer.timeout.connect(self._check_reminders)
        self._reminder_timer.start()

        self._listen_timer = QTimer(self)
        self._listen_timer.setInterval(200)
        self._listen_timer.timeout.connect(self._check_silence)

        QTimer.singleShot(5000, lambda: self._run_proactive(morning=True))

    # ------------------------------------------------------------------ fenêtre
    def _toggle_window(self) -> None:
        if self.window.isVisible():
            self._hide_window()
            return
        self._open_panel(self.panel.stack.currentIndex())

    def _open_panel(self, page: int = 0) -> None:
        if page == 3:
            self._load_settings()
        self.panel.set_page(page)
        self.bubble.hide_now()
        # La boule s'efface pendant que la fenêtre occupe l'écran, puis revient.
        self.orb.hide()
        self.window.show_workspace()
        self._refresh()

    def _hide_window(self) -> None:
        self.bubble.hide_now()
        self.window.hide()
        self.orb.show()

    def _on_window_hidden(self) -> None:
        self.orb.show()
        self.tray.showMessage(
            "Jarvis",
            "Je reste dans la boule, sur ton bureau. Clique dessus pour revenir.",
            QSystemTrayIcon.MessageIcon.Information,
            3000,
        )

    def _on_page_changed(self, index: int) -> None:
        if index == 3:
            self._load_settings()

    def _show_menu(self, position) -> None:
        menu = QMenu()
        menu.setStyleSheet(
            "QMenu { background: #FFFFFF; border: 1px solid rgba(99,102,241,40); border-radius: 10px; padding: 6px; }"
            "QMenu::item { padding: 7px 22px; border-radius: 7px; color: #1E1B4B; }"
            "QMenu::item:selected { background: #EEF2FF; color: #4F46E5; }"
        )
        actions = [
            ("Ouvrir Jarvis", lambda: self._open_panel(self.panel.stack.currentIndex())),
            ("Aujourd'hui", lambda: self._open_panel(0)),
            ("Devoirs", lambda: self._open_panel(1)),
            ("Mes cours", lambda: self._open_panel(2)),
            ("Réglages", lambda: self._open_panel(3)),
        ]
        for label, callback in actions:
            action = QAction(label, menu)
            action.triggered.connect(callback)
            menu.addAction(action)
        menu.addSeparator()
        recenter = QAction("Recentrer la boule", menu)
        recenter.triggered.connect(self._recenter)
        menu.addAction(recenter)
        quit_action = QAction("Quitter", menu)
        quit_action.triggered.connect(self._quit)
        menu.addAction(quit_action)
        menu.exec(position)

    def _recenter(self) -> None:
        self.cfg.set("ui.x", None)
        self.cfg.set("ui.y", None)
        self.orb.place_bottom_center(int(self.cfg.get("ui.bottom_margin", 24) or 24))

    # ------------------------------------------------------------------ bulle & parole
    def _show_bubble(self, text: str, seconds: int = 8) -> None:
        """Légende sombre au-dessus de la boule, seulement quand la fenêtre est fermée."""
        if self.window.isVisible():
            return
        text = truncate(text, 260, "…")
        if not text:
            return
        geometry = self.orb.geometry()
        self.bubble.show_text(
            text,
            seconds=seconds,
            anchor_bottom=geometry.top() - 6,
            center_x=geometry.center().x(),
        )

    def _say(self, text: str, seconds: int = 8) -> None:
        text = (text or "").strip()
        if not text:
            return
        self._show_bubble(text, seconds)
        self.panel.add_message("jarvis", text)
        self.speaker.say(text)

    def _on_talking(self, speaking: bool) -> None:
        if speaking:
            # Ne pas s'entendre soi-même prononcer « Hey Jarvis ».
            self._retire_wake()
            if not self.recorder.recording:
                self.orb.set_state("talking")
        elif not self._busy and not self.recorder.recording:
            self.orb.set_state("idle")
            self._maybe_wake()

    def _preview_voice(self, voice: str) -> None:
        """Fait écouter la voix choisie dans les réglages, tout de suite."""
        self.speaker.preview(
            "Bonjour, c'est Jarvis. Voilà ma voix : dis-moi si elle te plaît.", voice
        )

    # ------------------------------------------------------------------ tâches
    def _run_task(self, task: Task) -> None:
        self._tasks.append(task)

        def cleanup() -> None:
            if task in self._tasks:
                self._tasks.remove(task)

        task.finished.connect(cleanup)
        task.start()

    # ------------------------------------------------------------------ questions
    def _ask(self, question: str) -> None:
        question = (question or "").strip()
        if not question:
            return
        if self._busy:
            self._show_bubble("Je termine ce que je fais, une seconde.", 4)
            return
        self._busy = True
        self.panel.add_message("user", question)
        self.panel.set_busy(True)
        self.orb.set_state("thinking")
        task = Task(self.agent.ask, question)
        task.done.connect(self._on_answer)
        task.failed.connect(self._on_task_error)
        self._run_task(task)

    def _on_answer(self, answer) -> None:
        self._busy = False
        self.panel.set_busy(False)
        self.orb.set_state("idle")
        self.panel.set_status("connecté" if self.auth.connected else "hors ligne", self.auth.connected)
        self._say(str(answer), 9)
        self._turns += 1
        if self._turns % 10 == 0:
            task = Task(self.agent.consolidate)
            task.failed.connect(lambda message: LOG.info("Mémoire : %s", message))
            self._run_task(task)

    def _on_task_error(self, message: str) -> None:
        self._busy = False
        self.panel.set_busy(False)
        self.orb.set_state("idle")
        text = f"Je n'ai pas pu terminer : {message}"
        self._show_bubble(text, 9)
        self.panel.add_message("jarvis", text)
        self._maybe_wake()

    # ------------------------------------------------------------------ voix
    def _start_recording(self, hands_free: bool = False) -> None:
        self._retire_wake()
        self._hands_free = bool(hands_free)
        try:
            self.recorder.start()
        except VoiceError as error:
            self._hands_free = False
            self._show_bubble(str(error), 7)
            self._maybe_wake()
            return
        self.orb.set_state("listening")
        self.panel.set_status("je t'écoute…", True)
        self.speaker.stop()
        if self._hands_free:
            # Sans touche à relâcher : on coupe au premier silence.
            self._listen_timer.start()

    def _stop_recording(self) -> None:
        self._listen_timer.stop()
        self._hands_free = False
        path = self.recorder.stop()
        self.orb.set_state("idle")
        self.panel.set_status("connecté" if self.auth.connected else "hors ligne", self.auth.connected)
        if not path:
            self._maybe_wake()
            return
        self._transcribe(path)

    def _toggle_mic(self) -> None:
        if self.recorder.recording:
            self._stop_recording()
        else:
            self._start_recording()

    def _transcribe(self, path: str) -> None:
        self.orb.set_state("thinking")
        self.panel.set_busy(True)
        task = Task(self.transcriber.transcribe, path)
        task.done.connect(self._on_transcript)
        task.failed.connect(self._on_transcript_error)
        self._run_task(task)

    def _on_transcript(self, text) -> None:
        self.panel.set_busy(False)
        self.orb.set_state("idle")
        self._ask(str(text))

    def _on_transcript_error(self, message: str) -> None:
        self.panel.set_busy(False)
        self.orb.set_state("idle")
        self._show_bubble(f"Je n'ai pas compris : {message}", 7)
        self._maybe_wake()

    def _emergency(self) -> None:
        self._listen_timer.stop()
        self._hands_free = False
        self._retire_wake()
        self.speaker.stop()
        self.recorder.stop()
        self.orb.set_state("idle")
        self.panel.set_busy(False)
        self._busy = False
        self._show_bubble("J'arrête.", 4)

    # ------------------------------------------------------------------ écoute
    def _maybe_wake(self) -> None:
        """Écoute « Hey Jarvis » en fond, si le module est là et que rien ne parle."""
        if self._wake is not None or not self.cfg.get("wake.enabled", False):
            return
        if self.recorder.recording or self._busy or not ecoute.installed():
            return
        threshold = float(self.cfg.get("wake.threshold", 0.55) or 0.55)
        listener = ecoute.WakeListener(threshold, self)
        listener.detected.connect(self._on_wake_detected)
        listener.failed.connect(self._on_wake_failed)
        self._wake = listener
        listener.start()

    def _retire_wake(self, wait: bool = False) -> None:
        """Rend le micro à l'enregistrement sans bloquer l'interface."""
        listener, self._wake = self._wake, None
        if listener is None:
            return
        if listener.isFinished():
            return
        self._retired_wake.append(listener)
        listener.finished.connect(lambda item=listener: self._forget_wake(item))
        if wait:
            listener.stop()
        else:
            listener.request_stop()

    def _forget_wake(self, listener) -> None:
        if listener in self._retired_wake:
            self._retired_wake.remove(listener)

    def _on_wake_detected(self) -> None:
        self._retire_wake()
        if self._busy or self.recorder.recording:
            return
        self._start_recording(hands_free=True)

    def _on_wake_failed(self, message: str) -> None:
        self._retire_wake()
        LOG.info("Mot d'activation : %s", message)
        self.cfg.set("wake.enabled", False)
        self._wake_refresh()
        self._show_bubble(message, 9)

    def _toggle_wake(self, enabled: bool) -> None:
        self.cfg.set("wake.enabled", bool(enabled))
        if enabled:
            if not ecoute.installed():
                self._show_bubble("Télécharge d'abord le module d'écoute, juste en dessous.", 9)
            else:
                self._maybe_wake()
        else:
            self._retire_wake()
        self._wake_refresh()

    def _wake_refresh(self) -> None:
        busy = f"Téléchargement du module ({ecoute.download_mb()} Mo)…" if self._install_running else ""
        self.panel.settings.refresh_wake(
            ecoute.installed(), bool(self.cfg.get("wake.enabled", False)), busy
        )

    def _install_wake(self) -> None:
        if self._install_running:
            return
        self._install_running = True
        self._wake_refresh()
        task = Task(ecoute.install)
        task.done.connect(self._on_wake_installed)
        task.failed.connect(self._on_wake_install_failed)
        self._run_task(task)

    def _on_wake_installed(self, size) -> None:
        self._install_running = False
        self.cfg.set("wake.enabled", True)
        self._wake_refresh()
        self._show_bubble("« Hey Jarvis » est prêt : dis-le, puis parle.", 11)
        self._maybe_wake()

    def _on_wake_install_failed(self, message: str) -> None:
        self._install_running = False
        self._wake_refresh()
        self._show_bubble(f"Téléchargement impossible : {message}", 10)

    def _remove_wake(self) -> None:
        self._retire_wake(wait=True)
        self.cfg.set("wake.enabled", False)
        ecoute.remove()
        self._wake_refresh()
        self._show_bubble("Module d'écoute retiré, l'espace disque est libéré.", 8)

    # ------------------------------------------------------------------ données
    def _refresh(self, force: bool = False) -> None:
        if self._refreshing:
            return
        if not self.auth.connected:
            self.panel.set_status("hors ligne", False)
            return
        self._refreshing = True
        task = Task(self._collect)
        task.done.connect(self._apply_data)
        task.failed.connect(self._on_refresh_error)
        self._run_task(task)

    def _collect(self) -> dict:
        from datetime import timedelta

        today = now().replace(hour=0, minute=0, second=0, microsecond=0)
        payload: dict = {"homework": [], "messages": [], "moodle": [], "agenda": []}
        try:
            payload["info"] = self.ent.user_info()
        except (EntError, AuthRequired):
            payload["info"] = {}
        try:
            payload["agenda"] = self.ent.agenda(iso_day(today), iso_day(today + timedelta(days=7)))
        except (EntError, AuthRequired):
            payload["agenda"] = []
        try:
            payload["homework"] = self.ent.homework(10)
        except (EntError, AuthRequired):
            payload["homework"] = []
        try:
            payload["messages"] = self.ent.messages(8)
        except (EntError, AuthRequired):
            payload["messages"] = []
        try:
            payload["moodle"] = self.moodle.assignment_events(7)
        except Exception:  # noqa: BLE001 - Moodle facultatif
            payload["moodle"] = []
        return payload

    def _apply_data(self, payload) -> None:
        self._refreshing = False
        self.panel.set_status("connecté", True)
        data = payload or {}
        today_data = self._today_data(data)
        self.panel.update_today(today_data)
        self.panel.set_homework(today_data["homework_full"])

    def _on_refresh_error(self, message: str) -> None:
        self._refreshing = False
        self.panel.set_status("ENT indisponible", False)
        self._show_bubble(f"Je n'arrive pas à joindre l'ENT : {message}", 8)

    def _today_data(self, payload: dict) -> dict:
        first = str(self.cfg.get("identity.first_name") or "").strip()
        agenda = payload.get("agenda") or []
        lessons = [lesson for day in agenda for lesson in day.get("lessons") or []]
        lessons.sort(key=lambda item: item.get("start") or "")

        next_lesson = None
        for lesson in lessons:
            start = parse_dt(lesson.get("start"))
            if not start or lesson.get("canceled"):
                continue
            if start >= now() - timedelta(minutes=30):
                next_lesson = {
                    "subject": lesson.get("subject"),
                    "title": lesson.get("title"),
                    "room": lesson.get("room"),
                    "canceled": lesson.get("canceled"),
                    "when": self._when_label(start),
                }
                break

        overlay = self.state.homework_done()
        homework_rows = []
        for item in payload.get("homework") or []:
            due = parse_dt(item.get("due"))
            done = bool(item.get("done")) or item.get("id") in overlay
            homework_rows.append(
                {
                    "id": item.get("id"),
                    "title": item.get("title"),
                    "subject": item.get("subject"),
                    "due": item.get("due"),
                    "due_label": f"{fmt_short_day(due)} à {fmt_time(due)}" if due else "sans échéance",
                    "done": done,
                    "late": bool(due and due < now() and not done),
                }
            )
        homework_rows.sort(key=lambda item: (item["done"], item.get("due") or "9999"))
        pending = [item for item in homework_rows if not item["done"]]

        unread = [
            {"subject": item.get("subject"), "sender": item.get("sender")}
            for item in payload.get("messages") or []
            if not item.get("read")
        ]

        notes = []
        for item in self.state.find_notes("", 3):
            moment = parse_dt(item.get("at"))
            notes.append(
                {
                    "text": item.get("text"),
                    "when": f"{fmt_short_day(moment)} à {fmt_time(moment)}" if moment else "",
                }
            )

        reminders = []
        for item in self.reminders.pending()[:3]:
            when = parse_dt(item.get("due"))
            reminders.append(
                {
                    "text": item.get("text"),
                    "when": f"{fmt_short_day(when)} à {fmt_time(when)}" if when else "",
                }
            )

        return {
            "greeting": local_greeting(first),
            "subtitle": f"{fmt_day(now())} · {fmt_time(now())}",
            "advice": self._last_advice,
            "next": next_lesson,
            "homework": pending[:3],
            "homework_full": homework_rows,
            "unread": unread[:3],
            "moodle": payload.get("moodle") or [],
            "reminders": reminders,
            "notes": notes,
        }

    @staticmethod
    def _when_label(moment) -> str:
        from datetime import timedelta

        delta_days = (moment.date() - now().date()).days
        prefix = "aujourd'hui" if delta_days == 0 else "demain" if delta_days == 1 else fmt_day(moment)
        return f"{prefix} à {fmt_time(moment)}"

    def _toggle_homework(self, homework_id: str, done: bool) -> None:
        self.state.mark_homework(homework_id, done)
        task = Task(self._mark_homework, homework_id, done)
        task.done.connect(lambda _result: self._refresh(force=True))
        task.failed.connect(lambda message: self._show_bubble(message, 6))
        self._run_task(task)

    def _mark_homework(self, homework_id: str, done: bool) -> bool:
        self.ent.mark_homework(homework_id, done)
        return True

    def _search_courses(self, query: str) -> None:
        if not query.strip():
            self.panel.set_courses([], self.courses.count())
            return
        self.panel.set_courses(self.courses.search(query), self.courses.count())

    def _pick_courses(self) -> None:
        files, _filter = QFileDialog.getOpenFileNames(
            None,
            "Ajouter des cours",
            str(Path.home()),
            "Cours (*.pdf *.docx *.txt *.md *.png *.jpg *.jpeg *.webp)",
        )
        if files:
            self._add_courses(files)

    def _add_courses(self, files: list[str]) -> None:
        self._show_bubble("Je lis tes cours…", 5)
        task = Task(self._import_courses, files)
        task.done.connect(self._on_courses_added)
        task.failed.connect(self._on_task_error)
        self._run_task(task)

    def _import_courses(self, files: list[str]) -> dict:
        added, errors = self.courses.add(files, "", self.llm.transcribe_image)
        return {"added": added, "errors": errors}

    def _on_courses_added(self, result) -> None:
        added = (result or {}).get("added") or []
        errors = (result or {}).get("errors") or []
        if added:
            self._show_bubble(f"{len(added)} cours ajouté(s) à ma bibliothèque.", 6)
        if errors:
            self.panel.add_message("jarvis", "Certains fichiers n'ont pas pu être lus : " + " ; ".join(errors[:3]))
        self.panel.set_courses(self.courses.search(""), self.courses.count())

    # ------------------------------------------------------------------ proactive
    def _run_proactive(self, morning: bool = False) -> None:
        if self._proactive_running or not self.auth.connected:
            return
        self._proactive_running = True
        task = Task(self.proactive.tick, morning=morning)
        task.done.connect(lambda _result: setattr(self, "_proactive_running", False))
        task.failed.connect(self._on_proactive_error)
        self._run_task(task)

    def _check_reminders(self) -> None:
        due = self.reminders.due()
        for item in due:
            self._say(f"Rappel : {item.get('text')}", 16)
        if due and self.window.isVisible():
            self._refresh()

    def _on_proactive_error(self, message: str) -> None:
        self._proactive_running = False
        LOG.debug("Proactive : %s", message)

    def _on_proactive(self, text: str) -> None:
        self._last_advice = text
        self._say(text, 14)
        if self.window.isVisible():
            self._refresh()

    def _on_draft(self, draft) -> None:
        if not isinstance(draft, dict):
            return
        body = (
            f"Brouillon pour {draft.get('to') or 'le destinataire'} — {draft.get('subject') or ''}\n\n"
            f"{draft.get('body') or ''}"
        )
        self.panel.add_message("jarvis", body)
        self._show_bubble("Brouillon prêt : relis-le et envoie-le depuis la messagerie.", 9)

    # ------------------------------------------------------------------ connexions
    def _credentials(self) -> tuple[str, str]:
        username = self.panel.settings.username.text().strip() or str(self.cfg.get("ent.username") or "")
        password = self.panel.settings.password.text() or self.cfg.secret("educonnect_password")
        return username, password

    def _connect_ent(self) -> None:
        username, password = self._credentials()
        if not username or not password:
            self.panel.set_page(3)
            self._show_bubble("Renseigne ton identifiant et ton mot de passe ÉduConnect.", 8)
            return
        self._pending_password = password
        self.panel.set_status("connexion…", True)
        self.panel.settings.ent_status.setText("Connexion en cours…")
        task = Task(self.auth.login, username, password)
        task.done.connect(self._on_login)
        task.failed.connect(self._on_login_failed)
        self._run_task(task)

    def _on_login(self, identity) -> None:
        username, password = self._credentials()
        if username:
            self.cfg.set("ent.username", username)
        if self._pending_password:
            self.cfg.set_secret("educonnect_password", self._pending_password)
            self._pending_password = ""
        school = ""
        if isinstance(identity, dict):
            school = str(identity.get("school_name") or "")
        self.panel.set_status("connecté", True)
        self.panel.set_busy(False)
        self._load_settings()
        self._show_bubble(f"Connecté à {school or 'ton ENT'}.", 7)
        self._refresh(force=True)
        if username and password:
            task = Task(self.moodle.connect, username, password)
            task.done.connect(lambda _ok: self._show_bubble("Moodle est relié aussi.", 5))
            task.failed.connect(lambda message: LOG.info("Moodle : %s", message))
            self._run_task(task)

    def _on_login_failed(self, message: str) -> None:
        self.panel.set_status("connexion refusée", False)
        self.panel.set_busy(False)
        self.panel.settings.ent_status.setText(message)
        self._show_bubble(message, 10)

    def _manual_connect(self, callback_url: str) -> None:
        if not callback_url:
            url, _state, _nonce = self.auth.authorize_url()
            webbrowser.open(url)
            self._show_bubble("Connecte-toi dans le navigateur, puis colle l'URL de retour ici.", 12)
            return
        task = Task(self.auth.manual_callback, callback_url)
        task.done.connect(self._on_login)
        task.failed.connect(self._on_login_failed)
        self._run_task(task)

    def _connect_moodle(self) -> None:
        username, password = self._credentials()
        if not username or not password:
            self.panel.set_page(3)
            self._show_bubble("Renseigne d'abord tes identifiants ÉduConnect.", 8)
            return
        self.panel.settings.ent_status.setText("Connexion à Moodle…")
        task = Task(self.moodle.connect, username, password)
        task.done.connect(lambda _ok: self._show_bubble("Moodle est connecté.", 6))
        task.failed.connect(lambda message: self._show_bubble(f"Moodle : {message}", 10))
        self._run_task(task)

    def _open_ent(self) -> None:
        webbrowser.open("https://www.monbureaunumerique.fr/")

    # ------------------------------------------------------------------ réglages
    def _save_settings(self, values: dict) -> None:
        if values.get("username"):
            self.cfg.set("ent.username", values["username"])
        if values.get("password"):
            self.cfg.set_secret("educonnect_password", values["password"])
        for key, name in (
            ("groq", "groq_api_key"),
            ("gemini", "gemini_api_key"),
            ("openrouter", "openrouter_api_key"),
            ("exa", "exa_api_key"),
        ):
            if values.get(key):
                self.cfg.set_secret(name, values[key])
        self.cfg.set("voice.enabled", bool(values.get("voice_enabled", True)))
        self.cfg.set("voice.tts", bool(values.get("tts", True)))
        self.cfg.set("voice.rate", int(values.get("rate", 0)))
        self.cfg.set("voice.neural_voice", str(values.get("neural_voice") or "fr-FR-DeniseNeural"))
        self.cfg.set("pc.enabled", bool(values.get("pc_enabled", False)))
        self.cfg.set("pc.apps", values.get("apps") or {})
        self.cfg.set("llm.screen_vision", bool(values.get("screen_vision", False)))
        self.cfg.set("llm.tone", str(values.get("tone") or "direct"))
        self.cfg.set("autostart", bool(values.get("autostart", False)))
        self._apply_autostart(bool(values.get("autostart", False)))
        self.panel.settings.password.setText("")
        self._load_settings()
        self._show_bubble("C'est enregistré.", 5)
        if values.get("password") and not self.auth.connected:
            self._connect_ent()

    def _apply_autostart(self, enabled: bool) -> None:
        try:
            import winreg

            key = winreg.OpenKey(
                winreg.HKEY_CURRENT_USER,
                r"Software\Microsoft\Windows\CurrentVersion\Run",
                0,
                winreg.KEY_SET_VALUE,
            )
            if enabled:
                if getattr(sys, "frozen", False):
                    command = f'"{sys.executable}"'
                else:
                    pythonw = Path(sys.executable).with_name("pythonw.exe")
                    launcher = Path(__file__).resolve().parent.parent / "run.py"
                    command = f'"{pythonw}" "{launcher}"'
                winreg.SetValueEx(key, "Jarvis", 0, winreg.REG_SZ, command)
            else:
                try:
                    winreg.DeleteValue(key, "Jarvis")
                except FileNotFoundError:
                    pass
            winreg.CloseKey(key)
        except OSError as error:
            LOG.warning("Démarrage automatique : %s", error)

    def _clear_history(self) -> None:
        self.state.clear_history()
        self.panel.clear_chat()
        self._show_bubble("Historique effacé.", 4)

    # ------------------------------------------------------------------ fermeture
    def _quit(self) -> None:
        self._retire_wake(wait=True)
        self._save_position(None)
        if self._hotkey is not None:
            self._hotkey.stop()
            self._hotkey.wait(800)
        self.speaker.shutdown()
        self.bubble.hide_now()
        self.window.quit_for_real()
        self.tray.hide()
        self.orb.hide()
        self.app.quit()


# ---------------------------------------------------------------- entrée
def _single_instance() -> bool:
    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
    handle = kernel32.CreateMutexW(None, False, "Local\\JarvisSkolengo")
    if kernel32.GetLastError() == 183:  # ERROR_ALREADY_EXISTS
        return False
    globals()["_MUTEX"] = handle
    return True


def _setup_logging() -> None:
    paths.ensure_dirs()
    handler = RotatingFileHandler(paths.LOG_PATH, maxBytes=1_000_000, backupCount=2, encoding="utf-8")
    handler.setFormatter(logging.Formatter("%(asctime)s %(levelname)s %(name)s : %(message)s"))
    root = logging.getLogger()
    root.setLevel(logging.INFO)
    root.addHandler(handler)


def _voice_probe() -> int:
    """Diagnostic : vérifie que la voix neuronale répond depuis l'exécutable."""
    from .voice import VoiceError, synthesize

    text = "Bonjour. C'est Jarvis. Tu as un contrôle d'histoire lundi à huit heures."
    try:
        path = synthesize(text, str(CONFIG.get("voice.neural_voice") or ""))
    except VoiceError as error:
        LOG.error("Voix neuronale indisponible : %s", error)
        return 2
    size = Path(path).stat().st_size
    LOG.info("Voix neuronale : MP3 de %d octets (%s)", size, path)
    Path(path).unlink(missing_ok=True)
    return 0


def _wake_probe() -> int:
    """Diagnostic : le module d'écoute se charge-t-il depuis Jarvis.exe ?"""
    try:
        detail = ecoute.probe()
    except Exception as error:  # noqa: BLE001 - diagnostic
        LOG.error("Module d'écoute indisponible : %s", error)
        return 2
    LOG.info("Module d'écoute : %s", detail)
    return 0


def main() -> int:
    _setup_logging()
    if "--voice-probe" in sys.argv:
        return _voice_probe()
    if "--wake-probe" in sys.argv:
        return _wake_probe()
    if not _single_instance():
        return 0
    app = QApplication(sys.argv)
    app.setApplicationName("Jarvis")
    app.setQuitOnLastWindowClosed(False)
    controller = Jarvis(app)
    app._jarvis = controller  # type: ignore[attr-defined]
    return app.exec()


if __name__ == "__main__":
    raise SystemExit(main())
