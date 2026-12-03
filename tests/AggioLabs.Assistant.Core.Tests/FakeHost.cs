// FakeHost.cs - the tests of AggioLabs.Assistant.Core: a host without any application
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
// Two tools, read_thing (reads) and write_thing (writes); the answer of the card (Answer) and
// what the host refuses (Refused) set by each test; what was asked kept (Asked, Calls).

using System;
using System.Collections.Generic;
using System.IO;
using AggioLabs.Assistant.Core;

namespace AggioLabs.Assistant.Core.Tests
{
    sealed class FakeHost : IHost
    {
        public string Answer = "allow";
        public string Refused;
        public bool AllowAlways = true;
        public object TargetValue = "drawing 1";
        public readonly List<Card> Asked = new List<Card>();
        public readonly List<string> Calls = new List<string>();
        public readonly List<string> Said = new List<string>();

        public string ServerName => "fake";
        public string TokenVariable => "FAKE_ASSISTANT_TOKEN";
        public string Workspace { get; } = Path.Combine(Path.GetTempPath(), "AggioLabsAssistantTests", Guid.NewGuid().ToString("N"));

        public bool WithImage;

        public List<ToolSpec> Tools()
        {
            var l = new List<ToolSpec>
            {
                new ToolSpec { Name = "read_thing", Description = "Reads a thing" },
                new ToolSpec { Name = "write_thing", Description = "Writes a thing", Writes = true },
            };
            if (WithImage) l.Add(new ToolSpec { Name = "see_thing", Description = "A picture of a thing", Image = true });
            return l;
        }

        public object Call(string name, Dictionary<string, object> args, string useId)
        {
            Calls.Add(name);
            if (name == "read_thing") return JsonText.Write(new Dictionary<string, object> { ["thing"] = JsonText.Text(args, "id") ?? "none" });
            if (name == "see_thing") return new List<object>
            {
                new Dictionary<string, object> { ["type"] = "image", ["mimeType"] = "image/png", ["data"] = "AAAA" },
                new Dictionary<string, object> { ["type"] = "text", ["text"] = "a view" },
            };
            if (name == "write_thing") return JsonText.Write(new Dictionary<string, object> { ["changed"] = Approvals.Take(name, useId) });
            throw new ToolError("Unknown tool: " + name);
        }

        public string Refuse(string tool) => Refused;

        public Card Summary(string tool, Dictionary<string, object> input) =>
            new Card { Title = "Write " + (JsonText.Text(input, "id") ?? "a thing"), AllowAlways = AllowAlways };

        public object Target() => TargetValue;

        public string Ask(Card c)
        {
            Asked.Add(c);
            return Answer;
        }

        public string Prompt() => "Be brief.";

        public void Say(string msg) => Said.Add(msg);
    }
}
