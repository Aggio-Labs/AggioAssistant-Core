// BridgeTests.cs - the tests of the stdio bridge (AggioLabs.Assistant.Bridge)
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
// The bridge run in the process of the tests, against the real named pipe of the core and its
// fake host: its stdin and stdout are queues of lines, as an MCP client writes and reads them.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AggioLabs.Assistant.Bridge;
using Xunit;

namespace AggioLabs.Assistant.Core.Tests
{
    public class BridgeTests : IDisposable
    {
        readonly FakeHost _host = new FakeHost();
        readonly Func<IEnumerable<string>> _pipes = Finder.Pipes;
        readonly Func<int, DateTime?> _started = Finder.Started;

        public BridgeTests()
        {
            CoreHost.Current = _host;
            Approvals.Forget();
            Clients.Allowed = () => true;
        }

        public void Dispose()
        {
            Pipe.Stop();
            Clients.Allowed = () => Preferences.ExternalAgents;
            Finder.Pipes = _pipes;
            Finder.Started = _started;
        }

        // stdin of the bridge: the lines the test sends, then its end
        sealed class Lines : TextReader
        {
            readonly BlockingCollection<string> _q = new BlockingCollection<string>();
            public void Send(string line) => _q.Add(line);
            public void End() => _q.CompleteAdding();
            public override string ReadLine()
            {
                try { return _q.Take(); }
                catch (InvalidOperationException) { return null; }
            }
        }

        // stdout of the bridge: each line it writes
        sealed class Sink : TextWriter
        {
            public readonly BlockingCollection<string> Got = new BlockingCollection<string>();
            public override Encoding Encoding => Encoding.UTF8;
            public override void WriteLine(string value) => Got.Add(value);
            public object Next()
            {
                Assert.True(Got.TryTake(out var line, 5000), "no answer from the bridge");
                return JsonText.Parse(line);
            }
        }

        sealed class Run
        {
            public Lines In = new Lines();
            public Sink Out = new Sink();
            public StringWriter Log = new StringWriter();
            public Task<int> Done;
            int _id;

            public object Rpc(string method, object prms = null)
            {
                var m = new Dictionary<string, object> { ["jsonrpc"] = "2.0", ["id"] = ++_id, ["method"] = method };
                if (prms != null) m["params"] = prms;
                In.Send(JsonText.Write(m));
                return Out.Next();
            }

            public object Init(string name = "claude-code") => Rpc("initialize", new Dictionary<string, object>
            {
                ["protocolVersion"] = "2025-06-18",
                ["clientInfo"] = new Dictionary<string, object> { ["name"] = name, ["version"] = "2.0" },
            });

            public int End()
            {
                In.End();
                Assert.True(Done.Wait(5000), "the bridge did not end");
                return Done.Result;
            }
        }

        static Run Start(Options o)
        {
            var r = new Run();
            r.Done = Task.Run(() => Relay.Run(o, r.In, r.Out, r.Log));
            return r;
        }

        static Options Here(double wait = 2) => new Options
        {
            Server = "fake", Pid = Environment.ProcessId, Folder = @"C:\Projects\Tower", Wait = wait,
        };

        // --- what the bridge shares with the core

        [Fact]
        public void SpeaksTheNamesOfThePipeOfTheCore()
        {
            Assert.Equal(Pipe.Hello, Relay.Hello);
            Assert.Equal(Pipe.Prefix, Finder.Prefix);
            Finder.Pipes = () => new[] { "aggioassistant-fake-" + Environment.ProcessId };
            CoreHost.Current = _host;
            Assert.Equal(Pipe.Name, Finder.Find("fake", Environment.ProcessId).Name);
        }

        [Fact]
        public void SaysItsFolderInTheHelloOfTheCore()
        {
            var hello = JsonText.Parse(Relay.HelloLine(@"C:\Projets\Tour ""A"" é"));
            Assert.Equal(Pipe.Hello, JsonText.Text(hello, "method"));
            Assert.Null(JsonText.Get(hello, "id"));
            Assert.Equal(@"C:\Projets\Tour ""A"" é", JsonText.Text(hello, "params", "folder"));
        }

        // --- finding the pipe

        [Fact]
        public void FindsThePipeOfTheServerByItsNameOrItsLastPart()
        {
            Finder.Pipes = () => new[]
            {
                "aggioassistant-aggiolabs-autocad-10", "aggioassistant-aggiolabs-revit-11", "aggioassistant-autocad-x",
                "other-aggiolabs-autocad-12", "aggioassistant-notautocad-13", "aggioassistant-aggiolabs-autocad-0",
            };
            Assert.Equal(new[] { 10 }, Finder.Candidates("autocad").Select(f => f.Pid).ToArray());
            Assert.Equal(new[] { 10 }, Finder.Candidates("AGGIOLABS-AUTOCAD").Select(f => f.Pid).ToArray());
            Assert.Equal(new[] { 11 }, Finder.Candidates("revit").Select(f => f.Pid).ToArray());
            Assert.Empty(Finder.Candidates("labs-autocad-10"));
        }

