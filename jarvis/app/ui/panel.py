"""Les pages de Jarvis : aujourd'hui, devoirs, cours, réglages."""

from __future__ import annotations

from PyQt6.QtCore import QEasingCurve, QPointF, QPropertyAnimation, QRect, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import (
    QColor,
    QConicalGradient,
    QFont,
    QGuiApplication,
    QLinearGradient,
    QPainter,
    QPen,
)
from PyQt6.QtWidgets import (
    QCheckBox,
    QFrame,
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
from .settings import SettingsPage


# ---------------------------------------------------------------- briques de base
class MiniOrb(QWidget):
    def __init__(self, size: int = 34) -> None:
        super().__init__()
        self._size = size
        self.setFixedSize(size, size)

    def paintEvent(self, event) -> None:  # noqa: D102
        painter = QPainter(self)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing, True)
        rect = self.rect().adjusted(1, 1, -1, -1)
        gradient = QConicalGradient(QPointF(rect.center()), 210)
        gradient.setColorAt(0.0, QColor("#6366F1"))
        gradient.setColorAt(0.35, QColor("#8B5CF6"))
        gradient.setColorAt(0.66, QColor("#F472B6"))
        gradient.setColorAt(1.0, QColor("#6366F1"))
        painter.setPen(Qt.PenStyle.NoPen)
        painter.setBrush(gradient)
        painter.drawEllipse(rect)
        painter.setPen(QPen(QColor(255, 255, 255, 120), 1))
        painter.setBrush(Qt.BrushStyle.NoBrush)
        painter.drawEllipse(rect.adjusted(1, 1, -1, -1))


class MicButton(QPushButton):
    """Bouton micro dessiné à la main (les emojis ne rendent pas partout)."""

    def __init__(self) -> None:
        super().__init__()
        self.setObjectName("primary")
        self.setFixedSize(42, 42)
        self.setCursor(Qt.CursorShape.PointingHandCursor)
        self.setToolTip("Parler")

    def paintEvent(self, event) -> None:  # noqa: D102
        from PyQt6.QtCore import QRectF

        painter = QPainter(self)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing, True)
        rect = self.rect().adjusted(1, 1, -1, -1)
        gradient = QLinearGradient(
            QPointF(float(rect.left()), float(rect.top())),
            QPointF(float(rect.right()), float(rect.bottom())),
        )
        if self.isEnabled():
            gradient.setColorAt(0.0, QColor("#6366F1"))
            gradient.setColorAt(1.0, QColor("#8B5CF6"))
        else:
            gradient.setColorAt(0.0, QColor("#C7D2FE"))
            gradient.setColorAt(1.0, QColor("#DDD6FE"))
        painter.setPen(Qt.PenStyle.NoPen)
        painter.setBrush(gradient)
        painter.drawEllipse(rect)

        white = QColor(255, 255, 255)
        cx = rect.center().x() + 0.5
        cy = rect.center().y() - 1.0
        painter.setPen(Qt.PenStyle.NoPen)
        painter.setBrush(white)
        painter.drawRoundedRect(QRectF(cx - 2.7, cy - 8, 5.4, 11), 2.7, 2.7)
        painter.setBrush(Qt.BrushStyle.NoBrush)
        painter.setPen(QPen(white, 1.7, Qt.PenStyle.SolidLine, Qt.PenCapStyle.RoundCap))
        painter.drawArc(QRectF(cx - 6, cy - 6, 12, 12), 180 * 16, 180 * 16)
        painter.drawLine(QPointF(cx, cy + 6), QPointF(cx, cy + 9))
        painter.drawLine(QPointF(cx - 3, cy + 9), QPointF(cx + 3, cy + 9))


class Card(QFrame):
    def __init__(
        self,
        kicker: str,
        title: str,
        meta: str = "",
        chips: list[tuple[str, bool]] | None = None,
    ) -> None:
        super().__init__()
        self.setObjectName("cardFrame")
        layout = QVBoxLayout(self)
        layout.setContentsMargins(14, 11, 14, 12)
        layout.setSpacing(2)

        kicker_label = QLabel(kicker.upper())
        kicker_label.setObjectName("kicker")
        kicker_label.setFont(theme.font(7, QFont.Weight.Bold))
        layout.addWidget(kicker_label)

        title_label = QLabel(title)
        title_label.setObjectName("cardTitle")
        title_label.setFont(theme.font(10, QFont.Weight.DemiBold))
        title_label.setWordWrap(True)
        layout.addWidget(title_label)

        if meta:
            meta_label = QLabel(meta)
            meta_label.setObjectName("cardMeta")
            meta_label.setFont(theme.font(8))
            meta_label.setWordWrap(True)
            layout.addWidget(meta_label)

        if chips:
            row = QHBoxLayout()
            row.setSpacing(6)
            for text, pink in chips:
                chip = QLabel(text)
                chip.setObjectName("chipPink" if pink else "chip")
                chip.setFont(theme.font(7, QFont.Weight.DemiBold))
                row.addWidget(chip)
            row.addStretch()
            layout.addSpacing(4)
            layout.addLayout(row)


