// Pipe.cs - AggioLabs.Assistant.Core: the named pipe of the server, for agents outside the application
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
// An agent the user runs outside the application (Claude Code in a project folder, Codex,
// any MCP client) starts the stdio bridge, which connects here:
//   - a named pipe, aggioassistant-<server>-<process id> (Name), listening only while the
//     user allows external agents (Clients.Allowed), and only for this user: PipeOptions.
//     CurrentUserOnly (on Windows, the pipe is made for the account of the user and refuses
//     any other; elsewhere, a socket only its owner can open). No token: the system checks
//     who connects, so nothing secret is ever written on the disk;
//   - MCP over stdio, as the bridge relays it: one JSON-RPC message a line, in UTF-8. The
//     bridge may first send the notification aggioassistant/hello with the folder it runs
//     in (params.folder), shown on the card;
//   - the first initialize asks the user (Clients.Admit, its clientInfo.name on the card):
//     refused, it gets an error and the pipe is closed; until then, only ping is answered;
//   - then each message is answered by the server (Server.Answer), as an external client:
//     its instructions in initialize, no approve, its writes on cards with its name.
// Each connection runs on a thread of its own; a message waiting for a card holds only it.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AggioLabs.Assistant.Core
{
    public static class Pipe
    {
        public const string Hello = "aggioassistant/hello";
        public const string Prefix = "aggioassistant-";

        static CancellationTokenSource _stop;
        // the instance waiting for the next connection, closed by Stop at once: left to its
        // thread, a client could still connect to it after Stop, then lose it (Pipe is broken)
        static NamedPipeServerStream _waiting;
        static readonly object _lock = new object();

        // The name of the pipe of this process: the bridge finds it by its prefix and server.
        public static string Name => Prefix + CoreHost.Current.ServerName + "-" + Environment.ProcessId;

        public static bool Running => _stop != null;

        // Starts listening, only when external agents are allowed; false when they are not.
        public static bool Start()
        {
            if (Running) return true;
            if (!Clients.Allowed()) return false;
            var stop = new CancellationTokenSource();
            _stop = stop;
            var name = Name;
            new Thread(() => Loop(name, stop.Token)) { IsBackground = true, Name = "AggioAssistant pipe" }.Start();
            return true;
        }

        // Stops listening and ends every connection.
        public static void Stop()
        {
            var s = _stop;
            _stop = null;
            try { s?.Cancel(); } catch { }
            lock (_lock)
            {
                try { _waiting?.Dispose(); } catch { }
                _waiting = null;
            }
            Clients.DisconnectAll();
        }

        static void Loop(string name, CancellationToken stop)
        {
            while (!stop.IsCancellationRequested)
            {
                NamedPipeServerStream p = null;
                try
                {
                    lock (_lock)
                    {
                        if (stop.IsCancellationRequested) return;
                        p = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                        _waiting = p;
                    }
                    p.WaitForConnectionAsync(stop).GetAwaiter().GetResult();
                    lock (_lock)
                    {
                        if (_waiting == p) _waiting = null;
                        if (stop.IsCancellationRequested) { p.Dispose(); return; }
                    }
                }
                catch
                {
                    try { p?.Dispose(); } catch { }
                    if (stop.IsCancellationRequested) return;
                    Thread.Sleep(200);
                    continue;
                }
                var conn = p;
                new Thread(() => Serve(conn)) { IsBackground = true, Name = "AggioAssistant client" }.Start();
            }
        }

        static void Serve(NamedPipeServerStream p)
        {
            var client = Clients.Add(() => { try { p.Dispose(); } catch { } });
            try
            {
                var utf8 = new UTF8Encoding(false);
                using (var reader = new StreamReader(p, utf8, false, 4096, true))
                using (var writer = new StreamWriter(p, utf8, 4096, true) { AutoFlush = true, NewLine = "\n" })
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.Trim() == "") continue;
                        bool close;
                        var answer = Handle(line, client, out close);
                        if (answer != null) writer.WriteLine(JsonText.Write(answer));
                        if (close) break;
                    }
                }
            }
            catch { }
            finally
            {
                try { p.Dispose(); } catch { }
                Clients.Remove(client);
            }
        }

        // The answer to one line (null: nothing to send); close when the connection must end.
        internal static object Handle(string line, Client client, out bool close)
        {
            close = false;
            var msg = JsonText.TryParse(line);
            if (msg == null) return Error(null, -32700, "Parse error");
            if (msg is List<object> batch)
            {
                var answers = new List<object>();
                foreach (var m in batch)
                {
                    var a = One(m, client, out close);
                    if (a != null) answers.Add(a);
                    if (close) break;
                }
                return answers.Count == 0 ? null : answers;
            }
            return One(msg, client, out close);
        }

        static object One(object m, Client client, out bool close)
        {
            close = false;
            var method = JsonText.Text(m, "method");
            var id = JsonText.Get(m, "id");
            if (method == Hello)
            {
                if (!client.Admitted) client.Folder = JsonText.Text(m, "params", "folder");
                return null;
            }
            if (!client.Admitted)
            {
                if (method == "ping" || method == null) return Server.Answer(m, client);
                if (method != "initialize")
                    return id == null ? null : Error(id, -32002, "Not connected: send initialize first.");
                client.Name = JsonText.Text(m, "params", "clientInfo", "name");
                client.Version = JsonText.Text(m, "params", "clientInfo", "version");
                if (!Clients.Admit(client))
                {
                    close = true;
                    return Error(id, -32001, "The user did not allow this connection, or the palette of AggioAssistant is not open in the application.");
                }
            }
            return Server.Answer(m, client);
        }

        static object Error(object id, int code, string message) => new Dictionary<string, object>
        {
            ["jsonrpc"] = "2.0", ["id"] = id,
            ["error"] = new Dictionary<string, object> { ["code"] = code, ["message"] = message },
        };
    }
}
