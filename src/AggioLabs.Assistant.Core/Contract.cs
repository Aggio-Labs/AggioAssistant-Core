// Contract.cs - DynALisp.Assistant: what an application gives the core of the Assistant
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
// The core of the Assistant (this folder) knows no application of Autodesk: it finds and runs
// Claude Code (Cli.cs), holds the conversation (Chat.cs), serves the tools (Server.cs), asks
// the user before a change (Approvals.cs) and shows the conversation (ChatView.cs). What
// touches the application (AutoCAD today, Revit later) is behind IHost, which the plugin of
// that application fills (Installer\Assistant\AutoCAD\Palette.cs for AutoCAD) and gives to
// Assistant.Host when it loads.
//
// A tool is described by a ToolSpec: its name, what it does, the JSON Schema of its input,
// and whether it writes. A tool that reads is allowed without asking; a tool that writes is
// approved by the user on a card first (Approvals.Approve), the card made by the host
// (Summary), which may refuse it before any card (Refuse).

using System;
using System.Collections.Generic;

namespace DynALisp.Assistant
{
    // An error a tool gives Claude: its message, said as it is.
    sealed class ToolError : Exception
    {
        public ToolError(string msg) : base(msg) { }
    }

    // A tool of the server: its schema is a JSON Schema (Dictionary, List...).
    sealed class ToolSpec
    {
        public string Name, Description, Activity;
        public Dictionary<string, object> Schema;
        public bool Writes;

        public Dictionary<string, object> Mcp() => new Dictionary<string, object>
        {
            ["name"] = Name,
            ["description"] = Description,
            ["inputSchema"] = Schema ?? new Dictionary<string, object> { ["type"] = "object", ["properties"] = new Dictionary<string, object>() },
        };
    }

    // The approval card of a change: one sentence, where, the code or the command shown whole,
    // and what the host highlights while it waits (Objects, its own data).
    sealed class Card
    {
        public string Tool, Title, Where, Code;
        public object Objects;
        public bool Highlighted;
        public bool AllowAlways = true;
    }

    // An on/off choice of the palette menu (Allow Lisp).
    sealed class Toggle
    {
        public string Label, Note;
        public Func<bool> Get;
        public Action<bool> Set;
    }

    interface IHost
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

        // The palette: its first text, the theme (null: the plain colours of the core), the
        // choices of its menu, the docs, and a message on the command line.
        string Welcome { get; }
        System.Windows.ResourceDictionary[] Theme(bool dark);
        bool Dark();
        List<Toggle> Toggles();
        void OpenDocs();
        void Say(string msg);
    }

    static class Assistant
    {
        public static IHost Host;

        public static string Prefix => "mcp__" + Host.ServerName + "__";
    }
}