class ListCard(QFrame):
    def __init__(self, kicker: str, rows: list[tuple[str, str]]) -> None:
        super().__init__()
        self.setObjectName("cardFrame")
        layout = QVBoxLayout(self)
        layout.setContentsMargins(14, 11, 14, 12)
        layout.setSpacing(6)
        kicker_label = QLabel(kicker.upper())
        kicker_label.setObjectName("kicker")
        kicker_label.setFont(theme.font(7, QFont.Weight.Bold))
        layout.addWidget(kicker_label)
        for main, sub in rows:
            main_label = QLabel(main)
            main_label.setFont(theme.font(9, QFont.Weight.DemiBold))
            main_label.setWordWrap(True)
            layout.addWidget(main_label)
            if sub:
                sub_label = QLabel(sub)
                sub_label.setObjectName("cardMeta")
                sub_label.setFont(theme.font(8))
                sub_label.setWordWrap(True)
                layout.addWidget(sub_label)


def _clear(layout: QVBoxLayout) -> None:
    while layout.count():
        item = layout.takeAt(0)
        widget = item.widget()
        if widget is not None:
            widget.deleteLater()
        elif item.layout() is not None:
            _clear(item.layout())  # type: ignore[arg-type]


# ---------------------------------------------------------------- pages
class TodayPage(QWidget):
    open_ent = pyqtSignal()

    def __init__(self) -> None:
        super().__init__()
        layout = QVBoxLayout(self)
        layout.setContentsMargins(0, 2, 0, 0)
        layout.setSpacing(7)

        self.greeting = QLabel("Bonjour.")
        self.greeting.setFont(theme.font(13, QFont.Weight.Bold))
        layout.addWidget(self.greeting)

        self.subtitle = QLabel("")
        self.subtitle.setObjectName("subtitle")
        self.subtitle.setFont(theme.font(8))
        layout.addWidget(self.subtitle)

        scroll = QScrollArea()
        scroll.setWidgetResizable(True)
        scroll.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        holder = QWidget()
        holder.setObjectName("scrollHost")
        holder.setStyleSheet("#scrollHost { background: transparent; }")
        self.cards = QVBoxLayout(holder)
        self.cards.setContentsMargins(0, 0, 2, 0)
        self.cards.setSpacing(7)
        self.cards.addStretch()
        scroll.setWidget(holder)
        layout.addWidget(scroll, 1)

        footer = QHBoxLayout()
        footer.setSpacing(6)
        ent_button = QPushButton("Ouvrir l'ENT")
        ent_button.setObjectName("ghost")
        ent_button.setCursor(Qt.CursorShape.PointingHandCursor)
        ent_button.setFont(theme.font(8, QFont.Weight.DemiBold))
        ent_button.clicked.connect(self.open_ent.emit)
        footer.addWidget(ent_button)
        footer.addStretch()
        layout.addLayout(footer)

    def update_data(self, data: dict) -> None:
        self.greeting.setText(str(data.get("greeting") or "Bonjour."))
        self.subtitle.setText(str(data.get("subtitle") or ""))
        _clear(self.cards)
        inserted = 0

        if data.get("advice"):
            self.cards.addWidget(Card("Jarvis", str(data["advice"])))
            inserted += 1

        next_lesson = data.get("next")
        if next_lesson:
            chips = []
            if next_lesson.get("room"):
                chips.append((f"Salle {next_lesson['room']}", False))
            if next_lesson.get("canceled"):
                chips.append(("Annulé", True))
            self.cards.addWidget(
                Card(
                    "Prochain cours",
                    f"{next_lesson.get('subject') or 'Cours'} — {next_lesson.get('title') or ''}".strip(" —"),
                    str(next_lesson.get("when") or ""),
                    chips,
                )
            )
            inserted += 1

        homework = data.get("homework") or []
        if homework:
            rows = [
                (
                    item.get("title") or "Devoir",
                    f"{item.get('subject') or ''} · {item.get('due_label') or ''}",
                )
                for item in homework[:3]
            ]
            self.cards.addWidget(ListCard("Travail à faire", rows))
            inserted += 1

        unread = data.get("unread") or []
        if unread:
            rows = [(item.get("subject") or "Message", str(item.get("sender") or "")) for item in unread[:3]]
            self.cards.addWidget(ListCard("Messagerie", rows))
            inserted += 1

        reminders = data.get("reminders") or []
        if reminders:
            rows = [(item.get("text") or "Rappel", str(item.get("when") or "")) for item in reminders[:3]]
            self.cards.addWidget(ListCard("Rappels", rows))
            inserted += 1

        notes = data.get("notes") or []
        if notes:
            rows = [(str(item.get("text") or "Note"), str(item.get("when") or "")) for item in notes[:3]]
            self.cards.addWidget(ListCard("Notes", rows))
            inserted += 1

        moodle = data.get("moodle") or []
        if moodle:
            rows = [(item.get("name") or "Échéance", str(item.get("course") or "")) for item in moodle[:3]]
            self.cards.addWidget(ListCard("Moodle", rows))
            inserted += 1

        if not inserted:
            self.cards.addWidget(
                Card(
                    "Tout est calme",
                    "Rien d'urgent pour l'instant.",
                    "Je te préviens dès qu'un contrôle ou un devoir approche.",
                )
            )
        self.cards.addStretch()


