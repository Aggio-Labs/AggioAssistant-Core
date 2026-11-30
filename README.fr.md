# Claude Assistant — Core

[English](README.md) · **Français**

Le cœur commun des plug-ins **Claude Assistant** d'Aggio Labs : tout ce qui ne dépend d'aucun logiciel d'Autodesk. Les plug-ins AutoCAD et Revit sont construits dessus, si bien que le code partagé n'est écrit qu'une fois.

> **État : en construction.** L'Assistant est en train de sortir de [DynALisp](https://github.com/samagior/DynALisp), où il est né. Le cœur est ici, avec son historique ; le plug-in AutoCAD vient ensuite.

## Ce qu'il contient

- **Claude Code** : trouver, installer et lancer Claude Code, installé et connecté par l'utilisateur avec son propre compte Claude (jamais une clé d'API). Il tourne isolé (`--tools ""`, `--strict-mcp-config`, sans les réglages de l'utilisateur).
- **La conversation** : l'échange avec Claude Code et sa lecture en JSON.
- **Le serveur MCP** : HTTP sur `127.0.0.1`, avec un jeton par session. C'est le seul chemin par lequel Claude atteint le logiciel hôte.
- **Les approbations** : les lectures sont libres, chaque écriture est d'abord approuvée par l'utilisateur sur une carte, et ne s'applique qu'à la cible approuvée.
- **La vue de la conversation** (WPF, Windows seulement) et ses cartes d'approbation.
- **Le contrat de l'hôte** : `IHost`, ce que chaque logiciel fournit (ses outils et leur exécution, la carte d'une écriture, ses instructions, son dossier de travail), et `IHostView`, ce que montre sa palette (texte d'accueil, thème, menu, docs). Le plug-in donne son hôte à `CoreHost.Current` au chargement.
- **Le pont stdio** pour les clients Claude externes (plus tard).

## Ce qui en sort

- Le paquet NuGet **`AggioLabs.Assistant.Core`**, pour .NET 8 et .NET 10, publié sur nuget.org.
- **`AggioLabs.Assistant.Bridge.exe`**, le pont stdio (plus tard).

Pendant le développement, les plug-ins y réfèrent par une référence de projet locale ; une fois publiés, par numéro de version du paquet.

## Construire

```
dotnet build -c Release
dotnet test
```

Il faut le SDK .NET 10 (et le runtime .NET 8 pour les tests sous .NET 8). Le paquet est construit quatre fois : `net8.0` et `net10.0` sans la vue, `net8.0-windows` et `net10.0-windows` avec elle, les versions qu'utilise un plug-in (.NET 8 pour AutoCAD 2025 et 2026, .NET 10 pour AutoCAD 2027 et suivants).

| Dossier | Contenu |
|---|---|
| `src/AggioLabs.Assistant.Core` | Le cœur : `Cli.cs`, `Chat.cs`, `Server.cs`, `Approvals.cs`, `JsonText.cs`, `Contract.cs`, `ChatView.cs` |
| `tests/AggioLabs.Assistant.Core.Tests` | Les tests : JSON, serveur MCP en HTTP, approbations, arguments de Claude Code, avec un faux hôte. Ils tournent sans AutoCAD, Revit, Claude Code ni Windows. |

La CI construit et teste chaque push. Un tag `v<version>` publie cette version sur nuget.org par publication de confiance : une stratégie du propriétaire sur nuget.org fait confiance à ce dépôt, et le secret `NUGET_USER` nomme son membre. Aucune clé d'API n'est conservée.

## La famille Claude Assistant

| Dépôt | Rôle |
|---|---|
| [ClaudeAssistant-Core](https://github.com/Aggio-Labs/ClaudeAssistant-Core) | Le cœur commun, sans dépendance à un logiciel d'Autodesk |
| [ClaudeAssistant-forAutocad](https://github.com/Aggio-Labs/ClaudeAssistant-forAutocad) | Le plug-in AutoCAD |
| [ClaudeAssistant-forRevit](https://github.com/Aggio-Labs/ClaudeAssistant-forRevit) | Le plug-in Revit (plus tard) |
| [Autodesk-forClaudeAssistant](https://github.com/Aggio-Labs/Autodesk-forClaudeAssistant) | Le plugin de l'annuaire de Claude |

## Licence

Copyright © 2026 Aggio Labs. Distribué sous la licence publique générale GNU, version 3 ([GPL v3](LICENSE)) : chacun peut utiliser, modifier et redistribuer ce code, à condition que toute version distribuée reste sous GPL v3 avec son code source.

