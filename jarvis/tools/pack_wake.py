"""Fabrique wake-lock.json : les roues du module « Hey Jarvis ».

Le module d'activation n'est pas dans l'installateur. Ce script télécharge les
roues depuis PyPI, calcule leur empreinte SHA-256 et fige la liste dans
`wake-lock.json`, embarqué (lui, minuscule) dans Jarvis.exe. À l'installation du
module, Jarvis retélécharge exactement ces fichiers et vérifie leur empreinte.

    python tools/pack_wake.py
"""

from __future__ import annotations

import hashlib
import json
import pathlib
import shutil
import subprocess
import sys
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parent.parent
STAGING = ROOT / ".pack-tmp"
LOCK = ROOT / "wake-lock.json"

# Versions testées ensemble sur ce PC, avec Python 3.14 / Windows 64 bits.
PINNED = (
    "openwakeword==0.6.0",
    "onnxruntime==1.32.0",
    "numpy==2.5.5",
    "scipy==1.18.1",
    "scikit-learn==1.9.1",
)


# Modèles ONNX : le paquet PyPI ne les contient pas, ils vivent dans les
# "releases" du projet openWakeWord. Trois fichiers suffisent (« Hey Jarvis »).
MODELS_URL = "https://github.com/dscripka/openWakeWord/releases/download/v0.5.1"
MODELS = ("melspectrogram.onnx", "embedding_model.onnx", "hey_jarvis_v0.1.onnx")
MODELS_TARGET = "openwakeword/resources/models"


def _split(filename: str) -> tuple[str, str]:
    name, version, _rest = filename.split("-", 2)
    return name, version


def _url_for(filename: str, name: str, version: str) -> str:
    url = f"https://pypi.org/pypi/{name}/{version}/json"
    with urllib.request.urlopen(url, timeout=30) as response:
        payload = json.load(response)
    for item in payload.get("urls") or []:
        if item.get("filename") == filename:
            return str(item["url"])
    raise RuntimeError(f"{filename} absent de PyPI")


def main() -> int:
    shutil.rmtree(STAGING, ignore_errors=True)
    STAGING.mkdir(parents=True)
    command = [
        sys.executable,
        "-m",
        "pip",
        "download",
        *PINNED,
        "--dest",
        str(STAGING),
        "--no-cache-dir",
        "--only-binary=:all:",
        "-q",
    ]
    subprocess.run(command, check=True)

    packages = []
    total = 0
    for wheel in sorted(STAGING.glob("*.whl")):
        name, version = _split(wheel.name)
        size = wheel.stat().st_size
        digest = hashlib.sha256(wheel.read_bytes()).hexdigest()
        packages.append(
            {
                "name": name,
                "version": version,
                "filename": wheel.name,
                "sha256": digest,
                "size": size,
                "url": _url_for(wheel.name, name, version),
            }
        )
        total += size
    shutil.rmtree(STAGING, ignore_errors=True)

    files = []
    for name in MODELS:
        wheel = STAGING / name
        STAGING.mkdir(parents=True, exist_ok=True)
        url = f"{MODELS_URL}/{name}"
        with urllib.request.urlopen(url, timeout=60) as response, wheel.open("wb") as out:
            out.write(response.read())
        size = wheel.stat().st_size
        files.append(
            {
                "name": name,
                "filename": name,
                "sha256": hashlib.sha256(wheel.read_bytes()).hexdigest(),
                "size": size,
                "url": url,
                "target": MODELS_TARGET,
            }
        )
        total += size
    shutil.rmtree(STAGING, ignore_errors=True)

    LOCK.write_text(
        json.dumps({"version": 1, "packages": packages, "files": files, "total": total}, indent=2),
        encoding="utf-8",
    )
    print(f"{len(packages)} roues + {len(files)} modèles, {total / (1024 * 1024):.1f} Mo à télécharger")
    for item in [*packages, *files]:
        print(f"  {item['filename']:60} {item['size'] / (1024 * 1024):6.1f} Mo")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
