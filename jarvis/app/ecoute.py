"""Mot d'activation « Hey Jarvis » : un module téléchargé seulement si on le veut.

Rien de tout cela n'est dans l'installateur : openWakeWord, onnxruntime, numpy,
scipy et scikit-learn pèsent ~250 Mo décompressés (78 Mo à télécharger). Les roues (wheels) listées
dans `wake-lock.json` sont téléchargées depuis PyPI, vérifiées par empreinte
SHA-256, puis décompressées dans %USERPROFILE%\\.jarvis\\ecoute\\lib, ajouté au
`sys.path` uniquement au moment de s'en servir.
"""

from __future__ import annotations

import hashlib
import json
import logging
import os
import shutil
import sys
import threading
import time
import urllib.request
import zipfile
from pathlib import Path

from PyQt6.QtCore import QThread, pyqtSignal

from . import paths

LOG = logging.getLogger("jarvis.ecoute")

PACK_VERSION = 1
ESTIMATED_DISK_MB = 250
ECOUTE_DIR = paths.APP_DIR / "ecoute"
LIB_DIR = ECOUTE_DIR / "lib"
MARKER = ECOUTE_DIR / "pack.json"
MODEL = "hey_jarvis_v0.1"


# ------------------------------------------------------------------ inventaire
def _lock_path() -> Path:
    base = Path(getattr(sys, "_MEIPASS", Path(__file__).resolve().parent.parent))
    return base / "wake-lock.json"


