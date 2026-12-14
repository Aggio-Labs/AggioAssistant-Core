# AggioAssistant — Core

**English** · [Français](README.fr.md)

The shared core of the **AggioAssistant** plug-ins: everything that does not depend on any Autodesk software. The AutoCAD and Revit plug-ins are built on it, so the shared code is written only once.

> **Status: under construction.** The Assistant is being moved out of [DynALisp](https://github.com/samagior/DynALisp), where it started. The core is here, with its history; the AutoCAD plug-in comes next.

## What it contains

- **Claude Code**: finding, installing and launching Claude Code, installed and signed in by the user with their own Claude account (never an API key). It runs isolated (`--tools ""`, `--strict-mcp-config`, without the user's settings).
- **The conversation**: the exchange with Claude Code and its JSON parsing.
- **Other models**: a local model of [Ollama](https://ollama.com) (Qwen3, Llama), on the user's computer with no account, and GPT of OpenAI with the user's own API key, kept encrypted and refused until they allow pay-per-use billing (a preview, hidden until it is tried). The core runs the loop of the agent for them (`ApiChat.cs`), with the same tools and the same cards.
- **The MCP server**: HTTP on `127.0.0.1`, with one token per session, for Claude Code of the palette. It is the only way Claude reaches the host application.
- **External agents**: Claude Code run by the user in a project folder, Codex or any MCP client reach the same tools by a named pipe of the server, for the user's Windows account only (no token on disk). It listens only while the user allows external agents (off by default); each connection is accepted on a card, and each write still gets its card, with the agent's name.
- **The approvals**: reads are free, every write is approved by the user on a card first, and runs only on the target approved, whatever the client or the model that asks for it.
- **The conversation view** (WPF, Windows only) and its approval cards.
- **The host contract**: `IHost`, what each application provides (its tools and how they run, the card of a write, its instructions, its working folder), and `IHostView`, what its palette shows (welcome text, theme, menu, docs). The plug-in gives its host to `CoreHost.Current` when it loads.
- **The stdio bridge** (`AggioLabs.Assistant.Bridge`): an agent starts it as its MCP server (`claude mcp add aggioassistant-autocad -- "<path>\AggioLabs.Assistant.Bridge.exe" autocad`). It finds the pipe of the application (the one started last, or `--pid`), says the folder it runs in, shown on the card, then relays the lines both ways. It holds no token: Windows lets in the account that started it, and no other. When the application is not listening, it answers each request with what to do.

## What it produces

- The **`AggioLabs.Assistant.Core`** NuGet package, for .NET 8 and .NET 10, published on nuget.org.
- **`AggioLabs.Assistant.Bridge.exe`**, the stdio bridge, for .NET 8 and later, carried in the package under `tools/bridge` (Windows x64), so a plug-in ships the bridge of the version of its core.

During development, the plug-ins use a local project reference; once published, they reference the package by version number.

## Build

```
dotnet build -c Release
dotnet test
```

Needs the .NET 10 SDK (and the .NET 8 runtime for the tests on .NET 8). The package is built four times: `net8.0` and `net10.0` without the view, `net8.0-windows` and `net10.0-windows` with it, the builds a plug-in uses (.NET 8 for AutoCAD 2025 and 2026, .NET 10 for AutoCAD 2027 and later).

| Folder | What it holds |
|---|---|
| `src/AggioLabs.Assistant.Core` | The core: `Cli.cs`, `Chat.cs`, `Models.cs`, `ApiChat.cs`, `Preferences.cs`, `Server.cs`, `Pipe.cs`, `Clients.cs`, `ToolCalls.cs`, `Approvals.cs`, `JsonText.cs`, `Contract.cs`, `ChatView.cs` |
| `src/AggioLabs.Assistant.Bridge` | The stdio bridge: `Program.cs` (its command line), `Finder.cs` (the pipe of the application), `Relay.cs` (the lines both ways). It needs nothing but .NET, not even the core. |
| `tests/AggioLabs.Assistant.Core.Tests` | The tests: JSON, MCP server over HTTP and over the named pipe, the stdio bridge against that pipe, approvals, Claude Code arguments, the models of Ollama and OpenAI against answers written in the tests, with a fake host. They run without AutoCAD, Revit, Claude Code, Ollama, OpenAI or Windows. |

The CI builds and tests every push. A tag `v<version>` publishes that version on nuget.org with Trusted Publishing: a policy of the owner on nuget.org trusts this repository, and the secret `NUGET_USER` names its member. No API key is kept anywhere.

## The AggioAssistant family

| Repository | Role |
|---|---|
| [Assistant-Core](https://github.com/Aggio-Labs/Assistant-Core) | The shared core, independent of any Autodesk software |
| [Assistant-forAutocad](https://github.com/Aggio-Labs/Assistant-forAutocad) | The AutoCAD plug-in |
| [Assistant-forRevit](https://github.com/Aggio-Labs/Assistant-forRevit) | The Revit plug-in (later) |
| [AutodeskConnector-forClaude](https://github.com/Aggio-Labs/AutodeskConnector-forClaude) | The Claude directory plugin |

## License

Copyright © 2026 Aggio Labs. Released under the GNU General Public License, version 3 ([GPL v3](LICENSE)): anyone may use, modify and redistribute this code, provided that any distributed version stays under GPL v3 with its source code.

