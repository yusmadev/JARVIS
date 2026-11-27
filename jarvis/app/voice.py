"""Voix : parler (push-to-talk), transcrire, et répondre à voix haute.

L'enregistrement est local (sounddevice), la transcription passe par Whisper
chez Groq (gratuit), et la synthèse utilise six voix neuronales françaises
(edge-tts), gratuites et sans installation. Le texte est nettoyé avant d'être
lu (markdown, liens, emoji) pour que la voix ne prononce jamais de symboles.
La vieille voix SAPI de Windows ne reste qu'en tout dernier recours.
"""

from __future__ import annotations

import logging
import queue
import re
import tempfile
import threading
import time
import wave
from pathlib import Path

from PyQt6.QtCore import QObject, QTimer, QUrl, pyqtSignal

from . import paths
from .http import HttpError, HttpSession, encode_multipart

LOG = logging.getLogger("jarvis.voice")


class VoiceError(Exception):
    """Micro, transcription ou synthèse indisponible."""


class Recorder:
    def __init__(self, samplerate: int = 16000) -> None:
        self.samplerate = samplerate
        self._stream = None
        self._frames: list[bytes] = []
        self._lock = threading.Lock()
        self._started_at = 0.0
        self._last_sound = 0.0

    @property
    def recording(self) -> bool:
        return self._stream is not None

    def duration(self) -> float:
        return time.monotonic() - self._started_at if self.recording else 0.0

    def silence_seconds(self) -> float:
        return time.monotonic() - self._last_sound if self.recording else 0.0

    def start(self) -> None:
        try:
            import sounddevice as sd
        except ImportError as error:
            raise VoiceError("Le module audio n'est pas installé.") from error
        with self._lock:
            if self._stream is not None:
                return
            self._frames = []
            self._started_at = time.monotonic()
            self._last_sound = self._started_at

            def callback(indata, frames, time_info, status):  # noqa: ANN001
                chunk = bytes(indata)
                with self._lock:
                    if self._stream is not None:
                        self._frames.append(chunk)
                    peak = 0
                    if chunk:
                        for index in range(0, len(chunk), 64):
                            value = int.from_bytes(chunk[index:index + 2], "little", signed=True)
                            if abs(value) > peak:
                                peak = abs(value)
                    if peak > 700:
                        self._last_sound = time.monotonic()

            try:
                self._stream = sd.RawInputStream(
                    samplerate=self.samplerate,
                    channels=1,
                    dtype="int16",
                    blocksize=1600,
                    callback=callback,
                )
                self._stream.start()
            except Exception as error:  # noqa: BLE001 - périphérique absent
                self._stream = None
                raise VoiceError(f"Micro inaccessible : {error}") from error

    def stop(self) -> str | None:
        with self._lock:
            stream = self._stream
            frames = list(self._frames)
            self._stream = None
            self._frames = []
        if stream is None:
            return None
        try:
            stream.stop()
            stream.close()
        except Exception:  # noqa: BLE001
            pass
        if not frames:
            return None
        paths.ensure_dirs()
        target = paths.APP_DIR / f"voix-{int(time.time())}.wav"
        with wave.open(str(target), "wb") as handle:
            handle.setnchannels(1)
            handle.setsampwidth(2)
            handle.setframerate(self.samplerate)
            handle.writeframes(b"".join(frames))
        return str(target)


class Transcriber:
    URL = "https://api.groq.com/openai/v1/audio/transcriptions"

    def __init__(self, cfg) -> None:
        self.cfg = cfg
        self.session = HttpSession(timeout=90)

    def transcribe(self, path: str) -> str:
        key = self.cfg.secret("groq_api_key")
        if not key:
            raise VoiceError(
                "La transcription a besoin d'une clé Groq (gratuite) dans les réglages."
            )
        content = Path(path).read_bytes()
        body, content_type = encode_multipart(
            {"model": "whisper-large-v3-turbo", "language": "fr", "response_format": "json"},
            {"file": ("voix.wav", content, "audio/wav")},
        )
        response = self.session.post(
            self.URL,
            data=body,
            headers={"authorization": f"Bearer {key}", "content-type": content_type},
        )
        if response.status >= 400:
            raise VoiceError(f"Transcription refusée ({response.status}) : {response.text[:160]}")
        try:
            payload = response.json()
        except HttpError as error:
            raise VoiceError("Réponse de transcription illisible.") from error
        text = str(payload.get("text") or "").strip()
        if not text:
            raise VoiceError("Je n'ai rien entendu.")
        return text

