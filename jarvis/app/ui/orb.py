"""Le personnage : une sphère dégradée avec un vrai visage.

Un volume plein, des nappes de couleur qui tournent lentement à l'intérieur, un
reflet net en haut à gauche, un liseré lumineux en bas à droite et un halo qui
respire. Par-dessus : deux yeux brillants qui clignent, suivent la souris et
changent d'expression selon l'état, et une petite bouche qui remue quand il
parle. C'est une boule, mais c'est quelqu'un.

On la déplace à la souris, on clique pour ouvrir Jarvis, on dépose un PDF dessus
pour l'ajouter aux cours.
"""

from __future__ import annotations

import math
import random
import time
from pathlib import Path

from PyQt6.QtCore import QPoint, QPointF, QRectF, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import (
    QColor,
    QConicalGradient,
    QCursor,
    QGuiApplication,
    QPainter,
    QPainterPath,
    QPen,
    QRadialGradient,
)
from PyQt6.QtWidgets import QWidget

from ..courses import IMAGE_SUFFIXES, TEXT_SUFFIXES

# Nappes de couleur : teinte, rayon d'orbite, décalage, taille, opacité.
BLOBS = (
    (QColor("#FF5FB7"), 0.55, 0.60, 0.50, 255),
    (QColor("#22C7FF"), 0.52, 2.60, 0.44, 245),
    (QColor("#8B5CF6"), 0.62, 4.40, 0.54, 235),
    (QColor("#FFFFFF"), 0.22, 5.30, 0.28, 150),
)

IDEAL = {
    "idle": 0.10,
    "talking": 0.55,
    "thinking": 0.58,
    "listening": 1.0,
}


def _clamp(value: float, low: float, high: float) -> float:
    return max(low, min(high, value))


