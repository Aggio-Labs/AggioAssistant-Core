// Relay.cs - AggioLabs.Assistant.Bridge: the lines of the agent to the pipe, and back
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
// MCP over stdio is one JSON-RPC message a line, in UTF-8, and so is the pipe: the bridge
// reads nothing of the messages, it only passes them on, whole, in their order.
//   - It waits for the pipe (--wait seconds). Not found, or refused, it stays an MCP server
//     that answers each request with an error saying what to do (open the application and
//     its palette, allow external agents), so the agent can tell the user.
//   - Connected, it first sends aggioassistant/hello with the folder (shown on the card),
//     then each line of stdin to the pipe and each line of the pipe to stdout.
//   - It ends when stdin ends (the agent left: 0) or the pipe ends (the user refused or
//     disconnected the agent, or closed the application: 1).
// It never holds a token: the system lets in the account that started it, and no other.

using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace AggioLabs.Assistant.Bridge
{
    public static class Relay
    {
        // the same as Pipe.Hello of the core (a test checks it)
        public const string Hello = "aggioassistant/hello";
        public const int NotListening = -32000;

        public static int Run(Options o, TextReader input, TextWriter output, TextWriter log)
        {
            var found = Wait(o);
            NamedPipeClientStream pipe = null;
            if (found != null)
            {
                pipe = Open(found.Name);
                if (pipe == null) log.WriteLine("AggioAssistant: could not connect to " + found.Name + ".");
            }
            if (pipe == null)
            {
                log.WriteLine("AggioAssistant: " + Unavailable(o.Server));
                Refuse(o.Server, input, output);
                return 1;
            }
            log.WriteLine("AggioAssistant: connected to " + found.Name + ".");
            using (pipe)
                return Pump(o, pipe, input, output, log);
        }

        static Found Wait(Options o)
        {
            var until = DateTime.UtcNow.AddSeconds(o.Wait);
            while (true)
            {
                var f = Finder.Find(o.Server, o.Pid);
                if (f != null || DateTime.UtcNow >= until) return f;
                Thread.Sleep(250);
            }
        }

        static NamedPipeClientStream Open(string name)
        {
            // Asynchronous: on Windows a pipe opened for synchronous use does one operation at a
            // time, so the line read waiting for the application held every line written to it
            var p = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            try
            {
                p.Connect(3000);
                return p;
            }
            catch
            {
                p.Dispose();
                return null;
            }
        }

        static int Pump(Options o, Stream pipe, TextReader input, TextWriter output, TextWriter log)
        {
            var utf8 = new UTF8Encoding(false);
            var toPipe = new StreamWriter(pipe, utf8, 4096, true) { AutoFlush = true, NewLine = "\n" };
            var fromPipe = new StreamReader(pipe, utf8, false, 4096, true);
            var ended = new ManualResetEventSlim();
            int code = 0;

            try { toPipe.WriteLine(HelloLine(o.Folder)); }
            catch
            {
                log.WriteLine("AggioAssistant: the application closed the connection.");
                return 1;
            }

            // the application to the agent
            var back = new Thread(() =>
            {
                try
                {
                    string line;
                    while ((line = fromPipe.ReadLine()) != null)
                        lock (output) output.WriteLine(line);
                }
                catch { }
                if (!ended.IsSet)
                {
                    code = 1;
                    log.WriteLine("AggioAssistant: the application ended the connection (refused, disconnected or closed).");
                }
                ended.Set();
            }) { IsBackground = true, Name = "pipe to stdout" };

            // the agent to the application
            var forth = new Thread(() =>
            {
                try
                {
                    string line;
                    while ((line = input.ReadLine()) != null)
                    {
                        if (line.Trim() == "") continue;
                        toPipe.WriteLine(line);
                    }
                }
                catch { }
                ended.Set();
            }) { IsBackground = true, Name = "stdin to pipe" };

            back.Start();
            forth.Start();
            ended.Wait();
            try { pipe.Dispose(); } catch { }
            back.Join(2000);
            lock (output) output.Flush();
            return code;
        }

        public static string HelloLine(string folder)
        {
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms))
            {
                w.WriteStartObject();
                w.WriteString("jsonrpc", "2.0");
                w.WriteString("method", Hello);
                w.WriteStartObject("params");
                w.WriteString("folder", folder ?? "");
                w.WriteEndObject();
                w.WriteEndObject();
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }

        public static string Unavailable(string server) =>
            "AggioAssistant for " + server + " is not listening. Open the application and the palette of AggioAssistant, " +
            "turn on Allow external agents in its menu, then start this MCP server again.";

        // Without the application: each request gets an error that says what to do.
        static void Refuse(string server, TextReader input, TextWriter output)
        {
            string line;
            while ((line = input.ReadLine()) != null)
            {
                var answer = ErrorFor(line, server);
                if (answer != null) output.WriteLine(answer);
            }
            output.Flush();
        }

        // The error answering one line, null for a notification (it gets no answer).
        public static string ErrorFor(string line, string server)
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(line); }
            catch (JsonException) { return line.Trim() == "" ? null : Error(null, -32700, "Parse error"); }
            using (doc)
            {
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Array)
                {
                    var sb = new StringBuilder("[");
                    foreach (var m in root.EnumerateArray())
                    {
                        var one = OneError(m, server);
                        if (one == null) continue;
                        if (sb.Length > 1) sb.Append(',');
                        sb.Append(one);
                    }
                    return sb.Length == 1 ? null : sb.Append(']').ToString();
                }
                return OneError(root, server);
            }
        }

        static string OneError(JsonElement m, string server)
        {
            if (m.ValueKind != JsonValueKind.Object || !m.TryGetProperty("id", out var id)) return null;
            return Error(id.GetRawText(), NotListening, Unavailable(server));
        }

        static string Error(string rawId, int code, string message) =>
            "{\"jsonrpc\":\"2.0\",\"id\":" + (rawId ?? "null") + ",\"error\":{\"code\":" + code +
            ",\"message\":" + JsonSerializer.Serialize(message) + "}}";
    }
}
