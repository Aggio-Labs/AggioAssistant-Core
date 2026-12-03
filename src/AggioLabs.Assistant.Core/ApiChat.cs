// ApiChat.cs - AggioLabs.Assistant.Core: a conversation with a model of an API (Ollama, OpenAI)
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
// One Claude Code process for the whole conversation, reading the messages of the user on
// its standard input and writing its events on its output, one JSON object a line
//
// Claude Code runs the loop of an agent for Claude; for the other models the core runs it:
//   1. the conversation (the instructions of the host, the messages, the tools of the host
//      but approve, capture_view only to a model that sees images) is sent to the model, its
//      answer streamed (Delta);
//   2. when it asks for tools, each runs through ToolCalls.Run, as for any MCP client: a read
//      runs, a write shows its card first and runs only once allowed; the answers are added
//      to the conversation (an image as a message of the user, to a model that sees images)
//      and the model is asked again;
//   3. until it answers without a tool (Message, TurnEnd), Stop, or MaxSteps rounds.
// Two ways of saying it (IWire): the API of Ollama (/api/chat, its own context size, the
// thinking of Qwen3 off) and the Chat Completions of OpenAI (/v1/chat/completions, the key in
// the Authorization header only). The text inside <think> is never shown.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;

namespace AggioLabs.Assistant.Core
{
    // A message of the conversation, said the same way for every API.
    internal sealed class Turn
    {
        public string Role, Text, CallId, ToolName;
        public List<ToolCall> Calls = new List<ToolCall>();
        public List<KeyValuePair<string, string>> Images = new List<KeyValuePair<string, string>>();   // media type, base64
    }

    internal sealed class ToolCall
    {
        public string Id, Name, Args = "";
    }

    // What a model answers, as its stream comes.
    internal sealed class Reply
    {
        public readonly StringBuilder Text = new StringBuilder();
        public readonly List<ToolCall> Calls = new List<ToolCall>();
        public Action<string> OnText;
        public bool Done;

        public void Add(string t)
        {
            if (string.IsNullOrEmpty(t)) return;
            Text.Append(t);
            OnText?.Invoke(t);
        }
    }

    internal interface IWire
    {
        string Path { get; }
        object Body(string model, List<Turn> turns, List<ToolSpec> tools);
        void Line(string line, Reply r);
        string Error(string body);
    }

    public sealed class ApiChat : IChat
    {
        public ModelChoice Choice { get; private set; }
        public string Model
        {
            get => Choice.Id;
            set => Choice = ModelCatalog.Find(value) ?? Choice;
        }
        public bool Busy { get; private set; }
        public List<KeyValuePair<string, string>> Transcript { get; } = new List<KeyValuePair<string, string>>();
        public int MaxSteps = 25;

        // the HTTP of the tests (null: the real one), the address of Ollama and of OpenAI
        internal HttpMessageHandler Handler;
        public string OllamaUrl = Preferences.DefaultOllama;
        public string OpenAiUrl = "https://api.openai.com/v1";

        public event Action<string> Delta;
        public event Action<string> Message;
        public event Action<string, bool> TurnEnd;
        public event Action<string> KeySource { add { } remove { } }
        public event Action<string> ToolUse;

        readonly List<Turn> _turns = new List<Turn>();
        readonly object _lock = new object();
        CancellationTokenSource _cts;
        int _gen;

        public ApiChat(ModelChoice choice)
        {
            if (choice == null || choice.Provider == Provider.Claude) throw new ArgumentException("A model of Ollama or OpenAI.");
            Choice = choice;
        }

        internal IWire Wire => Choice.Provider == Provider.Ollama ? (IWire)new OllamaWire(Choice) : new OpenAiWire();
        string BaseUrl => Choice.Provider == Provider.Ollama ? OllamaUrl.TrimEnd('/') : OpenAiUrl.TrimEnd('/');

        // The key of OpenAI, read when a turn starts (a test gives its own).
        internal Func<string> Key = Preferences.Key;
        internal Func<bool> PayPerUse = () => Preferences.PayPerUse;

        public void Send(string text)
        {
            int gen;
            lock (_lock)
            {
                if (Busy) return;
                Busy = true;
                gen = ++_gen;
                _cts = new CancellationTokenSource();
                // the images of the turns before are said by a line: they fill the context
                foreach (var t in _turns.Where(t => t.Images.Count > 0))
                {
                    t.Images.Clear();
                    t.Text = (t.Text ?? "") + " [image no longer shown]";
                }
                _turns.Add(new Turn { Role = "user", Text = text });
                lock (Transcript) Transcript.Add(new KeyValuePair<string, string>("user", text));
            }
            var token = _cts.Token;
            new Thread(() => Loop(gen, token)) { IsBackground = true, Name = "Assistant model" }.Start();
        }

