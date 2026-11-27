"""Bibliothèque de cours locale.

L'élève dépose des PDF, DOCX, textes ou photos ; on en extrait le texte pour
que Jarvis puisse répondre à partir de ses vrais cours. Les photos passent par
Gemini (vision) quand une clé est configurée.
"""

from __future__ import annotations

import hashlib
import re
from pathlib import Path
from typing import Callable

from . import paths
from .util import atomic_write_json, fold, read_json, strip_html, truncate

TEXT_SUFFIXES = {".pdf", ".docx", ".txt", ".md", ".markdown", ".html", ".htm"}
IMAGE_SUFFIXES = {".jpg", ".jpeg", ".png", ".webp"}


class CourseError(Exception):
    """Fichier illisible ou non pris en charge."""


def _slug(text: str) -> str:
    folded = fold(text)
    slug = re.sub(r"[^a-z0-9]+", "-", folded).strip("-")
    return slug[:48] or "cours"


def _extract_pdf(path: Path) -> str:
    try:
        from pypdf import PdfReader
    except ImportError as error:
        raise CourseError("Lecture des PDF indisponible (pypdf manquant).") from error
    try:
        reader = PdfReader(str(path))
        pages = [page.extract_text() or "" for page in reader.pages]
    except Exception as error:  # noqa: BLE001 - PDF protégé ou corrompu
        raise CourseError(f"PDF illisible : {error}") from error
    return "\n\n".join(page.strip() for page in pages if page.strip())


def _extract_docx(path: Path) -> str:
    try:
        import docx
    except ImportError as error:
        raise CourseError("Lecture des DOCX indisponible (python-docx manquant).") from error
    try:
        document = docx.Document(str(path))
    except Exception as error:  # noqa: BLE001
        raise CourseError(f"DOCX illisible : {error}") from error
    parts = [paragraph.text for paragraph in document.paragraphs if paragraph.text.strip()]
    for table in document.tables:
        for row in table.rows:
            cells = [cell.text.strip() for cell in row.cells if cell.text.strip()]
            if cells:
                parts.append(" | ".join(cells))
    return "\n".join(parts)


class CourseStore:
    def __init__(self, cfg) -> None:
        self.cfg = cfg
        paths.ensure_dirs()

    # ------------------------------------------------------------------ index
    def entries(self) -> list[dict]:
        value = read_json(paths.COURSES_INDEX, [])
        return value if isinstance(value, list) else []

    def _save(self, entries: list[dict]) -> None:
        atomic_write_json(paths.COURSES_INDEX, entries)

    def count(self) -> int:
        return len(self.entries())

    # ------------------------------------------------------------------ ajout
    def add(
        self,
        files: list[str],
        source: str = "",
        transcribe: Callable[[str], str] | None = None,
    ) -> tuple[list[dict], list[str]]:
        added: list[dict] = []
        errors: list[str] = []
        entries = self.entries()
        for item in files:
            path = Path(item)
            try:
                entry = self._ingest(path, source, transcribe)
            except CourseError as error:
                errors.append(f"{path.name} : {error}")
                continue
            except OSError as error:
                errors.append(f"{path.name} : {error}")
                continue
            entries.append(entry)
            added.append(entry)
        if added:
            self._save(entries)
        return added, errors

    def _ingest(self, path: Path, source: str, transcribe: Callable[[str], str] | None) -> dict:
        if not path.exists() or not path.is_file():
            raise CourseError("fichier introuvable")
        suffix = path.suffix.lower()
        text = ""
        if suffix in {".txt", ".md", ".markdown"}:
            text = path.read_text(encoding="utf-8", errors="replace")
        elif suffix in {".html", ".htm"}:
            text = strip_html(path.read_text(encoding="utf-8", errors="replace"))
        elif suffix == ".pdf":
            text = _extract_pdf(path)
        elif suffix == ".docx":
            text = _extract_docx(path)
        elif suffix in IMAGE_SUFFIXES:
            if transcribe is None:
                raise CourseError(
                    "photo : ajoute une clé Gemini dans les réglages pour que je puisse la lire"
                )
            text = transcribe(str(path))
        else:
            raise CourseError(f"format non pris en charge ({suffix or 'sans extension'})")
        if not text.strip():
            raise CourseError("aucun texte lisible (scan ? essaie une photo plus nette)")

        digest = hashlib.sha1(f"{path}:{path.stat().st_mtime_ns}".encode()).hexdigest()[:8]
        entry_id = f"{_slug(path.stem)}-{digest}"
        copy = paths.COURSES_FILES / f"{entry_id}{suffix}"
        try:
            copy.write_bytes(path.read_bytes())
        except OSError:
            copy = None  # type: ignore[assignment]
        (paths.COURSES_TEXT / f"{entry_id}.txt").write_text(text, encoding="utf-8")

        return {
            "id": entry_id,
            "title": path.name,
            "file": str(copy) if copy else "",
            "type": suffix.lstrip(".") or "texte",
            "added": "",
            "chars": len(text),
            "source": source,
        }

    def add_text(self, title: str, text: str, source: str = "ENT") -> dict:
        text = (text or "").strip()
        if not text:
            raise CourseError("texte vide")
        digest = hashlib.sha1(f"{title}:{text[:200]}".encode()).hexdigest()[:8]
        entry_id = f"{_slug(title)}-{digest}"
        (paths.COURSES_TEXT / f"{entry_id}.txt").write_text(text, encoding="utf-8")
        entry = {
            "id": entry_id,
            "title": title,
            "file": "",
            "type": "texte",
            "added": "",
            "chars": len(text),
            "source": source,
        }
        entries = self.entries()
        entries.append(entry)
        self._save(entries)
        return entry

    def remove(self, entry_id: str) -> None:
        entries = [entry for entry in self.entries() if entry.get("id") != entry_id]
        self._save(entries)
        for path in (
            paths.COURSES_TEXT / f"{entry_id}.txt",
            *paths.COURSES_FILES.glob(f"{entry_id}.*"),
        ):
            try:
                Path(path).unlink(missing_ok=True)
            except OSError:
                pass

    # ------------------------------------------------------------------ lecture
    def text(self, entry_id: str) -> str:
        path = paths.COURSES_TEXT / f"{entry_id}.txt"
        try:
            return path.read_text(encoding="utf-8")
        except OSError:
            return ""

    def search(self, query: str, limit: int = 5) -> list[dict]:
        terms = [term for term in re.split(r"[^a-z0-9]+", fold(query)) if len(term) >= 2]
        if not terms:
            return []
        hits: list[dict] = []
        for entry in self.entries():
            text = self.text(str(entry.get("id")))
            if not text:
                continue
            folded = fold(text)
            score = 0
            first = -1
            for term in terms:
                start = 0
                while True:
                    index = folded.find(term, start)
                    if index < 0:
                        break
                    if first < 0:
                        first = index
                    score += 1
                    start = index + len(term)
            if score <= 0:
                continue
            if all(term in folded for term in terms):
                score *= 2
            snippet_start = max(0, first - 140)
            hits.append(
                {
                    "id": entry.get("id"),
                    "title": entry.get("title"),
                    "score": score,
                    "snippet": truncate(text[snippet_start : snippet_start + 480], 420),
                }
            )
        hits.sort(key=lambda item: item["score"], reverse=True)
        return hits[:limit]
