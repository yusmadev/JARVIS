"""Client HTTP minimal, avec jar de cookies et capture des redirections.

urllib suit normalement les redirections ; ici on les gère à la main pour
pouvoir intercepter le retour `skoapp-prod://sign-in-callback?...code=...`
que le SSO renvoie après la connexion.
"""

from __future__ import annotations

import http.cookiejar
import json
import re
import urllib.error
import urllib.parse
import urllib.request
from dataclasses import dataclass, field
from html.parser import HTMLParser
from typing import Any, Iterable

USER_AGENT = (
    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 "
    "(KHTML, like Gecko) Chrome/141.0 Safari/537.36"
)

REDIRECT_CODES = {301, 302, 303, 307, 308}


class HttpError(Exception):
    """Erreur HTTP ou réseau lisible par l'utilisateur."""


@dataclass
class Response:
    status: int
    url: str
    headers: dict[str, str]
    body: bytes

    @property
    def text(self) -> str:
        content_type = self.headers.get("content-type", "")
        match = re.search(r"charset=([\w-]+)", content_type, re.I)
        encoding = match.group(1) if match else "utf-8"
        try:
            return self.body.decode(encoding, errors="replace")
        except LookupError:
            return self.body.decode("utf-8", errors="replace")

    @property
    def location(self) -> str:
        return self.headers.get("location", "")

    def json(self) -> Any:
        try:
            return json.loads(self.text)
        except ValueError as error:
            raise HttpError(f"Réponse illisible ({self.status}) : {self.text[:200]}") from error

    @property
    def ok(self) -> bool:
        return 200 <= self.status < 400


class _NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):  # noqa: D102
        return None


@dataclass
class Form:
    action: str
    method: str
    inputs: list[dict[str, str]] = field(default_factory=list)
    buttons: list[dict[str, str]] = field(default_factory=list)

    @property
    def has_password(self) -> bool:
        return any((item.get("type") or "").lower() == "password" for item in self.inputs)

    def _field_type(self, item: dict[str, str]) -> str:
        return (item.get("type") or "text").lower()

    def fill(self, username: str, password: str) -> str:
        """Remplit le formulaire et renvoie le corps encodé."""
        values: list[tuple[str, str]] = []
        filled_user = False
        text_fields = [
            item
            for item in self.inputs
            if self._field_type(item) in {"text", "email", "tel", "search"}
            and item.get("name")
        ]
        for item in self.inputs:
            name = item.get("name")
            if not name:
                continue
            kind = self._field_type(item)
            if kind == "password":
                values.append((name, password))
            elif kind in {"text", "email", "tel", "search"}:
                lowered = f"{name} {item.get('id', '')}".lower()
                looks_like_user = any(
                    token in lowered
                    for token in ("user", "login", "identifiant", "email", "courriel", "mail", "account")
                )
                if looks_like_user or (len(text_fields) == 1 and not filled_user):
                    values.append((name, username))
                    filled_user = True
                else:
                    values.append((name, item.get("value", "")))
            elif kind in {"hidden", "submit"}:
                values.append((name, item.get("value", "")))
        if not filled_user:
            for item in text_fields:
                values.append((item["name"], username))
                break
        for button in self.buttons:
            name = button.get("name")
            if name:
                values.append((name, button.get("value", "")))
        return urllib.parse.urlencode(values)


class _FormParser(HTMLParser):
    def __init__(self) -> None:
        super().__init__(convert_charrefs=True)
        self.forms: list[Form] = []
        self._current: Form | None = None
        self._button: dict[str, str] | None = None

    def handle_starttag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        attributes = {key: (value or "") for key, value in attrs}
        if tag == "form":
            self._current = Form(
                action=attributes.get("action", ""),
                method=(attributes.get("method") or "get").lower(),
            )
            self.forms.append(self._current)
        elif self._current is not None and tag == "input":
            self._current.inputs.append(attributes)
        elif self._current is not None and tag == "button":
            self._button = {
                "name": attributes.get("name", ""),
                "value": attributes.get("value", ""),
                "type": attributes.get("type", "submit"),
            }
            self._current.buttons.append(self._button)

    def handle_endtag(self, tag: str) -> None:
        if tag == "form":
            self._current = None
        elif tag == "button":
            self._button = None


def parse_forms(html: str) -> list[Form]:
    parser = _FormParser()
    try:
        parser.feed(html or "")
    except Exception:  # noqa: BLE001 - HTML cassé : on garde ce qui a été lu
        pass
    return parser.forms


def find_links(html: str) -> list[tuple[str, str]]:
    """Renvoie (href, texte) pour chaque lien de la page."""
    pattern = re.compile(r"<a\b[^>]*href=[\"']([^\"']+)[\"'][^>]*>(.*?)</a>", re.I | re.S)
    links: list[tuple[str, str]] = []
    for match in pattern.finditer(html or ""):
        label = re.sub(r"<[^>]+>", " ", match.group(2))
        links.append((match.group(1), re.sub(r"\s+", " ", label).strip()))
    return links


