"""Connexion OAuth2 / OpenID Connect à Mon Bureau Numérique.

Le SSO du Grand Est n'accepte que le client mobile Skolengo et son schéma de
retour `skoapp-prod://sign-in-callback`. On rejoue donc le flux du client
mobile : CAS (identifiants ÉduConnect) → code → jetons.

L'utilisateur peut toujours se connecter à la main dans son navigateur et
coller l'URL de retour ; c'est le repli si le CAS demande une vérification
en deux étapes.
"""

from __future__ import annotations

import base64
import json
import re
import secrets
import time
import urllib.parse
from typing import Any

from ..http import HttpError, HttpSession, absolute, parse_forms

CLIENT_ID = "SkoApp.Prod.0d349217-9a4e-41ec-9af9-df9e69e09494"
CLIENT_SECRET = "7cb4d9a8-2580-4041-9ae8-d5803869183f"
REDIRECT_URI = "skoapp-prod://sign-in-callback"
SCOPE = "openid offline_access"
API_BASE = "https://api.skolengo.com/api/v1/bff-sko-app"

REDIRECT_CODES = {301, 302, 303, 307, 308}

_ERROR_HINTS = (
    "incorrect",
    "invalide",
    "invalid",
    "échec",
    "echec",
    "failed",
    "erreur d'identification",
)
_TWO_FACTOR_HINTS = (
    "code de vérification",
    "code de verification",
    "vérification en deux étapes",
    "double authentification",
    "sms",
)


class AuthError(Exception):
    """Connexion impossible (identifiants, 2FA, réseau…)."""


class AuthRequired(Exception):
    """Aucun jeton valide : il faut se reconnecter."""


def decode_jwt_payload(token: str) -> dict[str, Any]:
    """Lit la partie publique d'un JWT, sans vérifier la signature."""
    try:
        payload = token.split(".")[1]
        payload += "=" * (-len(payload) % 4)
        return json.loads(base64.urlsafe_b64decode(payload.replace("-", "+").replace("_", "/")))
    except (IndexError, ValueError, KeyError):
        return {}


def _looks_like_two_factor(html: str) -> bool:
    lowered = html.lower()
    return any(hint in lowered for hint in _TWO_FACTOR_HINTS)


def _looks_like_failure(html: str) -> bool:
    lowered = html.lower()
    return any(hint in lowered for hint in _ERROR_HINTS)


def _federation_link(html: str, base: str) -> str | None:
    """Trouve le bouton « Se connecter avec ÉduConnect » du CAS."""
    pattern = re.compile(r"<a\b[^>]*href=[\"']([^\"']+)[\"'][^>]*>(.*?)</a>", re.I | re.S)
    for match in pattern.finditer(html or ""):
        label = re.sub(r"<[^>]+>", " ", match.group(2)).lower()
        href = match.group(1).lower()
        if "educonnect" in label or "educonnect" in href:
            return absolute(base, match.group(1))
    return None


def cas_login(session: HttpSession, start_url: str, username: str, password: str) -> str:
    """Se connecte au CAS et renvoie l'URL finale (parfois `skoapp-prod://…`).

    Gère le formulaire CAS classique, la fédération ÉduConnect et le retour
    vers le client OAuth. Ne stocke jamais le mot de passe.
    """
    url = start_url
    visited: set[str] = set()
    password_posts = 0
    for _ in range(30):
        if url in visited:
            raise AuthError("Boucle de redirection pendant la connexion au CAS.")
        visited.add(url)

        response = session.get(url)
        if response.status in REDIRECT_CODES and response.location:
            target = absolute(url, response.location)
            if not target.lower().startswith(("http://", "https://")):
                return target
            url = target
            continue
        if response.status >= 400:
            raise AuthError(
                f"Le service de connexion a répondu {response.status}. "
                "Réessaie dans un instant ou connecte-toi manuellement."
            )

        html = response.text
        forms = parse_forms(html)
        login_form = next((form for form in forms if form.has_password), None)

        if login_form:
            if password_posts >= 2:
                raise AuthError(
                    "Identifiant ou mot de passe refusé. Vérifie tes identifiants ÉduConnect "
                    "dans les réglages."
                )
            password_posts += 1
            action = absolute(response.url, login_form.action or response.url)
            body = login_form.fill(username, password).encode("utf-8")
            posted = session.post(action, data=body)
            if posted.status in REDIRECT_CODES and posted.location:
                target = absolute(action, posted.location)
                if not target.lower().startswith(("http://", "https://")):
                    return target
                url = target
                continue
            if _looks_like_two_factor(posted.text) or _looks_like_failure(posted.text):
                raise AuthError(
                    "Le CAS demande une vérification supplémentaire (code, SMS…) : "
                    "la connexion automatique ne peut pas la faire. Utilise « Connexion manuelle » "
                    "dans les réglages."
                )
            url = posted.url
            continue

        # Une page de fédération (« Se connecter avec ÉduConnect »).
        federation_form = None
        for form in forms:
            blob = " ".join(
                f"{item.get('name', '')} {item.get('value', '')}" for item in form.inputs + form.buttons
            ).lower()
            if "educonnect" in blob:
                federation_form = form
                break
        if federation_form is not None:
            action = absolute(response.url, federation_form.action or response.url)
            body = federation_form.fill("", "").encode("utf-8")
            posted = session.post(action, data=body)
            if posted.status in REDIRECT_CODES and posted.location:
                target = absolute(action, posted.location)
                if not target.lower().startswith(("http://", "https://")):
                    return target
                url = target
            else:
                url = posted.url
            continue

        link = _federation_link(html, response.url)
        if link:
            url = link
            continue

        if _looks_like_two_factor(html):
            raise AuthError(
                "Le CAS demande un code de vérification. Utilise « Connexion manuelle » "
                "dans les réglages."
            )
        return response.url

    raise AuthError("La connexion au CAS n'a pas abouti (trop d'étapes).")


