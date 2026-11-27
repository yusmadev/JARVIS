"""L'icône de Jarvis, dessinée avec le même dégradé que la boule."""

from __future__ import annotations

import math

from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QColor, QIcon, QPainter, QPixmap, QRadialGradient


def orb_pixmap(size: int = 64) -> QPixmap:
    pixmap = QPixmap(size, size)
    pixmap.fill(Qt.GlobalColor.transparent)
    painter = QPainter(pixmap)
    painter.setRenderHint(QPainter.RenderHint.Antialiasing, True)
    painter.setPen(Qt.PenStyle.NoPen)

    radius = size * 0.5
    cx = cy = radius
    center = QPointF(cx, cy)

    base = QRadialGradient(QPointF(cx - radius * 0.30, cy - radius * 0.36), radius * 2.0)
    base.setColorAt(0.0, QColor("#C7CCFF"))
    base.setColorAt(0.35, QColor("#6D6BF5"))
    base.setColorAt(0.72, QColor("#4F46E5"))
    base.setColorAt(1.0, QColor("#1B1743"))
    painter.setBrush(base)
    painter.drawEllipse(center, radius - 0.5, radius - 0.5)

    blob = QRadialGradient(QPointF(cx + radius * 0.30, cy + radius * 0.24), radius * 0.78)
    blob.setColorAt(0.0, QColor(244, 114, 182, 190))
    blob.setColorAt(1.0, QColor(244, 114, 182, 0))
    painter.setBrush(blob)
    painter.drawEllipse(QPointF(cx + radius * 0.30, cy + radius * 0.24), radius * 0.78, radius * 0.78)

    spec = QRadialGradient(QPointF(cx - radius * 0.34, cy - radius * 0.40), radius * 0.62)
    spec.setColorAt(0.0, QColor(255, 255, 255, 225))
    spec.setColorAt(1.0, QColor(255, 255, 255, 0))
    painter.setBrush(spec)
    painter.drawEllipse(QPointF(cx - radius * 0.34, cy - radius * 0.40), radius * 0.62, radius * 0.56)

    painter.setBrush(QColor(255, 255, 255, 225))
    painter.drawEllipse(QPointF(cx - radius * 0.36, cy - radius * 0.45), radius * 0.09, radius * 0.07)

    # Petit éclat extérieur, comme sur la boule.
    angle = math.radians(-38)
    painter.setBrush(QColor(255, 255, 255, 170))
    painter.drawEllipse(
        QPointF(cx + math.cos(angle) * radius * 0.86, cy + math.sin(angle) * radius * 0.86),
        radius * 0.05,
        radius * 0.05,
    )
    painter.end()
    return pixmap


def orb_icon(size: int = 64) -> QIcon:
    return QIcon(orb_pixmap(size))
