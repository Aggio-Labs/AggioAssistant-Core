// PipeTests.cs - the tests of AggioLabs.Assistant.Core: agents outside the application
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
// A client of the named pipe, as the stdio bridge is: one JSON-RPC message a line.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using Xunit;

namespace AggioLabs.Assistant.Core.Tests
{
    public class PipeTests : IDisposable
    {
        readonly FakeHost _host = new FakeHost();
        readonly List<NamedPipeClientStream> _open = new List<NamedPipeClientStream>();

        public PipeTests()
        {
            CoreHost.Current = _host;
            Approvals.Forget();
            Clients.Allowed = () => true;
            Assert.True(Pipe.Start());
        }

        public void Dispose()
        {
            Pipe.Stop();
            foreach (var p in _open) p.Dispose();
            Clients.Allowed = () => Preferences.ExternalAgents;
        }

        sealed class Conn
        {
            public StreamReader In;
            public StreamWriter Out;
            int _id;

            public void Note(string method, object prms) =>
                Out.WriteLine(JsonText.Write(new Dictionary<string, object> { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = prms }));

            public object Rpc(string method, object prms = null)
            {
                var m = new Dictionary<string, object> { ["jsonrpc"] = "2.0", ["id"] = ++_id, ["method"] = method };
                if (prms != null) m["params"] = prms;
                Out.WriteLine(JsonText.Write(m));
                var line = In.ReadLine();
                return line == null ? null : JsonText.Parse(line);
            }

            public object Init(string name = "test-agent") => Rpc("initialize", new Dictionary<string, object>
            {
                ["protocolVersion"] = "2025-06-18",
                ["clientInfo"] = new Dictionary<string, object> { ["name"] = name, ["version"] = "1.0" },
            });

            public object Call(string tool, string id = "x") => Rpc("tools/call", new Dictionary<string, object>
            {
                ["name"] = tool,
                ["arguments"] = new Dictionary<string, object> { ["id"] = id },
            });
        }