class HomeworkPage(QWidget):
    toggled = pyqtSignal(str, bool)

    def __init__(self) -> None:
        super().__init__()
        layout = QVBoxLayout(self)
        layout.setContentsMargins(0, 2, 0, 0)
        layout.setSpacing(8)

        self.title = QLabel("Travail à faire")
        self.title.setFont(theme.font(11, QFont.Weight.Bold))
        layout.addWidget(self.title)

        scroll = QScrollArea()
        scroll.setWidgetResizable(True)
        scroll.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        holder = QWidget()
        holder.setObjectName("scrollHost")
        holder.setStyleSheet("#scrollHost { background: transparent; }")
        self.rows = QVBoxLayout(holder)
        self.rows.setContentsMargins(0, 0, 2, 0)
        self.rows.setSpacing(7)
        self.rows.addStretch()
        scroll.setWidget(holder)
        layout.addWidget(scroll, 1)

    def set_items(self, items: list[dict]) -> None:
        _clear(self.rows)
        if not items:
            self.rows.addWidget(Card("Devoirs", "Rien à faire.", "Profite-en."))
            self.rows.addStretch()
            return
        overdue = sum(1 for item in items if item.get("late"))
        self.title.setText(f"Travail à faire · {len(items)}" + (f" · {overdue} en retard" if overdue else ""))
        for item in items:
            self.rows.addWidget(self._row(item))
        self.rows.addStretch()

    def _row(self, item: dict) -> QWidget:
        frame = QFrame()
        frame.setObjectName("cardFrame")
        layout = QVBoxLayout(frame)
        layout.setContentsMargins(12, 9, 12, 10)
        layout.setSpacing(3)
        check = QCheckBox(str(item.get("title") or "Devoir"))
        check.setFont(theme.font(9, QFont.Weight.DemiBold))
        check.setChecked(bool(item.get("done")))
        check.toggled.connect(lambda value, hid=str(item.get("id")): self.toggled.emit(hid, value))
        layout.addWidget(check)
        meta = QLabel(
            f"{item.get('subject') or '?'} · {item.get('due_label') or 'sans échéance'}"
            + (" · en retard" if item.get("late") else "")
        )
        meta.setObjectName("cardMeta")
        meta.setFont(theme.font(8))
        layout.addWidget(meta)
        return frame


class CoursesPage(QWidget):
    search_requested = pyqtSignal(str)
    add_requested = pyqtSignal()

    def __init__(self) -> None:
        super().__init__()
        layout = QVBoxLayout(self)
        layout.setContentsMargins(0, 2, 0, 0)
        layout.setSpacing(8)

        header = QHBoxLayout()
        self.title = QLabel("Mes cours")
        self.title.setFont(theme.font(11, QFont.Weight.Bold))
        header.addWidget(self.title)
        header.addStretch()
        add_button = QPushButton("Ajouter")
        add_button.setObjectName("ghost")
        add_button.setFont(theme.font(8, QFont.Weight.DemiBold))
        add_button.setCursor(Qt.CursorShape.PointingHandCursor)
        add_button.clicked.connect(self.add_requested.emit)
        header.addWidget(add_button)
        layout.addLayout(header)

        self.search = QLineEdit()
        self.search.setObjectName("field")
        self.search.setPlaceholderText("Chercher dans mes cours…")
        self.search.setFont(theme.font(9))
        self.search.setClearButtonEnabled(True)
        layout.addWidget(self.search)
        self._debounce = QTimer(self)
        self._debounce.setSingleShot(True)
        self._debounce.setInterval(350)
        self._debounce.timeout.connect(lambda: self.search_requested.emit(self.search.text().strip()))
        self.search.textChanged.connect(lambda _text: self._debounce.start())

        scroll = QScrollArea()
        scroll.setWidgetResizable(True)
        scroll.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        holder = QWidget()
        holder.setObjectName("scrollHost")
        holder.setStyleSheet("#scrollHost { background: transparent; }")
        self.results = QVBoxLayout(holder)
        self.results.setContentsMargins(0, 0, 2, 0)
        self.results.setSpacing(7)
        self.results.addStretch()
        scroll.setWidget(holder)
        layout.addWidget(scroll, 1)

        self.hint = QLabel("Dépose un PDF, un DOCX ou une photo sur la boule.")
        self.hint.setObjectName("hint")
        self.hint.setFont(theme.font(7))
        self.hint.setWordWrap(True)
        layout.addWidget(self.hint)

    def set_results(self, hits: list[dict], total: int) -> None:
        _clear(self.results)
        if not hits:
            self.results.addWidget(
                Card("Bibliothèque", f"{total} cours enregistré(s).", "Cherche un mot-clé ou ajoute un fichier.")
            )
            self.results.addStretch()
            return
        for hit in hits:
            self.results.addWidget(Card(str(hit.get("title") or ""), str(hit.get("snippet") or "")))
        self.results.addStretch()