# Voix neuronales françaises (gratuites, via edge-tts) : rien à installer, et
# un rendu très éloigné de la voix SAPI de Windows.
VOICE_OPTIONS = (
    ("fr-FR-DeniseNeural", "Denise · douce et naturelle (conseillée)"),
    ("fr-FR-EloiseNeural", "Éloïse · jeune et claire"),
    ("fr-FR-VivienneMultilingualNeural", "Vivienne · posée, très nette"),
    ("fr-FR-HenriNeural", "Henri · voix d'homme"),
    ("fr-FR-RemyMultilingualNeural", "Rémy · homme, chaleureux"),
    ("fr-BE-CharlineNeural", "Charline · chaleureuse"),
)
DEFAULT_VOICE = VOICE_OPTIONS[0][0]

# Ce qu'une voix ne doit jamais lire tout haut.
_SPEECH_SUBS = (
    (re.compile(r"```.*?```", re.S), " "),
    (re.compile(r"`([^`]*)`"), r"\1"),
    (re.compile(r"!\[[^\]]*\]\([^)]*\)"), " "),
    (re.compile(r"\[([^\]]+)\]\([^)]*\)"), r"\1"),
    (re.compile(r"https?://\S+"), " "),
    (re.compile(r"^\s*#{1,6}\s*", re.M), ""),
    (re.compile(r"^\s*[-•*]\s+", re.M), ""),
    (re.compile(r"(\*\*|__|\*|_|~~)"), ""),
    (re.compile(r"[\U0001F000-\U0001FAFF\u2600-\u27BF\uFE0F]"), " "),
)


def clean_for_speech(text: str) -> str:
    """Retire ce qui sonne faux à l'oral : markdown, liens, emoji, puces."""
    clean = (text or "").replace("\u2019", "'")
    for pattern, replacement in _SPEECH_SUBS:
        clean = pattern.sub(replacement, clean)
    clean = re.sub(r"\s+", " ", clean)
    clean = re.sub(r"\s+([.,;:!?])", r"\1", clean)
    return clean.strip()


def synthesize(text: str, voice: str = DEFAULT_VOICE, rate: int = 0, folder: Path | None = None) -> str:
    """Fabrique un MP3 avec une voix neuronale.

    Trois essais espacés : un hoquet du réseau ne doit pas faire basculer sur la
    voix de Windows, qui n'est jamais ce qu'on veut entendre.
    """
    import asyncio
    import tempfile
    import uuid

    import edge_tts

    spoken = clean_for_speech(text)
    if not spoken:
        raise VoiceError("Rien à dire.")
    target_dir = folder or (Path(tempfile.gettempdir()) / "jarvis-voix")
    target_dir.mkdir(parents=True, exist_ok=True)
    percent = max(-50, min(50, int(rate) * 10))
    last_error: Exception | None = None
    for attempt in range(3):
        path = target_dir / f"{uuid.uuid4().hex}.mp3"
        try:
            speech = edge_tts.Communicate(
                spoken[:1200], voice or DEFAULT_VOICE, rate=f"{percent:+d}%"
            )
            asyncio.run(speech.save(str(path)))
        except Exception as error:  # noqa: BLE001 - réseau, service, quota
            last_error = error
            path.unlink(missing_ok=True)
            time.sleep(0.4 + attempt * 0.7)
            continue
        if path.exists() and path.stat().st_size > 512:
            return str(path)
        path.unlink(missing_ok=True)
        last_error = VoiceError("La voix neuronale n'a rien renvoyé.")
        time.sleep(0.3)
    raise VoiceError(f"Voix neuronale indisponible ({last_error})")


