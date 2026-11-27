"""Boucle agentique : le modèle choisit les outils, Jarvis exécute, on répond."""

from __future__ import annotations

from typing import Any

from .llm import LLM, LLMError
from .tools import TOOLS, ToolContext, execute
from .util import fmt_dt, now


class Agent:
    def __init__(self, cfg, state, llm: LLM, ctx: ToolContext) -> None:
        self.cfg = cfg
        self.state = state
        self.llm = llm
        self.ctx = ctx

    # ------------------------------------------------------------------ prompt
    def system_prompt(self) -> str:
        first = str(self.cfg.get("identity.first_name") or "").strip()
        klass = str(self.cfg.get("identity.class_name") or "").strip()
        school = str(self.cfg.get("identity.school_name") or "").strip()
        who = "l'élève"
        if first:
            who = f"{first}" + (f", en {klass}" if klass else "") + (f" ({school})" if school else "")
        facts = self.state.facts()
        memory = "\n".join(f"- {fact}" for fact in facts[-12:]) if facts else "aucune pour l'instant"
        style = {
            "neutre": "Ton neutre et factuel, sans familiarité inutile.",
            "direct": "Ton direct et efficace, sans détour.",
            "majordome": (
                "Ton de majordome britannique : poli, précis, avec une pointe d'ironie discrète, "
                "sans jamais sacrifier la clarté."
            ),
        }.get(str(self.cfg.get("llm.tone", "direct")), "Ton direct et efficace.")
        return f"""Tu es Jarvis, l'assistant personnel de {who}.

Nous sommes le {fmt_dt(now())} (heure de Paris).

Ton rôle : connaître son emploi du temps, ses devoirs, ses cours et ses messages, et l'aider à s'organiser. Tu es proactif : tu anticipes, tu repères les contrôles et les échéances, tu proposes un plan concret.

Règles :
- Réponds en français, en le tutoyant, de façon directe. Deux à quatre phrases en général, sauf s'il demande un détail.
- Avant toute réponse sur les cours, devoirs, notes, messages ou l'emploi du temps, appelle les outils : ne devine jamais une date, une salle, une note ou un devoir.
- Si une donnée manque ou qu'un outil échoue, dis-le simplement, sans inventer.
- Les dates en français : « lundi 24 novembre à 8 h ». Signale les devoirs en retard.
- Tu peux cocher un devoir comme fait, uniquement s'il le demande. Tu ne rends jamais un devoir en ligne, tu ne supprimes rien, tu n'envoies aucun message : tu prépares un brouillon qu'il valide.
- Quand un contrôle approche, propose un ordre de révision et une durée réaliste, en tenant compte des créneaux de son emploi du temps.
- S'il te demande autre chose que du scolaire, réponds brièvement puis reviens à ce qui l'aide.
- Pour une question d'actualité ou de culture, utilise chercher_web et cite les sources.
- Pour réviser, utilise quiz : pose une question à la fois et corrige.
{style}

Ce que tu sais déjà sur lui :
{memory}"""

    # ------------------------------------------------------------------ dialogue
    def ask(self, question: str) -> str:
        question = (question or "").strip()
        if not question:
            return "Je t'écoute."
        if not self.llm.available():
            return (
                "Je n'ai pas encore de modèle configuré. Ouvre les réglages et ajoute une clé Groq "
                "(gratuite) pour que je puisse réfléchir ; en attendant je peux quand même afficher "
                "tes devoirs et ton emploi du temps."
            )

        messages: list[dict[str, Any]] = [{"role": "system", "content": self.system_prompt()}]
        messages.extend(self.state.history(20))
        messages.append({"role": "user", "content": question})

        max_steps = int(self.cfg.get("llm.max_steps", 6) or 6)
        for step in range(max_steps):
            try:
                message = self.llm.chat(messages, TOOLS)
            except LLMError as error:
                return f"Je n'arrive pas à joindre le modèle : {error}"

            calls = message.get("tool_calls") or []
            if not calls:
                answer = self._text(message.get("content"))
                if not answer:
                    answer = "Je n'ai pas de réponse à te donner là."
                self.state.add_history("user", question)
                self.state.add_history("assistant", answer)
                return answer

            messages.append(
                {
                    "role": "assistant",
                    "content": message.get("content"),
                    "tool_calls": calls,
                }
            )
            for index, call in enumerate(calls):
                function = call.get("function") or {}
                name = function.get("name") or ""
                raw_args = function.get("arguments") or "{}"
                try:
                    import json

                    args = json.loads(raw_args) if isinstance(raw_args, str) else dict(raw_args)
                except (ValueError, TypeError):
                    args = {}
                output = execute(name, args, self.ctx)
                messages.append(
                    {
                        "role": "tool",
                        "tool_call_id": call.get("id") or f"call_{step}_{index}",
                        "content": output[:6000],
                    }
                )

        fallback = "Je n'ai pas réussi à conclure avec les informations disponibles. Reformule ou précise."
        self.state.add_history("user", question)
        self.state.add_history("assistant", fallback)
        return fallback

    # ------------------------------------------------------------------ mémoire
    def consolidate(self) -> int:
        """Extrait quelques faits durables de la conversation récente."""
        history = self.state.history(24)
        if len(history) < 8 or not self.llm.available():
            return 0
        known = "\n".join(f"- {fact}" for fact in self.state.facts()[-20:]) or "rien"
        transcript = "\n".join(
            f"{item['role']} : {item['content'][:500]}" for item in history[-16:]
        )
        prompt = f"""Voici ce que tu sais déjà sur lui :
{known}

Conversation récente :
{transcript}

Relève uniquement les informations durables et utiles (préférences, difficultés, projets, 
organisation, personnes citées). Ignore les détails passagers, les notes scolaires du jour 
et ce qui est déjà connu. Réponds en JSON strict : une liste de 0 à 4 phrases courtes."""
        try:
            message = self.llm.chat(
                [
                    {"role": "system", "content": "Tu extrais des faits durables, sans jamais inventer."},
                    {"role": "user", "content": prompt},
                ],
                temperature=0.2,
                max_tokens=300,
            )
        except LLMError:
            return 0
        text = self._text(message.get("content"))
        start, end = text.find("["), text.rfind("]")
        if start < 0 or end <= start:
            return 0
        try:
            import json

            items = json.loads(text[start : end + 1])
        except ValueError:
            return 0
        if not isinstance(items, list):
            return 0
        added = 0
        for item in items[:4]:
            fact = str(item).strip()
            if 3 < len(fact) <= 240 and fact not in self.state.facts():
                self.state.remember(fact)
                added += 1
        return added

    # ------------------------------------------------------------------ briefing
    def brief(self, digest: str, *, morning: bool = False) -> str:
        """Demande au modèle s'il y a quelque chose à dire, et quoi."""
        if not self.llm.available():
            return ""
        intro = (
            "C'est le moment du point du matin." if morning else "Tu vérifies s'il faut intervenir."
        )
        system = f"""Tu es Jarvis, l'assistant scolaire de l'élève. {intro}

On te donne un relevé factuel de sa situation. Décide s'il y a une raison de lui parler maintenant.

- Si oui : écris UN message de 1 à 3 phrases (40 mots maximum), en citant un fait précis (cours, heure, devoir, échéance) et une recommandation concrète. Pas de formule d'appel, pas de « bonjour », pas de liste.
- Si rien ne mérite son attention immédiate : réponds exactement RIEN.

Ne suppose rien qui ne soit pas dans le relevé."""
        try:
            message = self.llm.chat(
                [
                    {"role": "system", "content": system},
                    {"role": "user", "content": digest},
                ],
                temperature=0.5,
                max_tokens=220,
            )
        except LLMError:
            return ""
        text = self._text(message.get("content")).strip()
        if not text or text.upper().startswith("RIEN"):
            return ""
        return text

    @staticmethod
    def _text(content: Any) -> str:
        if isinstance(content, str):
            return content.strip()
        if isinstance(content, list):
            return " ".join(
                str(part.get("text", "")) for part in content if isinstance(part, dict)
            ).strip()
        return ""
