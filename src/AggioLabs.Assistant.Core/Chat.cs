// Chat.cs - AggioLabs.Assistant.Core: the conversation of the palette, a Claude Code that stays open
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
// (-p --input-format stream-json --output-format stream-json --verbose
// --include-partial-messages). The events come on a thread of their own: the palette shows
// them on its own thread (Dispatcher).
//
//   system/init       every turn: the session (kept, to resume it) and apiKeySource
//   stream_event      the text as it is written (content_block_delta / text_delta)
//   assistant         a message written whole
//   result            the end of the turn (is_error when it failed)
//
// Stop ends the process; the next message starts it again on the same session (--resume),
// so the conversation goes on. New chat forgets the session.
//
// The last conversation is kept for the next time the application opens (Last.json of the working
// folder, Cli.Workspace: its session, its model and the texts of its messages), written at
// the end of each turn; Resume last chat of the palette shows its messages again and goes
// on with its session (--resume). The uninstall removes the folder.
//
// The drawing: Claude Code is given the server of the tools (Server.cs) by --mcp-config, its
// token in the variable IHost.TokenVariable of its own process only. The tools that read are
// allowed (--allowedTools); those that write are asked to approve (--permission-prompt-tool
// mcp__<server>__approve), which shows the approval card of the palette (Approvals.cs). The
// instructions of the host (IHost.Prompt) are written to Instructions.txt of the working folder at
// the start of each process and added to those of Claude Code (--append-system-prompt-file).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace AggioLabs.Assistant.Core
{
    public sealed class Chat : IChat
    {
        public string Exe;
        public string Model { get; set; } = "sonnet";
        public string SessionId { get; private set; }
        public List<KeyValuePair<string, string>> Transcript { get; } = new List<KeyValuePair<string, string>>();   // role, text
        public bool Busy { get; private set; }

        public event Action<string> Delta;         // text written so far added to the message
        public event Action<string> Message;       // a message written whole
        public event Action<string, bool> TurnEnd; // the end of a turn: its error (null when none), sign-in needed
        public event Action<string> KeySource;     // apiKeySource of the session, when not "none"
        public event Action<string> ToolUse;       // a tool of the drawing called by Claude (its short name)

        Process _p;
        readonly object _lock = new object();
        readonly Queue<string> _err = new Queue<string>();

        static readonly string[] LoginWords = { "/login", "log in", "logged in", "login", "authenticat", "oauth", "invalid api key" };

        public void Send(string text)
        {
            lock (_lock)
            {
                if (_p == null || _p.HasExited) Start();
                Busy = true;
                lock (Transcript) Transcript.Add(new KeyValuePair<string, string>("user", text));
                var msg = new Dictionary<string, object>
                {
                    ["type"] = "user",
                    ["message"] = new Dictionary<string, object>
                    {
                        ["role"] = "user",
                        ["content"] = new List<object> { new Dictionary<string, object> { ["type"] = "text", ["text"] = text } },
                    },
                };
                Cli.Write(_p, JsonText.Write(msg) + "\n");
            }
        }

        public void Stop()
        {
            Process p;
            lock (_lock) { p = _p; _p = null; }
            Cli.Kill(p);
            if (Busy)
            {
                Busy = false;
                TurnEnd?.Invoke(null, false);
            }
        }

        public void Reset()
        {
            Stop();
            SessionId = null;
            lock (Transcript) Transcript.Clear();
            Approvals.Forget();
        }

        // ---- the last conversation --------------------------------------------------

        static string LastFile => Path.Combine(Cli.Workspace(), "Last.json");

        void Save()
        {
            List<KeyValuePair<string, string>> msgs;
            lock (Transcript) msgs = Transcript.ToList();
            if (string.IsNullOrEmpty(SessionId) || msgs.Count == 0) return;
            try
            {
                var o = new Dictionary<string, object>
                {
                    ["session"] = SessionId,
                    ["model"] = Model,
                    ["saved"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                    ["messages"] = msgs.Select(kv => (object)new Dictionary<string, object> { ["role"] = kv.Key, ["text"] = kv.Value }).ToList(),
                };
                File.WriteAllText(LastFile, JsonText.Write(o), new UTF8Encoding(false));
            }
            catch { }
        }

        // The last conversation saved: its date and first question, null when there is none.
        public static Dictionary<string, object> Last()
        {
            try
            {
                if (!File.Exists(LastFile)) return null;
                var o = JsonText.TryParse(File.ReadAllText(LastFile, Encoding.UTF8)) as Dictionary<string, object>;
                return string.IsNullOrEmpty(JsonText.Text(o, "session")) || !(JsonText.Get(o, "messages") is List<object>) ? null : o;
            }
            catch { return null; }
        }

        // Goes on with the conversation o (Last): its session, model and messages.
        public void Resume(Dictionary<string, object> o)
        {
            Reset();
            SessionId = JsonText.Text(o, "session");
            var m = JsonText.Text(o, "model");
            if (m == "sonnet" || m == "opus") Model = m;
            foreach (var x in (JsonText.Get(o, "messages") as List<object>) ?? new List<object>())
            {
                var role = JsonText.Text(x, "role");
                var text = JsonText.Text(x, "text");
                if ((role == "user" || role == "assistant") && text != null) Transcript.Add(new KeyValuePair<string, string>(role, text));
            }
        }

        void Start()
        {
            var host = CoreHost.Current;
            Server.Start();
            var args = Arguments(host, Model, Server.Url, PromptFile(), SessionId);
            lock (_err) _err.Clear();
            var psi = Cli.StartInfo(Exe, args);
            psi.EnvironmentVariables[host.TokenVariable] = Server.Token;
            var p = Process.Start(psi);
            _p = p;
            new Thread(() => ReadOut(p)) { IsBackground = true, Name = "Assistant output" }.Start();
            new Thread(() => ReadErr(p)) { IsBackground = true, Name = "Assistant errors" }.Start();
        }

        // The arguments of a process of Claude Code: stream-json both ways, isolated
        // (Cli.Isolated), the MCP server of the host (its token in the variable
        // host.TokenVariable, never on the command line), the tools that read allowed, approve
        // asked for the others, the instructions of the host (promptFile, null: none) and the
        // session to go on with (sessionId, null: a new one).
        internal static List<string> Arguments(IHost host, string model, string serverUrl, string promptFile, string sessionId)
        {
            var args = new List<string>
            {
                "-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose",
                "--include-partial-messages", "--model", model,
            };
            args.AddRange(Cli.Isolated);
            var mcp = new Dictionary<string, object>
            {
                ["mcpServers"] = new Dictionary<string, object>
                {
                    [host.ServerName] = new Dictionary<string, object>
                    {
                        ["type"] = "http",
                        ["url"] = serverUrl,
                        ["headers"] = new Dictionary<string, object> { ["Authorization"] = "Bearer ${" + host.TokenVariable + "}" },
                        ["timeout"] = 600000,
                    },
                },
            };
            args.Add("--mcp-config"); args.Add(JsonText.Write(mcp));
            var prefix = "mcp__" + host.ServerName + "__";
            args.Add("--allowedTools"); args.Add(string.Join(",", host.Tools().Where(t => !t.Writes).Select(t => prefix + t.Name)));
            args.Add("--permission-prompt-tool"); args.Add(prefix + "approve");
            if (promptFile != null) { args.Add("--append-system-prompt-file"); args.Add(promptFile); }
            if (!string.IsNullOrEmpty(sessionId)) { args.Add("--resume"); args.Add(sessionId); }
            return args;
        }

        // The instructions of the host, written for this process (Instructions.txt of the working
        // folder), null when it has none:
        static string PromptFile()
        {
            string text;
            try { text = CoreHost.Current.Prompt(); } catch { text = null; }
            if (string.IsNullOrWhiteSpace(text)) return null;
            var f = Path.Combine(Cli.Workspace(), "Instructions.txt");
            File.WriteAllText(f, text, new UTF8Encoding(false));
            return f;
        }

        void ReadErr(Process p)
        {
            try
            {
                string line;
                while ((line = p.StandardError.ReadLine()) != null)
                    lock (_err)
                    {
                        _err.Enqueue(line);
                        while (_err.Count > 20) _err.Dequeue();
                    }
            }
            catch { }
        }

        void ReadOut(Process p)
        {
            try
            {
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null) Event(JsonText.TryParse(line));
            }
            catch { }
            // the process ended in the middle of a turn (not by Stop): say why
            bool mine;
            lock (_lock) { mine = _p == p; if (mine) _p = null; }
            if (mine && Busy)
            {
                Busy = false;
                string err;
                lock (_err) err = string.Join("\n", _err.Where(l => l.Trim() != "")).Trim();
                if (err == "") err = "Claude Code stopped.";
                TurnEnd?.Invoke(err, NeedsLogin(err));
            }
        }

        void Event(object e)
        {
            switch (JsonText.Text(e, "type"))
            {
                case "system":
                    if (JsonText.Text(e, "subtype") != "init") break;
                    var sid = JsonText.Text(e, "session_id");
                    if (!string.IsNullOrEmpty(sid)) SessionId = sid;
                    var src = JsonText.Text(e, "apiKeySource");
                    if (!string.IsNullOrEmpty(src) && src != "none") KeySource?.Invoke(src);
                    break;
                case "stream_event":
                    if (JsonText.Text(e, "event", "type") == "content_block_delta" && JsonText.Text(e, "event", "delta", "type") == "text_delta")
                        Delta?.Invoke(JsonText.Text(e, "event", "delta", "text") ?? "");
                    break;
                case "assistant":
                    var text = TextOf(JsonText.Get(e, "message", "content"));
                    if (text != null)
                    {
                        lock (Transcript) Transcript.Add(new KeyValuePair<string, string>("assistant", text));
                        Message?.Invoke(text);
                    }
                    if (JsonText.Get(e, "message", "content") is List<object> blocks)
                        foreach (var b in blocks)
                            if (JsonText.Text(b, "type") == "tool_use")
                            {
                                var n = JsonText.Text(b, "name") ?? "";
                                var pre = CoreHost.Prefix;
                                ToolUse?.Invoke(n.StartsWith(pre, StringComparison.Ordinal) ? n.Substring(pre.Length) : n);
                            }
                    break;
                case "result":
                    Busy = false;
                    var sid2 = JsonText.Text(e, "session_id");
                    if (!string.IsNullOrEmpty(sid2)) SessionId = sid2;
                    Save();
                    if (JsonText.Get(e, "is_error") is bool bad && bad)
                    {
                        var msg = JsonText.Text(e, "result") ?? JsonText.Text(e, "subtype") ?? "Claude Code returned an error.";
                        TurnEnd?.Invoke(msg, NeedsLogin(msg));
                    }
                    else TurnEnd?.Invoke(null, false);
                    break;
            }
        }

        // The text blocks of a message, null when it has none (a tool call):
        static string TextOf(object content)
        {
            if (!(content is List<object> blocks)) return content as string;
            var sb = new StringBuilder();
            foreach (var b in blocks)
                if (JsonText.Text(b, "type") == "text") sb.Append(JsonText.Text(b, "text"));
            return sb.Length > 0 ? sb.ToString() : null;
        }

        public static bool NeedsLogin(string msg)
        {
            var m = (msg ?? "").ToLowerInvariant();
            return LoginWords.Any(m.Contains);
        }
    }
}
