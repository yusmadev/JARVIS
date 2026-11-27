"""Outils que le modèle peut appeler.

Chaque outil renvoie du texte déjà mis en forme : le modèle n'a plus qu'à
raisonner dessus, sans risquer d'inventer une date ou un devoir.
"""

from __future__ import annotations

import secrets
from datetime import datetime
from typing import Any, Callable

from .ent.client import EntError
from .moodle.client import MoodleError
from .util import fmt_dt, fmt_short_day, fmt_time, now, truncate

MAX_OUTPUT = 6000

TOOLS: list[dict[str, Any]] = [
    {
        "type": "function",
        "function": {
            "name": "emploi_du_temps",
            "description": "Emploi du temps de l'élève depuis l'ENT, avec matière, salle, professeur et annulations.",
            "parameters": {
                "type": "object",
                "properties": {
                    "jours": {"type": "integer", "description": "Nombre de jours à venir (défaut 7)."}
                },
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "devoirs",
            "description": "Travail à faire depuis l'ENT, avec matière, échéance et statut fait/à faire.",
            "parameters": {
                "type": "object",
                "properties": {
                    "jours": {"type": "integer", "description": "Horizon en jours (défaut 14)."},
                    "inclure_faits": {
                        "type": "boolean",
                        "description": "Inclure les devoirs déjà marqués faits (défaut faux).",
                    },
                },
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "marquer_devoir",
            "description": "Coche ou décoche un devoir comme fait dans l'ENT. Ne coche que si l'élève le demande.",
            "parameters": {
                "type": "object",
                "properties": {
                    "id": {"type": "string", "description": "Identifiant du devoir."},
                    "fait": {"type": "boolean", "description": "Vrai pour cocher, faux pour décocher."},
                },
                "required": ["id"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "messages",
            "description": "Derniers messages de la messagerie de l'ENT (boîte de réception).",
            "parameters": {
                "type": "object",
                "properties": {"limite": {"type": "integer", "description": "Nombre de messages (défaut 8)."}},
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "lire_message",
            "description": "Lire le contenu complet d'un message de l'ENT.",
            "parameters": {
                "type": "object",
                "properties": {"id": {"type": "string", "description": "Identifiant du message."}},
                "required": ["id"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "rediger_message",
            "description": (
                "Prépare un brouillon de message pour un professeur ou la vie scolaire. "
                "Le brouillon est montré à l'élève ; rien n'est envoyé sans sa validation."
            ),
            "parameters": {
                "type": "object",
                "properties": {
                    "destinataire": {"type": "string", "description": "Nom du destinataire."},
                    "sujet": {"type": "string", "description": "Objet du message."},
                    "corps": {"type": "string", "description": "Texte du message, en français."},
                },
                "required": ["destinataire", "sujet", "corps"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "cours_recents",
            "description": "Contenus de cours publiés par les professeurs dans le cahier de textes de l'ENT.",
            "parameters": {
                "type": "object",
                "properties": {
                    "jours": {"type": "integer", "description": "Nombre de jours en arrière (défaut 14)."}
                },
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "chercher_cours",
            "description": "Chercher dans les cours enregistrés localement (PDF, DOCX, photos, textes).",
            "parameters": {
                "type": "object",
                "properties": {
                    "requete": {"type": "string", "description": "Mots-clés à chercher."}
                },
                "required": ["requete"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "lire_cours",
            "description": "Lire le texte complet d'un cours local à partir de son identifiant.",
            "parameters": {
                "type": "object",
                "properties": {"id": {"type": "string", "description": "Identifiant du cours."}},
                "required": ["id"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "moodle_cours",
            "description": "Liste des cours Moodle du lycée.",
            "parameters": {"type": "object", "properties": {}},
        },
    },
    {
        "type": "function",
        "function": {
            "name": "moodle_echeances",
            "description": "Devoirs et échéances à venir sur Moodle.",
            "parameters": {
                "type": "object",
                "properties": {"jours": {"type": "integer", "description": "Horizon en jours (défaut 14)."}}
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "absences",
            "description": "Absences et retards enregistrés dans l'ENT.",
            "parameters": {"type": "object", "properties": {}},
        },
    },
    {
        "type": "function",
        "function": {
            "name": "ouvrir_appli",
            "description": "Ouvre une application autorisée sur le PC de l'élève.",
            "parameters": {
                "type": "object",
                "properties": {"nom": {"type": "string", "description": "Nom de l'application."}},
                "required": ["nom"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "volume",
            "description": "Règle le son du PC.",
            "parameters": {
                "type": "object",
                "properties": {
                    "sens": {"type": "string", "enum": ["up", "down", "mute"], "description": "Monter, baisser ou couper."}
                },
                "required": ["sens"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "verrouiller_pc",
            "description": "Verrouille la session Windows.",
            "parameters": {"type": "object", "properties": {}},
        },
    },
    {
        "type": "function",
        "function": {
            "name": "rappelle_moi",
            "description": (
                "Programme un rappel : il s'affichera et sera dit à voix haute à l'heure dite. "
                "Par exemple « révise l'histoire » dans 30 minutes."
            ),
            "parameters": {
                "type": "object",
                "properties": {
                    "texte": {"type": "string", "description": "Ce qu'il faut rappeler."},
                    "minutes": {"type": "integer", "description": "Dans combien de minutes."},
                },
                "required": ["texte", "minutes"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "rappels",
            "description": "Liste les rappels programmés et leur heure.",
            "parameters": {"type": "object", "properties": {}},
        },
    },
    {
        "type": "function",
        "function": {
            "name": "annuler_rappel",
            "description": "Annule un rappel programmé.",
            "parameters": {
                "type": "object",
                "properties": {"id": {"type": "string", "description": "Identifiant du rappel."}},
                "required": ["id"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "lire_ecran",
            "description": (
                "Regarde une capture de l'écran de l'élève et répond à sa question à partir de ce qui "
                "est affiché (exercice, consigne, erreur). Nécessite l'option dans les réglages."
            ),
            "parameters": {
                "type": "object",
                "properties": {
                    "question": {"type": "string", "description": "Ce qu'il faut regarder ou expliquer."}
                },
                "required": ["question"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "chercher_web",
            "description": (
                "Cherche sur le web et renvoie des résultats avec leur URL. À utiliser pour une "
                "question d'actualité, une définition ou un exposé ; cite ensuite les sources."
            ),
            "parameters": {
                "type": "object",
                "properties": {"question": {"type": "string", "description": "La recherche à effectuer."}},
                "required": ["question"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "quiz",
            "description": (
                "Prépare un quiz oral à partir des cours de l'élève sur une matière ou un thème. "
                "Tu poses ensuite les questions une par une et tu corriges."
            ),
            "parameters": {
                "type": "object",
                "properties": {
                    "matiere": {"type": "string", "description": "Matière ou thème à réviser."},
                    "nombre": {"type": "integer", "description": "Nombre de questions (1 à 10)."},
                },
                "required": ["matiere"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "note",
            "description": "Enregistre une note rapide, horodatée, que l'élève pourra retrouver.",
            "parameters": {
                "type": "object",
                "properties": {"texte": {"type": "string", "description": "Le contenu de la note."}},
                "required": ["texte"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "mes_notes",
            "description": "Relit les notes enregistrées, éventuellement filtrées par un mot.",
            "parameters": {
                "type": "object",
                "properties": {"recherche": {"type": "string", "description": "Mot à chercher (facultatif)."}},
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "oublier",
            "description": "Efface un fait de la mémoire durable de Jarvis.",
            "parameters": {
                "type": "object",
                "properties": {"fait": {"type": "string", "description": "Le fait à oublier."}},
                "required": ["fait"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "ma_memoire",
            "description": "Liste ce que Jarvis retient durablement de l'élève.",
            "parameters": {"type": "object", "properties": {}},
        },
    },
    {
        "type": "function",
        "function": {
            "name": "memoriser",
            "description": "Retient un fait durable sur l'élève (préférence, objectif, difficulté).",
            "parameters": {
                "type": "object",
                "properties": {"fait": {"type": "string", "description": "Le fait à retenir, court."}},
                "required": ["fait"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "heure",
            "description": "Date et heure actuelles.",
            "parameters": {"type": "object", "properties": {}},
        },
    },
]


class ToolContext:
    def __init__(
        self,
        cfg,
        state,
        auth,
        ent,
        moodle,
        courses,
        pc,
        llm=None,
        reminders=None,
        capture_screen=None,
        web=None,
    ) -> None:
        self.cfg = cfg
        self.state = state
        self.auth = auth
        self.ent = ent
        self.moodle = moodle
        self.courses = courses
        self.pc = pc
        self.llm = llm
        self.reminders = reminders
        self.capture_screen = capture_screen
        self.web = web
        self.on_draft: Callable[[dict], None] | None = None
        self.on_notify: Callable[[str, str], None] | None = None


def _clip(text: str) -> str:
    return truncate(text, MAX_OUTPUT, "…")


def _line_lesson(lesson: dict) -> str:
    label = lesson.get("subject") or "Cours"
    title = lesson.get("title") or ""
    room = f" · salle {lesson['room']}" if lesson.get("room") else ""
    teachers = ", ".join(lesson.get("teachers") or [])
    suffix = " · ANNULÉ" if lesson.get("canceled") else ""
    teacher = f" · {teachers}" if teachers else ""
    when = f"{fmt_dt(lesson.get('start'))} → {fmt_time(lesson.get('end'))}"
    return f"{when} | {label}{f' — {title}' if title else ''}{room}{teacher}{suffix} (id {lesson.get('id')})"


def _line_homework(item: dict) -> str:
    status = "fait" if item.get("done") else "à faire"
    due = fmt_dt(item.get("due")) if item.get("due") else "sans échéance"
    body = f" — {item['text']}" if item.get("text") else ""
    return f"[{status}] {due} · {item.get('subject') or '?'} : {item.get('title')}{body} (id {item.get('id')})"


def _message_text(message: dict[str, Any]) -> str:
    content = message.get("content") or ""
    if isinstance(content, str):
        return content.strip()
    if isinstance(content, list):
        return " ".join(
            str(part.get("text", "")) for part in content if isinstance(part, dict)
        ).strip()
    return ""


def execute(name: str, args: dict[str, Any], ctx: ToolContext) -> str:
    try:
        return _clip(_dispatch(name, args or {}, ctx))
    except (EntError, MoodleError) as error:
        return f"Je n'ai pas pu récupérer cette information : {error}"
    except Exception as error:  # noqa: BLE001 - le modèle doit pouvoir expliquer l'échec
        return f"Erreur pendant l'action « {name} » : {error}"


def _dispatch(name: str, args: dict[str, Any], ctx: ToolContext) -> str:
    if name == "heure":
        moment = now()
        return f"{fmt_dt(moment)} ({moment.strftime('%A')})."

    if name == "emploi_du_temps":
        days = int(args.get("jours") or 7)
        from datetime import timedelta

        from .util import iso_day

        start = iso_day()
        end = iso_day(now() + timedelta(days=days))
        agenda = ctx.ent.agenda(start, end)
        lines = []
        for day in agenda:
            lessons = [lesson for lesson in day.get("lessons") or []]
            if not lessons:
                continue
            lines.append(f"— {fmt_short_day(day.get('date'))} :")
            lines.extend("  " + _line_lesson(lesson) for lesson in lessons)
        return "\n".join(lines) if lines else "Aucun cours sur cette période."

    if name == "devoirs":
        days = int(args.get("jours") or 14)
        include_done = bool(args.get("inclure_faits"))
        items = ctx.ent.homework(days, include_done=include_done)
        overlay = ctx.state.homework_done()
        for item in items:
            if item["id"] in overlay:
                item["done"] = True
        if not items:
            return "Aucun devoir à faire sur cette période."
        return "\n".join(_line_homework(item) for item in items)

    if name == "marquer_devoir":
        homework_id = str(args.get("id") or "")
        if not homework_id:
            return "Identifiant manquant."
        done = bool(args.get("fait", True))
        ctx.ent.mark_homework(homework_id, done)
        ctx.state.mark_homework(homework_id, done)
        return "Devoir coché comme fait." if done else "Devoir remis dans « à faire »."

    if name == "messages":
        limit = int(args.get("limite") or 8)
        items = ctx.ent.messages(limit)
        if not items:
            return "Boîte de réception vide."
        return "\n".join(
            f"{'lu' if item['read'] else 'NON LU'} · {fmt_dt(item.get('date'))} · "
            f"{item['sender']} : {item['subject']} — {item['preview']} (id {item['id']})"
            for item in items
        )

    if name == "lire_message":
        detail = ctx.ent.read_message(str(args.get("id") or ""))
        body = "\n\n".join(
            f"--- {entry['from']} ({fmt_dt(entry.get('date'))}) ---\n{entry['text']}"
            for entry in detail["messages"]
        )
        return f"Sujet : {detail['subject']}\n\n{body}"

    if name == "rediger_message":
        draft = {
            "id": secrets.token_hex(3),
            "to": str(args.get("destinataire") or "").strip(),
            "subject": str(args.get("sujet") or "").strip(),
            "body": str(args.get("corps") or "").strip(),
            "at": now().isoformat(timespec="seconds"),
        }
        if not draft["body"]:
            return "Le brouillon est vide."
        drafts = ctx.state.get("drafts", {})
        if not isinstance(drafts, dict):
            drafts = {}
        drafts[draft["id"]] = draft
        ctx.state.set("drafts", drafts)
        if ctx.on_draft:
            ctx.on_draft(draft)
        return (
            f"Brouillon prêt pour {draft['to'] or 'le destinataire'} : « {draft['subject']} ». "
            "Je l'affiche à l'élève ; il devra le valider lui-même dans la messagerie."
        )

    if name == "cours_recents":
        days = int(args.get("jours") or 14)
        contents = ctx.ent.recent_contents(days, 6)
        if not contents:
            return "Aucun contenu de cours publié récemment dans l'ENT."
        blocks = []
        for lesson in contents:
            head = f"## {fmt_short_day(lesson.get('start'))} · {lesson.get('subject') or 'Cours'} : {lesson.get('title') or ''}"
            body = "\n".join(
                f"{content['title'] + ' : ' if content['title'] else ''}{content['text']}"
                for content in lesson.get("contents") or []
            )
            blocks.append(f"{head}\n{body}")
        return "\n\n".join(blocks)

    if name == "chercher_cours":
        hits = ctx.courses.search(str(args.get("requete") or ""))
        if not hits:
            return "Aucun cours local ne correspond. L'élève peut en ajouter depuis le panneau « Cours »."
        return "\n\n".join(f"# {hit['title']} (id {hit['id']})\n{hit['snippet']}" for hit in hits)

    if name == "lire_cours":
        entry_id = str(args.get("id") or "")
        text = ctx.courses.text(entry_id)
        return text or "Ce cours est vide ou introuvable."

    if name == "moodle_cours":
        items = ctx.moodle.courses()
        if not items:
            return "Aucun cours Moodle accessible."
        return "\n".join(f"- {item['name']} (id {item['id']})" for item in items)

    if name == "moodle_echeances":
        days = int(args.get("jours") or 14)
        events = ctx.moodle.assignment_events(days)
        if not events:
            return "Aucune échéance Moodle à venir."
        return "\n".join(
            f"- {event['course']} : {event['name']} — "
            f"{fmt_dt(datetime.fromtimestamp(event['due'])) if event.get('due') else 'sans date'}"
            for event in events
        )

    if name == "absences":
        items = ctx.ent.absences()
        if not items:
            return "Aucune absence enregistrée."
        return "\n".join(
            f"- {fmt_dt(item.get('start'))} → {fmt_time(item.get('end'))} · "
            f"{item.get('reason') or 'sans motif'} · {'justifiée' if item.get('justified') else 'à justifier'}"
            for item in items
        )

    if name == "ouvrir_appli":
        return ctx.pc.open_app(str(args.get("nom") or ""))

    if name == "volume":
        return ctx.pc.volume(str(args.get("sens") or "up"))

    if name == "verrouiller_pc":
        if not ctx.pc.enabled:
            return "Le contrôle du PC est désactivé dans les réglages."
        return ctx.pc.lock()

    if name == "rappelle_moi":
        if ctx.reminders is None:
            return "Les rappels ne sont pas disponibles."
        text = str(args.get("texte") or "").strip()
        minutes = int(args.get("minutes") or 0)
        if not text or minutes <= 0:
            return "Dis-moi quoi te rappeler et dans combien de minutes."
        item = ctx.reminders.add(text, minutes)
        return f"C'est noté : rappel « {item['text']} » dans {minutes} minutes."

    if name == "rappels":
        if ctx.reminders is None:
            return "Les rappels ne sont pas disponibles."
        items = ctx.reminders.pending()
        if not items:
            return "Aucun rappel programmé."
        return "\n".join(
            f"- {fmt_dt(item.get('due'))} : {item.get('text')} (id {item.get('id')})"
            for item in items
        )

    if name == "annuler_rappel":
        if ctx.reminders is None:
            return "Les rappels ne sont pas disponibles."
        reminder_id = str(args.get("id") or "")
        return "Rappel annulé." if ctx.reminders.cancel(reminder_id) else "Je ne trouve pas ce rappel."

    if name == "lire_ecran":
        if not ctx.cfg.get("llm.screen_vision", False):
            return (
                "La lecture de l'écran est désactivée. Elle s'active dans les réglages, "
                "et la capture part chez Gemini."
            )
        if ctx.capture_screen is None or ctx.llm is None:
            return "Je ne peux pas regarder l'écran pour l'instant."
        path = ctx.capture_screen()
        if not path:
            return "Je n'ai pas réussi à capturer l'écran."
        question = str(args.get("question") or "Explique-moi ce qui est affiché.")
        prompt = (
            "Voici une capture de l'écran de l'élève. Réponds à sa question en te fondant "
            "uniquement sur ce qui est visible, en français, de façon concise.\n\n"
            f"Question : {question}"
        )
        return ctx.llm.ask_image(path, prompt)

    if name == "chercher_web":
        if ctx.web is None:
            return "La recherche web n'est pas disponible."
        question = str(args.get("question") or "").strip()
        if not question:
            return "Dis-moi quoi chercher."
        try:
            results = ctx.web.search(question, 5)
        except Exception as error:  # noqa: BLE001
            return str(error)
        if not results:
            return "Je n'ai trouvé aucun résultat."
        blocks = [
            f"{index}. {item['title']}\n{str(item['snippet'])[:380]}\nSource : {item['url']}"
            for index, item in enumerate(results, 1)
        ]
        return "\n\n".join(blocks) + "\n\nAppuie-toi sur ces extraits et cite les URL."

    if name == "quiz":
        if ctx.llm is None or ctx.courses is None:
            return "Le quiz n'est pas disponible."
        subject = str(args.get("matiere") or "").strip()
        try:
            count = max(1, min(int(args.get("nombre") or 5), 10))
        except (TypeError, ValueError):
            count = 5
        hits = ctx.courses.search(subject, 3) if subject else []
        if not hits:
            return (
                "Je ne trouve pas de cours sur ce sujet. Dépose le cours dans « Mes cours », "
                "puis redemande."
            )
        extracts = "\n\n".join(
            f"--- {hit.get('title')} ---\n{truncate(ctx.courses.text(str(hit.get('id'))), 3500)}"
            for hit in hits
        )
        prompt = (
            f"Prépare {count} questions de révision sur « {subject} » à partir de ces cours.\n"
            "Mélange des questions de cours, d'application et de raisonnement.\n"
            "Réponds uniquement par un tableau JSON : "
            '[{"question": "...", "reponse": "...", "indice": "..."}]\n\n'
            + extracts
        )
        try:
            message = ctx.llm.chat(
                [
                    {"role": "system", "content": "Tu es un professeur qui prépare un contrôle oral."},
                    {"role": "user", "content": prompt},
                ],
                temperature=0.4,
                max_tokens=1400,
            )
        except Exception as error:  # noqa: BLE001
            return f"Je n'ai pas pu préparer le quiz : {error}"
        text = _message_text(message)
        start, end = text.find("["), text.rfind("]")
        try:
            import json

            items = json.loads(text[start : end + 1]) if start >= 0 and end > start else []
        except ValueError:
            items = []
        if not isinstance(items, list) or not items:
            return "Je n'ai pas réussi à écrire des questions. Réessaie avec un thème plus précis."
        lines = [f"Quiz sur {subject} — {len(items)} questions."]
        for index, item in enumerate(items, 1):
            if not isinstance(item, dict):
                continue
            lines.append(f"{index}. {item.get('question')}")
            lines.append(f"   Réponse attendue : {item.get('reponse')}")
            if item.get("indice"):
                lines.append(f"   Indice : {item.get('indice')}")
        lines.append(
            "Consigne : pose la question 1 maintenant, attends sa réponse, corrige avec bienveillance, "
            "puis enchaîne. À la fin, dis-lui ce qui est fragile."
        )
        return "\n".join(lines)

    if name == "note":
        text = str(args.get("texte") or "").strip()
        if not text:
            return "Qu'est-ce que je note ?"
        item = ctx.state.add_note(text)
        return f"Note enregistrée (id {item.get('id')})."

    if name == "mes_notes":
        query = str(args.get("recherche") or "")
        items = ctx.state.find_notes(query, 8)
        if not items:
            return "Aucune note pour l'instant."
        return "\n".join(f"- {fmt_dt(item.get('at'))} : {item.get('text')}" for item in items)

    if name == "oublier":
        removed = ctx.state.forget(str(args.get("fait") or ""))
        return "C'est oublié." if removed else "Je ne trouve rien de tel dans ma mémoire."

    if name == "ma_memoire":
        facts = ctx.state.facts()
        return "\n".join(f"- {fact}" for fact in facts) if facts else "Je ne sais encore rien de durable."

    if name == "memoriser":
        fact = str(args.get("fait") or "").strip()
        ctx.state.remember(fact)
        return "Noté, je m'en souviendrai."

    return f"Outil inconnu : {name}"
