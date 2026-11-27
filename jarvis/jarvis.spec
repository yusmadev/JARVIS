# -*- mode: python ; coding: utf-8 -*-
"""Empaquetage PyInstaller : un dossier autonome dist/Jarvis avec Jarvis.exe.

Version allégée : tout ce qui n'est pas utile à la boule, à la voix neuronale
(edge-tts), à l'ENT et à Moodle reste dehors — numpy, scipy, scikit-learn,
openwakeword et onnxruntime pèsent ~225 Mo décompressés et forment le module
d'activation téléchargé à la demande. On émonde aussi Qt (OpenGL logiciel,
traductions non françaises).
"""

import ast
import os
import sys
from pathlib import Path

from PyInstaller.utils.hooks import collect_all

ROOT = Path(SPECPATH)

datas: list = []
binaries: list = []
hiddenimports: list = [
    "app",
    "app.main",
    "app.ui.workspace",
    "app.ui.window",
    "app.ui.tray",
    "app.ui.icons",
]

for package in ("edge_tts", "certifi"):
    try:
        package_datas, package_binaries, package_hidden = collect_all(package)
    except Exception:  # noqa: BLE001 - paquet facultatif
        continue
    datas += package_datas
    binaries += package_binaries
    hiddenimports += package_hidden

# Le module d'écoute (openWakeWord) est téléchargé à la demande : Jarvis.exe
# n'embarque que le plan de téléchargement, pas les 228 Mo de paquets.
datas.append((str(ROOT / "wake-lock.json"), "."))

# Sans site-packages, l'exe gelé doit quand même fournir les modules standard
# qu'utilisent numpy, scipy ou scikit-learn au chargement (fileinput, zoneinfo…).
_PACK_SKIP = {"tkinter", "unittest", "doctest", "pydoc", "test", "idlelib", "turtle"}
_PACK_BUILTINS = (
    "_collections_abc",
    "_ctypes",
    "_multiprocessing",
    "_socket",
    "_thread",
    "_winapi",
)
_PACK_FALLBACK = (
    "abc argparse array ast asyncio atexit base64 binascii bisect builtins bz2 calendar cmath "
    "codecs collections compression concurrent contextlib contextvars copy copyreg csv ctypes "
    "dataclasses datetime decimal difflib dis email encodings enum errno faulthandler fileinput "
    "fnmatch fractions functools gc glob gzip hashlib heapq hmac html http importlib inspect io "
    "ipaddress itertools json keyword linecache locale logging lzma math mimetypes mmap msvcrt "
    "multiprocessing netrc numbers opcode operator os pathlib pickle pkgutil platform pprint "
    "queue random re reprlib runpy secrets select shlex shutil signal socket ssl stat statistics "
    "string struct subprocess sys sysconfig tarfile tempfile textwrap threading time timeit "
    "tokenize tomllib traceback tracemalloc types typing unicodedata urllib uuid warnings wave "
    "weakref winreg zipfile zlib zoneinfo"
).split()


def _pack_imports() -> list:
    """Modules standard dont le pack téléchargé a besoin une fois l'exe gelé."""
    folder = Path(os.environ.get("USERPROFILE") or Path.home()) / ".jarvis" / "ecoute" / "lib"
    stdlib = set(sys.stdlib_module_names)
    found = set() if folder.is_dir() else set(_PACK_FALLBACK)
    if folder.is_dir():
        for path in folder.rglob("*.py"):
            try:
                tree = ast.parse(path.read_text(encoding="utf-8", errors="ignore"))
            except (OSError, SyntaxError, ValueError):
                continue
            for node in ast.walk(tree):
                if isinstance(node, ast.Import):
                    names = [alias.name for alias in node.names]
                elif isinstance(node, ast.ImportFrom) and node.level == 0 and node.module:
                    names = [node.module]
                else:
                    continue
                for name in names:
                    top = name.split(".")[0]
                    if top in stdlib and top not in _PACK_SKIP and not top.startswith("_"):
                        found.add(top)
    found.update(_PACK_BUILTINS)
    return sorted(found)


hiddenimports += _pack_imports()

# Ce qui n'a plus sa place dans un Jarvis léger.
HEAVY = [
    "numpy",
    "scipy",
    "sklearn",
    "onnxruntime",
    "openwakeword",
    "torch",
    "tqdm",
    "pandas",
    "matplotlib",
    "PIL",
    "numba",
    "llvmlite",
    "IPython",
    "pytest",
    "tkinter",
    "PyQt6.QtWebEngineCore",
    "PyQt6.QtWebEngineWidgets",
    "PyQt6.QtQml",
    "PyQt6.QtQuick",
    "PyQt6.QtPdf",
    "PyQt6.QtDesigner",
]

a = Analysis(
    [str(ROOT / "run.py")],
    pathex=[str(ROOT)],
    binaries=binaries,
    datas=datas,
    hiddenimports=hiddenimports,
    hookspath=[],
    runtime_hooks=[],
    excludes=HEAVY,
    noarchive=False,
    optimize=0,
)
pyz = PYZ(a.pure)

exe = EXE(
    pyz,
    a.scripts,
    [],
    exclude_binaries=True,
    name="Jarvis",
    debug=False,
    bootloader_ignore_signals=False,
    strip=False,
    upx=False,
    console=False,
    disable_windowed_traceback=False,
    argv_emulation=False,
    target_arch=None,
    codesign_identity=None,
    entitlements_file=None,
    icon=str(ROOT / "design" / "jarvis.ico"),
    version=str(ROOT / "design" / "version_info.txt"),
)

coll = COLLECT(
    exe,
    a.binaries,
    a.datas,
    strip=False,
    upx=False,
    name="Jarvis",
)


def _slim(dist: Path) -> None:
    """Émonde le dossier produit : rien qui ne serve à l'interface ou à la voix."""
    qt = dist / "_internal" / "PyQt6" / "Qt6"
    # OpenGL logiciel : QtWidgets dessine en raster, cette DLL ne sert jamais.
    (qt / "bin" / "opengl32sw.dll").unlink(missing_ok=True)
    translations = qt / "translations"
    if translations.is_dir():
        for item in translations.glob("*.qm"):
            if "_fr" not in item.name.lower():
                item.unlink(missing_ok=True)


_slim(Path(DISTPATH) / "Jarvis")
