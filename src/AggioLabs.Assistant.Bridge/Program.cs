// Program.cs - AggioLabs.Assistant.Bridge: the stdio bridge for agents outside the application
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
// An MCP client starts the bridge as a server over stdio:
//
//   AggioLabs.Assistant.Bridge.exe <server> [--pid <id>] [--folder <path>] [--wait <seconds>]
//
//   claude mcp add aggioassistant-autocad -- "<path>\AggioLabs.Assistant.Bridge.exe" autocad
//
// <server> names the plug-in: its MCP server name (aggiolabs-autocad), or its last part
// (autocad). The bridge finds its pipe (Finder), connects as the user who started it (the
// pipe refuses any other account), says the folder it runs in (aggioassistant/hello, shown on
// the card of the connection), then relays the lines both ways (Relay). What it says for
// itself goes to stderr: stdout is the MCP stream only.

using System;
using System.IO;
using System.Text;

namespace AggioLabs.Assistant.Bridge
{
    public static class Program
    {
        public const string Usage =
            "Usage: AggioLabs.Assistant.Bridge <server> [--pid <id>] [--folder <path>] [--wait <seconds>]\n" +
            "  <server>  the plug-in: autocad, or its full server name (aggiolabs-autocad)\n" +
            "  --pid     the process of the application, when several are open (else the latest)\n" +
            "  --folder  the folder shown on the card (else the current folder)\n" +
            "  --wait    seconds to wait for the application (else 5)";

        public static int Main(string[] args)
        {
            var o = Options.Parse(args, out var error);
            if (o == null)
            {
                Console.Error.WriteLine(error);
                Console.Error.WriteLine(Usage);
                return 2;
            }
            var utf8 = new UTF8Encoding(false);
            var input = new StreamReader(Console.OpenStandardInput(), utf8);
            var output = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" };
            return Relay.Run(o, input, output, Console.Error);
        }
    }

    // The arguments of the command line.
    public sealed class Options
    {
        public string Server;
        public int? Pid;
        public string Folder;
        public double Wait = 5;

        public static Options Parse(string[] args, out string error)
        {
            error = null;
            var o = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                var a = args[i];
                string Next()
                {
                    if (i + 1 >= args.Length) return null;
                    return args[++i];
                }
                switch (a)
                {
                    case "--pid":
                        if (!int.TryParse(Next(), out var pid) || pid <= 0) { error = "--pid needs a process id."; return null; }
                        o.Pid = pid;
                        break;
                    case "--folder":
                        o.Folder = Next();
                        if (string.IsNullOrWhiteSpace(o.Folder)) { error = "--folder needs a path."; return null; }
                        break;
                    case "--wait":
                        if (!double.TryParse(Next(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w) || w < 0)
                        { error = "--wait needs a number of seconds."; return null; }
                        o.Wait = w;
                        break;
                    case "-h":
                    case "--help":
                        error = "AggioAssistant stdio bridge.";
                        return null;
                    default:
                        if (a.StartsWith("-")) { error = "Unknown option " + a + "."; return null; }
                        if (o.Server != null) { error = "One server only."; return null; }
                        o.Server = a;
                        break;
                }
            }
            if (string.IsNullOrWhiteSpace(o.Server)) { error = "Name the plug-in (autocad)."; return null; }
            if (!Finder.ValidServer(o.Server)) { error = "The server name has letters, digits and dashes only."; return null; }
            o.Server = o.Server.ToLowerInvariant();
            o.Folder ??= Environment.CurrentDirectory;
            return o;
        }
    }
}
