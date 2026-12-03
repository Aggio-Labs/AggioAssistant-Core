// ServerTests.cs - the tests of AggioLabs.Assistant.Core: the MCP server, over HTTP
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

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using Xunit;

namespace AggioLabs.Assistant.Core.Tests
{
    public class ServerTests : IDisposable
    {
        readonly FakeHost _host = new FakeHost();
        readonly HttpClient _http = new HttpClient();

        public ServerTests()
        {
            CoreHost.Current = _host;
            Approvals.Forget();
            Server.Start();
        }

        public void Dispose()
        {
            Server.Stop();
            _http.Dispose();
        }

        HttpResponseMessage Post(string body, string token = "ok", string origin = null)
        {
            var q = new HttpRequestMessage(HttpMethod.Post, Server.Url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            if (token != null) q.Headers.TryAddWithoutValidation("Authorization", "Bearer " + (token == "ok" ? Server.Token : token));
            if (origin != null) q.Headers.TryAddWithoutValidation("Origin", origin);
            return _http.Send(q);
        }

        object Rpc(string method, object prms = null, object id = null)
        {
            var m = new Dictionary<string, object> { ["jsonrpc"] = "2.0", ["id"] = id ?? 1, ["method"] = method };
            if (prms != null) m["params"] = prms;
            var r = Post(JsonText.Write(m));
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return JsonText.Parse(r.Content.ReadAsStringAsync().Result);
        }

        object Call(string tool, Dictionary<string, object> args, string useId = null)
        {
            var p = new Dictionary<string, object> { ["name"] = tool, ["arguments"] = args };
            if (useId != null) p["_meta"] = new Dictionary<string, object> { ["claudecode/toolUseId"] = useId };
            return Rpc("tools/call", p);
        }

        static string TextOf(object answer) =>
            JsonText.Text(((List<object>)JsonText.Get(answer, "result", "content"))[0], "text");

        [Fact]
        public void ListensOnTheLoopbackOnly()
        {
            Assert.StartsWith("http://127.0.0.1:", Server.Url);
            Assert.Equal(64, Server.Token.Length);
        }

        [Fact]
        public void RefusesARequestWithoutTheToken()
        {
            Assert.Equal(HttpStatusCode.Unauthorized, Post("{}", token: null).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, Post("{}", token: "wrong").StatusCode);
        }

        [Fact]
        public void RefusesAWebPage()
        {
            Assert.Equal(HttpStatusCode.Forbidden, Post("{}", origin: "https://example.com").StatusCode);
        }

        [Fact]
        public void RefusesAGet()
        {
            var q = new HttpRequestMessage(HttpMethod.Get, Server.Url);
            q.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Server.Token);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, _http.Send(q).StatusCode);
        }

        [Fact]
        public void InitializesWithTheNameOfTheHost()
        {
            var r = Rpc("initialize", new Dictionary<string, object> { ["protocolVersion"] = "2025-06-18" });
            Assert.Equal("2.0", JsonText.Text(r, "jsonrpc"));
            Assert.Equal(1.0, JsonText.Get(r, "id"));
            Assert.Equal("fake", JsonText.Text(r, "result", "serverInfo", "name"));
            Assert.Equal("2025-06-18", JsonText.Text(r, "result", "protocolVersion"));
        }