class OrbWidget(QWidget):
    clicked = pyqtSignal()
    menu_requested = pyqtSignal(QPoint)
    files_dropped = pyqtSignal(list)
    drag_finished = pyqtSignal(QPoint)

    HALO = 26
    BLINK_SECONDS = 0.17

    def __init__(self, size: int = 108) -> None:
        super().__init__(
            None,
            Qt.WindowType.FramelessWindowHint
            | Qt.WindowType.WindowStaysOnTopHint
            | Qt.WindowType.Tool
            | Qt.WindowType.NoDropShadowWindowHint,
        )
        self.setAttribute(Qt.WidgetAttribute.WA_TranslucentBackground, True)
        self.setAttribute(Qt.WidgetAttribute.WA_ShowWithoutActivating, True)
        self.setAcceptDrops(True)
        self.setCursor(Qt.CursorShape.OpenHandCursor)
        self.setWindowTitle("Jarvis")
        self.setToolTip("Jarvis — clique pour ouvrir, clic droit pour le menu")

        self._size = max(64, int(size))
        self.setFixedSize(self._size + self.HALO * 2, self._size + self.HALO * 2)

        self._t = 0.0
        self._state = "idle"
        self._energy = 0.0
        self._pressed_at: QPoint | None = None
        self._window_at: QPoint | None = None
        self._dragged = False
        self._hover = False
        self._pulse = 0.0

        # Le regard : une cible lissée, pour que les yeux ne sautent jamais.
        self._gaze = QPointF(0.0, 0.0)
        self._gaze_target = QPointF(0.0, 0.0)
        self._blink = 0.0
        self._blink_start: float | None = None
        self._next_blink = time.monotonic() + 2.4

        self._timer = QTimer(self)
        self._timer.setInterval(33)
        self._timer.timeout.connect(self._tick)
        self._timer.start()

    # ------------------------------------------------------------------ état
    def set_state(self, state: str, immediate: bool = False) -> None:
        if state != self._state:
            self._pulse = 1.0
        self._state = state
        if immediate:
            self._energy = self._target_energy()
        self.update()

    def state(self) -> str:
        return self._state

    def _target_energy(self) -> float:
        return IDEAL.get(self._state, 0.1)

    def place(self, x: int, y: int) -> None:
        self.move(int(x), int(y))

    def place_bottom_center(self, bottom_margin: int = 24) -> None:
        screen = QGuiApplication.primaryScreen()
        if not screen:
            return
        area = screen.availableGeometry()
        x = area.center().x() - self.width() // 2
        y = area.bottom() - self.height() - bottom_margin
        self.move(x, y)

    def center_global(self) -> QPoint:
        return self.geometry().center()

    def _tick(self) -> None:
        self._t += 0.033
        # L'énergie rejoint sa cible en douceur : aucun saut entre les états.
        self._energy += (self._target_energy() - self._energy) * 0.09
        self._pulse *= 0.94
        self._update_gaze()
        self._update_blink()
        self.update()

    # ------------------------------------------------------------------ regard
    def _update_gaze(self) -> None:
        """Les yeux suivent la souris ; sinon ils flânent doucement."""
        target_x = target_y = 0.0
        if self.isVisible():
            local = self.mapFromGlobal(QCursor.pos())
            half_w = max(1.0, self.width() / 2)
            half_h = max(1.0, self.height() / 2)
            dx = (local.x() - half_w) / half_w
            dy = (local.y() - half_h) / half_h
            if abs(dx) < 2.2 and abs(dy) < 2.2:
                target_x = _clamp(dx, -1.25, 1.25)
                target_y = _clamp(dy * 0.8, -1.0, 1.0)
        if target_x == 0.0 and target_y == 0.0:
            target_x = math.sin(self._t * 0.47) * 0.55
            target_y = math.sin(self._t * 0.63 + 1.1) * 0.32
        self._gaze_target = QPointF(target_x, target_y)
        self._gaze += (self._gaze_target - self._gaze) * 0.12

    def _update_blink(self) -> None:
        now = time.monotonic()
        if self._blink_start is not None:
            progress = (now - self._blink_start) / self.BLINK_SECONDS
            if progress >= 1.0:
                self._blink_start = None
                self._blink = 0.0
            else:
                self._blink = math.sin(progress * math.pi)
        elif now >= self._next_blink:
            self._blink_start = now
            # Parfois deux clignements rapprochés : ça fait vivant.
            self._next_blink = now + (0.28 if random.random() < 0.18 else random.uniform(2.8, 6.8))

    # ------------------------------------------------------------------ rendu
    def paintEvent(self, event) -> None:  # noqa: D102
        painter = QPainter(self)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing, True)
        painter.setPen(Qt.PenStyle.NoPen)

        size = float(self._size)
        pad = float(self.HALO)
        t = self._t
        state = self._state
        energy = max(0.0, min(1.2, self._energy))

        # Une petite respiration : la boule flotte, s'apaise quand elle réfléchit.
        bob = math.sin(t * 0.95) * (1.1 - 0.7 * energy)
        breathe = 1.0 + 0.012 * math.sin(t * 1.6) + 0.025 * energy
        hover = 1.035 if self._hover else 1.0
        scale = (breathe + 0.05 * self._pulse) * hover

        radius = size * 0.5 * scale
        cx = pad + size / 2
        cy = pad + size / 2 + bob
        center = QPointF(cx, cy)

        pulse = 1.0
        if state == "talking":
            pulse = 0.85 + 0.15 * math.sin(t * 9.0)
        glow_alpha = 0.55 + 0.45 * energy

        # ---------------------------------------------------------- halo
        glow_radius = radius * (1.55 + 0.22 * energy + 0.05 * self._pulse)
        glow = QRadialGradient(center, glow_radius)
        glow.setColorAt(0.48, QColor(129, 140, 248, int(52 * glow_alpha)))
        glow.setColorAt(0.68, QColor(168, 85, 247, int(40 * glow_alpha)))
        glow.setColorAt(0.86, QColor(244, 114, 182, int(18 * glow_alpha)))
        glow.setColorAt(1.0, QColor(244, 114, 182, 0))
        painter.setBrush(glow)
        painter.drawEllipse(center, glow_radius, glow_radius)

        # ---------------------------------------------------------- ondes
        if energy > 0.06:
            for index in range(3):
                progress = (t * (0.42 + 0.30 * energy) + index / 3.0) % 1.0
                ring = radius * (1.02 + 0.62 * progress)
                alpha = int(105 * (1.0 - progress) ** 1.5 * energy)
                if alpha <= 2:
                    continue
                painter.setBrush(Qt.BrushStyle.NoBrush)
                painter.setPen(QPen(QColor(165, 180, 252, alpha), max(1.0, radius * 0.022)))
                painter.drawEllipse(center, ring, ring)

        # ---------------------------------------------------------- sphère
        sphere = QPainterPath()
        sphere.addEllipse(center, radius - 0.5, radius - 0.5)
        painter.save()
        painter.setClipPath(sphere)
        painter.setPen(Qt.PenStyle.NoPen)

        base = QRadialGradient(QPointF(cx - radius * 0.32, cy - radius * 0.38), radius * 2.15)
        base.setColorAt(0.0, QColor("#E4E7FF"))
        base.setColorAt(0.28, QColor("#7B79F8"))
        base.setColorAt(0.60, QColor("#4338CA"))
        base.setColorAt(0.84, QColor("#241F5C"))
        base.setColorAt(1.0, QColor("#0B0924"))
        painter.setBrush(base)
        painter.drawEllipse(center, radius, radius)

        # Nappes iridescentes qui tournent dans le volume.
        spin = t * (0.20 + 0.55 * energy)
        for index, (color, orbit, phase, blob_scale, alpha) in enumerate(BLOBS):
            angle = spin * (1.0 + 0.22 * index) + phase
            bx = cx + math.cos(angle) * radius * orbit
            by = cy + math.sin(angle * 0.87 + 0.6) * radius * orbit * 0.80
            blob_radius = radius * blob_scale
            grad = QRadialGradient(QPointF(bx, by), blob_radius)
            strength = int(alpha * (0.72 + 0.28 * energy) * pulse)
            grad.setColorAt(0.0, QColor(color.red(), color.green(), color.blue(), min(255, strength)))
            grad.setColorAt(0.52, QColor(color.red(), color.green(), color.blue(), int(strength * 0.30)))
            grad.setColorAt(1.0, QColor(color.red(), color.green(), color.blue(), 0))
            painter.setBrush(grad)
            painter.drawEllipse(QPointF(bx, by), blob_radius, blob_radius)

        # Nappe conique : l'iridescence change de teinte en tournant.
        sheet = QConicalGradient(center, math.degrees(spin) * 1.6)
        sheet.setColorAt(0.0, QColor(56, 189, 248, 34))
        sheet.setColorAt(0.30, QColor(244, 114, 182, 36))
        sheet.setColorAt(0.58, QColor(167, 139, 250, 30))
        sheet.setColorAt(0.82, QColor(125, 211, 252, 28))
        sheet.setColorAt(1.0, QColor(56, 189, 248, 34))
        painter.setBrush(sheet)
        painter.drawEllipse(center, radius, radius)

        # Un voile clair quand elle écoute ou parle.
        if energy > 0.05:
            wash = QRadialGradient(QPointF(cx - radius * 0.2, cy - radius * 0.3), radius * 1.5)
            wash.setColorAt(0.0, QColor(255, 255, 255, int(26 * energy)))
            wash.setColorAt(1.0, QColor(255, 255, 255, 0))
            painter.setBrush(wash)
            painter.drawEllipse(center, radius, radius)

        # Ombre interne en bas : donne le volume.
        shade = QRadialGradient(QPointF(cx, cy + radius * 0.24), radius * 1.24)
        shade.setColorAt(0.0, QColor(9, 7, 32, 0))
        shade.setColorAt(0.62, QColor(9, 7, 32, 34))
        shade.setColorAt(0.88, QColor(9, 7, 32, 120))
        shade.setColorAt(1.0, QColor(9, 7, 32, 186))
        painter.setBrush(shade)
        painter.drawEllipse(center, radius, radius)

        # Fines traînées lumineuses, comme une bille de verre qui tourne.
        painter.setBrush(Qt.BrushStyle.NoBrush)
        painter.setPen(QPen(QColor(255, 255, 255, 52), max(1.0, radius * 0.026), Qt.PenStyle.SolidLine, Qt.PenCapStyle.RoundCap))
        painter.drawArc(
            QRectF(cx - radius * 0.74, cy - radius * 0.74, radius * 1.48, radius * 1.48),
            int((200 + math.degrees(spin) * 0.35) * 16),
            int(70 * 16),
        )
        painter.setPen(QPen(QColor(255, 255, 255, 30), max(1.0, radius * 0.014)))
        painter.drawArc(
            QRectF(cx - radius * 0.52, cy - radius * 0.52, radius * 1.04, radius * 1.04),
            int((20 - math.degrees(spin) * 0.25) * 16),
            int(90 * 16),
        )
        painter.setPen(Qt.PenStyle.NoPen)

        # Reflet principal, large et doux.
        spec = QRadialGradient(QPointF(cx - radius * 0.34, cy - radius * 0.40), radius * 0.68)
        spec.setColorAt(0.0, QColor(255, 255, 255, 220))
        spec.setColorAt(0.42, QColor(255, 255, 255, 92))
        spec.setColorAt(1.0, QColor(255, 255, 255, 0))
        painter.setBrush(spec)
        painter.drawEllipse(QPointF(cx - radius * 0.34, cy - radius * 0.40), radius * 0.68, radius * 0.62)

        # Petit éclat net.
        painter.setBrush(QColor(255, 255, 255, 232))
        painter.drawEllipse(
            QPointF(cx - radius * 0.36, cy - radius * 0.45), radius * 0.085, radius * 0.062
        )

        # Liseré lumineux en bas à droite (lumière froide).
        rim = QRadialGradient(QPointF(cx + radius * 0.46, cy + radius * 0.52), radius * 0.95)
        rim.setColorAt(0.0, QColor(125, 211, 252, 120))
        rim.setColorAt(0.35, QColor(167, 139, 250, 60))
        rim.setColorAt(1.0, QColor(167, 139, 250, 0))
        painter.setBrush(rim)
        painter.drawEllipse(center, radius, radius)

        # ---------------------------------------------------------- visage
        self._paint_face(painter, cx, cy, radius, state, t)

        painter.restore()

        # ---------------------------------------------------------- contour
        painter.setBrush(Qt.BrushStyle.NoBrush)
        painter.setPen(QPen(QColor(255, 255, 255, 78), max(1.0, radius * 0.016)))
        painter.drawEllipse(center, radius - 0.8, radius - 0.8)

        # ---------------------------------------------------------- éclats
        flicker = 0.5 + 0.5 * math.sin(t * 2.1)
        painter.setPen(Qt.PenStyle.NoPen)
        painter.setBrush(QColor(255, 255, 255, int(40 + 60 * flicker)))
        sx = cx + radius * 0.86
        sy = cy - radius * 0.52
        painter.drawEllipse(QPointF(sx, sy), radius * 0.022, radius * 0.022)

        # ---------------------------------------------------------- états
        if state == "thinking":
            # Trois points qui tournent autour de la sphère.
            for index in range(3):
                angle = t * 1.9 + index * 2.094
                dot = QPointF(
                    cx + math.cos(angle) * radius * 1.19,
                    cy + math.sin(angle) * radius * 1.19,
                )
                alpha = 120 + int(100 * (0.5 + 0.5 * math.sin(angle + t * 2.4)))
                painter.setBrush(QColor(199, 210, 254, alpha))
                dot_radius = radius * (0.035 + 0.008 * math.sin(t * 4 + index))
                painter.drawEllipse(dot, dot_radius, dot_radius)

        elif state == "listening":
            # Un liseré qui pulse doucement, sans accessoire autour.
            breathe_alpha = 70 + int(80 * (0.5 + 0.5 * math.sin(t * 3.4)))
            painter.setBrush(Qt.BrushStyle.NoBrush)
            painter.setPen(QPen(QColor(199, 210, 254, breathe_alpha), max(1.2, radius * 0.022)))
            painter.drawEllipse(center, radius * 1.06, radius * 1.06)
            painter.setPen(Qt.PenStyle.NoPen)

    # ------------------------------------------------------------------ visage
    def _paint_face(
        self,
        painter: QPainter,
        cx: float,
        cy: float,
        radius: float,
        state: str,
        t: float,
    ) -> None:
        """Deux yeux brillants et une bouche : c'est ce qui en fait quelqu'un."""
        gaze_x = self._gaze.x()
        gaze_y = self._gaze.y()

        # Expression : ouverture des yeux et courbure de la bouche.
        opening = 1.0
        if state == "listening":
            opening = 1.14
        elif state == "thinking":
            opening = 0.74
            gaze_x += math.cos(t * 1.15) * 0.45
            gaze_y -= 0.5 + math.sin(t * 0.9) * 0.12
        elif state == "talking":
            opening = 0.95 + 0.05 * math.sin(t * 6.5)

        blink = _clamp(self._blink, 0.0, 1.0)
        openness = max(0.05, opening * (1.0 - blink))

        eye_dx = radius * 0.315
        eye_cy = cy - radius * 0.10
        eye_w = radius * 0.235
        eye_h = radius * 0.30 * openness

        look_x = _clamp(gaze_x, -1.3, 1.3) * radius * 0.055
        look_y = _clamp(gaze_y, -1.1, 1.1) * radius * 0.045

        for side in (-1.0, 1.0):
            ex = cx + side * eye_dx + look_x
            ey = eye_cy + look_y

            # Ombre douce autour de l'œil : l'œil est creusé dans la sphère.
            socket = QRadialGradient(QPointF(ex, ey), eye_w * 2.0)
            socket.setColorAt(0.0, QColor(12, 8, 40, 120))
            socket.setColorAt(0.65, QColor(12, 8, 40, 60))
            socket.setColorAt(1.0, QColor(12, 8, 40, 0))
            painter.setBrush(socket)
            painter.drawEllipse(QPointF(ex, ey), eye_w * 2.0, eye_w * 2.0)

            if blink > 0.82:
                # Paupière fermée : un simple trait lumineux.
                painter.setBrush(Qt.BrushStyle.NoBrush)
                painter.setPen(
                    QPen(QColor(226, 232, 255, 200), max(1.0, radius * 0.022), Qt.PenStyle.SolidLine, Qt.PenCapStyle.RoundCap)
                )
                painter.drawLine(
                    QPointF(ex - eye_w * 0.8, ey),
                    QPointF(ex + eye_w * 0.8, ey),
                )
                painter.setPen(Qt.PenStyle.NoPen)
                continue

            # Globe de l'œil : dégradé sombre, presque noir, très brillant.
            globe = QRadialGradient(QPointF(ex - eye_w * 0.18, ey - eye_h * 0.30), eye_h * 1.9)
            globe.setColorAt(0.0, QColor("#2A2B5E"))
            globe.setColorAt(0.45, QColor("#12122F"))
            globe.setColorAt(1.0, QColor("#05040F"))
            painter.setBrush(globe)
            painter.drawEllipse(QPointF(ex, ey), eye_w * 0.62, eye_h * 0.62)

            # Reflet haut gauche : la vie dans l'œil.
            painter.setBrush(QColor(255, 255, 255, 235))
            painter.drawEllipse(
                QPointF(ex - eye_w * 0.22, ey - eye_h * 0.24),
                max(1.0, eye_w * 0.19),
                max(1.0, eye_h * 0.19),
            )
            painter.setBrush(QColor(255, 255, 255, 110))
            painter.drawEllipse(
                QPointF(ex + eye_w * 0.19, ey + eye_h * 0.22),
                max(0.8, eye_w * 0.09),
                max(0.8, eye_h * 0.09),
            )

        # ---------------------------------------------------------- bouche
        mouth_x = cx + look_x * 0.7
        mouth_y = cy + radius * 0.30 + look_y * 0.4

        if state == "talking":
            # La bouche s'ouvre au rythme des mots.
            mouth_h = radius * (0.030 + 0.085 * abs(math.sin(t * 8.4)))
            width = radius * (0.115 + 0.02 * math.sin(t * 3.1))
            painter.setBrush(QColor(8, 6, 26, 205))
            painter.drawEllipse(QPointF(mouth_x, mouth_y), width, mouth_h)
            painter.setBrush(QColor(255, 255, 255, 40))
            painter.drawEllipse(
                QPointF(mouth_x, mouth_y + mouth_h * 0.30), width * 0.55, mouth_h * 0.35
            )
        else:
            # Un sourire : plus large quand il écoute, plus discret sinon.
            width = radius * (0.16 if state == "listening" else 0.12)
            depth = radius * (0.10 if state == "listening" else 0.065)
            if state == "thinking":
                width = radius * 0.085
                depth = radius * 0.035
            painter.setBrush(Qt.BrushStyle.NoBrush)
            painter.setPen(
                QPen(
                    QColor(12, 10, 40, 210),
                    max(1.2, radius * 0.030),
                    Qt.PenStyle.SolidLine,
                    Qt.PenCapStyle.RoundCap,
                )
            )
            rect = QRectF(mouth_x - width, mouth_y - depth, width * 2, depth * 2)
            painter.drawArc(rect, int(200 * 16), int(140 * 16))
            painter.setPen(
                QPen(
                    QColor(255, 255, 255, 70 if state == "listening" else 45),
                    max(0.8, radius * 0.011),
                    Qt.PenStyle.SolidLine,
                    Qt.PenCapStyle.RoundCap,
                )
            )
            painter.drawArc(
                QRectF(rect.x(), rect.y() - radius * 0.012, rect.width(), rect.height()),
                int(200 * 16),
                int(140 * 16),
            )
            painter.setPen(Qt.PenStyle.NoPen)

    # ------------------------------------------------------------------ souris
    def enterEvent(self, event) -> None:  # noqa: D102
        self._hover = True
        self.setCursor(Qt.CursorShape.OpenHandCursor)
        self.update()

    def leaveEvent(self, event) -> None:  # noqa: D102
        self._hover = False
        self.update()

    def mousePressEvent(self, event) -> None:  # noqa: D102
        if event.button() == Qt.MouseButton.LeftButton:
            self._pressed_at = event.globalPosition().toPoint()
            self._window_at = self.pos()
            self._dragged = False
            self.setCursor(Qt.CursorShape.ClosedHandCursor)

    def mouseMoveEvent(self, event) -> None:  # noqa: D102
        if self._pressed_at is None or self._window_at is None:
            return
        delta = event.globalPosition().toPoint() - self._pressed_at
        if abs(delta.x()) > 4 or abs(delta.y()) > 4:
            self._dragged = True
        self.move(self._window_at + delta)

    def mouseReleaseEvent(self, event) -> None:  # noqa: D102
        if event.button() != Qt.MouseButton.LeftButton:
            return
        self.setCursor(Qt.CursorShape.OpenHandCursor)
        dragged = self._dragged
        self._pressed_at = None
        self._window_at = None
        self._dragged = False
        if dragged:
            self.drag_finished.emit(self.pos())
        else:
            self.clicked.emit()

    def contextMenuEvent(self, event) -> None:  # noqa: D102
        self.menu_requested.emit(event.globalPos())

    # ------------------------------------------------------------------ fichiers
    def dragEnterEvent(self, event) -> None:  # noqa: D102
        if event.mimeData().hasUrls():
            event.acceptProposedAction()

    def dropEvent(self, event) -> None:  # noqa: D102
        paths = []
        for url in event.mimeData().urls():
            local = Path(url.toLocalFile())
            if local.suffix.lower() in TEXT_SUFFIXES | IMAGE_SUFFIXES:
                paths.append(str(local))
        if paths:
            self.files_dropped.emit(paths)
            event.acceptProposedAction()
