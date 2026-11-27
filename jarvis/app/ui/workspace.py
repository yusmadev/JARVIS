"""L'interface de Jarvis : une vraie fenêtre plein écran, posée et lisible.

À gauche les pages utiles (aujourd'hui, devoirs, cours, réglages), à droite la
conversation qui occupe toute la place. La boule, elle, reste sur le bureau :
fermer cette fenêtre ne fait que la réduire.
"""

from __future__ import annotations

from PyQt6.QtCore import Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QFont
from PyQt6.QtWidgets import (
    QFrame,
    QGridLayout,
    QHBoxLayout,
    QLabel,
    QLineEdit,
    QPushButton,
    QScrollArea,
    QStackedWidget,
    QVBoxLayout,
    QWidget,
)

from . import theme
from .panel import CoursesPage, HomeworkPage, MicButton, MiniOrb, TodayPage, _clear
from .settings import SettingsPage


class Workspace(QWidget):
    submitted = pyqtSignal(str)
    mic_clicked = pyqtSignal()
    closed = pyqtSignal()
    homework_toggled = pyqtSignal(str, bool)
    add_courses = pyqtSignal()
    search_courses = pyqtSignal(str)
    open_ent = pyqtSignal()
    page_changed = pyqtSignal(int)

    def __init__(self) -> None:
        super().__init__()
        self.setObjectName("workspace")
        self.setStyleSheet(theme.PANEL_QSS + theme.WORKSPACE_QSS)

        root = QVBoxLayout(self)
        root.setContentsMargins(26, 20, 26, 20)
        root.setSpacing(16)

        # ---------------------------------------------------------- en-tête
        header = QHBoxLayout()
        header.setSpacing(11)
        header.addWidget(MiniOrb(32))

        titles = QVBoxLayout()
        titles.setSpacing(0)
        self.brand = QLabel("Jar<span style='color:#8B5CF6'>vis</span>")
        self.brand.setObjectName("brand")
        self.brand.setTextFormat(Qt.TextFormat.RichText)
        self.brand.setFont(theme.font(17, QFont.Weight.Bold))
        titles.addWidget(self.brand)
        self.caption = QLabel("Assistant scolaire · tout reste sur ton PC")
        self.caption.setObjectName("subtitle")
        self.caption.setFont(theme.font(8.5))
        titles.addWidget(self.caption)
        header.addLayout(titles)
        header.addStretch()

        self.status = QLabel("hors ligne")
        self.status.setObjectName("pill")
        self.status.setFont(theme.font(8, QFont.Weight.DemiBold))
        header.addWidget(self.status)

        hide_button = QPushButton("Réduire dans la boule")
        hide_button.setObjectName("ghost")
        hide_button.setCursor(Qt.CursorShape.PointingHandCursor)
        hide_button.setFont(theme.font(8.5, QFont.Weight.DemiBold))
        hide_button.clicked.connect(self._close)
        header.addWidget(hide_button)

        close = QPushButton("×")
        close.setObjectName("close")
        close.setFixedSize(32, 32)
        close.setCursor(Qt.CursorShape.PointingHandCursor)
        close.setToolTip("Fermer la fenêtre (la boule reste)")
        close.clicked.connect(self._close)
        header.addWidget(close)
        root.addLayout(header)

        # ---------------------------------------------------------- corps
        body = QHBoxLayout()
        body.setSpacing(18)

        self.sidebar = QFrame()
        self.sidebar.setObjectName("sidebar")
        self.sidebar.setFixedWidth(408)
        side = QVBoxLayout(self.sidebar)
        side.setContentsMargins(16, 16, 16, 16)
        side.setSpacing(12)

        nav = QGridLayout()
        nav.setSpacing(6)
        self._nav_buttons: list[QPushButton] = []
        for index, label in enumerate(("Aujourd'hui", "Devoirs", "Mes cours", "Réglages")):
            button = QPushButton(label)
            button.setObjectName("nav")
            button.setCheckable(True)
            button.setAutoExclusive(True)
            button.setCursor(Qt.CursorShape.PointingHandCursor)
            button.setFont(theme.font(8.5, QFont.Weight.DemiBold))
            button.clicked.connect(lambda _checked=False, i=index: self.set_page(i))
            nav.addWidget(button, index // 2, index % 2)
            self._nav_buttons.append(button)
        self._nav_buttons[0].setChecked(True)
        side.addLayout(nav)

        self.stack = QStackedWidget()
        self.today = TodayPage()
        self.homework = HomeworkPage()
        self.courses = CoursesPage()
        self.settings = SettingsPage()
        self.today.open_ent.connect(self.open_ent.emit)
        self.homework.toggled.connect(self.homework_toggled.emit)
        self.courses.search_requested.connect(self.search_courses.emit)
        self.courses.add_requested.connect(self.add_courses.emit)
        for page in (self.today, self.homework, self.courses, self.settings):
            self.stack.addWidget(page)
        side.addWidget(self.stack, 1)
        body.addWidget(self.sidebar)

        # ---------------------------------------------------------- conversation
        chat_card = QFrame()
        chat_card.setObjectName("chatCard")
        chat = QVBoxLayout(chat_card)
        chat.setContentsMargins(22, 18, 22, 18)
        chat.setSpacing(12)

        chat_header = QHBoxLayout()
        title = QLabel("Conversation")
        title.setObjectName("chatTitle")
        title.setFont(theme.font(12, QFont.Weight.DemiBold))
        chat_header.addWidget(title)
        chat_header.addStretch()
        chat_hint = QLabel("Ctrl + Alt + Espace pour parler")
        chat_hint.setObjectName("chatHint")
        chat_hint.setFont(theme.font(8))
        chat_header.addWidget(chat_hint)
        chat.addLayout(chat_header)

        self.chat_scroll = QScrollArea()
        self.chat_scroll.setWidgetResizable(True)
        self.chat_scroll.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        chat_holder = QWidget()
        chat_holder.setObjectName("scrollHost")
        chat_holder.setStyleSheet("#scrollHost { background: transparent; }")
        self.chat_layout = QVBoxLayout(chat_holder)
        self.chat_layout.setContentsMargins(0, 0, 6, 0)
        self.chat_layout.setSpacing(8)
        self.chat_layout.addStretch()
        self.chat_scroll.setWidget(chat_holder)
        chat.addWidget(self.chat_scroll, 1)

        input_row = QHBoxLayout()
        input_row.setSpacing(9)
        self.input = QLineEdit()
        self.input.setObjectName("input")
        self.input.setPlaceholderText("Demande-moi quelque chose…")
        self.input.setFont(theme.font(10.5))
        self.input.setMinimumHeight(46)
        self.input.returnPressed.connect(self._submit)
        input_row.addWidget(self.input, 1)
        self.mic = MicButton()
        self.mic.clicked.connect(self.mic_clicked.emit)
        input_row.addWidget(self.mic)
        chat.addLayout(input_row)

        self.hint = QLabel(
            "Maintiens Ctrl + Alt + Espace pour parler · Ctrl + Alt + S pour m'arrêter · "
            "dépose un cours sur la boule pour l'ajouter"
        )
        self.hint.setObjectName("hint")
        self.hint.setFont(theme.font(7.5))
        self.hint.setAlignment(Qt.AlignmentFlag.AlignHCenter)
        chat.addWidget(self.hint)
        body.addWidget(chat_card, 1)

        root.addLayout(body, 1)

        self.settings.saved.connect(self._on_settings_saved)

    # ------------------------------------------------------------------ affichage
    def _close(self) -> None:
        self.closed.emit()

    def set_page(self, index: int) -> None:
        self.stack.setCurrentIndex(index)
        if 0 <= index < len(self._nav_buttons):
            self._nav_buttons[index].setChecked(True)
        self.page_changed.emit(index)

    def focus_input(self) -> None:
        self.input.setFocus()
        self.input.selectAll()

    def set_status(self, text: str, ok: bool = True) -> None:
        self.status.setText(text)
        self.status.setObjectName("pill" if ok else "pillWarn")
        self.status.style().unpolish(self.status)
        self.status.style().polish(self.status)

    def set_busy(self, busy: bool) -> None:
        self.input.setEnabled(not busy)
        self.mic.setEnabled(not busy)
        if busy:
            self.set_status("je réfléchis…", ok=True)
            self.input.setPlaceholderText("Je réfléchis…")
        else:
            self.input.setPlaceholderText("Demande-moi quelque chose…")

    # ------------------------------------------------------------------ données
    def update_today(self, data: dict) -> None:
        self.today.update_data(data)

    def set_homework(self, items: list[dict]) -> None:
        self.homework.set_items(items)

    def set_courses(self, hits: list[dict], total: int) -> None:
        self.courses.set_results(hits, total)

    def load_settings(self, values: dict, secrets: dict) -> None:
        self.settings.load(values, secrets)

    # ------------------------------------------------------------------ conversation
    def add_message(self, role: str, text: str) -> None:
        text = (text or "").strip()
        if not text:
            return
        label = QLabel(text)
        label.setWordWrap(True)
        label.setTextInteractionFlags(Qt.TextInteractionFlag.TextSelectableByMouse)
        label.setFont(theme.font(9.5))
        # Largeur naturelle : une bulle courte reste courte, une longue se déplie.
        natural = 110 + len(text) * 7.6
        ceiling = 560 if role == "jarvis" else 430
        label.setFixedWidth(int(min(ceiling, max(200, natural))))
        label.setObjectName("userBubble" if role == "user" else "jarvisBubble")
        row = QHBoxLayout()
        row.setContentsMargins(0, 0, 0, 0)
        if role == "user":
            row.addStretch()
            row.addWidget(label)
        else:
            row.addWidget(label)
            row.addStretch()
        self.chat_layout.insertLayout(self.chat_layout.count() - 1, row)
        QTimer.singleShot(30, self._scroll_chat)

    def _scroll_chat(self) -> None:
        bar = self.chat_scroll.verticalScrollBar()
        bar.setValue(bar.maximum())

    def clear_chat(self) -> None:
        _clear(self.chat_layout)
        self.chat_layout.addStretch()

    def _submit(self) -> None:
        text = self.input.text().strip()
        if not text:
            return
        self.input.clear()
        self.submitted.emit(text)

    def _on_settings_saved(self, values: dict) -> None:
        self.set_status("enregistré", ok=True)
