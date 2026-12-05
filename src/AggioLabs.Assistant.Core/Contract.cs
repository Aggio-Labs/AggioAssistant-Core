// Contract.cs - AggioLabs.Assistant.Core: what an application gives the core of the Assistant
// Copyright (C) 2026  Samuel Martineau
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.
//
// The core of the Assistant knows no application of Autodesk: it finds and runs Claude Code
// (Cli.cs), holds the conversation (Chat.cs), serves the tools (Server.cs), asks the user
// before a change (Approvals.cs) and shows the conversation (ChatView.cs, Windows only). What
// touches the application (AutoCAD today, Revit later) is behind IHost, which the plugin of
// that application fills and gives to CoreHost.Current when it loads; the palette asks it for
// IHostView too (ChatView.cs).
//
// A tool is described by a ToolSpec: its name, what it does, the JSON Schema of its input,
// and whether it writes. A tool that reads is allowed without asking; a tool that writes is
// approved by the user on a card first (Approvals.Approve), the card made by the host
// (Summary), which may refuse it before any card (Refuse). An agent outside the application
// (Claude Code in a project folder, Codex...) reaches the same tools by the named pipe of the
// server (Pipe.cs), once the user allowed it (Clients.cs); its writes get the same cards.

using System;
using System.Collections.Generic;

namespace AggioLabs.Assistant.Core
{
    // An error a tool gives Claude: its message, said as it is.
    public sealed class ToolError : Exception
    {
        public ToolError(string msg) : base(msg) { }
    }

    // A tool of the server: its schema is a JSON Schema (Dictionary, List...).
    public sealed class ToolSpec
    {
        public string Name, Description, Activity;
        public Dictionary<string, object> Schema;
        public bool Writes;
        // answers an image (capture_view): given only to a model that sees images
        public bool Image;

        public Dictionary<string, object> Mcp() => new Dictionary<string, object>
        {
            ["name"] = Name,
            ["description"] = Description,
            ["inputSchema"] = Schema ?? new Dictionary<string, object> { ["type"] = "object", ["properties"] = new Dictionary<string, object>() },
            // what a client shows of it (ChatGPT asks before a tool not read only); the card
            // of the palette is asked for a write whatever the client does
            ["annotations"] = new Dictionary<string, object> { ["readOnlyHint"] = !Writes, ["destructiveHint"] = Writes },
        };
    }

    // The approval card of a change: one sentence, where, the code or the command shown whole,
    // and what the host highlights while it waits (Objects, its own data).
    public sealed class Card
    {
        public string Tool, Title, Where, Code;
        public object Objects;
        public bool Highlighted;
        public bool AllowAlways = true;
        // the agent that asks, when it is not the chat of the palette (an external client:
        // Clients.cs), shown on the card; null: the palette
        public string Client;
    }

    // An on/off choice of the palette menu (Allow Lisp).
    public sealed class Toggle
    {
        public string Label, Note;
        public Func<bool> Get;
        public Action<bool> Set;
    }

    public interface IHost
    {
        // The name of the server Claude sees (mcp__<ServerName>__<tool>), the variable of the
        // process of Claude Code that holds the token of the server, and the working folder.
        string ServerName { get; }
        string TokenVariable { get; }
        string Workspace { get; }

        // The tools, those of the application and of its extensions, without approve; the
        // call of a tool on a thread of the server (an answer: a text of JSON, or a list of
        // MCP contents), a write only once Approvals.Take gave it its target.
        List<ToolSpec> Tools();
        object Call(string name, Dictionary<string, object> args, string useId);

        // The approval of a write: a reason to refuse it before any card (null: none), its
        // card (a ToolError refuses it), the target the change is approved for (the active
        // drawing), and the card shown and answered: "allow", "always", "deny" or "busy".
        string Refuse(string tool);
        Card Summary(string tool, Dictionary<string, object> input);
        object Target();
        string Ask(Card c);

        // The instructions added to those of Claude Code, written to a file at the start of
        // each process (null: none).
        string Prompt();

        // A message for the user outside the conversation (the command line of AutoCAD).
        void Say(string msg);
    }

    // The host of the Assistant, given by the plugin when it loads. (Not named Assistant: a
    // plugin whose namespace ends in .Assistant would read Assistant.Host as its own.)
    public static class CoreHost
    {
        public static IHost Current;

        public static string Prefix => "mcp__" + Current.ServerName + "__";
    }
}
