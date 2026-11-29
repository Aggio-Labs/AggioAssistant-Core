# Claude Assistant — Core

[English](README.md) · **Français**

Le cœur commun des plug-ins **Claude Assistant** d'Aggio Labs : tout ce qui ne dépend d'aucun logiciel d'Autodesk. Les plug-ins AutoCAD et Revit sont construits dessus, si bien que le code partagé n'est écrit qu'une fois.

> **État : en construction.** L'Assistant est en train de sortir de [DynALisp](https://github.com/samagior/DynALisp), où il est né. Ce dépôt se remplit au fil des étapes du plan de migration.

## Ce qu'il contient

- **Claude Code** : trouver, installer et lancer Claude Code, installé et connecté par l'utilisateur avec son propre compte Claude (jamais une clé d'API). Il tourne isolé (`--tools ""`, `--strict-mcp-config`, sans les réglages de l'utilisateur).
- **La conversation** : l'échange avec Claude Code et sa lecture en JSON.
- **Le serveur MCP** : HTTP sur `127.0.0.1`, avec un jeton par session. C'est le seul chemin par lequel Claude atteint le logiciel hôte.
- **La vue de la conversation** (WPF) et ses **cartes d'approbation** : les lectures sont libres, chaque écriture est approuvée par l'utilisateur.
- **Le contrat de l'hôte et des extensions** (`IHost`) : ce que chaque logiciel fournit (exécuter sur le fil principal, ouvrir et fermer un groupe d'annulation, lire un réglage, la sélection, ses outils) et la façon dont une extension ajoute ses outils et ses instructions.
- **Le pont stdio** pour les clients Claude externes.

## Ce qui en sort

- Le paquet NuGet **`AggioLabs.Assistant.Core`**, pour .NET 8 et .NET 10, publié sur nuget.org.
- **`AggioLabs.Assistant.Bridge.exe`**, le pont stdio.

Pendant le développement, les plug-ins y réfèrent par une référence de projet locale ; une fois publiés, par numéro de version du paquet.

## Construire

Une fois le code importé :

```
dotnet build -c Release
dotnet test
```

Les tests (serveur MCP, JSON, arguments de Claude Code) tournent sans AutoCAD ni Revit.

## La famille Claude Assistant

| Dépôt | Rôle |
|---|---|
| [ClaudeAssistant-Core](https://github.com/Aggio-Labs/ClaudeAssistant-Core) | Le cœur commun, sans dépendance à un logiciel d'Autodesk |
| [ClaudeAssistant-forAutocad](https://github.com/Aggio-Labs/ClaudeAssistant-forAutocad) | Le plug-in AutoCAD |
| [ClaudeAssistant-forRevit](https://github.com/Aggio-Labs/ClaudeAssistant-forRevit) | Le plug-in Revit (plus tard) |
| [Autodesk-forClaudeAssistant](https://github.com/Aggio-Labs/Autodesk-forClaudeAssistant) | Le plugin de l'annuaire de Claude |

## Licence

Copyright © 2026 Aggio Labs. Distribué sous la licence publique générale GNU, version 3 ([GPL v3](LICENSE)) : chacun peut utiliser, modifier et redistribuer ce code, à condition que toute version distribuée reste sous GPL v3 avec son code source.