class Speaker(QObject):
    """Parle avec une voix neuronale, depuis un fil de fond.

    La synthèse se fait hors du fil graphique, la lecture MP3 sur le fil
    graphique (QtMultimedia). Si le réseau manque, on retombe sur SAPI.
    """

    talking = pyqtSignal(bool)
    _audio_ready = pyqtSignal(str)

    def __init__(self, cfg) -> None:
        super().__init__()
        self.cfg = cfg
        self._queue: queue.Queue[str] = queue.Queue()
        self._thread: threading.Thread | None = None
        self._lock = threading.Lock()
        self._player = None
        self._output = None
        self._playlist: list[str] = []
        self._playing: str = ""
        self._folder = Path(tempfile.gettempdir()) / "jarvis-voix"
        self._override = ""
        self._audio_ready.connect(self._enqueue_audio)

    # ------------------------------------------------------------------ API
    def say(self, text: str) -> None:
        if not self.cfg.get("voice.enabled", True) or not self.cfg.get("voice.tts", True):
            return
        text = (text or "").strip()
        if not text:
            return
        self._ensure_thread()
        self._queue.put(text)

    def preview(self, text: str, voice: str | None = None) -> None:
        """Fait écouter une voix immédiatement, pour la choisir dans les réglages."""
        self.stop()
        self._override = str(voice or "")
        self._ensure_thread()
        self._queue.put((text or "").strip() or "Voilà ma voix.")

    def _ensure_thread(self) -> None:
        with self._lock:
            if self._thread is None or not self._thread.is_alive():
                self._thread = threading.Thread(target=self._run, name="jarvis-voice", daemon=True)
                self._thread.start()

    def stop(self) -> None:
        while not self._queue.empty():
            try:
                self._queue.get_nowait()
            except queue.Empty:
                break
        self._playlist.clear()
        if self._player is not None:
            try:
                self._player.stop()
                self._player.setSource(QUrl())
            except Exception:  # noqa: BLE001 - lecteur déjà fermé
                pass
        self._discard(self._playing)
        self._playing = ""
        self.talking.emit(False)

    def shutdown(self) -> None:
        self.stop()
        try:
            for item in self._folder.glob("*.mp3"):
                item.unlink(missing_ok=True)
        except OSError:
            pass

    # ------------------------------------------------------------------ synthèse
    def _run(self) -> None:
        while True:
            try:
                text = self._queue.get(timeout=25)
            except queue.Empty:
                break
            if not text:
                continue
            voice = self._override or str(self.cfg.get("voice.neural_voice") or DEFAULT_VOICE)
            self._override = ""
            rate = int(self.cfg.get("voice.rate", 0) or 0)
            try:
                path = synthesize(text, voice, rate, self._folder)
            except Exception as error:  # noqa: BLE001 - hors ligne, service indisponible
                LOG.info("Voix neuronale indisponible (%s), retour à SAPI.", error)
                self._sapi(text, rate)
            else:
                self._audio_ready.emit(path)

    def _sapi(self, text: str, rate: int) -> None:
        try:
            import comtypes
            import comtypes.client

            comtypes.CoInitialize()
            voice = comtypes.client.CreateObject("SAPI.SpVoice")
            wanted = str(self.cfg.get("voice.voice") or "").lower()
            tokens = voice.GetVoices()
            for index in range(tokens.Count):
                token = tokens.Item(index)
                description = str(token.GetDescription()).lower()
                if (wanted and wanted in description) or (
                    not wanted and ("french" in description or "français" in description)
                ):
                    voice.Voice = token
                    break
            voice.Rate = max(-10, min(10, rate * 2))
            self.talking.emit(True)
            voice.Speak(text, 0)
        except Exception as error:  # noqa: BLE001 - pas de voix installée
            LOG.warning("Voix système indisponible : %s", error)
        finally:
            self.talking.emit(False)

    # ------------------------------------------------------------------ lecture
    def _ensure_player(self) -> bool:
        if self._player is not None:
            return True
        try:
            from PyQt6.QtMultimedia import QAudioOutput, QMediaPlayer
        except ImportError:
            LOG.warning("QtMultimedia absent : la voix ne peut pas être lue.")
            return False
        self._player = QMediaPlayer(self)
        self._output = QAudioOutput(self)
        self._output.setVolume(0.95)
        self._player.setAudioOutput(self._output)
        self._player.mediaStatusChanged.connect(self._on_status)
        return True

    def _enqueue_audio(self, path: str) -> None:
        if not self._ensure_player():
            self._discard(path)
            return
        self._playlist.append(path)
        if self._player.playbackState() != self._player.PlaybackState.PlayingState:
            self._next()

    def _next(self) -> None:
        if self._player is None:
            return
        if not self._playlist:
            self.talking.emit(False)
            return
        path = self._playlist.pop(0)
        self._discard(self._playing)
        self._playing = path
        self._player.setSource(QUrl.fromLocalFile(path))
        self._player.play()
        self.talking.emit(True)

    def _on_status(self, status) -> None:  # noqa: D102
        from PyQt6.QtMultimedia import QMediaPlayer

        if status in (
            QMediaPlayer.MediaStatus.EndOfMedia,
            QMediaPlayer.MediaStatus.InvalidMedia,
        ):
            self._discard(self._playing)
            self._playing = ""
            QTimer.singleShot(40, self._next)

    def _discard(self, path: str) -> None:
        if not path:
            return
        try:
            Path(path).unlink(missing_ok=True)
        except OSError:
            pass