class EntAuth:
    """Jetons OIDC, rafraîchissement et identité de l'élève."""

    def __init__(self, cfg) -> None:
        self.cfg = cfg
        self.session = HttpSession()
        self._discovery: dict[str, Any] = {}
        self._tokens: dict[str, Any] = {}
        raw = cfg.secret("ent_tokens")
        if raw:
            try:
                self._tokens = json.loads(raw)
            except ValueError:
                self._tokens = {}

    # ------------------------------------------------------------------ état
    @property
    def connected(self) -> bool:
        return bool(self._tokens.get("access_token"))

    @property
    def sub(self) -> str:
        return str(decode_jwt_payload(self._tokens.get("id_token", "")).get("sub", ""))

    def identity(self) -> dict[str, Any]:
        return dict(self.cfg.get("identity", {}))

    def _discover(self) -> dict[str, Any]:
        if self._discovery:
            return self._discovery
        url = self.cfg.get("identity.well_known")
        if not url:
            raise AuthError("Adresse de connexion de l'ENT absente de la configuration.")
        try:
            response = HttpSession(timeout=20).get(url)
            payload = response.json()
        except HttpError as error:
            raise AuthError(f"Impossible de joindre le SSO : {error}") from error
        if not payload.get("authorization_endpoint") or not payload.get("token_endpoint"):
            raise AuthError("Le SSO a renvoyé une configuration inattendue.")
        self._discovery = payload
        return payload

    # ------------------------------------------------------------------ jetons
    def access_token(self, force: bool = False) -> str:
        token = self._tokens.get("access_token", "")
        if not token:
            raise AuthRequired("Pas encore connecté à l'ENT.")
        expires_at = float(self._tokens.get("expires_at") or 0)
        if force or (expires_at and expires_at - 90 < time.time()):
            self.refresh()
            return str(self._tokens.get("access_token", ""))
        return token

    def refresh(self) -> None:
        refresh_token = self._tokens.get("refresh_token")
        if not refresh_token:
            raise AuthRequired("Session ENT expirée : reconnecte-toi dans les réglages.")
        token_url = self._discover()["token_endpoint"]
        try:
            payload = self._token_request(
                token_url,
                {
                    "grant_type": "refresh_token",
                    "refresh_token": refresh_token,
                },
            )
        except AuthError as error:
            self.logout()
            raise AuthRequired(f"Session ENT expirée ({error}). Reconnecte-toi.") from error
        if "refresh_token" not in payload:
            payload["refresh_token"] = refresh_token
        self._store(payload)

    def _token_request(self, url: str, data: dict[str, str]) -> dict[str, Any]:
        body = urllib.parse.urlencode(data).encode("utf-8")
        basic = base64.b64encode(f"{CLIENT_ID}:{CLIENT_SECRET}".encode()).decode()
        response = self.session.post(
            url,
            data=body,
            headers={"authorization": f"Basic {basic}"},
        )
        if response.status in (400, 401):
            # Certains déploiements veulent les identifiants dans le corps.
            body = urllib.parse.urlencode(
                {**data, "client_id": CLIENT_ID, "client_secret": CLIENT_SECRET}
            ).encode("utf-8")
            response = self.session.post(url, data=body)
        if response.status >= 400:
            detail = response.text[:200]
            raise AuthError(f"Le SSO a refusé la demande de jeton ({response.status}) : {detail}")
        try:
            payload = response.json()
        except HttpError as error:
            raise AuthError("Réponse de jeton illisible.") from error
        if "access_token" not in payload:
            raise AuthError(f"Réponse de jeton inattendue : {str(payload)[:200]}")
        return payload

    def _store(self, payload: dict[str, Any]) -> None:
        tokens = dict(payload)
        if "expires_in" in tokens:
            tokens["expires_at"] = int(time.time()) + int(tokens["expires_in"])
        self._tokens = tokens
        self.cfg.set_secret("ent_tokens", json.dumps(tokens))

    def logout(self) -> None:
        self._tokens = {}
        self.cfg.set_secret("ent_tokens", "")

    def api_headers(self) -> dict[str, str]:
        headers = {
            "authorization": f"Bearer {self.access_token()}",
            "x-skolengo-date-format": "utc",
        }
        school_id = self.cfg.get("identity.school_id")
        ems_code = self.cfg.get("identity.ems_code")
        if school_id:
            headers["x-skolengo-school-id"] = str(school_id)
        if ems_code:
            headers["x-skolengo-ems-code"] = str(ems_code)
        return headers

    # ------------------------------------------------------------------ connexion
    def authorize_url(self) -> tuple[str, str, str]:
        discovery = self._discover()
        state = secrets.token_hex(16)
        nonce = secrets.token_hex(16)
        params = {
            "client_id": CLIENT_ID,
            "response_type": "code",
            "redirect_uri": REDIRECT_URI,
            "scope": SCOPE,
            "state": state,
            "nonce": nonce,
        }
        endpoint = discovery["authorization_endpoint"]
        separator = "&" if "?" in endpoint else "?"
        return f"{endpoint}{separator}{urllib.parse.urlencode(params)}", state, nonce

    def login(self, username: str, password: str) -> dict[str, Any]:
        """Connexion automatisée : CAS puis échange du code OAuth."""
        if not username or not password:
            raise AuthError("Identifiant et mot de passe ÉduConnect requis.")
        url, _state, _nonce = self.authorize_url()
        final_url = cas_login(self.session, url, username, password)
        if "error=" in final_url:
            params = urllib.parse.parse_qs(urllib.parse.urlparse(final_url).query)
            raise AuthError(f"Le SSO a refusé la connexion : {params.get('error', [''])[0]}")
        code = urllib.parse.parse_qs(urllib.parse.urlparse(final_url).query).get("code", [""])[0]
        if not code:
            raise AuthError(
                "Le SSO n'a pas renvoyé de code de connexion. Utilise la connexion manuelle."
            )
        payload = self._token_request(
            self._discover()["token_endpoint"],
            {
                "grant_type": "authorization_code",
                "code": code,
                "redirect_uri": REDIRECT_URI,
            },
        )
        self._store(payload)
        self._apply_claims()
        self._resolve_school()
        return self.identity()

    def manual_callback(self, callback_url: str) -> dict[str, Any]:
        """Échange une URL `skoapp-prod://…code=…` collée par l'utilisateur."""
        text = (callback_url or "").strip()
        if not text:
            raise AuthError("URL de retour vide.")
        if "code=" not in text:
            text = f"{REDIRECT_URI}?code={urllib.parse.quote(text)}"
        code = urllib.parse.parse_qs(urllib.parse.urlparse(text).query).get("code", [""])[0]
        if not code:
            raise AuthError("Aucun code trouvé dans cette URL.")
        payload = self._token_request(
            self._discover()["token_endpoint"],
            {
                "grant_type": "authorization_code",
                "code": code,
                "redirect_uri": REDIRECT_URI,
            },
        )
        self._store(payload)
        self._apply_claims()
        self._resolve_school()
        return self.identity()

    def _apply_claims(self) -> None:
        claims = decode_jwt_payload(self._tokens.get("id_token", ""))
        if not claims:
            return
        first = claims.get("given_name") or claims.get("givenName") or ""
        if first:
            self.cfg.set("identity.first_name", str(first))
        if not self.cfg.get("ent.username") and claims.get("preferred_username"):
            self.cfg.set("ent.username", str(claims["preferred_username"]))

    def ensure_school(self) -> None:
        if not self.cfg.get("identity.school_id"):
            self._resolve_school()

    def _resolve_school(self) -> None:
        """Retrouve l'établissement (identifiant + URL OIDC) pour les en-têtes d'API."""
        if self.cfg.get("identity.school_id"):
            return
        names = [
            str(self.cfg.get("identity.school_name") or ""),
            str(self.cfg.get("identity.city") or ""),
        ]
        for target in dict.fromkeys(name for name in names if name):
            if self._try_school(target):
                return

    def _try_school(self, target: str) -> bool:
        try:
            query = urllib.parse.urlencode(
                {
                    "filter[text]": target,
                    "page[limit]": 10,
                    "page[offset]": 0,
                }
            )
            response = self.session.get(f"{API_BASE}/schools?{query}")
            payload = response.json()
        except (HttpError, ValueError):
            return False
        candidates = payload.get("data") or []
        if not candidates:
            return False
        chosen = next(
            (item for item in candidates if (item.get("attributes") or {}).get("emsCode") == "gdest"),
            candidates[0],
        )
        attrs = chosen.get("attributes") or {}
        self.cfg.set("identity.school_id", chosen.get("id") or "")
        if attrs.get("name"):
            self.cfg.set("identity.school_name", attrs["name"])
        if attrs.get("emsCode"):
            self.cfg.set("identity.ems_code", attrs["emsCode"])
        if attrs.get("emsOIDCWellKnownUrl"):
            self.cfg.set("identity.well_known", attrs["emsOIDCWellKnownUrl"])
        return bool(self.cfg.get("identity.school_id"))
