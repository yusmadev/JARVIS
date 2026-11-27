"""Emplacements sur le disque. Tout vit dans %USERPROFILE%\\.jarvis."""

from __future__ import annotations

import os
from pathlib import Path

APP_NAME = "Jarvis"

HOME = Path(os.environ.get("USERPROFILE") or Path.home())
APP_DIR = HOME / ".jarvis"

CONFIG_PATH = APP_DIR / "config.json"
STATE_PATH = APP_DIR / "state.json"
SECRETS_PATH = APP_DIR / "secrets.dat"
LOG_PATH = APP_DIR / "jarvis.log"

COURSES_DIR = APP_DIR / "cours"
COURSES_TEXT = COURSES_DIR / "text"
COURSES_FILES = COURSES_DIR / "files"
COURSES_INDEX = COURSES_DIR / "index.json"


def ensure_dirs() -> None:
    for folder in (APP_DIR, COURSES_DIR, COURSES_TEXT, COURSES_FILES):
        folder.mkdir(parents=True, exist_ok=True)