        Conn Connect(string folder = @"C:\Projects\Tower")
        {
            var p = new NamedPipeClientStream(".", Pipe.Name, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            p.Connect(5000);
            _open.Add(p);
            var utf8 = new UTF8Encoding(false);
            var c = new Conn { In = new StreamReader(p, utf8), Out = new StreamWriter(p, utf8) { AutoFlush = true, NewLine = "\n" } };
            if (folder != null) c.Note(Pipe.Hello, new Dictionary<string, object> { ["folder"] = folder });
            return c;
        }

        static string TextOf(object answer) =>
            JsonText.Text(((List<object>)JsonText.Get(answer, "result", "content"))[0], "text");

        static void WaitFor(Func<bool> f)
        {
            for (int i = 0; i < 100 && !f(); i++) Thread.Sleep(20);
        }

        [Fact]
        public void DoesNotListenUnlessExternalAgentsAreAllowed()
        {
            Pipe.Stop();
            Clients.Allowed = () => false;
            Assert.False(Pipe.Start());
            Assert.False(Pipe.Running);
        }

        [Fact]
        public void NamesThePipeAfterTheServerAndTheProcess()
        {
            Assert.Equal("aggioassistant-fake-" + Environment.ProcessId, Pipe.Name);
        }

        [Fact]
        public void AsksTheUserBeforeLettingAnAgentIn()
        {
            var c = Connect();
            var r = c.Init("claude-code");
            Assert.Equal("fake", JsonText.Text(r, "result", "serverInfo", "name"));
            var card = Assert.Single(_host.Asked);
            Assert.Equal("connect", card.Tool);
            Assert.Contains("claude-code", card.Title);
            Assert.Equal(@"C:\Projects\Tower", card.Where);
            Assert.False(card.AllowAlways);
            WaitFor(() => Clients.List().Count == 1);
            Assert.Equal("claude-code", Clients.List()[0].Name);
        }

        [Fact]
        public void ClosesTheConnectionTheUserRefuses()
        {
            _host.Answer = "deny";
            var c = Connect();
            Assert.Equal(-32001.0, JsonText.Get(c.Init(), "error", "code"));
            Assert.Null(c.In.ReadLine());
            Assert.Empty(Clients.List());
        }

        [Fact]
        public void RefusesTheConnectionWhenThePaletteIsClosed()
        {
            _host.Answer = "busy";
            Assert.Contains("palette", JsonText.Text(Connect().Init(), "error", "message"));
        }

        [Fact]
        public void AnswersNothingButPingBeforeInitialize()
        {
            var c = Connect();
            Assert.Equal(-32002.0, JsonText.Get(c.Rpc("tools/list"), "error", "code"));
            Assert.NotNull(JsonText.Get(c.Rpc("ping"), "result"));
            Assert.Empty(_host.Asked);
            Assert.Empty(_host.Calls);
        }

        [Fact]
        public void GivesTheAgentTheRulesAndTheInstructionsOfTheHost()
        {
            var text = JsonText.Text(Connect().Init(), "result", "instructions");
            Assert.StartsWith(Server.ExternalRules, text);
            Assert.EndsWith("Be brief.", text);
        }

        [Fact]
        public void ListsTheToolsWithoutApprove()
        {
            var c = Connect();
            c.Init();
            var tools = (List<object>)JsonText.Get(c.Rpc("tools/list"), "result", "tools");
            Assert.Equal(new[] { "read_thing", "write_thing" }, tools.Select(t => JsonText.Text(t, "name")).ToArray());
            Assert.Equal(true, JsonText.Get(c.Call("approve"), "result", "isError"));
        }

        [Fact]
        public void ReadsWithoutACard()
        {
            var c = Connect();
            c.Init();
            _host.Asked.Clear();
            Assert.Contains("\"thing\":\"r1\"", TextOf(c.Call("read_thing", "r1")));
            Assert.Empty(_host.Asked);
        }

        [Fact]
        public void AsksEachWriteOnACardThatNamesTheAgent()
        {
            var c = Connect();
            c.Init("codex");
            _host.Asked.Clear();
            var r = c.Call("write_thing");
            Assert.Equal(false, JsonText.Get(r, "result", "isError"));
            Assert.Contains("drawing 1", TextOf(r));
            var card = Assert.Single(_host.Asked);
            Assert.Equal("write_thing", card.Tool);
            Assert.Equal(@"codex (C:\Projects\Tower)", card.Client);
        }

        [Fact]
        public void ChangesNothingTheUserRefuses()
        {
            var c = Connect();
            c.Init();
            _host.Answer = "deny";
            var r = c.Call("write_thing");
            Assert.Equal(true, JsonText.Get(r, "result", "isError"));
            Assert.DoesNotContain("write_thing", _host.Calls);
        }

        [Fact]
        public void KeepsAllowForThisSessionToTheAgentThatGotIt()
        {
            var a = Connect(@"C:\A");
            a.Init("a");
            var b = Connect(@"C:\B");
            b.Init("b");
            _host.Answer = "always";
            a.Call("write_thing");
            _host.Answer = "allow";
            _host.Asked.Clear();
            a.Call("write_thing");
            Assert.Empty(_host.Asked);
            b.Call("write_thing");
            Assert.Single(_host.Asked);
            _host.Asked.Clear();
            Approvals.Forget();
            a.Call("write_thing");
            Assert.Empty(_host.Asked);
        }

        [Fact]
        public void ForgetsTheApprovalsOfAnAgentThatLeaves()
        {
            var a = Connect();
            a.Init();
            _host.Answer = "always";
            a.Call("write_thing");
            Clients.Disconnect(Clients.List()[0].Id);
            WaitFor(() => Clients.List().Count == 0);
            Assert.Empty(Clients.List());
            _host.Answer = "allow";
            _host.Asked.Clear();
            var b = Connect();
            b.Init();
            b.Call("write_thing");
            Assert.Equal(2, _host.Asked.Count);
        }

        [Fact]
        public void ListensAgainAtOnceAfterStop()
        {
            for (int i = 0; i < 5; i++)
            {
                Pipe.Stop();
                Assert.True(Pipe.Start());
                Assert.Equal("fake", JsonText.Text(Connect().Init(), "result", "serverInfo", "name"));
            }
        }

        [Fact]
        public void EndsEveryConnectionWhenItStops()
        {
            var c = Connect();
            c.Init();
            WaitFor(() => Clients.List().Count == 1);
            Pipe.Stop();
            Assert.Empty(Clients.List());
            Assert.Null(c.In.ReadLine());
        }
    }
}