        public void Stop()
        {
            bool was;
            lock (_lock)
            {
                was = Busy;
                Busy = false;
                _gen++;
                try { _cts?.Cancel(); } catch { }
            }
            if (was) TurnEnd?.Invoke(null, false);
        }

        public void Reset()
        {
            Stop();
            lock (_lock) _turns.Clear();
            lock (Transcript) Transcript.Clear();
            Approvals.Forget();
        }

        // Goes on with the conversation saved (its messages, without the tools they used).
        public void Resume(Dictionary<string, object> last)
        {
            Reset();
            foreach (var x in (JsonText.Get(last, "messages") as List<object>) ?? new List<object>())
            {
                var role = JsonText.Text(x, "role");
                var text = JsonText.Text(x, "text");
                if ((role == "user" || role == "assistant") && text != null)
                {
                    Transcript.Add(new KeyValuePair<string, string>(role, text));
                    _turns.Add(new Turn { Role = role, Text = text });
                }
            }
        }

        // ---- the loop ---------------------------------------------------------------

        bool Mine(int gen)
        {
            lock (_lock) return gen == _gen;
        }

        void End(int gen, string err, bool key)
        {
            lock (_lock)
            {
                if (gen != _gen) return;
                Busy = false;
            }
            if (err == null) Save();
            TurnEnd?.Invoke(err, key);
        }

