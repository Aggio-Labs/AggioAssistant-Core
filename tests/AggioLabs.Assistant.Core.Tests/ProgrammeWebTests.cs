// The prototype of the programme editor (bubble diagram), web/programme: its example and its
// format stay in step. The editor is HTML without dependency; these tests read its files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

public class ProgrammeWebTests
{
    static string Folder()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var f = Path.Combine(d.FullName, "web", "programme");
            if (Directory.Exists(f)) return f;
        }
        throw new DirectoryNotFoundException("web/programme");
    }

    static JsonElement Read(string name) => JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder(), name))).RootElement;

    [Fact]
    public void ExampleHasTheFormatOfTheSchema()
    {
        var schema = Read("programme.schema.json");
        var format = schema.GetProperty("properties").GetProperty("format").GetProperty("const").GetString();
        Assert.Equal("aggioassistant.programme/1", format);
        Assert.Equal(format, Read("exemple-maison.json").GetProperty("format").GetString());
    }

    [Fact]
    public void ExampleLinksNameItsRoomsWithKnownRelations()
    {
        var ex = Read("exemple-maison.json");
        var relations = Read("programme.schema.json").GetProperty("properties").GetProperty("links")
            .GetProperty("items").GetProperty("properties").GetProperty("relation").GetProperty("enum")
            .EnumerateArray().Select(e => e.GetString()).ToHashSet();
        var ids = ex.GetProperty("rooms").EnumerateArray().Select(r => r.GetProperty("id").GetString()).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        var zones = ex.GetProperty("zones").EnumerateArray().Select(z => z.GetProperty("id").GetString()).ToHashSet();
        foreach (var r in ex.GetProperty("rooms").EnumerateArray())
        {
            Assert.True(r.GetProperty("area").GetDouble() > 0);
            Assert.Contains(r.GetProperty("zone").GetString(), zones);
        }
        var pairs = new HashSet<string>();
        foreach (var l in ex.GetProperty("links").EnumerateArray())
        {
            string a = l.GetProperty("a").GetString(), b = l.GetProperty("b").GetString();
            Assert.Contains(a, ids);
            Assert.Contains(b, ids);
            Assert.NotEqual(a, b);
            Assert.Contains(l.GetProperty("relation").GetString(), relations);
            Assert.True(pairs.Add(string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a), "two links " + a + " " + b);
        }
    }

    [Fact]
    public void EditorHoldsTheSameExampleAsItsFile()
    {
        var html = File.ReadAllText(Path.Combine(Folder(), "index.html"));
        var m = Regex.Match(html, @"const EXAMPLE = (\{[\s\S]*?\n\});");
        Assert.True(m.Success);
        var inline = JsonDocument.Parse(m.Groups[1].Value).RootElement;
        Assert.Equal(Read("exemple-maison.json").GetRawText().Replace(" ", "").Replace("\n", "").Replace("\r", ""),
            inline.GetRawText().Replace(" ", "").Replace("\n", "").Replace("\r", ""));
    }

    // The templates of the editor, held inline in index.html: two at least per type of project, each a
    // programme of the format whose links name its rooms and stay on one floor or go through a stair
    // or an elevator, every name given in English and French.
    [Fact]
    public void EditorTemplatesAreProgrammesOfTheFormat()
    {
        var html = File.ReadAllText(Path.Combine(Folder(), "index.html"));
        var m = Regex.Match(html, @"const TEMPLATES = (\[[\s\S]*?\n\]);");
        Assert.True(m.Success);
        var templates = JsonDocument.Parse(m.Groups[1].Value).RootElement.EnumerateArray().ToList();
        foreach (var type in new[] { "single-family", "multiplex", "apartment-tower" })
            Assert.True(templates.Count(t => t.GetProperty("type").GetString() == type) >= 2, type);
        var relations = Read("programme.schema.json").GetProperty("properties").GetProperty("links")
            .GetProperty("items").GetProperty("properties").GetProperty("relation").GetProperty("enum")
            .EnumerateArray().Select(e => e.GetString()).ToHashSet();
        foreach (var t in templates)
        {
            var id = t.GetProperty("id").GetString();
            Assert.NotEmpty(t.GetProperty("name").GetProperty("en").GetString());
            Assert.NotEmpty(t.GetProperty("name").GetProperty("fr").GetString());
            var p = t.GetProperty("programme");
            Assert.Equal("aggioassistant.programme/1", p.GetProperty("format").GetString());
            Assert.Equal(t.GetProperty("type").GetString(), p.GetProperty("project").GetProperty("type").GetString());
            var levels = p.GetProperty("levels").EnumerateArray().Select(l => l.GetProperty("id").GetString()).ToHashSet();
            var zones = p.GetProperty("zones").EnumerateArray().Select(z => z.GetProperty("id").GetString()).ToHashSet();
            var rooms = p.GetProperty("rooms").EnumerateArray().ToDictionary(r => r.GetProperty("id").GetString());
            Assert.Contains(rooms.Values, r => r.TryGetProperty("isEntrance", out _));
            foreach (var r in rooms.Values)
            {
                // A circulation bubble has no area: the plan sizes it.
                if (r.TryGetProperty("circulation", out _)) Assert.False(r.TryGetProperty("area", out _), id + ": circulation with an area");
                else Assert.True(r.GetProperty("area").GetDouble() > 0);
                Assert.NotEmpty(r.GetProperty("name").GetProperty("en").GetString());
                if (r.TryGetProperty("zone", out var z)) Assert.Contains(z.GetString(), zones);
                if (!r.TryGetProperty("vertical", out _)) Assert.Contains(r.GetProperty("level").GetString(), levels);
            }
            // A stair or an elevator set in a room, or between two, on a floor: rooms of that floor.
            foreach (var r in rooms.Values)
            {
                if (!r.TryGetProperty("host", out var host)) continue;
                Assert.True(r.TryGetProperty("vertical", out _), id + ": host on a room that is not a stair or an elevator");
                foreach (var h in host.EnumerateObject())
                {
                    Assert.Contains(h.Name, levels);
                    var ids = h.Value.ValueKind == JsonValueKind.Array ? h.Value.EnumerateArray().Select(x => x.GetString()).ToList() : new List<string> { h.Value.GetString() };
                    Assert.InRange(ids.Count, 1, 2);
                    foreach (var x in ids) Assert.True(rooms.ContainsKey(x) && rooms[x].GetProperty("level").GetString() == h.Name, id + ": host " + x);
                }
            }
            var pairs = new HashSet<string>();
            foreach (var l in p.GetProperty("links").EnumerateArray())
            {
                string a = l.GetProperty("a").GetString(), b = l.GetProperty("b").GetString();
                Assert.True(rooms.ContainsKey(a) && rooms.ContainsKey(b), id + ": " + a + " " + b);
                Assert.Contains(l.GetProperty("relation").GetString(), relations);
                Assert.True(pairs.Add(string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a), id + ": two links " + a + " " + b);
                JsonElement A = rooms[a], B = rooms[b];
                if (!A.TryGetProperty("vertical", out _) && !B.TryGetProperty("vertical", out _))
                    Assert.True(A.GetProperty("level").GetString() == B.GetProperty("level").GetString(), id + ": " + a + " and " + b + " on two floors");
            }
        }
    }
}
