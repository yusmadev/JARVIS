# Version archivée — Python / PyQt6

Ce dossier est l'ancienne implémentation de Jarvis, en Python. Elle n'est plus
maintenue : le produit actif est [`../jarvis-win/`](../jarvis-win/), en C# / WPF,
et l'installateur Windows désinstalle activement cette version.

Il reste ici pour deux raisons :

- trois fonctions n'ont pas encore d'équivalent dans la version native (dépôt de
  cours et de PDF, recherche web sourcée, quiz oral) et le code Python sert de
  référence pour les porter ;
- l'historique des décisions de conception y est plus lisible.

Aucune correction ne doit y être faite sans être reportée dans `jarvis-win/`.
`docs/fournisseurs-gratuits.md` reste valable pour les deux versions.