        [Fact]
        public void TakesTheProcessAskedElseTheOneStartedLast()
        {
            Finder.Pipes = () => new[] { "aggioassistant-aggiolabs-autocad-10", "aggioassistant-aggiolabs-autocad-20", "aggioassistant-aggiolabs-autocad-30" };
            var at = new DateTime(2026, 12, 12, 8, 0, 0);
            Finder.Started = pid => pid == 10 ? at : pid == 20 ? at.AddHours(1) : (DateTime?)null;
            Assert.Equal(20, Finder.Find("autocad", null).Pid);
            Assert.Equal(10, Finder.Find("autocad", 10).Pid);
            Assert.Null(Finder.Find("autocad", 99));
            Finder.Started = pid => null;
            Assert.Null(Finder.Find("autocad", null));
        }

        [Fact]
        public void ReadsItsCommandLine()
        {
            var o = Options.Parse(new[] { "AutoCAD", "--pid", "42", "--folder", @"C:\P", "--wait", "0.5" }, out var e);
            Assert.Null(e);
            Assert.Equal("autocad", o.Server);
            Assert.Equal(42, o.Pid);
            Assert.Equal(@"C:\P", o.Folder);
            Assert.Equal(0.5, o.Wait);
            Assert.Equal(Environment.CurrentDirectory, Options.Parse(new[] { "autocad" }, out _).Folder);
            Assert.Null(Options.Parse(new string[0], out e));
            Assert.Null(Options.Parse(new[] { "autocad", "--pid" }, out e));
            Assert.Null(Options.Parse(new[] { "autocad", "--token", "x" }, out e));
            Assert.Null(Options.Parse(new[] { "auto/cad" }, out e));
            Assert.Null(Options.Parse(new[] { "autocad", "revit" }, out e));
        }

        // --- relaying, against the real pipe

        [Fact]
        public void RelaysAnAgentThroughTheCardOfItsConnection()
        {
            Assert.True(Pipe.Start());
            var r = Start(Here());
            var init = r.Init("claude-code");
            Assert.Equal("fake", JsonText.Text(init, "result", "serverInfo", "name"));
            Assert.StartsWith(Server.ExternalRules, JsonText.Text(init, "result", "instructions"));
            var card = Assert.Single(_host.Asked);
            Assert.Equal("connect", card.Tool);
            Assert.Contains("claude-code", card.Title);
            Assert.Equal(@"C:\Projects\Tower", card.Where);

            var tools = (List<object>)JsonText.Get(r.Rpc("tools/list"), "result", "tools");
            Assert.Contains("write_thing", tools.Select(t => JsonText.Text(t, "name")));

            _host.Asked.Clear();
            r.Rpc("tools/call", new Dictionary<string, object> { ["name"] = "write_thing", ["arguments"] = new Dictionary<string, object> { ["id"] = "x" } });
            Assert.Equal(@"claude-code (C:\Projects\Tower)", Assert.Single(_host.Asked).Client);
            Assert.Contains("write_thing", _host.Calls);

            Assert.Equal(0, r.End());
            for (int i = 0; i < 100 && Clients.List().Count > 0; i++) Thread.Sleep(20);
            Assert.Empty(Clients.List());
        }

        [Fact]
        public void EndsWhenTheUserRefusesTheAgent()
        {
            Assert.True(Pipe.Start());
            _host.Answer = "deny";
            var r = Start(Here());
            Assert.Equal(-32001.0, JsonText.Get(r.Init(), "error", "code"));
            Assert.True(r.Done.Wait(5000));
            Assert.Equal(1, r.Done.Result);
        }

        [Fact]
        public void EndsWhenTheUserDisconnectsTheAgent()
        {
            Assert.True(Pipe.Start());
            var r = Start(Here());
            r.Init();
            Clients.DisconnectAll();
            Assert.True(r.Done.Wait(5000));
            Assert.Equal(1, r.Done.Result);
        }

        [Fact]
        public void SaysWhatToDoWhenTheApplicationIsNotListening()
        {
            Pipe.Stop();
            Clients.Allowed = () => false;
            Assert.False(Pipe.Start());
            var r = Start(Here(0));
            var e = r.Init();
            Assert.Equal((double)Relay.NotListening, JsonText.Get(e, "error", "code"));
            Assert.Equal(1.0, JsonText.Get(e, "id"));
            Assert.Contains("Allow external agents", JsonText.Text(e, "error", "message"));
            r.In.Send("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
            Assert.Equal(-32000.0, JsonText.Get(r.Rpc("tools/list"), "error", "code"));
            Assert.Equal(1, r.End());
            Assert.Empty(r.Out.Got);
            Assert.Contains("not listening", r.Log.ToString());
        }

        [Fact]
        public void AnswersEveryRequestOfABatchWithItsOwnId()
        {
            var line = Relay.ErrorFor("[{\"jsonrpc\":\"2.0\",\"id\":\"a\",\"method\":\"x\"},{\"jsonrpc\":\"2.0\",\"method\":\"n\"},{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"y\"}]", "autocad");
            var all = (List<object>)JsonText.Parse(line);
            Assert.Equal(new object[] { "a", 7.0 }, all.Select(a => JsonText.Get(a, "id")).ToArray());
            Assert.Null(Relay.ErrorFor("{\"jsonrpc\":\"2.0\",\"method\":\"n\"}", "autocad"));
            Assert.Equal(-32700.0, JsonText.Get(JsonText.Parse(Relay.ErrorFor("{oops", "autocad")), "error", "code"));
        }
    }
}
