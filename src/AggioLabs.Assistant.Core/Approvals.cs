// Approvals.cs - AggioLabs.Assistant.Core: the approval of each change, before it runs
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
// Nothing changes the drawing without a click of the user:
//   1. Claude Code calls approve (--permission-prompt-tool) with the tool and its input;
//      Approve asks the host whether it refuses the tool outright (Refuse: Allow Lisp off),
//      then for its card (Summary: one sentence of what it will do, the objects it changes),
//      and shows it (Ask: Allow, Deny, Allow for this chat). Allow for this chat answers the
//      next calls of the same tool without a card, until New chat; never for a card that
//      says no (AllowAlways false: run_command, run_lisp, asked every time).
//   2. Approve keeps the target approved for that call (its tool_use_id: the active
//      drawing) and answers {"behavior":"allow","updatedInput":...} or
//      {"behavior":"deny","message":...}.
//   3. the tool runs (its _meta gives the same tool_use_id): the host takes its target
//      (Take) and changes it only.
// A client that never calls approve (another MCP client, the models of an API: Models.cs)
// gets the same card when the tool is called (Ensure, from ToolCalls.Run): the card first, the
// change only once allowed, so no client and no model can change the drawing without it.

using System;
using System.Collections.Generic;
using System.Linq;

namespace AggioLabs.Assistant.Core
{
    public static class Approvals
    {
        // tool_use_id -> the target approved for that call
        static readonly Dictionary<string, object> _approved = new Dictionary<string, object>();
        // the tools allowed for this chat (Allow for this chat), until New chat
        static readonly HashSet<string> _always = new HashSet<string>();

        public static void Forget()
        {
            lock (_approved) { _approved.Clear(); _always.Clear(); }
        }

        public static ToolSpec Spec() => new ToolSpec
        {
            Name = "approve",
            Description = "Asks the user to approve a change of the drawing (called by Claude Code before a tool that writes).",
            Schema = new Dictionary<string, object>
            {
                ["type"] = "object",
                ["properties"] = new Dictionary<string, object>
                {
                    ["tool_name"] = new Dictionary<string, object> { ["type"] = "string" },
                    ["input"] = new Dictionary<string, object> { ["type"] = "object" },
                    ["tool_use_id"] = new Dictionary<string, object> { ["type"] = "string" },
                },
                ["required"] = new List<object> { "tool_name", "input" },
            },
        };

        public static string Approve(Dictionary<string, object> a)
        {
            var full = JsonText.Text(a, "tool_name") ?? "";
            var input = JsonText.Get(a, "input") as Dictionary<string, object> ?? new Dictionary<string, object>();
            var useId = JsonText.Text(a, "tool_use_id");
            var prefix = CoreHost.Prefix;
            var tool = full.StartsWith(prefix, StringComparison.Ordinal) ? full.Substring(prefix.Length) : null;
            var why = Decide(tool, input, useId);
            return why != null ? Deny(why) : JsonText.Write(new Dictionary<string, object> { ["behavior"] = "allow", ["updatedInput"] = input });
        }

        // A tool that writes, called without approve (ToolCalls.Run): its card now, unless this
        // call (useId) was approved already; a ToolError when it is not allowed. Answers the id
        // the approval is kept under, for Take.
        public static string Ensure(string tool, Dictionary<string, object> input, string useId)
        {
            var host = CoreHost.Current;
            if (!host.Tools().Any(t => t.Writes && t.Name == tool)) return useId;
            lock (_approved)
                if ((useId != null && _approved.ContainsKey(useId)) || (useId == null && _approved.ContainsKey("tool:" + tool)))
                    return useId;
            var id = useId ?? ("call:" + Guid.NewGuid().ToString("N"));
            var why = Decide(tool, input ?? new Dictionary<string, object>(), id);
            if (why != null) throw new ToolError(why);
            return id;
        }

        // The card of a write and its answer, the target kept under useId when allowed; the
        // reason it is not allowed, null when it is.
        static string Decide(string tool, Dictionary<string, object> input, string useId)
        {
            var host = CoreHost.Current;
            if (tool == null || !host.Tools().Any(t => t.Writes && t.Name == tool))
                return "Only the tools of the drawing are allowed here.";
            var why = host.Refuse(tool);
            if (why != null) return why;
            Card card;
            object target;
            try
            {
                card = host.Summary(tool, input);
                target = host.Target();
            }
            catch (ToolError e) { return e.Message; }
            card.Tool = tool;
            bool always;
            lock (_approved) always = _always.Contains(tool) && card.AllowAlways;
            string answer = always ? "allow" : host.Ask(card);
            if (answer == "always" && card.AllowAlways) { lock (_approved) _always.Add(tool); answer = "allow"; }
            else if (answer == "always") answer = "allow";
            if (answer != "allow") return answer == "busy" ? "The palette is not open: nothing was changed." : "The user refused this change. Do not try it again unless they ask.";
            lock (_approved) _approved[useId ?? ("tool:" + tool)] = target;
            return null;
        }

        // The target approved for this call of the tool, taken once; a ToolError when the user
        // did not approve it.
        public static object Take(string tool, string useId)
        {
            lock (_approved)
            {
                var key = useId != null && _approved.ContainsKey(useId) ? useId : "tool:" + tool;
                if (!_approved.TryGetValue(key, out var target))
                    throw new ToolError("This change was not approved by the user: nothing was changed.");
                _approved.Remove(key);
                return target;
            }
        }

        static string Deny(string why) => JsonText.Write(new Dictionary<string, object> { ["behavior"] = "deny", ["message"] = why });
    }
}
