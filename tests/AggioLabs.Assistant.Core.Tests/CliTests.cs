// CliTests.cs - the tests of AggioLabs.Assistant.Core: the command line of Claude Code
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
using System.Linq;
using Xunit;

namespace AggioLabs.Assistant.Core.Tests
{
    public class CliTests
    {
        [Theory]
        [InlineData("plain", "plain")]
        [InlineData("", "\"\"")]
        [InlineData("two words", "\"two words\"")]
        [InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
        [InlineData("C:\\a b\\", "\"C:\\a b\\\\\"")]
        [InlineData("a\\\"b", "\"a\\\\\\\"b\"")]
        [InlineData("{\"k\":\"v\"}", "\"{\\\"k\\\":\\\"v\\\"}\"")]
        public void QuotesAsWindowsReadsIt(string arg, string quoted)
        {
            Assert.Equal(quoted, Cli.Quote(arg));
        }

        [Fact]
        public void IsolatedTurnsOffTheToolsAndSettingsOfTheUser()
        {
            var a = Cli.Isolated.ToList();
            Assert.Equal("", a[a.IndexOf("--tools") + 1]);
            Assert.Contains("--strict-mcp-config", a);
            Assert.Equal("project", a[a.IndexOf("--setting-sources") + 1]);
            Assert.Contains("--disable-slash-commands", a);
        }
    }

    public class ArgumentsTests
    {
        static List<string> Args(string prompt = null, string session = null) =>
            Chat.Arguments(new FakeHost(), "sonnet", "http://127.0.0.1:5000/mcp/", prompt, session);

        static string After(List<string> a, string option) => a[a.IndexOf(option) + 1];

        [Fact]
        public void StreamsJsonBothWaysInPrintMode()
        {
            var a = Args();
            Assert.Equal("-p", a[0]);
            Assert.Equal("stream-json", After(a, "--input-format"));
            Assert.Equal("stream-json", After(a, "--output-format"));
            Assert.Contains("--verbose", a);
            Assert.Contains("--include-partial-messages", a);
            Assert.Equal("sonnet", After(a, "--model"));
        }

        [Fact]
        public void RunsIsolated()
        {
            var a = Args();
            Assert.Equal("", After(a, "--tools"));
            Assert.Contains("--strict-mcp-config", a);
            Assert.Equal("project", After(a, "--setting-sources"));
        }

        [Fact]
        public void GivesTheServerWithTheTokenInAVariableOnly()
        {
            var mcp = JsonText.Parse(After(Args(), "--mcp-config"));
            Assert.Equal("http", JsonText.Text(mcp, "mcpServers", "fake", "type"));
            Assert.Equal("http://127.0.0.1:5000/mcp/", JsonText.Text(mcp, "mcpServers", "fake", "url"));
            Assert.Equal("Bearer ${FAKE_ASSISTANT_TOKEN}", JsonText.Text(mcp, "mcpServers", "fake", "headers", "Authorization"));
        }

        [Fact]
        public void AllowsTheReadsAndAsksForTheWrites()
        {
            var a = Args();
            Assert.Equal("mcp__fake__read_thing", After(a, "--allowedTools"));
            Assert.Equal("mcp__fake__approve", After(a, "--permission-prompt-tool"));
        }

        [Fact]
        public void AddsThePromptAndTheSessionOnlyWhenThereAreSome()
        {
            var none = Args();
            Assert.DoesNotContain("--append-system-prompt-file", none);
            Assert.DoesNotContain("--resume", none);
            var both = Args("C:\\Work\\Instructions.txt", "1234-abcd");
            Assert.Equal("C:\\Work\\Instructions.txt", After(both, "--append-system-prompt-file"));
            Assert.Equal("1234-abcd", After(both, "--resume"));
        }
    }
}
