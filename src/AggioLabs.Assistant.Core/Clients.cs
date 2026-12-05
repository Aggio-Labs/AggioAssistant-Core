// Clients.cs - AggioLabs.Assistant.Core: the agents outside the application, allowed by the user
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
// An agent outside the application (Claude Code run by the user in a project folder, Codex,
// any MCP client) reaches the tools by the named pipe of the server (Pipe.cs), through the
// stdio bridge. It is let in only:
//   - while the user allows external agents (Preferences.ExternalAgents, off on a new
//     installation): otherwise the pipe does not even listen;
//   - once the user accepted its connection on a card of the palette (Admit): its name (the
//     clientInfo of initialize) and its folder (said by the bridge) shown, Connect or Deny,
//     asked again at each connection;
//   - until it disconnects or the user disconnects it (Disconnect).
// Each client keeps its own approvals (Approvals.cs: Allow for this session lasts as long as
// its connection), and each of its writes gets its card, its name on it.

using System;
using System.Collections.Generic;
using System.Linq;

namespace AggioLabs.Assistant.Core
{
    // An agent connected by the pipe.
    public sealed class Client
    {
        public string Id { get; internal set; }
        public string Name { get; internal set; }
        public string Version { get; internal set; }
        public string Folder { get; internal set; }
        public DateTime Since { get; internal set; }
        public bool Admitted { get; internal set; }

        // closes its connection (Pipe.cs)
        internal Action Close;

        // The name shown to the user: the name it gives, its folder after it.
        public string Label => (string.IsNullOrWhiteSpace(Name) ? "An external agent" : Name)
            + (string.IsNullOrWhiteSpace(Folder) ? "" : " (" + Folder + ")");
    }

    public static class Clients
    {
        static readonly List<Client> _list = new List<Client>();

        // Whether external agents may ask to connect (a test gives its own).
        public static Func<bool> Allowed = () => Preferences.ExternalAgents;

        // Raised when a client connects, is admitted or leaves (the palette lists them).
        public static event Action Changed;

        public static List<Client> List()
        {
            lock (_list) return _list.Where(c => c.Admitted).ToList();
        }

        internal static Client Add(Action close)
        {
            var c = new Client { Id = Guid.NewGuid().ToString("N").Substring(0, 12), Since = DateTime.Now, Close = close };
            lock (_list) _list.Add(c);
            return c;
        }

        internal static void Remove(Client c)
        {
            bool was;
            lock (_list) was = _list.Remove(c);
            Approvals.Forget(c);
            if (was && c.Admitted) Raise();
        }

        // The card of a connection: true when the user accepted it.
        internal static bool Admit(Client c)
        {
            var host = CoreHost.Current;
            var card = new Card
            {
                Tool = "connect",
                Title = (string.IsNullOrWhiteSpace(c.Name) ? "An external agent" : c.Name) + " asks to work in this application",
                Where = string.IsNullOrWhiteSpace(c.Folder) ? "Folder not given" : c.Folder,
                AllowAlways = false,
                Client = c.Label,
            };
            string answer;
            try { answer = host.Ask(card); }
            catch { answer = "deny"; }
            if (answer != "allow" && answer != "always") return false;
            c.Admitted = true;
            Raise();
            return true;
        }

        // Ends the connection of a client (the palette).
        public static void Disconnect(string id)
        {
            Client c;
            lock (_list) c = _list.FirstOrDefault(x => x.Id == id);
            if (c == null) return;
            try { c.Close?.Invoke(); } catch { }
            Remove(c);
        }

        // Ends every connection (external agents turned off, the application closing).
        public static void DisconnectAll()
        {
            List<Client> all;
            lock (_list) all = _list.ToList();
            foreach (var c in all) Disconnect(c.Id);
        }

        static void Raise()
        {
            try { Changed?.Invoke(); } catch { }
        }
    }
}