        [Fact]
        public void AnswersANotificationWithNoBody()
        {
            var r = Post("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
            Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
        }

        [Fact]
        public void AnswersAnUnknownMethodWithAnError()
        {
            Assert.Equal(-32601.0, JsonText.Get(Rpc("server/discover"), "error", "code"));
        }

        [Fact]
        public void AnswersTextThatIsNotJsonWithAParseError()
        {
            var r = Post("not json");
            Assert.Equal(-32700.0, JsonText.Get(JsonText.Parse(r.Content.ReadAsStringAsync().Result), "error", "code"));
        }

        [Fact]
        public void ListsTheToolsOfTheHostAndApprove()
        {
            var tools = (List<object>)JsonText.Get(Rpc("tools/list"), "result", "tools");
            var names = tools.Select(t => JsonText.Text(t, "name")).ToList();
            Assert.Equal(new[] { "read_thing", "write_thing", "approve" }, names);
            Assert.Equal("object", JsonText.Text(tools[0], "inputSchema", "type"));
        }

        [Fact]
        public void AnswersABatch()
        {
            var r = Post("[{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"},{\"jsonrpc\":\"2.0\",\"method\":\"notifications/x\"},{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"ping\"}]");
            var l = Assert.IsType<List<object>>(JsonText.Parse(r.Content.ReadAsStringAsync().Result));
            Assert.Equal(2, l.Count);
        }

        [Fact]
        public void CallsAReadWithoutAsking()
        {
            var r = Call("read_thing", new Dictionary<string, object> { ["id"] = "A1" });
            Assert.Equal(false, JsonText.Get(r, "result", "isError"));
            Assert.Equal("A1", JsonText.Text(JsonText.Parse(TextOf(r)), "thing"));
            Assert.Empty(_host.Asked);
        }

        [Fact]
        public void GivesAToolErrorToClaudeAsItIs()
        {
            var r = Call("no_such_tool", new Dictionary<string, object>());
            Assert.Equal(true, JsonText.Get(r, "result", "isError"));
            Assert.Equal("Unknown tool: no_such_tool", TextOf(r));
        }

        [Fact]
        public void AsksTheCardOfAWriteCalledWithoutApprove()
        {
            // another MCP client never calls approve: the card is shown when the tool is called
            var w = Call("write_thing", new Dictionary<string, object> { ["id"] = "C3" });
            Assert.Equal(false, JsonText.Get(w, "result", "isError"));
            Assert.Equal("Write C3", Assert.Single(_host.Asked).Title);
            Assert.Equal("drawing 1", JsonText.Text(JsonText.Parse(TextOf(w)), "changed"));
        }

        [Fact]
        public void RefusesAWriteTheUserRefuses()
        {
            _host.Answer = "deny";
            var r = Call("write_thing", new Dictionary<string, object>(), "use-1");
            Assert.Equal(true, JsonText.Get(r, "result", "isError"));
            Assert.Contains("refused", TextOf(r));
            Assert.DoesNotContain("write_thing", _host.Calls);
        }

        [Fact]
        public void RefusesAWriteTheHostRefusesWithoutACard()
        {
            _host.Refused = "Allow Lisp is off.";
            var r = Call("write_thing", new Dictionary<string, object>());
            Assert.Equal("Allow Lisp is off.", TextOf(r));
            Assert.Empty(_host.Asked);
        }

        [Fact]
        public void MarksTheToolsThatOnlyRead()
        {
            var tools = (List<object>)JsonText.Get(Rpc("tools/list"), "result", "tools");
            Assert.Equal(true, JsonText.Get(tools[0], "annotations", "readOnlyHint"));
            Assert.Equal(false, JsonText.Get(tools[1], "annotations", "readOnlyHint"));
        }

        [Fact]
        public void RunsAWriteOnceApprovedOnTheTargetApproved()
        {
            var a = Call("approve", new Dictionary<string, object>
            {
                ["tool_name"] = "mcp__fake__write_thing",
                ["input"] = new Dictionary<string, object> { ["id"] = "B2" },
                ["tool_use_id"] = "use-2",
            });
            Assert.Equal("allow", JsonText.Text(JsonText.Parse(TextOf(a)), "behavior"));
            Assert.Equal("Write B2", Assert.Single(_host.Asked).Title);
            var w = Call("write_thing", new Dictionary<string, object> { ["id"] = "B2" }, "use-2");
            Assert.Equal("drawing 1", JsonText.Text(JsonText.Parse(TextOf(w)), "changed"));
            Assert.Single(_host.Asked);
            // the approval is taken once: the same call again asks again
            _host.Answer = "deny";
            var again = Call("write_thing", new Dictionary<string, object> { ["id"] = "B2" }, "use-2");
            Assert.Equal(true, JsonText.Get(again, "result", "isError"));
            Assert.Equal(2, _host.Asked.Count);
        }
    }
}
