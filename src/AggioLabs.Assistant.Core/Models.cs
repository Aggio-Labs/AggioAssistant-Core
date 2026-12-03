// Models.cs - AggioLabs.Assistant.Core: the models the palette offers, and what a conversation is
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
// The palette talks to a model through IChat, whatever runs it:
//   - Claude (Sonnet, Opus), through Claude Code signed in by the user with their own Claude
//     account (Chat.cs), as before;
//   - a local model of Ollama (Qwen3, Llama), on the computer of the user, nothing sent
//     anywhere, no account and no key (ApiChat.cs, OllamaWire);
//   - GPT of OpenAI, through its API with a key of the user, billed by OpenAI for each use
//     (ApiChat.cs, OpenAiWire): a preview, never shown until the host asks for it
//     (ModelCatalog.ShowPreview), and refused until the user allows pay-per-use billing.
// The tools are the same for every model (ToolCalls.Run): a read runs, a write is approved on
// its card first.

using System;
using System.Collections.Generic;
using System.Linq;

namespace AggioLabs.Assistant.Core
{
    // A conversation with a model: the palette sends the text of the user, and is told what the
    // model writes, the tools it uses and the end of its turn.
    public interface IChat
    {
        string Model { get; set; }
        bool Busy { get; }
        List<KeyValuePair<string, string>> Transcript { get; }   // role, text

        event Action<string> Delta;         // text written so far added to the message
        event Action<string> Message;       // a message written whole
        event Action<string, bool> TurnEnd; // the end of a turn: its error (null when none), sign-in or key needed
        event Action<string> KeySource;     // an API key used in place of the subscription (Claude Code)
        event Action<string> ToolUse;       // a tool of the host called by the model (its short name)

        void Send(string text);
        void Stop();
        void Reset();
        void Resume(Dictionary<string, object> last);
    }

    // Who runs a model.
    public enum Provider { Claude, Ollama, OpenAI }

    // A model of the palette: its id in the settings (claude:sonnet, ollama:qwen3:8b,
    // openai:gpt-6.2-astra), its label, who runs it, its name for them, whether it sees images
    // (capture_view is given only then) and whether it is a preview, hidden until asked for.
    public sealed class ModelChoice
    {
        public string Label, Name;
        public Provider Provider;
        public bool Vision, Preview;

        public string Id => (Provider == Provider.Claude ? "claude" : Provider == Provider.Ollama ? "ollama" : "openai") + ":" + Name;
        public bool Local => Provider == Provider.Ollama;
        public bool PayPerUse => Provider == Provider.OpenAI;
    }

    public static class ModelCatalog
    {
        public static readonly List<ModelChoice> All = new List<ModelChoice>
        {
            new ModelChoice { Label = "Claude Sonnet", Name = "sonnet", Provider = Provider.Claude, Vision = true },
            new ModelChoice { Label = "Claude Opus", Name = "opus", Provider = Provider.Claude, Vision = true },
            new ModelChoice { Label = "Qwen3 8B (local)", Name = "qwen3:8b", Provider = Provider.Ollama },
            new ModelChoice { Label = "Qwen3 14B (local)", Name = "qwen3:14b", Provider = Provider.Ollama },
            new ModelChoice { Label = "Llama 3.1 8B (local)", Name = "llama3.1:8b", Provider = Provider.Ollama },
            new ModelChoice { Label = "GPT-6.2 Astra", Name = "gpt-6.2-astra", Provider = Provider.OpenAI, Vision = true, Preview = true },
            new ModelChoice { Label = "GPT-6.2 Sol", Name = "gpt-6.2-sol", Provider = Provider.OpenAI, Vision = true, Preview = true },
        };

        // The previews (GPT) are offered only once the host turns this on, when they are tried.
        public static bool ShowPreview;

        public static List<ModelChoice> Shown() => All.Where(m => !m.Preview || ShowPreview).ToList();

        public static ModelChoice Find(string id) => All.FirstOrDefault(m => m.Id == id);

        public static ModelChoice Default => All[0];
    }
}
