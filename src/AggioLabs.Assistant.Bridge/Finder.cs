// Finder.cs - AggioLabs.Assistant.Bridge: the pipe of the application the agent asks for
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
// The plug-in names its pipe aggioassistant-<server>-<process id> (Pipe.Name of the core), and
// listens only while the user allows external agents. The bridge lists the pipes open on the
// computer (on Windows \\.\pipe\, elsewhere the sockets .NET makes in the temporary folder),
// keeps those of the server asked (its full name, or a name ending with -<server>), and takes
// the process asked (--pid), else the one started last: the application the user just opened.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace AggioLabs.Assistant.Bridge
{
    public sealed class Found
    {
        public string Name;
        public string Server;
        public int Pid;
    }

    public static class Finder
    {
        // the same as Pipe.Prefix of the core (a test checks it)
        public const string Prefix = "aggioassistant-";

        // The names of the pipes open on this computer (a test gives its own).
        public static Func<IEnumerable<string>> Pipes = OpenPipes;

        // When a process started (a test gives its own); null when it is gone.
        public static Func<int, DateTime?> Started = StartOf;

        public static bool ValidServer(string s) =>
            !string.IsNullOrEmpty(s) && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') && s[0] != '-' && s[^1] != '-';

        // The pipe to connect to; null when the application is not listening.
        public static Found Find(string server, int? pid)
        {
            var all = Candidates(server).ToList();
            if (pid != null) return all.FirstOrDefault(f => f.Pid == pid);
            return all
                .Select(f => (f, at: Started(f.Pid)))
                .Where(x => x.at != null)
                .OrderByDescending(x => x.at)
                .Select(x => x.f)
                .FirstOrDefault();
        }

        // The pipes of the server asked: aggioassistant-<server>-<pid>, or <server> the last
        // part of its name (autocad for aggiolabs-autocad).
        public static IEnumerable<Found> Candidates(string server)
        {
            server = server.ToLowerInvariant();
            foreach (var n in Pipes() ?? Enumerable.Empty<string>())
            {
                if (n == null || !n.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var rest = n.Substring(Prefix.Length);
                var dash = rest.LastIndexOf('-');
                if (dash <= 0 || !int.TryParse(rest.Substring(dash + 1), out var id) || id <= 0) continue;
                var s = rest.Substring(0, dash).ToLowerInvariant();
                if (s == server || s.EndsWith("-" + server)) yield return new Found { Name = n, Server = s, Pid = id };
            }
        }

        static IEnumerable<string> OpenPipes()
        {
            try
            {
                if (OperatingSystem.IsWindows())
                    return Directory.GetFiles(@"\\.\pipe\").Select(Path.GetFileName).ToList();
                // .NET on Linux and macOS: a Unix socket <temp>/CoreFxPipe_<name>
                const string unix = "CoreFxPipe_";
                return Directory.GetFiles(Path.GetTempPath(), unix + Prefix + "*")
                    .Select(p => Path.GetFileName(p).Substring(unix.Length)).ToList();
            }
            catch { return Enumerable.Empty<string>(); }
        }

        static DateTime? StartOf(int pid)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                try { return p.HasExited ? null : p.StartTime; }
                // running, but its time is not given (another level of rights): kept, last
                catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is NotSupportedException) { return DateTime.MinValue; }
            }
            catch { return null; }
        }
    }
}
