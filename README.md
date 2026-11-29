# Claude Assistant — Core

**English** · [Français](README.fr.md)

The shared core of the Aggio Labs **Claude Assistant** plug-ins: everything that does not depend on any Autodesk software. The AutoCAD and Revit plug-ins are built on it, so the shared code is written only once.

> **Status: under construction.** The Assistant is being moved out of [DynALisp](https://github.com/samagior/DynALisp), where it started. This repository fills up step by step as the migration plan goes.

## What it contains

- **Claude Code**: finding, installing and launching Claude Code, installed and signed in by the user with their own Claude account (never an API key). It runs isolated (`--tools ""`, `--strict-mcp-config`, without the user's settings).
- **The conversation**: the exchange with Claude Code and its JSON parsing.
- **The MCP server**: HTTP on `127.0.0.1`, with one token per session. It is the only way Claude reaches the host application.
- **The conversation view** (WPF) and its **approval cards**: reads are free, every write is approved by the user.
- **The host and extension contract** (`IHost`): what each application provides (running on the main thread, opening and closing an undo group, reading a setting, the selection, its tools) and how an extension adds its tools and instructions.
- **The stdio bridge** for external Claude clients.

## What it produces

- The **`AggioLabs.Assistant.Core`** NuGet package, for .NET 8 and .NET 10, published on nuget.org.
- **`AggioLabs.Assistant.Bridge.exe`**, the stdio bridge.

During development, the plug-ins use a local project reference; once published, they reference the package by version number.

## Build

Once the code is imported:

```
dotnet build -c Release
dotnet test
```

The tests (MCP server, JSON, Claude Code arguments) run without AutoCAD or Revit.

## The Claude Assistant family

| Repository | Role |
|---|---|
| [ClaudeAssistant-Core](https://github.com/Aggio-Labs/ClaudeAssistant-Core) | The shared core, independent of any Autodesk software |
| [ClaudeAssistant-forAutocad](https://github.com/Aggio-Labs/ClaudeAssistant-forAutocad) | The AutoCAD plug-in |
| [ClaudeAssistant-forRevit](https://github.com/Aggio-Labs/ClaudeAssistant-forRevit) | The Revit plug-in (later) |
| [Autodesk-forClaudeAssistant](https://github.com/Aggio-Labs/Autodesk-forClaudeAssistant) | The Claude directory plugin |

## License

Copyright © 2026 Aggio Labs. Released under the GNU General Public License, version 3 ([GPL v3](LICENSE)): anyone may use, modify and redistribute this code, provided that any distributed version stays under GPL v3 with its source code.