def lock() -> dict:
    """Liste des roues à télécharger (figée à la construction du projet)."""
    try:
        data = json.loads(_lock_path().read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return {"packages": [], "total": 0}
    return data if isinstance(data, dict) else {"packages": [], "total": 0}


def download_size() -> int:
    return int(lock().get("total") or 0)


def download_mb() -> int:
    return max(1, round(download_size() / (1024 * 1024)))


def installed() -> bool:
    return MARKER.is_file() and (LIB_DIR / "openwakeword").is_dir()


def installed_size() -> int:
    total = 0
    for root, _dirs, files in os.walk(LIB_DIR):
        for name in files:
            try:
                total += (Path(root) / name).stat().st_size
            except OSError:
                continue
    return total


def activate() -> bool:
    """Met les paquets téléchargés à portée d'import. Ne charge rien."""
    if not installed():
        return False
    entry = str(LIB_DIR)
    if entry not in sys.path:
        sys.path.insert(0, entry)
    # numpy et scipy posent leurs DLL dans des dossiers *.libs à côté.
    for extra in LIB_DIR.glob("*.libs"):
        try:
            os.add_dll_directory(str(extra))  # type: ignore[attr-defined]
        except (AttributeError, OSError):
            continue
    return True


# ------------------------------------------------------------------ installation
def _unpack(wheel: Path, target: Path) -> None:
    """Décompresse une roue, en remontant les dossiers .data/platlib."""
    with zipfile.ZipFile(wheel) as archive:
        archive.extractall(target)
    for data_dir in target.glob("*.data"):
        for kind in ("platlib", "purelib"):
            source = data_dir / kind
            if not source.is_dir():
                continue
            for item in source.iterdir():
                destination = target / item.name
                if destination.is_dir():
                    shutil.copytree(item, destination, dirs_exist_ok=True)
                else:
                    shutil.copy2(item, destination)
        shutil.rmtree(data_dir, ignore_errors=True)


def install(progress=None) -> int:
    """Télécharge, vérifie et installe le module. Renvoie sa taille sur disque."""
    data = lock()
    packages = data.get("packages") or []
    files = data.get("files") or []
    if not packages:
        raise RuntimeError("La liste du module est introuvable dans cette version de Jarvis.")
    ECOUTE_DIR.mkdir(parents=True, exist_ok=True)
    staging = ECOUTE_DIR / "telechargement"
    shutil.rmtree(staging, ignore_errors=True)
    staging.mkdir(parents=True)

    downloads = [*packages, *files]
    total = sum(int(item.get("size") or 0) for item in downloads) or 1
    done = 0
    try:
        for item in downloads:
            target = staging / str(item["filename"])
            digest = hashlib.sha256()
            request = urllib.request.Request(
                str(item["url"]), headers={"User-Agent": "Jarvis/1.0"}
            )
            with urllib.request.urlopen(request, timeout=120) as response, target.open("wb") as out:
                while True:
                    chunk = response.read(256 * 1024)
                    if not chunk:
                        break
                    out.write(chunk)
                    digest.update(chunk)
                    done += len(chunk)
                    if progress is not None:
                        progress(min(1.0, done / total))
            if digest.hexdigest() != item.get("sha256"):
                raise RuntimeError(f"{item.get('name')} : fichier abîmé pendant le téléchargement.")

        shutil.rmtree(LIB_DIR, ignore_errors=True)
        LIB_DIR.mkdir(parents=True)
        for item in packages:
            _unpack(staging / str(item["filename"]), LIB_DIR)
        for item in files:
            folder = LIB_DIR / str(item.get("target") or "")
            folder.mkdir(parents=True, exist_ok=True)
            shutil.copy2(staging / str(item["filename"]), folder / str(item["filename"]))
    finally:
        shutil.rmtree(staging, ignore_errors=True)

    size = installed_size()
    if not (LIB_DIR / "openwakeword").is_dir():
        raise RuntimeError("Installation incomplète : relance le téléchargement.")
    MARKER.write_text(
        json.dumps(
            {
                "version": PACK_VERSION,
                "installed": time.strftime("%Y-%m-%dT%H:%M:%S"),
                "bytes": size,
            },
            ensure_ascii=False,
        ),
        encoding="utf-8",
    )
    LOG.info("Module d'écoute installé : %.0f Mo", size / (1024 * 1024))
    return size


def remove() -> None:
    """Efface le module et rend les ~250 Mo qu'il occupait."""
    shutil.rmtree(ECOUTE_DIR, ignore_errors=True)
    entry = str(LIB_DIR)
    if entry in sys.path:
        sys.path.remove(entry)
    LOG.info("Module d'écoute retiré.")


# ------------------------------------------------------------------ écoute
class WakeListener(QThread):
    """Écoute le micro en fond et signale « Hey Jarvis »."""

    detected = pyqtSignal()
    failed = pyqtSignal(str)

    def __init__(self, threshold: float = 0.55, parent=None) -> None:
        super().__init__(parent)
        self.threshold = max(0.1, min(0.95, float(threshold)))
        self._running = False
        self._model = None

    def request_stop(self) -> None:
        """Demande l'arrêt ; le fil sort au plus tard après son bloc audio."""
        self._running = False

    def stop(self) -> None:
        self._running = False
        self.wait(1500)

    def run(self) -> None:  # noqa: D102
        self._running = True
        try:
            if not activate():
                self.failed.emit("Le module d'écoute n'est pas installé.")
                return
            import numpy as np
            import sounddevice as sd
            from openwakeword.model import Model
        except Exception as error:  # noqa: BLE001 - dépendances ou audio manquants
            LOG.warning("Module d'écoute inutilisable : %s", error)
            self.failed.emit(f"Mot d'activation indisponible : {error}")
            return
        try:
            self._model = Model(wakeword_models=[MODEL], inference_framework="onnx")
        except Exception as error:  # noqa: BLE001 - modèle illisible
            LOG.warning("Modèle d'activation illisible : %s", error)
            self.failed.emit(f"Modèle d'activation illisible : {error}")
            return
        try:
            with sd.RawInputStream(
                samplerate=16000, channels=1, dtype="int16", blocksize=1280
            ) as stream:
                while self._running:
                    data, _overflow = stream.read(1280)
                    if not self._running:
                        break
                    audio = np.frombuffer(bytes(data), dtype=np.int16)
                    scores = self._model.predict(audio)
                    if float(scores.get(MODEL, 0.0)) >= self.threshold:
                        self._model.reset()
                        LOG.info("Mot d'activation entendu.")
                        self.detected.emit()
                        break
        except Exception as error:  # noqa: BLE001 - micro perdu en cours de route
            if self._running:
                LOG.info("Micro du mot d'activation : %s", error)
                self.failed.emit(f"Micro inaccessible : {error}")
        finally:
            self._running = False
            self._model = None


_PROBE_LOCK = threading.Lock()


def probe() -> str:
    """Diagnostic : charge le modèle et l'exécute sur une seconde de silence."""
    if not activate():
        raise RuntimeError("Module non installé.")
    import numpy as np

    from openwakeword.model import Model

    with _PROBE_LOCK:
        model = Model(wakeword_models=[MODEL], inference_framework="onnx")
        silence = np.zeros(16000, dtype=np.int16)
        scores = model.predict(silence)
    return f"{MODEL} chargé, sortie {sorted(scores)}"
