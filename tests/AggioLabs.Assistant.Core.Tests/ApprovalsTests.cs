// ApprovalsTests.cs - the tests of AggioLabs.Assistant.Core: the approval of each change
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

using System.Collections.Generic;
using Xunit;

namespace AggioLabs.Assistant.Core.Tests
{
    public class ApprovalsTests
    {
        readonly FakeHost _host = new FakeHost();

        public ApprovalsTests()
        {
            CoreHost.Current = _host;
            Approvals.Forget();
        }

        static Dictionary<string, object> Ask(string tool, string useId = "use") => new Dictionary<string, object>
        {
            ["tool_name"] = tool,
            ["input"] = new Dictionary<string, object> { ["id"] = "x" },
            ["tool_use_id"] = useId,
        };

        static string Behavior(string answer) => JsonText.Text(JsonText.Parse(answer), "behavior");
        static string Message(string answer) => JsonText.Text(JsonText.Parse(answer), "message");

        [Fact]
        public void AllowsWhatTheUserAllowsWithItsInput()
        {
            var a = JsonText.Parse(Approvals.Approve(Ask("mcp__fake__write_thing")));
            Assert.Equal("allow", JsonText.Text(a, "behavior"));
            Assert.Equal("x", JsonText.Text(a, "updatedInput", "id"));
            Assert.Equal("write_thing", _host.Asked[0].Tool);
            Assert.Equal("drawing 1", Approvals.Take("write_thing", "use"));
        }

        [Fact]
        public void DeniesWhatTheUserRefuses()
        {
            _host.Answer = "deny";
            var a = Approvals.Approve(Ask("mcp__fake__write_thing"));
            Assert.Equal("deny", Behavior(a));
            Assert.Contains("refused", Message(a));
            Assert.Throws<ToolError>(() => Approvals.Take("write_thing", "use"));
        }

        [Fact]
        public void DeniesWhenThePaletteIsClosed()
        {
            _host.Answer = "busy";
            Assert.Contains("not open", Message(Approvals.Approve(Ask("mcp__fake__write_thing"))));
        }

        [Theory]
        [InlineData("mcp__fake__read_thing")]
        [InlineData("mcp__other__write_thing")]
        [InlineData("Bash")]
        [InlineData("")]
        public void DeniesAnythingButAWriteOfTheHost(string tool)
        {
            Assert.Equal("deny", Behavior(Approvals.Approve(Ask(tool))));
            Assert.Empty(_host.Asked);
        }

        [Fact]
        public void DeniesWhatTheHostRefusesBeforeAnyCard()
        {
            _host.Refused = "Allow Lisp is off.";
            var a = Approvals.Approve(Ask("mcp__fake__write_thing"));
            Assert.Equal("Allow Lisp is off.", Message(a));
            Assert.Empty(_host.Asked);
        }

        [Fact]
        public void AllowForThisChatSkipsTheNextCardsUntilNewChat()
        {
            _host.Answer = "always";
            Assert.Equal("allow", Behavior(Approvals.Approve(Ask("mcp__fake__write_thing", "u1"))));
            _host.Answer = "deny";
            Assert.Equal("allow", Behavior(Approvals.Approve(Ask("mcp__fake__write_thing", "u2"))));
            Assert.Single(_host.Asked);
            Approvals.Forget();
            Assert.Equal("deny", Behavior(Approvals.Approve(Ask("mcp__fake__write_thing", "u3"))));
        }

        [Fact]
        public void AllowForThisChatIsNeverKeptForACardThatAsksEveryTime()
        {
            _host.AllowAlways = false;
            _host.Answer = "always";
            Assert.Equal("allow", Behavior(Approvals.Approve(Ask("mcp__fake__write_thing", "u1"))));
            _host.Answer = "deny";
            Assert.Equal("deny", Behavior(Approvals.Approve(Ask("mcp__fake__write_thing", "u2"))));
            Assert.Equal(2, _host.Asked.Count);
        }
    }
}
