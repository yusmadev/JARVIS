"""Jetons visuels du style C (Compagnon) : indigo, violet, rose, cartes douces."""

from __future__ import annotations

from PyQt6.QtGui import QColor, QFont
from PyQt6.QtWidgets import QGraphicsDropShadowEffect, QWidget

INK = "#1E1B4B"
MUTED = "#6B7280"
SOFT = "#9CA3AF"
ACCENT = "#6366F1"
VIOLET = "#8B5CF6"
PINK = "#F472B6"
PINK_TEXT = "#DB2777"
CHIP_BG = "#EEF2FF"
CHIP_TEXT = "#4F46E5"
PINK_CHIP_BG = "#FCE7F3"
CARD_BG = "rgba(255, 255, 255, 224)"
CARD_BORDER = "rgba(255, 255, 255, 235)"

PANEL_GRADIENT = (
    "qlineargradient(x1:0, y1:0, x2:0.4, y2:1, "
    "stop:0 #F3F5FF, stop:0.55 #FBF3FA, stop:1 #FFF7F1)"
)

FONT_FAMILIES = ["Segoe UI Variable Display", "Segoe UI", "Inter", "Arial"]


def font(size: int = 13, weight: QFont.Weight = QFont.Weight.Normal, italic: bool = False) -> QFont:
    f = QFont()
    f.setFamilies(FONT_FAMILIES)
    f.setPointSizeF(float(size))
    f.setWeight(weight)
    f.setItalic(italic)
    return f


def shadow(widget: QWidget, blur: int = 28, y: int = 10, alpha: int = 46) -> None:
    effect = QGraphicsDropShadowEffect(widget)
    effect.setBlurRadius(blur)
    effect.setOffset(0, y)
    effect.setColor(QColor(79, 70, 229, alpha))
    widget.setGraphicsEffect(effect)


