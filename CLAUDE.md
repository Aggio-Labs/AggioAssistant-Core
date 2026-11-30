# ClaudeAssistant-Core

The core shared by the Claude Assistant plug-ins of Aggio Labs (AutoCAD now, Revit later). Read `README.md` first. When a new convention is agreed, add it here, in its section, with the reason for it, in the same change.

## The core

- It knows **no application of Autodesk**: no reference to AutoCAD or Revit, no word of their API. What an application gives goes through `IHost` (and `IHostView` for the palette), filled by its plug-in and given to `CoreHost.Current`.
- Claude Code is the one **signed in by the user** (their own Claude account), never the API with a key of the user, run isolated (`Cli.Isolated`); nothing changes the host's document without the user's click (`Approvals`). A change that weakens either is never made without the user's explicit agreement.
- The MCP server listens on `127.0.0.1` only, every request carries the token of the session, given to Claude Code in a variable of its process, never on its command line or on disk.
- The view (`ChatView.cs`, WPF) is built only for the `-windows` targets; everything else builds for `net8.0` and `net10.0` too, so the tests run anywhere.
- A public type never takes the name of a namespace a host may bring (`JsonText`, not `Json`: AutoCAD has a namespace `Json`), nor the last segment of a plug-in's namespace (`CoreHost`, not `Assistant`).

*Why: the same core runs in every Autodesk application, so it can only depend on what they all share; the user pays for and controls Claude, so the Assistant never acts on their behalf without asking.*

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