def absolute(base: str, target: str) -> str:
    return urllib.parse.urljoin(base, target)


class HttpSession:
    """Session HTTP avec cookies et redirections contrôlées."""

    def __init__(self, timeout: int = 30) -> None:
        self.jar = http.cookiejar.CookieJar()
        self.timeout = timeout
        self.opener = urllib.request.build_opener(
            urllib.request.HTTPCookieProcessor(self.jar),
            _NoRedirect(),
        )

    def cookie_header(self) -> str:
        parts = []
        for cookie in self.jar:
            parts.append(f"{cookie.name}={cookie.value}")
        return "; ".join(parts)

    def import_cookies(self, cookies: Iterable[dict[str, Any]]) -> None:
        for item in cookies:
            cookie = http.cookiejar.Cookie(
                version=0,
                name=str(item.get("name", "")),
                value=str(item.get("value", "")),
                port=None,
                port_specified=False,
                domain=str(item.get("domain", "")),
                domain_specified=bool(item.get("domain")),
                domain_initial_dot=str(item.get("domain", "")).startswith("."),
                path=str(item.get("path", "/")),
                path_specified=True,
                secure=bool(item.get("secure")),
                expires=item.get("expires"),
                discard=False,
                comment=None,
                comment_url=None,
                rest={"HttpOnly": None},
                rfc2109=False,
            )
            self.jar.set_cookie(cookie)

    def export_cookies(self) -> list[dict[str, Any]]:
        return [
            {
                "name": cookie.name,
                "value": cookie.value,
                "domain": cookie.domain,
                "path": cookie.path,
                "secure": cookie.secure,
                "expires": cookie.expires,
            }
            for cookie in self.jar
        ]

    def request(
        self,
        method: str,
        url: str,
        *,
        data: bytes | None = None,
        json_body: Any = None,
        headers: dict[str, str] | None = None,
    ) -> Response:
        if json_body is not None:
            data = json.dumps(json_body).encode("utf-8")
            headers = {**(headers or {}), "content-type": "application/json"}
        request_headers = {
            "user-agent": USER_AGENT,
            "accept": "text/html,application/json;q=0.9,*/*;q=0.8",
            "accept-language": "fr-FR,fr;q=0.9",
            **(headers or {}),
        }
        if data is not None and "content-type" not in {key.lower() for key in request_headers}:
            request_headers["content-type"] = "application/x-www-form-urlencoded"
        request = urllib.request.Request(url, data=data, method=method.upper(), headers=request_headers)
        try:
            with self.opener.open(request, timeout=self.timeout) as raw:
                return Response(raw.status, raw.geturl(), dict(raw.headers), raw.read())
        except urllib.error.HTTPError as error:
            try:
                body = error.read()
            except Exception:  # noqa: BLE001
                body = b""
            return Response(error.code, error.geturl() or url, dict(error.headers), body)
        except urllib.error.URLError as error:
            raise HttpError(f"Connexion impossible : {error.reason}") from error
        except TimeoutError as error:
            raise HttpError("Le serveur ne répond pas (délai dépassé).") from error

    def get(self, url: str, headers: dict[str, str] | None = None) -> Response:
        return self.request("GET", url, headers=headers)

    def post(
        self,
        url: str,
        data: bytes | None = None,
        *,
        json_body: Any = None,
        headers: dict[str, str] | None = None,
    ) -> Response:
        return self.request("POST", url, data=data, json_body=json_body, headers=headers)

    def follow(self, url: str, max_steps: int = 25) -> Response:
        """Suit les redirections HTTP, sans suivre les schémas personnalisés."""
        current = url
        response: Response | None = None
        for _ in range(max_steps):
            response = self.get(current)
            if response.status not in REDIRECT_CODES or not response.location:
                return response
            target = absolute(current, response.location)
            if not target.lower().startswith(("http://", "https://")):
                return response
            current = target
        if response is None:
            raise HttpError("Aucune réponse du serveur.")
        return response


def encode_multipart(fields: dict[str, str], files: dict[str, tuple[str, bytes, str]]) -> tuple[bytes, str]:
    """Construit un corps multipart/form-data (pour Whisper)."""
    boundary = "----JarvisBoundary" + str(abs(hash(tuple(files))))[:12]
    lines: list[bytes] = []
    for name, value in fields.items():
        lines.append(f"--{boundary}".encode())
        lines.append(f'Content-Disposition: form-data; name="{name}"'.encode())
        lines.append(b"")
        lines.append(str(value).encode("utf-8"))
    for name, (filename, content, content_type) in files.items():
        lines.append(f"--{boundary}".encode())
        lines.append(
            f'Content-Disposition: form-data; name="{name}"; filename="{filename}"'.encode()
        )
        lines.append(f"Content-Type: {content_type}".encode())
        lines.append(b"")
        lines.append(content)
    lines.append(f"--{boundary}--".encode())
    lines.append(b"")
    body = b"\r\n".join(lines)
    return body, f"multipart/form-data; boundary={boundary}"
