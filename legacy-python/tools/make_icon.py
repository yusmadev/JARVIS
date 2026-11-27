"""Fabrique design/jarvis.ico (multi-résolutions) à partir du dégradé de la boule."""

from __future__ import annotations

import os
import struct
import sys
from pathlib import Path

os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from PyQt6.QtCore import QBuffer, QIODevice  # noqa: E402
from PyQt6.QtWidgets import QApplication  # noqa: E402

from app.ui.icons import orb_pixmap  # noqa: E402

SIZES = (16, 24, 32, 48, 64, 128, 256)


def png_bytes(size: int) -> bytes:
    pixmap = orb_pixmap(size)
    buffer = QBuffer()
    buffer.open(QIODevice.OpenModeFlag.WriteOnly)
    pixmap.save(buffer, "PNG")
    return bytes(buffer.data())


def main() -> int:
    app = QApplication([])
    payloads = [png_bytes(size) for size in SIZES]

    header = struct.pack("<HHH", 0, 1, len(SIZES))
    offset = 6 + 16 * len(SIZES)
    entries = b""
    data = b""
    for size, payload in zip(SIZES, payloads):
        dimension = 0 if size >= 256 else size
        entries += struct.pack("<BBBBHHII", dimension, dimension, 0, 0, 1, 32, len(payload), offset)
        offset += len(payload)
        data += payload

    target = ROOT / "design" / "jarvis.ico"
    target.write_bytes(header + entries + data)
    print(f"{target} ({target.stat().st_size} octets)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