        void Loop(int gen, CancellationToken token)
        {
            try
            {
                if (Choice.PayPerUse && !PayPerUse()) { End(gen, "Pay-per-use billing is not allowed: turn it on in the menu of the palette to use " + Choice.Label + ".", true); return; }
                string key = null;
                if (Choice.Provider == Provider.OpenAI)
                {
                    key = Key();
                    if (string.IsNullOrEmpty(key)) { End(gen, "Enter your OpenAI API key in the menu of the palette.", true); return; }
                }
                var tools = Offered();
                using (var http = Handler != null ? new HttpClient(Handler, false) : new HttpClient())
                {
                    http.Timeout = Timeout.InfiniteTimeSpan;
                    for (int step = 0; step < MaxSteps; step++)
                    {
                        List<Turn> turns;
                        lock (_lock) turns = new List<Turn> { new Turn { Role = "system", Text = Instructions() } }.Concat(_turns).ToList();
                        var reply = Ask(http, key, turns, tools, gen, token, out var err, out var keyBad);
                        if (!Mine(gen)) return;
                        if (err != null) { End(gen, err, keyBad); return; }
                        var text = Think.Strip(reply.Text.ToString()).Trim();
                        var turn = new Turn { Role = "assistant", Text = text, Calls = reply.Calls };
                        lock (_lock) _turns.Add(turn);
                        if (text != "")
                        {
                            lock (Transcript) Transcript.Add(new KeyValuePair<string, string>("assistant", text));
                            Message?.Invoke(text);
                        }
                        if (reply.Calls.Count == 0) { End(gen, null, false); return; }
                        var images = new List<KeyValuePair<string, string>>();
                        foreach (var c in reply.Calls)
                        {
                            if (!Mine(gen)) return;
                            ToolUse?.Invoke(c.Name);
                            var answer = Run(c, tools);
                            lock (_lock) _turns.Add(new Turn { Role = "tool", CallId = c.Id, ToolName = c.Name, Text = answer.IsError ? "Error: " + answer.Text() : answer.Text() });
                            if (Choice.Vision) images.AddRange(answer.Images());
                        }
                        if (images.Count > 0)
                            lock (_lock) _turns.Add(new Turn { Role = "user", Text = "The image answered by the tool above.", Images = images });
                    }
                    End(gen, "Stopped after " + MaxSteps + " rounds of tools: ask again to go on.", false);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { End(gen, e.Message, false); }
        }

        // The tools given to the model: those of the host, capture_view (an image) only to a
        // model that sees images.
        internal List<ToolSpec> Offered()
        {
            var l = CoreHost.Current.Tools();
            return Choice.Vision ? l : l.Where(t => !t.Image).ToList();
        }

        static ToolCalls.Answer Run(ToolCall c, List<ToolSpec> tools)
        {
            if (!tools.Any(t => t.Name == c.Name)) return ToolCalls.Result(() => throw new ToolError("Unknown tool: " + c.Name));
            Dictionary<string, object> args;
            if (string.IsNullOrWhiteSpace(c.Args)) args = new Dictionary<string, object>();
            else if ((args = JsonText.TryParse(c.Args) as Dictionary<string, object>) == null)
                return ToolCalls.Result(() => throw new ToolError("The arguments are not an object of JSON: " + c.Args));
            return ToolCalls.Run(c.Name, args, null);
        }

        internal static string Preamble =
            "You work in the application of the person through the tools you are given: call them to read what you need, never guess. " +
            "A tool that changes the document shows a card to the person first; if they refuse, do not try again unless they ask. " +
            "Call one tool at a time when a change depends on what you read.";

        static string Instructions()
        {
            string host;
            try { host = CoreHost.Current.Prompt(); } catch { host = null; }
            return string.IsNullOrWhiteSpace(host) ? Preamble : host.TrimEnd() + "\n\n" + Preamble;
        }

        Reply Ask(HttpClient http, string key, List<Turn> turns, List<ToolSpec> tools, int gen, CancellationToken token, out string err, out bool keyBad)
        {
            err = null;
            keyBad = false;
            var wire = Wire;
            var think = new Think();
            var reply = new Reply
            {
                OnText = t =>
                {
                    var shown = think.Feed(t);
                    if (shown != "" && Mine(gen)) Delta?.Invoke(shown);
                },
            };
            var q = new HttpRequestMessage(HttpMethod.Post, BaseUrl + "/" + wire.Path)
            {
                Content = new StringContent(JsonText.Write(wire.Body(Choice.Name, turns, tools)), new UTF8Encoding(false), "application/json"),
            };
            if (key != null) q.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
            HttpResponseMessage r;
            try { r = http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, token).GetAwaiter().GetResult(); }
            catch (HttpRequestException e)
            {
                err = Choice.Provider == Provider.Ollama
                    ? "Ollama does not answer at " + OllamaUrl + ". Start Ollama (install it from ollama.com), then try again."
                    : "Unable to reach OpenAI: " + e.Message;
                return reply;
            }
            using (r)
            {
                if (!r.IsSuccessStatusCode)
                {
                    var body = r.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    var msg = wire.Error(body) ?? ((int)r.StatusCode + " " + r.ReasonPhrase);
                    if (Choice.Provider == Provider.Ollama && r.StatusCode == HttpStatusCode.NotFound)
                        msg = Choice.Label + " is not downloaded: run ollama pull " + Choice.Name + " (Download model in the palette).";
                    keyBad = r.StatusCode == HttpStatusCode.Unauthorized || r.StatusCode == HttpStatusCode.Forbidden;
                    err = msg;
                    return reply;
                }
                using (var s = r.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                using (var sr = new StreamReader(s, Encoding.UTF8))
                {
                    string line;
                    while (!reply.Done && (line = sr.ReadLine()) != null)
                    {
                        token.ThrowIfCancellationRequested();
                        if (line.Trim() == "") continue;
                        wire.Line(line, reply);
                    }
                }
            }
            for (int i = 0; i < reply.Calls.Count; i++)
                if (string.IsNullOrEmpty(reply.Calls[i].Id)) reply.Calls[i].Id = "call_" + i + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            return reply;
        }

        // ---- the last conversation --------------------------------------------------

        void Save()
        {
            List<KeyValuePair<string, string>> msgs;
            lock (Transcript) msgs = Transcript.ToList();
            if (msgs.Count == 0) return;
            try
            {
                var o = new Dictionary<string, object>
                {
                    ["session"] = "api",
                    ["model"] = Choice.Id,
                    ["saved"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                    ["messages"] = msgs.Select(kv => (object)new Dictionary<string, object> { ["role"] = kv.Key, ["text"] = kv.Value }).ToList(),
                };
                File.WriteAllText(Path.Combine(Cli.Workspace(), "Last.json"), JsonText.Write(o), new UTF8Encoding(false));
            }
            catch { }
        }

        // ---- readiness ----------------------------------------------------------------

        // What stops this model now: null when it can be used, else what to say and what the
        // palette offers (install: Ollama to install; pull: the model to download; key: the
        // key or the billing of OpenAI).
        public sealed class Readiness
        {
            public string Problem, Action;
        }

        public Readiness Check()
        {
            if (Choice.Provider == Provider.OpenAI)
            {
                if (!PayPerUse()) return new Readiness { Problem = Choice.Label + " uses your OpenAI API key, billed by OpenAI for each use. Allow pay-per-use billing in the menu of the palette to use it.", Action = "key" };
                if (!Preferences.HasKey) return new Readiness { Problem = "Enter your OpenAI API key in the menu of the palette.", Action = "key" };
                return null;
            }
            try
            {
                using (var http = Handler != null ? new HttpClient(Handler, false) : new HttpClient())
                {
                    http.Timeout = TimeSpan.FromSeconds(5);
                    var body = http.GetStringAsync(BaseUrl + "/api/tags").GetAwaiter().GetResult();
                    var names = ((JsonText.Get(JsonText.TryParse(body), "models") as List<object>) ?? new List<object>())
                        .Select(m => JsonText.Text(m, "name") ?? JsonText.Text(m, "model")).Where(n => n != null).ToList();
                    if (!names.Any(n => n == Choice.Name || n == Choice.Name + ":latest"))
                        return new Readiness { Problem = Choice.Label + " is not downloaded yet (" + Choice.Name + ", a few GB). Download it once, then Check again.", Action = "pull" };
                    return null;
                }
            }
            catch
            {
                return new Readiness { Problem = "Ollama does not answer at " + OllamaUrl + ". Install Ollama (free, from ollama.com) and start it, then Check again.", Action = "install" };
            }
        }

        public string PullCommand => "\"ollama pull " + Choice.Name + "\"";
    }

    // ---- the API of Ollama --------------------------------------------------------------

    internal sealed class OllamaWire : IWire
    {
        readonly ModelChoice _m;
        public OllamaWire(ModelChoice m) { _m = m; }

        // the context of Ollama is 4096 tokens unless asked: the tools and their instructions
        // alone fill most of it
        public const int Context = 16384;

        public string Path => "api/chat";

        public object Body(string model, List<Turn> turns, List<ToolSpec> tools)
        {
            var b = new Dictionary<string, object>
            {
                ["model"] = model,
                ["messages"] = turns.Select(Msg).ToList(),
                ["stream"] = true,
                ["options"] = new Dictionary<string, object> { ["num_ctx"] = Context },
            };
            if (tools.Count > 0) b["tools"] = Wires.Functions(tools);
            // Qwen3 thinks before each answer unless told not to: minutes on a laptop
            if (model.StartsWith("qwen3", StringComparison.Ordinal)) b["think"] = false;
            return b;
        }

        static object Msg(Turn t)
        {
            var m = new Dictionary<string, object> { ["role"] = t.Role, ["content"] = t.Text ?? "" };
            if (t.Images.Count > 0) m["images"] = t.Images.Select(i => (object)i.Value).ToList();
            if (t.Calls.Count > 0)
                m["tool_calls"] = t.Calls.Select(c => (object)new Dictionary<string, object>
                {
                    ["function"] = new Dictionary<string, object> { ["name"] = c.Name, ["arguments"] = JsonText.TryParse(c.Args) ?? new Dictionary<string, object>() },
                }).ToList();
            if (t.Role == "tool") m["tool_name"] = t.ToolName;
            return m;
        }

        public void Line(string line, Reply r)
        {
            var o = JsonText.TryParse(line);
            if (o == null) return;
            var e = JsonText.Text(o, "error");
            if (e != null) throw new InvalidOperationException("Ollama: " + e);
            r.Add(JsonText.Text(o, "message", "content"));
            if (JsonText.Get(o, "message", "tool_calls") is List<object> calls)
                foreach (var c in calls)
                {
                    var a = JsonText.Get(c, "function", "arguments");
                    r.Calls.Add(new ToolCall
                    {
                        Id = JsonText.Text(c, "id"),
                        Name = JsonText.Text(c, "function", "name") ?? "",
                        Args = a is string s ? s : JsonText.Write(a ?? new Dictionary<string, object>()),
                    });
                }
            if (JsonText.Get(o, "done") is bool d && d) r.Done = true;
        }

        public string Error(string body) => JsonText.Text(JsonText.TryParse(body), "error");
    }

    // ---- the Chat Completions of OpenAI -----------------------------------------------

    internal sealed class OpenAiWire : IWire
    {
        public string Path => "chat/completions";

        public object Body(string model, List<Turn> turns, List<ToolSpec> tools)
        {
            var b = new Dictionary<string, object>
            {
                ["model"] = model,
                ["messages"] = turns.Select(Msg).ToList(),
                ["stream"] = true,
            };
            if (tools.Count > 0) b["tools"] = Wires.Functions(tools);
            return b;
        }

        static object Msg(Turn t)
        {
            var m = new Dictionary<string, object> { ["role"] = t.Role };
            if (t.Images.Count > 0)
            {
                var parts = new List<object> { new Dictionary<string, object> { ["type"] = "text", ["text"] = t.Text ?? "" } };
                foreach (var i in t.Images)
                    parts.Add(new Dictionary<string, object>
                    {
                        ["type"] = "image_url",
                        ["image_url"] = new Dictionary<string, object> { ["url"] = "data:" + i.Key + ";base64," + i.Value },
                    });
                m["content"] = parts;
            }
            else m["content"] = t.Text ?? "";
            if (t.Calls.Count > 0)
                m["tool_calls"] = t.Calls.Select(c => (object)new Dictionary<string, object>
                {
                    ["id"] = c.Id,
                    ["type"] = "function",
                    ["function"] = new Dictionary<string, object> { ["name"] = c.Name, ["arguments"] = string.IsNullOrEmpty(c.Args) ? "{}" : c.Args },
                }).ToList();
            if (t.Role == "tool") m["tool_call_id"] = t.CallId;
            return m;
        }

        // data: {...} lines, data: [DONE] at the end; a call comes in pieces, by its index
        public void Line(string line, Reply r)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) return;
            var data = line.Substring(5).Trim();
            if (data == "[DONE]") { r.Done = true; return; }
            var o = JsonText.TryParse(data);
            if (o == null) return;
            var e = JsonText.Text(o, "error", "message");
            if (e != null) throw new InvalidOperationException("OpenAI: " + e);
            if (!(JsonText.Get(o, "choices") is List<object> choices) || choices.Count == 0) return;
            var delta = JsonText.Get(choices[0], "delta");
            r.Add(JsonText.Text(delta, "content"));
            if (JsonText.Get(delta, "tool_calls") is List<object> calls)
                foreach (var c in calls)
                {
                    int i = JsonText.Get(c, "index") is double d ? (int)d : r.Calls.Count;
                    while (r.Calls.Count <= i) r.Calls.Add(new ToolCall());
                    var call = r.Calls[i];
                    call.Id = JsonText.Text(c, "id") ?? call.Id;
                    call.Name += JsonText.Text(c, "function", "name") ?? "";
                    call.Args += JsonText.Text(c, "function", "arguments") ?? "";
                }
        }

        public string Error(string body) => JsonText.Text(JsonText.TryParse(body), "error", "message");
    }

