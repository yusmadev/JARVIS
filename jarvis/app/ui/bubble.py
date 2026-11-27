"""La légende : ce que Jarvis dit, lisible par-dessus n'importe quelle fenêtre.

Plus de petite pastille translucide : un bandeau sombre, opaque, large et
contrasté, posé au-dessus de la boule. Il s'efface tout seul, et un clic ouvre
Jarvis.
"""

from __future__ import annotations

from PyQt6.QtCore import QEasingCurve, QPoint, QPropertyAnimation, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QColor, QGuiApplication
from PyQt6.QtWidgets import QFrame, QGraphicsDropShadowEffect, QHBoxLayout, QLabel, QVBoxLayout, QWidget

from . import theme


class AccentDot(QWidget):
    """Petite pastille dégradée, rappel de la boule."""

    def __init__(self) -> None:
        super().__init__()
        self.setFixedSize(10, 10)

    def paintEvent(self, event) -> None:  # noqa: D102
        from PyQt6.QtCore import QPointF
        from PyQt6.QtGui import QPainter, QRadialGradient

        painter = QPainter(self)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing, True)
        painter.setPen(Qt.PenStyle.NoPen)
        gradient = QRadialGradient(QPointF(3.4, 3.2), 9.0)
        gradient.setColorAt(0.0, QColor("#C7D2FE"))
        gradient.setColorAt(0.55, QColor("#6366F1"))
        gradient.setColorAt(1.0, QColor("#8B5CF6"))
        painter.setBrush(gradient)
        painter.drawEllipse(0, 0, 10, 10)


class Bubble(QWidget):
    clicked = pyqtSignal()

    MAX_WIDTH = 620
    MAX_CHARS = 280

    def __init__(self) -> None:
        super().__init__(
            None,
            Qt.WindowType.FramelessWindowHint
            | Qt.WindowType.WindowStaysOnTopHint
            | Qt.WindowType.Tool
            | Qt.WindowType.NoDropShadowWindowHint
            | Qt.WindowType.WindowDoesNotAcceptFocus,
        )
        self.setAttribute(Qt.WidgetAttribute.WA_TranslucentBackground, True)
        self.setAttribute(Qt.WidgetAttribute.WA_ShowWithoutActivating, True)
        self.setCursor(Qt.CursorShape.PointingHandCursor)

        outer = QVBoxLayout(self)
        outer.setContentsMargins(10, 10, 10, 10)
        self._card = QFrame()
        self._card.setObjectName("caption")
        self._card.setStyleSheet(
            "#caption { background: rgba(17, 24, 39, 246); border-radius: 18px;"
            " border: 1px solid rgba(255, 255, 255, 30); }"
        )
        shadow = QGraphicsDropShadowEffect(self._card)
        shadow.setBlurRadius(42)
        shadow.setOffset(0, 10)
        shadow.setColor(QColor(15, 23, 42, 110))
        self._card.setGraphicsEffect(shadow)

        layout = QHBoxLayout(self._card)
        layout.setContentsMargins(18, 14, 20, 14)
        layout.setSpacing(11)
        dot_holder = QVBoxLayout()
        dot_holder.setContentsMargins(0, 5, 0, 0)
        dot_holder.addWidget(AccentDot())
        dot_holder.addStretch()
        layout.addLayout(dot_holder)

        self._label = QLabel("")
        self._label.setWordWrap(True)
        self._label.setFont(theme.font(13))
        self._label.setStyleSheet("color: #F8FAFC; background: transparent;")
        self._label.setTextInteractionFlags(Qt.TextInteractionFlag.TextSelectableByMouse)
        layout.addWidget(self._label, 1)
        outer.addWidget(self._card)

        self._timer = QTimer(self)
        self._timer.setSingleShot(True)
        self._timer.timeout.connect(self._fade_out)
        self._fade = QPropertyAnimation(self, b"windowOpacity", self)
        self._fade.setDuration(170)
        self._fade.setEasingCurve(QEasingCurve.Type.OutCubic)

    # ------------------------------------------------------------------ affichage
    def show_text(
        self,
        text: str,
        seconds: int = 8,
        anchor_bottom: int | None = None,
        center_x: int | None = None,
    ) -> None:
        text = (text or "").strip()
        if not text:
            return
        if len(text) > self.MAX_CHARS:
            text = text[: self.MAX_CHARS - 1].rstrip() + "…"
        self._label.setText(text)

        width = min(self.MAX_WIDTH, max(260, 140 + len(text) * 7))
        self._label.setFixedWidth(width - 20 - 36 - 22)
        height = self._label.heightForWidth(self._label.width())
        self._label.setFixedHeight(max(22, height))
        self.adjustSize()

        screen = QGuiApplication.primaryScreen()
        x = center_x if center_x is not None else self.geometry().center().x()
        y = anchor_bottom - self.height() - 12 if anchor_bottom is not None else self.y()
        if screen:
            area = screen.availableGeometry()
            x = max(area.left() + 12, min(x - self.width() // 2, area.right() - self.width() - 12))
            y = max(area.top() + 12, y)
            if anchor_bottom is None:
                y = area.bottom() - self.height() - 48
        self.move(QPoint(int(x), int(y)))

        self.setWindowOpacity(0.0)
        self.show()
        self.raise_()
        self._fade.stop()
        try:
            self._fade.finished.disconnect()
        except TypeError:
            pass
        self._fade.setStartValue(0.0)
        self._fade.setEndValue(1.0)
        self._fade.start()
        if seconds > 0:
            self._timer.start(max(2, seconds) * 1000)

    def hide_now(self) -> None:
        self._timer.stop()
        self._fade.stop()
        self.hide()

    def _fade_out(self) -> None:
        self._fade.stop()
        self._fade.setStartValue(self.windowOpacity())
        self._fade.setEndValue(0.0)
        try:
            self._fade.finished.disconnect()
        except TypeError:
            pass
        self._fade.finished.connect(self.hide)
        self._fade.start()

    # ------------------------------------------------------------------ souris
    def mouseReleaseEvent(self, event) -> None:  # noqa: D102
        if event.button() == Qt.MouseButton.LeftButton:
            self.clicked.emit()
