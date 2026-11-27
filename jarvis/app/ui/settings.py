"""Réglages modifiables sans toucher au JSON."""

from __future__ import annotations

from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import (
    QCheckBox,
    QComboBox,
    QFrame,
    QHBoxLayout,
    QLabel,
    QLineEdit,
    QPushButton,
    QScrollArea,
    QSlider,
    QVBoxLayout,
    QWidget,
)

from .. import ecoute
from ..voice import VOICE_OPTIONS
from . import theme


def _section(title: str) -> QLabel:
    label = QLabel(title.upper())
    label.setObjectName("sectionTitle")
    label.setFont(theme.font(7, theme.QFont.Weight.Bold))
    return label


def _field(label_text: str, widget: QWidget, hint: str = "") -> QWidget:
    holder = QWidget()
    layout = QVBoxLayout(holder)
    layout.setContentsMargins(0, 0, 0, 0)
    layout.setSpacing(3)
    label = QLabel(label_text)
    label.setFont(theme.font(8, theme.QFont.Weight.DemiBold))
    layout.addWidget(label)
    layout.addWidget(widget)
    if hint:
        note = QLabel(hint)
        note.setObjectName("hint")
        note.setFont(theme.font(7))
        note.setWordWrap(True)
        layout.addWidget(note)
    return holder


