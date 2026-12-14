# AggioAssistant — Core

[English](README.md) · **Français**

Le cœur commun des plug-ins d'**AggioAssistant** : tout ce qui ne dépend d'aucun logiciel d'Autodesk. Les plug-ins AutoCAD et Revit sont construits dessus, si bien que le code partagé n'est écrit qu'une fois.

> **État : en construction.** L'Assistant est en train de sortir de [DynALisp](https://github.com/samagior/DynALisp), où il est né. Le cœur est ici, avec son historique ; le plug-in AutoCAD vient ensuite.

## Ce qu'il contient

- **Claude Code** : trouver, installer et lancer Claude Code, installé et connecté par l'utilisateur avec son propre compte Claude (jamais une clé d'API). Il tourne isolé (`--tools ""`, `--strict-mcp-config`, sans les réglages de l'utilisateur).
- **La conversation** : l'échange avec Claude Code et sa lecture en JSON.
- **Les autres modèles** : un modèle local d'[Ollama](https://ollama.com) (Qwen3, Llama), sur l'ordinateur de l'utilisateur sans compte, et GPT d'OpenAI avec la clé d'API de l'utilisateur, gardée chiffrée et refusée tant qu'il n'a pas autorisé la facturation à l'usage (un aperçu, caché tant qu'il n'est pas essayé). Le cœur fait pour eux la boucle de l'agent (`ApiChat.cs`), avec les mêmes outils et les mêmes cartes.
- **Le serveur MCP** : HTTP sur `127.0.0.1`, avec un jeton par session, pour le Claude Code de la palette. C'est le seul chemin par lequel Claude atteint le logiciel hôte.
- **Les agents externes** : Claude Code lancé par l'utilisateur dans un dossier de projet, Codex ou tout client MCP atteignent les mêmes outils par un tube nommé du serveur, réservé au compte Windows de l'utilisateur (aucun jeton sur le disque). Il n'écoute que si l'utilisateur autorise les agents externes (éteint par défaut) ; chaque connexion est acceptée sur une carte, et chaque écriture garde sa carte, avec le nom de l'agent.
- **Les approbations** : les lectures sont libres, chaque écriture est d'abord approuvée par l'utilisateur sur une carte, et ne s'applique qu'à la cible approuvée, quel que soit le client ou le modèle qui la demande.
- **La vue de la conversation** (WPF, Windows seulement) et ses cartes d'approbation.
- **Le contrat de l'hôte** : `IHost`, ce que chaque logiciel fournit (ses outils et leur exécution, la carte d'une écriture, ses instructions, son dossier de travail), et `IHostView`, ce que montre sa palette (texte d'accueil, thème, menu, docs). Le plug-in donne son hôte à `CoreHost.Current` au chargement.
- **Le pont stdio** (`AggioLabs.Assistant.Bridge`) : un agent le lance comme son serveur MCP (`claude mcp add aggioassistant-autocad -- "<chemin>\AggioLabs.Assistant.Bridge.exe" autocad`). Il trouve le tube de l'application (la dernière lancée, ou `--pid`), dit le dossier où il tourne, affiché sur la carte, puis relaie les lignes dans les deux sens. Il ne garde aucun jeton : Windows laisse entrer le compte qui l'a lancé, et nul autre. Quand l'application n'écoute pas, il répond à chaque requête ce qu'il faut faire.

## Ce qui en sort

- Le paquet NuGet **`AggioLabs.Assistant.Core`**, pour .NET 8 et .NET 10, publié sur nuget.org.
- **`AggioLabs.Assistant.Bridge.exe`**, le pont stdio, pour .NET 8 et suivants, porté dans le paquet sous `tools/bridge` (Windows x64) : un plug-in livre le pont de la version de son cœur.

Pendant le développement, les plug-ins y réfèrent par une référence de projet locale ; une fois publiés, par numéro de version du paquet.

## Construire

```
dotnet build -c Release
dotnet test
```

Il faut le SDK .NET 10 (et le runtime .NET 8 pour les tests sous .NET 8). Le paquet est construit quatre fois : `net8.0` et `net10.0` sans la vue, `net8.0-windows` et `net10.0-windows` avec elle, les versions qu'utilise un plug-in (.NET 8 pour AutoCAD 2025 et 2026, .NET 10 pour AutoCAD 2027 et suivants).

| Dossier | Contenu |
|---|---|
| `src/AggioLabs.Assistant.Core` | Le cœur : `Cli.cs`, `Chat.cs`, `Models.cs`, `ApiChat.cs`, `Preferences.cs`, `Server.cs`, `Pipe.cs`, `Clients.cs`, `ToolCalls.cs`, `Approvals.cs`, `JsonText.cs`, `Contract.cs`, `ChatView.cs` |
| `src/AggioLabs.Assistant.Bridge` | Le pont stdio : `Program.cs` (sa ligne de commande), `Finder.cs` (le tube de l'application), `Relay.cs` (les lignes dans les deux sens). Il n'a besoin que de .NET, pas même du cœur. |
| `tests/AggioLabs.Assistant.Core.Tests` | Les tests : JSON, serveur MCP en HTTP et par le tube nommé, le pont stdio face à ce tube, approbations, arguments de Claude Code, les modèles d'Ollama et d'OpenAI face à des réponses écrites dans les tests, avec un faux hôte. Ils tournent sans AutoCAD, Revit, Claude Code, Ollama, OpenAI ni Windows. |

La CI construit et teste chaque push. Un tag `v<version>` publie cette version sur nuget.org par publication de confiance : une stratégie du propriétaire sur nuget.org fait confiance à ce dépôt, et le secret `NUGET_USER` nomme son membre. Aucune clé d'API n'est conservée.

## La famille AggioAssistant

| Dépôt | Rôle |
|---|---|
| [Assistant-Core](https://github.com/Aggio-Labs/Assistant-Core) | Le cœur commun, sans dépendance à un logiciel d'Autodesk |
| [Assistant-forAutocad](https://github.com/Aggio-Labs/Assistant-forAutocad) | Le plug-in AutoCAD |
| [Assistant-forRevit](https://github.com/Aggio-Labs/Assistant-forRevit) | Le plug-in Revit (plus tard) |
| [AutodeskConnector-forClaude](https://github.com/Aggio-Labs/AutodeskConnector-forClaude) | Le plugin de l'annuaire de Claude |

## Licence

Copyright © 2026 Aggio Labs. Distribué sous la licence publique générale GNU, version 3 ([GPL v3](LICENSE)) : chacun peut utiliser, modifier et redistribuer ce code, à condition que toute version distribuée reste sous GPL v3 avec son code source.

