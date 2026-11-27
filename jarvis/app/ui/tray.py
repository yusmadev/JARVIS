"""L'icône de la zone de notification : rouvrir, parler, quitter."""

from __future__ import annotations

from PyQt6.QtCore import pyqtSignal
from PyQt6.QtGui import QAction
from PyQt6.QtWidgets import QMenu, QSystemTrayIcon

from .icons import orb_icon


class TrayIcon(QSystemTrayIcon):
    open_requested = pyqtSignal()
    talk_requested = pyqtSignal()
    settings_requested = pyqtSignal()
    quit_requested = pyqtSignal()

    def __init__(self, parent=None) -> None:
        super().__init__(orb_icon(64), parent)
        self.setToolTip("Jarvis — assistant scolaire")

        menu = QMenu()
        menu.setStyleSheet(
            "QMenu { background: #FFFFFF; border: 1px solid rgba(99,102,241,40);"
            " border-radius: 10px; padding: 6px; }"
            "QMenu::item { padding: 7px 22px; border-radius: 7px; color: #1E1B4B; }"
            "QMenu::item:selected { background: #EEF2FF; color: #4F46E5; }"
        )
        for label, signal in (
            ("Ouvrir Jarvis", self.open_requested),
            ("Parler maintenant", self.talk_requested),
            ("Réglages", self.settings_requested),
        ):
            action = QAction(label, menu)
            action.triggered.connect(signal.emit)
            menu.addAction(action)
        menu.addSeparator()
        quit_action = QAction("Quitter Jarvis", menu)
        quit_action.triggered.connect(self.quit_requested.emit)
        menu.addAction(quit_action)

        self.setContextMenu(menu)
        self._menu = menu
        self.activated.connect(self._on_activated)

    def _on_activated(self, reason) -> None:  # noqa: D102
        if reason in (QSystemTrayIcon.ActivationReason.Trigger, QSystemTrayIcon.ActivationReason.DoubleClick):
            self.open_requested.emit()
