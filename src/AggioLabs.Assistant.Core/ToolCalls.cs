// ToolCalls.cs - AggioLabs.Assistant.Core: a call of a tool of the host, from any client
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
//
// A call of a tool of the host, the same for every client: the MCP server (Claude Code, another
// MCP client) and the models of an API (Models.cs). A tool that writes gets its card first
// (Approvals.Ensure) unless approve allowed it already; the answer is a list of MCP contents
// (text, image), isError when the tool failed or was refused.

using System;
using System.Collections.Generic;

namespace AggioLabs.Assistant.Core
{
    public static class ToolCalls
    {
        public sealed class Answer
        {
            public List<object> Content;
            public bool IsError;

            // The text of the answer, its images left out (said by a line).
            public string Text()
            {
                var sb = new System.Text.StringBuilder();
                foreach (var c in Content)
                {
                    if (sb.Length > 0) sb.Append("\n");
                    if (JsonText.Text(c, "type") == "text") sb.Append(JsonText.Text(c, "text"));
                    else sb.Append("[" + (JsonText.Text(c, "type") ?? "content") + "]");
                }
                return sb.ToString();
            }

            // The images of the answer: their media type and data (base64).
            public List<KeyValuePair<string, string>> Images()
            {
                var l = new List<KeyValuePair<string, string>>();
                foreach (var c in Content)
                    if (JsonText.Text(c, "type") == "image")
                        l.Add(new KeyValuePair<string, string>(JsonText.Text(c, "mimeType") ?? "image/png", JsonText.Text(c, "data") ?? ""));
                return l;
            }
        }

        // client: the external agent that calls (Clients.cs), null for the palette.
        public static Answer Run(string name, Dictionary<string, object> args, string useId, Client client = null)
        {
            args = args ?? new Dictionary<string, object>();
            return Result(() =>
            {
                var id = Approvals.Ensure(name, args, useId, client);
                return CoreHost.Current.Call(name, args, id);
            });
        }

        // What f answers, as MCP contents: a text, or the list the host gave; its error as a text.
        public static Answer Result(Func<object> f)
        {
            bool isError = false;
            object answer;
            try { answer = f(); }
            catch (ToolError e) { answer = e.Message; isError = true; }
            catch (Exception e) { answer = "Error: " + e.Message; isError = true; }
            return new Answer
            {
                Content = answer as List<object>
                    ?? new List<object> { new Dictionary<string, object> { ["type"] = "text", ["text"] = answer as string ?? "" } },
                IsError = isError,
            };
        }
    }
}
