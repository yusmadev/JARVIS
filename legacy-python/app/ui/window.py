"""La fenêtre principale : plein écran, classique, refermable sans quitter.

La fermer ne coupe pas Jarvis : la boule reste sur le bureau et l'icône de la
zone de notification permet de revenir.
"""

from __future__ import annotations

from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtGui import QCloseEvent, QGuiApplication
from PyQt6.QtWidgets import QMainWindow

from .icons import orb_icon
from .workspace import Workspace


class MainWindow(QMainWindow):
    hidden_to_orb = pyqtSignal()

    def __init__(self, workspace: Workspace) -> None:
        super().__init__()
        self.workspace = workspace
        self.setWindowTitle("Jarvis — assistant scolaire")
        self.setWindowIcon(orb_icon())
        self.setMinimumSize(1040, 700)
        self.setCentralWidget(workspace)
        self._quitting = False
        self._first_show = True

        screen = QGuiApplication.primaryScreen()
        if screen:
            area = screen.availableGeometry()
            self.resize(int(area.width() * 0.9), int(area.height() * 0.9))

    def show_workspace(self) -> None:
        if self._first_show:
            self._first_show = False
            self.showMaximized()
        else:
            self.show()
            if self.isMinimized():
                self.showNormal()
        self.raise_()
        self.activateWindow()
        self.workspace.focus_input()

    def closeEvent(self, event: QCloseEvent) -> None:  # noqa: D102
        if self._quitting:
            event.accept()
            return
        event.ignore()
        self.hide()
        self.hidden_to_orb.emit()

    def quit_for_real(self) -> None:
        self._quitting = True
        self.close()