    internal static class Wires
    {
        // The tools as functions, the same for both APIs.
        public static List<object> Functions(List<ToolSpec> tools) => tools.Select(t => (object)new Dictionary<string, object>
        {
            ["type"] = "function",
            ["function"] = new Dictionary<string, object>
            {
                ["name"] = t.Name,
                ["description"] = t.Description ?? "",
                ["parameters"] = t.Schema ?? new Dictionary<string, object> { ["type"] = "object", ["properties"] = new Dictionary<string, object>() },
            },
        }).ToList();
    }

    // Hides the text between <think> and </think>, even when a tag comes in two pieces.
    internal sealed class Think
    {
        const string Open = "<think>", Close = "</think>";
        bool _in;
        string _held = "";

        public string Feed(string chunk)
        {
            var s = _held + chunk;
            _held = "";
            var sb = new StringBuilder();
            while (s.Length > 0)
            {
                var tag = _in ? Close : Open;
                int i = s.IndexOf(tag, StringComparison.Ordinal);
                if (i >= 0)
                {
                    if (!_in) sb.Append(s, 0, i);
                    s = s.Substring(i + tag.Length);
                    _in = !_in;
                    continue;
                }
                // the start of a tag at the end waits for the next piece
                int keep = 0;
                for (int k = Math.Min(tag.Length - 1, s.Length); k > 0; k--)
                    if (tag.StartsWith(s.Substring(s.Length - k), StringComparison.Ordinal)) { keep = k; break; }
                if (!_in) sb.Append(s, 0, s.Length - keep);
                _held = s.Substring(s.Length - keep);
                break;
            }
            return sb.ToString();
        }

        public static string Strip(string text)
        {
            var t = new Think();
            return t.Feed(text) + (t._in ? "" : t._held);
        }
    }
}
