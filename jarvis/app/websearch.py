"""Recherche web avec sources (Exa).

Une clé gratuite suffit. Les résultats reviennent avec leur URL, pour que
Jarvis cite ce qu'il avance au lieu d'inventer.
"""

from __future__ import annotations

from .http import HttpError, HttpSession


class WebError(Exception):
    """Recherche indisponible."""


class WebSearch:
    URL = "https://api.exa.ai/search"

    def __init__(self, cfg) -> None:
        self.cfg = cfg
        self.session = HttpSession(timeout=35)

    def available(self) -> bool:
        return bool(self.cfg.secret("exa_api_key"))

    def search(self, query: str, count: int = 5) -> list[dict]:
        key = self.cfg.secret("exa_api_key")
        if not key:
            raise WebError(
                "La recherche web demande une clé Exa (gratuite) dans les réglages."
            )
        body = {
            "query": query,
            "numResults": max(1, min(int(count or 5), 8)),
            "type": "auto",
            "contents": {"text": {"maxCharacters": 900}},
        }
        response = self.session.post(
            self.URL,
            json_body=body,
            headers={"x-api-key": key, "content-type": "application/json"},
        )
        if response.status >= 400:
            raise WebError(f"Recherche refusée ({response.status}) : {response.text[:160]}")
        try:
            payload = response.json()
        except HttpError as error:
            raise WebError("Réponse de recherche illisible.") from error
        results: list[dict] = []
        for item in payload.get("results") or []:
            if not isinstance(item, dict):
                continue
            text = str(item.get("text") or "").strip().replace("\n", " ")
            results.append(
                {
                    "title": str(item.get("title") or item.get("url") or "Sans titre").strip(),
                    "url": str(item.get("url") or "").strip(),
                    "snippet": text[:420],
                }
            )
        return results
