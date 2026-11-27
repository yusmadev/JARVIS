"""Désérialisation des réponses JSON:API de l'API mobile Skolengo.

L'API renvoie `{"data": ..., "included": [...]}` avec des relations par
identifiant. On reconstruit des dictionnaires imbriqués pour que le reste du
code manipule simplement `lesson["subject"]["label"]`.
"""

from __future__ import annotations

from typing import Any


def deserialize(payload: Any) -> Any:
    if not isinstance(payload, dict):
        return payload

    included = {
        (item.get("type"), item.get("id")): item
        for item in (payload.get("included") or [])
        if isinstance(item, dict)
    }
    memo: dict[tuple, dict] = {}

    def build(resource: dict | None) -> Any:
        if not isinstance(resource, dict):
            return None
        key = (resource.get("type"), resource.get("id"))
        if key in memo:
            return memo[key]

        out: dict[str, Any] = {
            "id": resource.get("id"),
            "type": resource.get("type"),
        }
        memo[key] = out
        attributes = resource.get("attributes") or {}
        if isinstance(attributes, dict):
            out.update(attributes)

        for name, relationship in (resource.get("relationships") or {}).items():
            if not isinstance(relationship, dict):
                continue
            linked = relationship.get("data")
            if isinstance(linked, list):
                out[name] = [
                    build(included.get((item.get("type"), item.get("id")), item))
                    for item in linked
                    if isinstance(item, dict)
                ]
            elif isinstance(linked, dict):
                out[name] = build(included.get((linked.get("type"), linked.get("id")), linked))
            else:
                out[name] = None
        return out

    data = payload.get("data")
    if isinstance(data, list):
        return [build(item) for item in data]
    return build(data)


def included_of(payload: Any, kind: str) -> list[dict]:
    """Liste les ressources d'un type donné dans `included`."""
    if not isinstance(payload, dict):
        return []
    return [
        item
        for item in (payload.get("included") or [])
        if isinstance(item, dict) and item.get("type") == kind
    ]
