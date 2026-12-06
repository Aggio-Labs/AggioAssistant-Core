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
}
