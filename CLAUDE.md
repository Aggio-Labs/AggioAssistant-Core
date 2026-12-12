# ClaudeAssistant-Core

The core shared by the Claude Assistant plug-ins of Aggio Labs (AutoCAD now, Revit later). Read `README.md` first. When a new convention is agreed, add it here, in its section, with the reason for it, in the same change.

## The core

- It knows **no application of Autodesk**: no reference to AutoCAD or Revit, no word of their API. What an application gives goes through `IHost` (and `IHostView` for the palette), filled by its plug-in and given to `CoreHost.Current`.
- Claude Code is the one **signed in by the user** (their own Claude account), never the API with a key of the user, run isolated (`Cli.Isolated`); nothing changes the host's document without the user's click (`Approvals`). A change that weakens either is never made without the user's explicit agreement.
- **Other models** (`ModelCatalog`, `ApiChat`) are a choice of the user, beside Claude: a local model of **Ollama** (Qwen3, Llama), on their computer, with no account nor key; **GPT** of OpenAI with the user's own API key. A model of an API is never Claude: Claude is always reached through Claude Code. A key of the user is typed by them, kept encrypted for their Windows account (`Preferences`, DPAPI), sent only to its provider, never written in clear, logged or shown; a model billed for each use is refused until the user ticks **Allow pay-per-use billing** (off on a new installation). A model not yet tried in the application is a **preview** (`Preview`), hidden until the host shows it (`ModelCatalog.ShowPreview`).
- Every model reaches the tools of the host one way, **`ToolCalls.Run`**: a read runs, a write shows its card first (`Approvals.Ensure`) unless `approve` allowed it already. The MCP server asks the card itself, so a client that never calls `approve` is asked too.
- The MCP server listens on `127.0.0.1` only, every request carries the token of the session, given to Claude Code in a variable of its process, never on its command line or on disk.
- An **external agent** (Claude Code run by the user in a project folder, Codex, any MCP client) reaches the tools only by the **named pipe** of the server (`Pipe`), made for the user's account only (`PipeOptions.CurrentUserOnly`), never by a token written somewhere. The pipe listens only while the user allows external agents (`Preferences.ExternalAgents`, off on a new installation); each connection is accepted on a card (`Clients.Admit`), asked again at each connection; the agent gets the rules and the host's instructions in its `initialize`, never `approve`, and its approvals are kept apart from the palette's, its name on each card.
- The **stdio bridge** (`src/AggioLabs.Assistant.Bridge`) only relays lines between the agent and the pipe: it never reads, changes or answers a message itself (but the error it gives when the application is not listening), never takes a token or a password, and depends on nothing but .NET, so it runs beside any plug-in. Its names of the pipe (`Finder.Prefix`, `Relay.Hello`) are those of `Pipe`, checked by a test. It is built for .NET 8 with `RollForward` `LatestMajor` (a computer with AutoCAD 2027 alone has .NET 10 only) and carried in the package under `tools/bridge`, so a plug-in ships the bridge of the version of its core.
- The view (`ChatView.cs`, WPF) is built only for the `-windows` targets; everything else builds for `net8.0` and `net10.0` too, so the tests run anywhere.
- A public type never takes the name of a namespace a host may bring (`JsonText`, not `Json`: AutoCAD has a namespace `Json`), nor the last segment of a plug-in's namespace (`CoreHost`, not `Assistant`).

*Why: the same core runs in every Autodesk application, so it can only depend on what they all share; the user pays for and controls Claude, so the Assistant never acts on their behalf without asking. Samuel chose to offer GPT, Qwen3 and Llama beside Claude (2026-12-03): with an API key, every use is billed to the user, so it is their explicit choice, and the card that approves a change must not depend on the client or the model that asks for it. Samuel chose to let his own Claude Code, run in a project folder with his subscription, drive the application (2026-12-05): the agent is his, so the core only opens a door he controls, closed by default, and keeps every card.*

## Tests

- A change of the core comes with its tests in `tests/AggioLabs.Assistant.Core.Tests`, against `FakeHost`: `dotnet test` passes before every commit.
- What is worth testing is made testable without a process or a window (the arguments of Claude Code are `Chat.Arguments`).

## Versions

- The version of the package is set by the tag `v<version>` that publishes it (`publish.yml`); the `Version` of the project is the one a local build gets. A plug-in references the package by version once it is published, a local project reference while both change together.
- A change that breaks a host (a member of `IHost` or `IHostView` added, removed or renamed) raises the minor version while below 1.0, the major one after.

## Git

- Branches have descriptive names: `feature/<name>`, `fix/<name>` or `refactor/<name>`, in lower case with hyphens, made from `main`. `main` always builds and passes its tests.
- Stage by path, never `git add -A`; one commit per step done, a rename in a commit of its own. The message: a summary line in the imperative (72 characters at most), a blank line, short lines on what changed and why, plain ASCII.
- Never force push, rebase or amend a commit already pushed. Merging into `main` and tagging a release are the user's call.

*Why: the same rules as DynALisp, where the Assistant started, so its history reads the same on both sides.*