PANEL_QSS = f"""
#card {{
    background: {PANEL_GRADIENT};
    border-radius: 26px;
    border: 1px solid rgba(255, 255, 255, 240);
}}
QLabel {{ color: {INK}; background: transparent; }}
#brand {{ color: {INK}; }}
#brandAccent {{ color: {VIOLET}; }}
#subtitle {{ color: {MUTED}; }}
#kicker {{ color: #A5B4FC; font-weight: 700; letter-spacing: 1px; }}
#cardTitle {{ color: {INK}; font-weight: 650; }}
#cardMeta {{ color: {MUTED}; }}
#chip {{
    background: {CHIP_BG};
    color: {CHIP_TEXT};
    border-radius: 10px;
    padding: 3px 9px;
    font-weight: 600;
}}
#chipPink {{
    background: {PINK_CHIP_BG};
    color: {PINK_TEXT};
    border-radius: 10px;
    padding: 3px 9px;
    font-weight: 600;
}}
#pill {{
    background: rgba(255, 255, 255, 200);
    border: 1px solid rgba(99, 102, 241, 50);
    border-radius: 11px;
    padding: 4px 10px;
    color: {ACCENT};
    font-weight: 600;
}}
#pillWarn {{
    background: #FEF3C7;
    border: 1px solid rgba(217, 119, 6, 40);
    border-radius: 11px;
    padding: 4px 10px;
    color: #B45309;
    font-weight: 600;
}}
#nav {{
    background: rgba(255, 255, 255, 150);
    border: 1px solid rgba(99, 102, 241, 24);
    border-radius: 14px;
    color: {MUTED};
    padding: 7px 4px;
    font-weight: 600;
}}
#nav:hover {{ background: rgba(255, 255, 255, 220); color: {ACCENT}; }}
#nav:checked {{ background: white; color: {ACCENT}; border: 1px solid rgba(99, 102, 241, 50); }}
#primary {{
    background-color: {ACCENT};
    color: white;
    border: none;
    border-radius: 16px;
    padding: 10px 16px;
    font-weight: 700;
}}
#primary:hover {{ background-color: #7C7FF5; }}
#primary:disabled {{ background-color: #C7D2FE; color: #EEF2FF; }}
#ghost {{
    background: rgba(255, 255, 255, 170);
    border: 1px solid rgba(99, 102, 241, 40);
    border-radius: 14px;
    color: {ACCENT};
    padding: 8px 12px;
    font-weight: 600;
}}
#ghost:hover {{ background: white; }}
#close {{
    background: rgba(255, 255, 255, 140);
    border: none;
    border-radius: 12px;
    color: {MUTED};
    font-size: 15px;
    font-weight: 700;
}}
#close:hover {{ background: white; color: {INK}; }}
#input {{
    background: rgba(255, 255, 255, 235);
    border: 1px solid rgba(99, 102, 241, 45);
    border-radius: 16px;
    padding: 10px 13px;
    color: {INK};
    selection-background-color: #C7D2FE;
}}
#input:focus {{ border: 1px solid {ACCENT}; }}
#cardFrame {{
    background: {CARD_BG};
    border: 1px solid {CARD_BORDER};
    border-radius: 20px;
}}
#bubble {{
    background: rgba(255, 255, 255, 248);
    border: 1px solid rgba(99, 102, 241, 30);
    border-radius: 18px;
}}
#userBubble {{
    background-color: #E8ECFF;
    border: 1px solid rgba(99, 102, 241, 30);
    border-radius: 14px;
    color: {INK};
    padding: 8px 12px;
}}
#jarvisBubble {{
    background: rgba(255, 255, 255, 235);
    border: 1px solid rgba(99, 102, 241, 26);
    border-radius: 14px;
    color: #374151;
    padding: 8px 12px;
}}
QScrollArea, QScrollArea > QWidget > QWidget {{ background: transparent; border: none; }}
QScrollBar:vertical {{ background: transparent; width: 8px; margin: 2px; }}
QScrollBar::handle:vertical {{ background: rgba(99, 102, 241, 70); border-radius: 4px; min-height: 24px; }}
QScrollBar::add-line:vertical, QScrollBar::sub-line:vertical {{ height: 0; }}
QCheckBox {{ color: {INK}; spacing: 8px; }}
QCheckBox::indicator {{
    width: 19px; height: 19px; border-radius: 6px;
    border: 1px solid rgba(99, 102, 241, 90);
    background: white;
}}
QCheckBox::indicator:checked {{
    background: qlineargradient(x1:0, y1:0, x2:1, y2:1, stop:0 {ACCENT}, stop:1 {VIOLET});
    border: 1px solid {ACCENT};
}}
QLineEdit#field {{
    background: rgba(255, 255, 255, 235);
    border: 1px solid rgba(99, 102, 241, 40);
    border-radius: 12px;
    padding: 8px 11px;
    color: {INK};
}}
QLineEdit#field:focus {{ border: 1px solid {ACCENT}; }}
QComboBox#field {{
    background: rgba(255, 255, 255, 235);
    border: 1px solid rgba(99, 102, 241, 40);
    border-radius: 12px;
    padding: 7px 11px;
    color: {INK};
}}
QSlider::groove:horizontal {{ height: 5px; background: #E5E7EB; border-radius: 3px; }}
QSlider::handle:horizontal {{
    background: {ACCENT}; width: 16px; margin: -6px 0; border-radius: 8px;
}}
#sectionTitle {{ color: #A5B4FC; font-weight: 700; letter-spacing: 1px; }}
#hint {{ color: {SOFT}; }}
#status {{ color: {MUTED}; }}
"""

WORKSPACE_QSS = f"""
#workspace {{
    background: qlineargradient(x1:0, y1:0, x2:0.6, y2:1,
        stop:0 #EEF0FF, stop:0.45 #F7F2FF, stop:1 #FFF4F3);
}}
#sidebar {{
    background: rgba(255, 255, 255, 168);
    border: 1px solid rgba(255, 255, 255, 230);
    border-radius: 24px;
}}
#chatCard {{
    background: rgba(255, 255, 255, 196);
    border: 1px solid rgba(255, 255, 255, 235);
    border-radius: 24px;
}}
#chatTitle {{ color: {INK}; }}
#chatHint {{ color: {SOFT}; }}
QPushButton#nav {{
    padding: 9px 10px;
    font-size: 13px;
}}
QPushButton#ghost {{
    padding: 7px 14px;
}}
"""
