# Claude Assistant — Core

**English** · [Français](README.fr.md)

The shared core of the Aggio Labs **Claude Assistant** plug-ins: everything that does not depend on any Autodesk software. The AutoCAD and Revit plug-ins are built on it, so the shared code is written only once.

> **Status: under construction.** The Assistant is being moved out of [DynALisp](https://github.com/samagior/DynALisp), where it started. The core is here, with its history; the AutoCAD plug-in comes next.

## What it contains

- **Claude Code**: finding, installing and launching Claude Code, installed and signed in by the user with their own Claude account (never an API key). It runs isolated (`--tools ""`, `--strict-mcp-config`, without the user's settings).
- **The conversation**: the exchange with Claude Code and its JSON parsing.
- **The MCP server**: HTTP on `127.0.0.1`, with one token per session. It is the only way Claude reaches the host application.
- **The approvals**: reads are free, every write is approved by the user on a card first, and runs only on the target approved.
- **The conversation view** (WPF, Windows only) and its approval cards.
- **The host contract**: `IHost`, what each application provides (its tools and how they run, the card of a write, its instructions, its working folder), and `IHostView`, what its palette shows (welcome text, theme, menu, docs). The plug-in gives its host to `CoreHost.Current` when it loads.
- **The stdio bridge** for external Claude clients (later).

## What it produces

- The **`AggioLabs.Assistant.Core`** NuGet package, for .NET 8 and .NET 10, published on nuget.org.
- **`AggioLabs.Assistant.Bridge.exe`**, the stdio bridge (later).

During development, the plug-ins use a local project reference; once published, they reference the package by version number.

## Build

```
dotnet build -c Release
dotnet test
```

Needs the .NET 10 SDK (and the .NET 8 runtime for the tests on .NET 8). The package is built four times: `net8.0` and `net10.0` without the view, `net8.0-windows` and `net10.0-windows` with it, the builds a plug-in uses (.NET 8 for AutoCAD 2025 and 2026, .NET 10 for AutoCAD 2027 and later).

| Folder | What it holds |
|---|---|
| `src/AggioLabs.Assistant.Core` | The core: `Cli.cs`, `Chat.cs`, `Server.cs`, `Approvals.cs`, `JsonText.cs`, `Contract.cs`, `ChatView.cs` |
| `tests/AggioLabs.Assistant.Core.Tests` | The tests: JSON, MCP server over HTTP, approvals, Claude Code arguments, with a fake host. They run without AutoCAD, Revit, Claude Code or Windows. |

The CI builds and tests every push. A tag `v<version>` publishes that version on nuget.org with Trusted Publishing: a policy of the owner on nuget.org trusts this repository, and the secret `NUGET_USER` names its member. No API key is kept anywhere.

## The Claude Assistant family

| Repository | Role |
|---|---|
| [ClaudeAssistant-Core](https://github.com/Aggio-Labs/ClaudeAssistant-Core) | The shared core, independent of any Autodesk software |
| [ClaudeAssistant-forAutocad](https://github.com/Aggio-Labs/ClaudeAssistant-forAutocad) | The AutoCAD plug-in |
| [ClaudeAssistant-forRevit](https://github.com/Aggio-Labs/ClaudeAssistant-forRevit) | The Revit plug-in (later) |
| [Autodesk-forClaudeAssistant](https://github.com/Aggio-Labs/Autodesk-forClaudeAssistant) | The Claude directory plugin |

## License

Copyright © 2026 Aggio Labs. Released under the GNU General Public License, version 3 ([GPL v3](LICENSE)): anyone may use, modify and redistribute this code, provided that any distributed version stays under GPL v3 with its source code.

