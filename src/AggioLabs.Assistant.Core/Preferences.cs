// Preferences.cs - AggioLabs.Assistant.Core: the choices of the palette, and the API key of the user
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
// Kept in the working folder of the host (Cli.Workspace), for this user of Windows only:
//   - Preferences.json: the model chosen (its id), whether pay-per-use billing is allowed
//     (off until the user turns it on), the address of Ollama and whether agents outside
//     the application may ask to connect (off until the user turns it on);
//   - OpenAI.key: the API key of OpenAI, encrypted for this user of Windows (DPAPI), never in
//     clear on the disk, in a setting or in a message, and never sent anywhere but to OpenAI.
// Claude Code keeps nothing here: it runs with no tool, so it reads no file of this folder.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AggioLabs.Assistant.Core
{
    public static class Preferences
    {
        public const string DefaultOllama = "http://localhost:11434";

        static string File_ => Path.Combine(Cli.Workspace(), "Preferences.json");
        static string KeyFile => Path.Combine(Cli.Workspace(), "OpenAI.key");

        static Dictionary<string, object> Read()
        {
            try { return File.Exists(File_) ? JsonText.TryParse(File.ReadAllText(File_, Encoding.UTF8)) as Dictionary<string, object> ?? new Dictionary<string, object>() : new Dictionary<string, object>(); }
            catch { return new Dictionary<string, object>(); }
        }

        static void Write(string key, object value)
        {
            var o = Read();
            o[key] = value;
            File.WriteAllText(File_, JsonText.Write(o), new UTF8Encoding(false));
        }

        // The model chosen, shown in the palette (a preview hidden falls back to the first).
        public static ModelChoice Model
        {
            get
            {
                var m = ModelCatalog.Find(JsonText.Text(Read(), "model") ?? "");
                return m != null && ModelCatalog.Shown().Contains(m) ? m : ModelCatalog.Default;
            }
            set => Write("model", value.Id);
        }

        // Pay-per-use billing allowed by the user (an API key billed for each use): off until
        // they turn it on.
        public static bool PayPerUse
        {
            get => JsonText.Get(Read(), "payPerUse") is bool b && b;
            set => Write("payPerUse", value);
        }

        // Agents outside the application (Claude Code in a project folder, Codex...) allowed
        // to ask for a connection by the named pipe of the server (Pipe.cs): off until the user
        // turns it on; each connection is still approved on a card (Clients.cs).
        public static bool ExternalAgents
        {
            get => JsonText.Get(Read(), "externalAgents") is bool b && b;
            set => Write("externalAgents", value);
        }

        public static string OllamaUrl
        {
            get
            {
                var u = JsonText.Text(Read(), "ollamaUrl");
                return string.IsNullOrWhiteSpace(u) ? DefaultOllama : u.TrimEnd('/');
            }
            set => Write("ollamaUrl", value);
        }

        // ---- the API key of OpenAI ----------------------------------------------------

        public static bool HasKey => File.Exists(KeyFile);

        public static string Key()
        {
            try { return HasKey ? Unprotect(File.ReadAllBytes(KeyFile)) : null; }
            catch { return null; }
        }

        // Keeps the key encrypted; an empty key removes it.
        public static void SetKey(string key)
        {
            key = (key ?? "").Trim();
            if (key == "") { if (HasKey) File.Delete(KeyFile); return; }
            File.WriteAllBytes(KeyFile, Protect(key));
        }

        // How the key is encrypted: DPAPI for this user of Windows (a test gives its own).
        public static Func<string, byte[]> Protect = Dpapi.Protect;
        public static Func<byte[], string> Unprotect = Dpapi.Unprotect;
    }

    static class Dpapi
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AggioLabs.Assistant.OpenAI");

        [StructLayout(LayoutKind.Sequential)]
        struct Blob { public int Size; public IntPtr Data; }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptProtectData(ref Blob data, string desc, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptUnprotectData(ref Blob data, IntPtr desc, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr mem);

        const int UiForbidden = 0x1;

        public static byte[] Protect(string text) => Run(Encoding.UTF8.GetBytes(text), true);
        public static string Unprotect(byte[] data) => Encoding.UTF8.GetString(Run(data, false));

        static byte[] Run(byte[] input, bool protect)
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) throw new PlatformNotSupportedException("The API key is kept only on Windows.");
            var hIn = GCHandle.Alloc(input, GCHandleType.Pinned);
            var hEn = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
            try
            {
                var a = new Blob { Size = input.Length, Data = hIn.AddrOfPinnedObject() };
                var e = new Blob { Size = Entropy.Length, Data = hEn.AddrOfPinnedObject() };
                Blob o;
                bool ok = protect
                    ? CryptProtectData(ref a, "AggioAssistant", ref e, IntPtr.Zero, IntPtr.Zero, UiForbidden, out o)
                    : CryptUnprotectData(ref a, IntPtr.Zero, ref e, IntPtr.Zero, IntPtr.Zero, UiForbidden, out o);
                if (!ok) throw new InvalidOperationException("Unable to " + (protect ? "encrypt" : "decrypt") + " the API key (" + Marshal.GetLastWin32Error() + ").");
                try
                {
                    var r = new byte[o.Size];
                    Marshal.Copy(o.Data, r, 0, o.Size);
                    return r;
                }
                finally { LocalFree(o.Data); }
            }
            finally { hIn.Free(); hEn.Free(); }
        }
    }
}
