"""Modèles de langage gratuits, avec bascule automatique.

Groq est utilisé en premier (rapide, outils, quota gratuit généreux), puis
Gemini (vision pour les photos de cours), puis OpenRouter en dernier recours.
Tous parlent le dialecte OpenAI, donc un seul client suffit.
"""

from __future__ import annotations

import base64
import json
import mimetypes
from pathlib import Path
from typing import Any

from .http import HttpError, HttpSession

PROVIDERS: dict[str, dict[str, Any]] = {
    "groq": {
        "label": "Groq",
        "base": "https://api.groq.com/openai/v1",
        "model": "openai/gpt-oss-120b",
        "secret": "groq_api_key",
        "vision": False,
    },
    "gemini": {
        "label": "Gemini",
        "base": "https://generativelanguage.googleapis.com/v1beta/openai",
        "model": "gemini-2.5-flash",
        "secret": "gemini_api_key",
        "vision": True,
    },
    "openrouter": {
        "label": "OpenRouter",
        "base": "https://openrouter.ai/api/v1",
        "model": "meta-llama/llama-3.3-70b-instruct:free",
        "secret": "openrouter_api_key",
        "vision": False,
    },
}


class LLMError(Exception):
    """Aucun modèle n'a pu répondre."""


class LLM:
    def __init__(self, cfg, state=None) -> None:
        self.cfg = cfg
        self.state = state
        self.session = HttpSession(timeout=120)
        self.last_provider = ""

    # ------------------------------------------------------------------ état
    def configured(self) -> list[str]:
        return [name for name in self.cfg.llm_order() if self.cfg.has_secret(PROVIDERS[name]["secret"])]

    def available(self) -> bool:
        return bool(self.configured())

    def label(self) -> str:
        providers = self.configured()
        if not providers:
            return "aucun modèle configuré"
        name = providers[0]
        return f"{PROVIDERS[name]['label']} · {self._model(name)}"

    def _under_cap(self, provider: str) -> bool:
        if self.state is None:
            return True
        caps = self.cfg.get("llm.daily_caps", {}) or {}
        try:
            cap = int(caps.get(provider, 0) or 0)
        except (TypeError, ValueError):
            cap = 0
        if cap <= 0:
            return True
        return self.state.used_today(provider) < cap

    def _model(self, provider: str) -> str:
        override = self.cfg.get(f"llm.models.{provider}")
        return str(override or PROVIDERS[provider]["model"])

    # ------------------------------------------------------------------ appels
    def chat(
        self,
        messages: list[dict[str, Any]],
        tools: list[dict[str, Any]] | None = None,
        *,
        temperature: float | None = None,
        max_tokens: int = 1200,
        allow_vision: bool = False,
    ) -> dict[str, Any]:
        errors: list[str] = []
        order = self.configured()
        if not order:
            raise LLMError(
                "Aucune clé d'API n'est configurée. Ouvre les réglages pour ajouter "
                "une clé Groq (gratuite) : console.groq.com/keys."
            )
        allowed = [name for name in order if self._under_cap(name)]
        if not allowed:
            raise LLMError(
                "Le plafond quotidien est atteint pour tous les modèles. Je reprendrai demain ; "
                "tu peux aussi vérifier le quota sur le site du fournisseur."
            )
        order = allowed
        if allow_vision and not any(PROVIDERS[name].get("vision") for name in order):
            raise LLMError(
                "Cette action demande une clé Gemini (gratuite) dans les réglages."
            )
        for provider in order:
            if allow_vision and not PROVIDERS[provider].get("vision"):
                continue
            try:
                message = self._call(
                    provider,
                    messages,
                    tools,
                    temperature=temperature,
                    max_tokens=max_tokens,
                )
                self.last_provider = provider
                if self.state is not None:
                    self.state.bump_usage(provider)
                return message
            except LLMError as error:
                errors.append(f"{PROVIDERS[provider]['label']} : {error}")
                continue
            except Exception as error:  # noqa: BLE001 - on tente le suivant
                errors.append(f"{PROVIDERS[provider]['label']} : {error}")
                continue
        raise LLMError("Aucun modèle n'a répondu.\n" + "\n".join(errors))

    def _call(
        self,
        provider: str,
        messages: list[dict[str, Any]],
        tools: list[dict[str, Any]] | None,
        *,
        temperature: float | None,
        max_tokens: int,
    ) -> dict[str, Any]:
        key = self.cfg.secret(PROVIDERS[provider]["secret"])
        body: dict[str, Any] = {
            "model": self._model(provider),
            "messages": messages,
            "stream": False,
            "temperature": float(
                temperature if temperature is not None else self.cfg.get("llm.temperature", 0.3)
            ),
            "max_tokens": max_tokens,
        }
        if tools:
            body["tools"] = tools
            body["tool_choice"] = "auto"
        headers = {"authorization": f"Bearer {key}"}
        if provider == "openrouter":
            headers["http-referer"] = "https://jarvis.local"
            headers["x-title"] = "Jarvis"
        response = self.session.post(f"{PROVIDERS[provider]['base']}/chat/completions", json_body=body, headers=headers)
        if response.status >= 400:
            detail = response.text[:300]
            try:
                payload = json.loads(response.text)
                detail = str((payload.get("error") or {}).get("message") or detail)
            except ValueError:
                pass
            raise LLMError(f"HTTP {response.status} — {detail}")
        payload = response.json()
        choices = payload.get("choices") or []
        if not choices:
            raise LLMError("réponse vide")
        message = choices[0].get("message") or {}
        if not message:
            raise LLMError("réponse sans message")
        return message

    # ------------------------------------------------------------------ vision
    def ask_image(self, path: str, prompt: str, max_tokens: int = 800) -> str:
        """Pose une question sur une image (capture d'écran, photo)."""
        if not self.cfg.has_secret("gemini_api_key"):
            raise LLMError("Cette action demande une clé Gemini (gratuite) dans les réglages.")
        mime = mimetypes.guess_type(path)[0] or "image/png"
        data = base64.b64encode(Path(path).read_bytes()).decode("ascii")
        messages = [
            {
                "role": "user",
                "content": [
                    {"type": "text", "text": prompt},
                    {"type": "image_url", "image_url": {"url": f"data:{mime};base64,{data}"}},
                ],
            }
        ]
        message = self.chat(messages, temperature=0.2, max_tokens=max_tokens, allow_vision=True)
        content = message.get("content") or ""
        if isinstance(content, list):
            content = " ".join(str(part.get("text", "")) for part in content if isinstance(part, dict))
        return str(content).strip()

    def transcribe_image(self, path: str, hint: str = "") -> str:
        """Transcrit une photo de cours (Gemini uniquement)."""
        if not self.cfg.has_secret("gemini_api_key"):
            raise LLMError(
                "La transcription des photos demande une clé Gemini (gratuite) dans les réglages."
            )
        mime = mimetypes.guess_type(path)[0] or "image/jpeg"
        data = base64.b64encode(open(path, "rb").read()).decode("ascii")
        prompt = (
            "Transcris fidèlement ce document de cours, en français, en gardant la structure "
            "(titres, listes, formules). N'invente rien ; si un passage est illisible, écris [illisible]."
        )
        if hint:
            prompt += f"\nContexte donné par l'élève : {hint}"
        messages = [
            {
                "role": "user",
                "content": [
                    {"type": "text", "text": prompt},
                    {"type": "image_url", "image_url": {"url": f"data:{mime};base64,{data}"}},
                ],
            }
        ]
        message = self.chat(messages, temperature=0.1, max_tokens=3000, allow_vision=True)
        content = message.get("content") or ""
        if isinstance(content, list):
            content = " ".join(str(part.get("text", "")) for part in content if isinstance(part, dict))
        return str(content).strip()
