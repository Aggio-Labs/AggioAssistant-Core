// ApiChatTests.cs - the tests of AggioLabs.Assistant.Core: the models of Ollama and OpenAI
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
// The loop of ApiChat against answers written here (FakeHttp), in the format of each API:
// no Ollama, no OpenAI, no network.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace AggioLabs.Assistant.Core.Tests
{
    sealed class FakeHttp : HttpMessageHandler
    {
        public readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> Answers = new Queue<Func<HttpRequestMessage, HttpResponseMessage>>();
        public readonly List<(string Url, string Auth, object Body)> Sent = new List<(string, string, object)>();

        public void Stream(params string[] lines) => Answers.Enqueue(_ => Ok(string.Join("\n", lines) + "\n"));
        public void Status(HttpStatusCode code, string body) => Answers.Enqueue(_ => new HttpResponseMessage(code) { Content = new StringContent(body) });

        static HttpResponseMessage Ok(string body) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8) };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage q, CancellationToken token)
        {
            var body = q.Content == null ? null : JsonText.TryParse(q.Content.ReadAsStringAsync().Result);
            Sent.Add((q.RequestUri.ToString(), q.Headers.Authorization?.ToString(), body));
            if (Answers.Count == 0) throw new HttpRequestException("Connection refused");
            return Task.FromResult(Answers.Dequeue()(q));
        }
    }

    public class ApiChatTests
    {
        readonly FakeHost _host = new FakeHost();
        readonly FakeHttp _http = new FakeHttp();

        public ApiChatTests()
        {
            CoreHost.Current = _host;
            Approvals.Forget();
        }

        static ModelChoice Qwen => ModelCatalog.Find("ollama:qwen3:8b");
        static ModelChoice Llama => ModelCatalog.Find("ollama:llama3.1:8b");
        static ModelChoice Gpt => ModelCatalog.All.First(m => m.Provider == Provider.OpenAI);

        ApiChat Chat(ModelChoice m, bool payPerUse = true, string key = "sk-test") =>
            new ApiChat(m) { Handler = _http, Key = () => key, PayPerUse = () => payPerUse };

        // Sends text and waits for the end of the turn: its error, the messages and the tools.
        static (string Err, bool Key, List<string> Messages, List<string> Tools, string Deltas) Turn(ApiChat c, string text)
        {
            var done = new ManualResetEventSlim();
            string err = null;
            bool key = false;
            var msgs = new List<string>();
            var tools = new List<string>();
            var deltas = new StringBuilder();
            c.Message += m => msgs.Add(m);
            c.ToolUse += t => tools.Add(t);
            c.Delta += d => deltas.Append(d);
            c.TurnEnd += (e, k) => { err = e; key = k; done.Set(); };
            c.Send(text);
            Assert.True(done.Wait(10000), "the turn did not end");
            return (err, key, msgs, tools, deltas.ToString());
        }

        static string Ollama(string content = null, string call = null, string args = "{}", bool done = false)
        {
            var msg = new Dictionary<string, object> { ["role"] = "assistant", ["content"] = content ?? "" };
            if (call != null)
                msg["tool_calls"] = new List<object> { new Dictionary<string, object> { ["function"] = new Dictionary<string, object> { ["name"] = call, ["arguments"] = JsonText.Parse(args) } } };
            return JsonText.Write(new Dictionary<string, object> { ["message"] = msg, ["done"] = done });
        }

        static List<object> Messages(object body) => (List<object>)JsonText.Get(body, "messages");

        [Fact]
        public void StreamsTheAnswerOfOllama()
        {
            _http.Stream(Ollama("Hello "), Ollama("there."), Ollama(done: true));
            var c = Chat(Qwen);
            var r = Turn(c, "Hi");
            Assert.Null(r.Err);
            Assert.Equal("Hello there.", r.Deltas);
            Assert.Equal(new[] { "Hello there." }, r.Messages);
            var (url, auth, body) = _http.Sent[0];
            Assert.Equal("http://localhost:11434/api/chat", url);
            Assert.Null(auth);
            Assert.Equal("qwen3:8b", JsonText.Text(body, "model"));
            Assert.Equal(false, JsonText.Get(body, "think"));
            Assert.Equal((double)OllamaWire.Context, JsonText.Get(body, "options", "num_ctx"));
            Assert.Equal("system", JsonText.Text(Messages(body)[0], "role"));
            Assert.Contains("Be brief.", JsonText.Text(Messages(body)[0], "content"));
            Assert.Equal("Hi", JsonText.Text(Messages(body)[1], "content"));
            Assert.False(c.Busy);
            Assert.Equal(2, c.Transcript.Count);
        }

        [Fact]
        public void GivesTheToolsButApproveAndTheImagesToAModelThatSeesThem()
        {
            _host.WithImage = true;
            _http.Stream(Ollama("ok", done: true));
            Turn(Chat(Llama), "Hi");
            var names = ((List<object>)JsonText.Get(_http.Sent[0].Body, "tools")).Select(t => JsonText.Text(t, "function", "name")).ToList();
            Assert.Equal(new[] { "read_thing", "write_thing" }, names);
            Assert.Null(JsonText.Get(_http.Sent[0].Body, "think"));
            Assert.Contains("see_thing", Chat(Gpt).Offered().Select(t => t.Name));
        }

        [Fact]
        public void RunsAReadAndGivesItsAnswerBack()
        {
            _http.Stream(Ollama(call: "read_thing", args: "{\"id\":\"A1\"}"), Ollama(done: true));
            _http.Stream(Ollama("It is A1."), Ollama(done: true));
            var r = Turn(Chat(Qwen), "What is A1?");
            Assert.Null(r.Err);
            Assert.Equal(new[] { "read_thing" }, r.Tools);
            Assert.Equal(new[] { "read_thing" }, _host.Calls);
            Assert.Empty(_host.Asked);
            var msgs = Messages(_http.Sent[1].Body);
            var call = msgs[msgs.Count - 2];
            Assert.Equal("read_thing", JsonText.Text(((List<object>)JsonText.Get(call, "tool_calls"))[0], "function", "name"));
            var tool = msgs.Last();
            Assert.Equal("tool", JsonText.Text(tool, "role"));
            Assert.Equal("read_thing", JsonText.Text(tool, "tool_name"));
            Assert.Equal("A1", JsonText.Text(JsonText.Parse(JsonText.Text(tool, "content")), "thing"));
            Assert.Equal(new[] { "It is A1." }, r.Messages);
        }

        [Fact]
        public void AsksTheCardOfAWriteAndSaysARefusal()
        {
            _host.Answer = "deny";
            _http.Stream(Ollama(call: "write_thing", args: "{\"id\":\"W1\"}", done: true));
            _http.Stream(Ollama("You refused.", done: true));
            var r = Turn(Chat(Qwen), "Change W1");
            Assert.Equal("Write W1", Assert.Single(_host.Asked).Title);
            Assert.Empty(_host.Calls);
            var tool = Messages(_http.Sent[1].Body).Last();
            Assert.StartsWith("Error: The user refused", JsonText.Text(tool, "content"));
            Assert.Null(r.Err);
        }

        [Fact]
        public void RunsAWriteTheUserAllows()
        {
            _http.Stream(Ollama(call: "write_thing", args: "{\"id\":\"W2\"}", done: true));
            _http.Stream(Ollama("Done.", done: true));
            Turn(Chat(Qwen), "Change W2");
            Assert.Single(_host.Asked);
            Assert.Equal(new[] { "write_thing" }, _host.Calls);
            Assert.Contains("drawing 1", JsonText.Text(Messages(_http.Sent[1].Body).Last(), "content"));
        }

        [Fact]
        public void RefusesAToolItWasNotGiven()
        {
            _http.Stream(Ollama(call: "approve", done: true));
            _http.Stream(Ollama("Sorry.", done: true));
            Turn(Chat(Qwen), "Hi");
            Assert.Empty(_host.Calls);
            Assert.Equal("Error: Unknown tool: approve", JsonText.Text(Messages(_http.Sent[1].Body).Last(), "content"));
        }

        [Fact]
        public void SaysWhenOllamaDoesNotAnswer()
        {
            var r = Turn(Chat(Qwen), "Hi");
            Assert.Contains("Ollama does not answer", r.Err);
            Assert.False(r.Key);
        }

        [Fact]
        public void SaysWhenTheModelIsNotDownloaded()
        {
            _http.Status(HttpStatusCode.NotFound, "{\"error\":\"model 'qwen3:8b' not found\"}");
            var r = Turn(Chat(Qwen), "Hi");
            Assert.Contains("ollama pull qwen3:8b", r.Err);
        }

        [Fact]
        public void StopsAfterMaxSteps()
        {
            for (int i = 0; i < 3; i++) _http.Stream(Ollama(call: "read_thing", done: true));
            var c = Chat(Qwen);
            c.MaxSteps = 3;
            var r = Turn(c, "Hi");
            Assert.Contains("Stopped after 3", r.Err);
            Assert.Equal(3, _host.Calls.Count);
        }

        [Fact]
        public void HidesWhatQwenThinks()
        {
            _http.Stream(Ollama("<th"), Ollama("ink>plan</th"), Ollama("ink>Answer"), Ollama(done: true));
            var r = Turn(Chat(Qwen), "Hi");
            Assert.Equal("Answer", r.Deltas);
            Assert.Equal(new[] { "Answer" }, r.Messages);
        }

        // ---- OpenAI -------------------------------------------------------------------

        static string Sse(object delta) => "data: " + JsonText.Write(new Dictionary<string, object>
        {
            ["choices"] = new List<object> { new Dictionary<string, object> { ["index"] = 0.0, ["delta"] = delta } },
        });

        static Dictionary<string, object> CallPiece(string id, string name, string args) => new Dictionary<string, object>
        {
            ["tool_calls"] = new List<object>
            {
                new Dictionary<string, object>
                {
                    ["index"] = 0.0,
                    ["id"] = id,
                    ["function"] = new Dictionary<string, object> { ["name"] = name, ["arguments"] = args },
                },
            },
        };

        [Fact]
        public void RefusesGptUntilPayPerUseIsAllowed()
        {
            var r = Turn(Chat(Gpt, payPerUse: false), "Hi");
            Assert.Contains("Pay-per-use", r.Err);
            Assert.True(r.Key);
            Assert.Empty(_http.Sent);
        }

        [Fact]
        public void RefusesGptWithoutAKey()
        {
            var r = Turn(Chat(Gpt, key: null), "Hi");
            Assert.Contains("API key", r.Err);
            Assert.Empty(_http.Sent);
        }

        [Fact]
        public void PutsTogetherACallOfGptGivenInPieces()
        {
            _host.WithImage = true;
            _http.Stream(Sse(CallPiece("call_1", "see_", "")), Sse(CallPiece(null, "thing", "{\"id\":")), Sse(CallPiece(null, "", "\"Z\"}")), "data: [DONE]");
            _http.Stream(Sse(new Dictionary<string, object> { ["content"] = "A view." }), "data: [DONE]");
            var r = Turn(Chat(Gpt), "Look");
            Assert.Null(r.Err);
            Assert.Equal(new[] { "see_thing" }, _host.Calls);
            var (url, auth, body) = _http.Sent[1];
            Assert.Equal("https://api.openai.com/v1/chat/completions", url);
            Assert.Equal("Bearer sk-test", auth);
            var msgs = Messages(body);
            var call = ((List<object>)JsonText.Get(msgs[msgs.Count - 3], "tool_calls"))[0];
            Assert.Equal("call_1", JsonText.Text(call, "id"));
            Assert.Equal("{\"id\":\"Z\"}", JsonText.Text(call, "function", "arguments"));
            Assert.Equal("call_1", JsonText.Text(msgs[msgs.Count - 2], "tool_call_id"));
            // the image as a message of the user
            var parts = (List<object>)JsonText.Get(msgs.Last(), "content");
            Assert.Equal("data:image/png;base64,AAAA", JsonText.Text(parts[1], "image_url", "url"));
        }

        [Fact]
        public void SaysAKeyRefusedByOpenAI()
        {
            _http.Status(HttpStatusCode.Unauthorized, "{\"error\":{\"message\":\"Incorrect API key provided.\"}}");
            var r = Turn(Chat(Gpt), "Hi");
            Assert.Equal("Incorrect API key provided.", r.Err);
            Assert.True(r.Key);
        }

        // ---- the catalog, the preferences, readiness ----------------------------------

        [Fact]
        public void HidesGptUntilThePreviewIsShown()
        {
            ModelCatalog.ShowPreview = false;
            Assert.DoesNotContain(ModelCatalog.Shown(), m => m.Provider == Provider.OpenAI);
            Assert.Contains(ModelCatalog.Shown(), m => m.Name == "qwen3:8b");
            Assert.Contains(ModelCatalog.Shown(), m => m.Name == "llama3.1:8b");
        }

        [Fact]
        public void KeepsTheChoicesAndTheKeyEncrypted()
        {
            Preferences.Protect = s => Encoding.UTF8.GetBytes(new string(s.Reverse().ToArray()));
            Preferences.Unprotect = b => new string(Encoding.UTF8.GetString(b).Reverse().ToArray());
            Assert.False(Preferences.PayPerUse);
            Assert.Equal(ModelCatalog.Default, Preferences.Model);
            Preferences.Model = Llama;
            Preferences.PayPerUse = true;
            Assert.Equal(Llama, Preferences.Model);
            Assert.True(Preferences.PayPerUse);
            Preferences.SetKey("sk-secret");
            Assert.DoesNotContain("sk-secret", File.ReadAllText(Path.Combine(_host.Workspace, "OpenAI.key")));
            Assert.Equal("sk-secret", Preferences.Key());
            Preferences.SetKey("");
            Assert.False(Preferences.HasKey);
        }

        [Fact]
        public void ChecksThatTheModelIsDownloaded()
        {
            _http.Answers.Enqueue(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"models\":[{\"name\":\"llama3.1:8b\"}]}") });
            Assert.Null(Chat(Llama).Check());
            _http.Answers.Enqueue(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"models\":[]}") });
            Assert.Equal("pull", Chat(Qwen).Check().Action);
            Assert.Equal("install", Chat(Qwen).Check().Action);
        }

        [Fact]
        public void HidesThinkTagsCutAnywhere()
        {
            var t = new Think();
            var s = string.Concat(new[] { "a<", "thi", "nk>x</", "think>b<t" }.Select(t.Feed));
            Assert.Equal("ab", s);
            Assert.Equal("a<b", Think.Strip("a<b"));
        }
    }
}