class SettingsPage(QWidget):
    saved = pyqtSignal(dict)
    preview_voice = pyqtSignal(str)
    wake_toggled = pyqtSignal(bool)
    install_wake = pyqtSignal()
    remove_wake = pyqtSignal()
    connect_ent = pyqtSignal()
    manual_connect = pyqtSignal(str)
    connect_moodle = pyqtSignal()
    recenter = pyqtSignal()
    clear_history = pyqtSignal()

    def __init__(self) -> None:
        super().__init__()
        self._quiet = False
        root = QVBoxLayout(self)
        root.setContentsMargins(0, 2, 0, 0)
        root.setSpacing(8)

        scroll = QScrollArea()
        scroll.setWidgetResizable(True)
        scroll.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        holder = QWidget()
        holder.setObjectName("scrollHost")
        holder.setStyleSheet("#scrollHost { background: transparent; }")
        form = QVBoxLayout(holder)
        form.setContentsMargins(0, 0, 4, 0)
        form.setSpacing(10)

        # ---------------------------------------------------------- ÉduConnect
        form.addWidget(_section("ÉduConnect"))
        self.username = QLineEdit()
        self.username.setObjectName("field")
        self.username.setPlaceholderText("prenom.nom")
        self.username.setFont(theme.font(9))
        form.addWidget(_field("Identifiant", self.username))

        self.password = QLineEdit()
        self.password.setObjectName("field")
        self.password.setEchoMode(QLineEdit.EchoMode.Password)
        self.password.setFont(theme.font(9))
        self.password.setPlaceholderText("mot de passe (chiffré sur ce PC)")
        form.addWidget(
            _field(
                "Mot de passe",
                self.password,
                "Chiffré avec ton compte Windows. Il sert à ouvrir l'ENT et Moodle.",
            )
        )

        ent_row = QHBoxLayout()
        ent_row.setSpacing(6)
        self.ent_button = QPushButton("Se connecter à l'ENT")
        self.ent_button.setObjectName("primary")
        self.ent_button.setCursor(Qt.CursorShape.PointingHandCursor)
        self.ent_button.setFont(theme.font(8, theme.QFont.Weight.DemiBold))
        self.ent_button.clicked.connect(self.connect_ent.emit)
        ent_row.addWidget(self.ent_button, 1)
        moodle_button = QPushButton("Connecter Moodle")
        moodle_button.setObjectName("ghost")
        moodle_button.setCursor(Qt.CursorShape.PointingHandCursor)
        moodle_button.setFont(theme.font(8, theme.QFont.Weight.DemiBold))
        moodle_button.clicked.connect(self.connect_moodle.emit)
        ent_row.addWidget(moodle_button)
        form.addLayout(ent_row)

        self.ent_status = QLabel("Pas encore connecté.")
        self.ent_status.setObjectName("status")
        self.ent_status.setFont(theme.font(7.5))
        self.ent_status.setWordWrap(True)
        form.addWidget(self.ent_status)

        self.manual = QLineEdit()
        self.manual.setObjectName("field")
        self.manual.setPlaceholderText("skoapp-prod://sign-in-callback?code=…")
        self.manual.setFont(theme.font(8))
        form.addWidget(
            _field(
                "Connexion manuelle",
                self.manual,
                "Si le CAS demande un code : connecte-toi dans ton navigateur, puis colle ici l'URL de retour.",
            )
        )
        manual_button = QPushButton("Valider l'URL")
        manual_button.setObjectName("ghost")
        manual_button.setCursor(Qt.CursorShape.PointingHandCursor)
        manual_button.setFont(theme.font(8, theme.QFont.Weight.DemiBold))
        manual_button.clicked.connect(lambda: self.manual_connect.emit(self.manual.text().strip()))
        form.addWidget(manual_button)

        # ---------------------------------------------------------- Modèle
        form.addWidget(_section("Modèle gratuit"))
        self.groq = self._secret_field(form, "Groq (recommandé)", "console.groq.com/keys")
        self.gemini = self._secret_field(form, "Gemini (photos de cours)", "aistudio.google.com/apikey")
        self.openrouter = self._secret_field(form, "OpenRouter (secours)", "openrouter.ai/keys")
        self.exa = self._secret_field(form, "Exa (recherche web)", "dashboard.exa.ai")
        self.screen_vision = QCheckBox("L'autoriser à regarder mon écran (capture envoyée à Gemini)")
        self.screen_vision.setFont(theme.font(8.5))
        form.addWidget(self.screen_vision)
        self.tone = QComboBox()
        self.tone.setFont(theme.font(8))
        for label, value in (("Direct", "direct"), ("Neutre", "neutre"), ("Majordome", "majordome")):
            self.tone.addItem(label, value)
        form.addWidget(_field("Ton des réponses", self.tone))

        # ---------------------------------------------------------- Voix
        form.addWidget(_section("Voix"))
        self.voice_enabled = QCheckBox("Répondre à voix haute")
        self.voice_enabled.setFont(theme.font(8.5))
        form.addWidget(self.voice_enabled)
        self.tts = QCheckBox("Parler quand je te préviens d'un contrôle")
        self.tts.setFont(theme.font(8.5))
        form.addWidget(self.tts)
        self.neural_voice = QComboBox()
        self.neural_voice.setFont(theme.font(8))
        for value, label in VOICE_OPTIONS:
            self.neural_voice.addItem(label, value)
        form.addWidget(
            _field(
                "Voix de Jarvis",
                self.neural_voice,
                "Six voix neuronales gratuites et naturelles. Écoute-les et garde celle que tu préfères.",
            )
        )
        self.listen_button = QPushButton("Écouter cette voix")
        self.listen_button.setObjectName("ghost")
        self.listen_button.setFont(theme.font(7.5))
        self.listen_button.setCursor(Qt.CursorShape.PointingHandCursor)
        self.listen_button.clicked.connect(
            lambda: self.preview_voice.emit(str(self.neural_voice.currentData() or ""))
        )
        form.addWidget(self.listen_button)
        self.rate = QSlider(Qt.Orientation.Horizontal)
        self.rate.setRange(-3, 3)
        self.rate.setValue(0)
        form.addWidget(_field("Vitesse de la voix", self.rate))

        # ---------------------------------------------------------- Mot d'activation
        form.addWidget(_section("Mot d'activation"))
        self.wake_enabled = QCheckBox("M'écouter en fond pour entendre « Hey Jarvis »")
        self.wake_enabled.setFont(theme.font(8.5))
        self.wake_enabled.toggled.connect(self._on_wake_toggled)
        form.addWidget(self.wake_enabled)
        self.wake_status = QLabel("")
        self.wake_status.setObjectName("hint")
        self.wake_status.setFont(theme.font(7))
        self.wake_status.setWordWrap(True)
        form.addWidget(self.wake_status)
        self.wake_install = QPushButton(f"Télécharger le module ({ecoute.download_mb()} Mo)")
        self.wake_install.setObjectName("ghost")
        self.wake_install.setFont(theme.font(7.5))
        self.wake_install.setCursor(Qt.CursorShape.PointingHandCursor)
        self.wake_install.clicked.connect(self.install_wake.emit)
        form.addWidget(self.wake_install)
        self.wake_remove = QPushButton("Retirer le module d'écoute")
        self.wake_remove.setObjectName("ghost")
        self.wake_remove.setFont(theme.font(7.5))
        self.wake_remove.setCursor(Qt.CursorShape.PointingHandCursor)
        self.wake_remove.clicked.connect(self.remove_wake.emit)
        form.addWidget(self.wake_remove)

        # ---------------------------------------------------------- PC
        form.addWidget(_section("Contrôle du PC"))
        self.pc_enabled = QCheckBox("L'autoriser à ouvrir des applications")
        self.pc_enabled.setFont(theme.font(8.5))
        form.addWidget(self.pc_enabled)
        self.apps = QLineEdit()
        self.apps.setObjectName("field")
        self.apps.setFont(theme.font(8))
        self.apps.setPlaceholderText("bloc-notes=notepad.exe, calculatrice=calc.exe")
        form.addWidget(_field("Applications autorisées", self.apps, "Une par virgule : nom=commande"))

        # ---------------------------------------------------------- Démarrage
        form.addWidget(_section("Démarrage"))
        self.autostart = QCheckBox("Lancer Jarvis à l'ouverture de session")
        self.autostart.setFont(theme.font(8.5))
        form.addWidget(self.autostart)

        # ---------------------------------------------------------- Données
        form.addWidget(_section("Données"))
        data_row = QHBoxLayout()
        data_row.setSpacing(6)
        recenter_button = QPushButton("Recentrer la boule")
        recenter_button.setObjectName("ghost")
        recenter_button.setFont(theme.font(7.5))
        recenter_button.setCursor(Qt.CursorShape.PointingHandCursor)
        recenter_button.clicked.connect(self.recenter.emit)
        data_row.addWidget(recenter_button)
        clear_button = QPushButton("Vider l'historique")
        clear_button.setObjectName("ghost")
        clear_button.setFont(theme.font(7.5))
        clear_button.setCursor(Qt.CursorShape.PointingHandCursor)
        clear_button.clicked.connect(self.clear_history.emit)
        data_row.addWidget(clear_button)
        data_row.addStretch()
        form.addLayout(data_row)

        form.addStretch()
        scroll.setWidget(holder)
        root.addWidget(scroll, 1)

        save = QPushButton("Enregistrer")
        save.setObjectName("primary")
        save.setCursor(Qt.CursorShape.PointingHandCursor)
        save.setFont(theme.font(9, theme.QFont.Weight.Bold))
        save.clicked.connect(lambda: self.saved.emit(self.collect()))
        root.addWidget(save)

    # ------------------------------------------------------------------ helpers
    def _on_wake_toggled(self, checked: bool) -> None:
        if not self._quiet:
            self.wake_toggled.emit(checked)

    def refresh_wake(self, installed: bool, enabled: bool, busy: str = "") -> None:
        """Met la section « Mot d'activation » en accord avec le disque."""
        self._quiet = True
        self.wake_enabled.setChecked(bool(enabled) and installed)
        self._quiet = False
        self.wake_enabled.setEnabled(installed and not busy)
        self.wake_install.setVisible(not installed)
        self.wake_install.setEnabled(not busy)
        self.wake_remove.setVisible(installed)
        self.wake_remove.setEnabled(not busy and not enabled)
        if busy:
            self.wake_status.setText(busy)
        elif installed:
            size = ecoute.installed_size() // (1024 * 1024)
            self.wake_status.setText(
                f"Module installé ({size} Mo). Le micro reste ouvert, sans enregistrer : "
                "dire « Hey Jarvis » lance la question, puis un silence rend le micro."
            )
        else:
            self.wake_status.setText(
                f"Non installé. Le module n'est pas dans l'installateur : {ecoute.download_mb()} Mo "
                f"à télécharger, ~{ecoute.ESTIMATED_DISK_MB} Mo sur le disque. "
                "Le raccourci Ctrl + Alt + Espace marche sans lui."
            )

    def _secret_field(self, form: QVBoxLayout, label: str, hint: str) -> QLineEdit:
        edit = QLineEdit()
        edit.setObjectName("field")
        edit.setEchoMode(QLineEdit.EchoMode.Password)
        edit.setFont(theme.font(8))
        form.addWidget(_field(label, edit, hint))
        return edit

    def load(self, values: dict, secrets: dict) -> None:
        ent = values.get("ent", {}) or {}
        identity = values.get("identity", {}) or {}
        voice = values.get("voice", {}) or {}
        pc = values.get("pc", {}) or {}

        self.username.setText(str(ent.get("username") or ""))
        self.password.setText("")
        self.password.setPlaceholderText(
            "•••••••• (enregistré)" if secrets.get("educonnect_password") else "mot de passe"
        )
        for widget, key, label in (
            (self.groq, "groq_api_key", "Groq"),
            (self.gemini, "gemini_api_key", "Gemini"),
            (self.openrouter, "openrouter_api_key", "OpenRouter"),
            (self.exa, "exa_api_key", "Exa"),
        ):
            widget.setText("")
            widget.setPlaceholderText(f"•••••••• (clé {label} enregistrée)" if secrets.get(key) else "colle ta clé ici")

        connected = bool(secrets.get("ent_tokens"))
        school = identity.get("school_name") or "ton établissement"
        self.ent_status.setText(
            f"Connecté à {school}." if connected else "Pas encore connecté : renseigne tes identifiants."
        )

        llm = values.get("llm", {}) or {}
        self.screen_vision.setChecked(bool(llm.get("screen_vision", False)))
        index = self.tone.findData(str(llm.get("tone", "direct")))
        self.tone.setCurrentIndex(index if index >= 0 else 0)
        self.voice_enabled.setChecked(bool(voice.get("enabled", True)))
        self.tts.setChecked(bool(voice.get("tts", True)))
        self.rate.setValue(int(voice.get("rate", 0) or 0))
        voice_index = self.neural_voice.findData(str(voice.get("neural_voice") or VOICE_OPTIONS[0][0]))
        self.neural_voice.setCurrentIndex(max(0, voice_index))
        self.pc_enabled.setChecked(bool(pc.get("enabled", False)))
        apps = pc.get("apps", {}) or {}
        self.apps.setText(", ".join(f"{name}={command}" for name, command in apps.items()))
        self.autostart.setChecked(bool(values.get("autostart", False)))

    def collect(self) -> dict:
        apps: dict[str, str] = {}
        for chunk in self.apps.text().replace("\n", ",").split(","):
            if "=" not in chunk:
                continue
            name, command = chunk.split("=", 1)
            name, command = name.strip(), command.strip()
            if name and command:
                apps[name] = command
        return {
            "username": self.username.text().strip(),
            "password": self.password.text(),
            "groq": self.groq.text().strip(),
            "gemini": self.gemini.text().strip(),
            "openrouter": self.openrouter.text().strip(),
            "exa": self.exa.text().strip(),
            "tone": self.tone.currentData(),
            "voice_enabled": self.voice_enabled.isChecked(),
            "tts": self.tts.isChecked(),
            "rate": self.rate.value(),
            "neural_voice": self.neural_voice.currentData(),
            "pc_enabled": self.pc_enabled.isChecked(),
            "apps": apps,
            "screen_vision": self.screen_vision.isChecked(),
            "autostart": self.autostart.isChecked(),
        }
