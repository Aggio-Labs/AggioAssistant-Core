// JsonTextTests.cs - the tests of AggioLabs.Assistant.Core: the JSON reader and writer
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

using System;
using System.Collections.Generic;
using Xunit;

// The core keeps a host and the approvals in static fields: one test at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace AggioLabs.Assistant.Core.Tests
{
    public class JsonTextTests
    {
        [Fact]
        public void ParsesObjectsArraysAndScalars()
        {
            var v = JsonText.Parse("{\"a\": [1, 2.5, -3e2], \"b\": {\"c\": true, \"d\": null}, \"e\": \"x\"}");
            var d = Assert.IsType<Dictionary<string, object>>(v);
            var a = Assert.IsType<List<object>>(d["a"]);
            Assert.Equal(new object[] { 1.0, 2.5, -300.0 }, a.ToArray());
            Assert.Equal(true, JsonText.Get(v, "b", "c"));
            Assert.Null(JsonText.Get(v, "b", "d"));
            Assert.Equal("x", JsonText.Text(v, "e"));
        }

        [Fact]
        public void ReadsEscapesAndUnicode()
        {
            Assert.Equal("a\"b\\c\nd\u00e9\U0001F600", JsonText.Parse("\"a\\\"b\\\\c\\nd\\u00e9\\ud83d\\ude00\""));
        }

        [Fact]
        public void WritesWhatItReads()
        {
            var o = new Dictionary<string, object>
            {
                ["text"] = "quote \" backslash \\ line\nend é",
                ["int"] = 42,
                ["long"] = 12345678901L,
                ["real"] = 0.1,
                ["yes"] = true,
                ["none"] = null,
                ["list"] = new List<object> { "x", 1, false },
            };
            var back = JsonText.Parse(JsonText.Write(o)) as Dictionary<string, object>;
            Assert.NotNull(back);
            Assert.Equal(o["text"], back["text"]);
            Assert.Equal(42.0, back["int"]);
            Assert.Equal(12345678901.0, back["long"]);
            Assert.Equal(0.1, back["real"]);
            Assert.Equal(true, back["yes"]);
            Assert.Null(back["none"]);
            Assert.Equal(new object[] { "x", 1.0, false }, ((List<object>)back["list"]).ToArray());
        }

        [Fact]
        public void WritesNumbersWithoutTheCultureOfTheComputer()
        {
            var was = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("fr-CA");
                Assert.Equal("[1.5]", JsonText.Write(new List<object> { 1.5 }));
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = was; }
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("{\"a\":")]
        [InlineData("[1, 2] x")]
        [InlineData("not json")]
        public void TryParseGivesNullForWhatIsNotJson(string s)
        {
            Assert.Null(JsonText.TryParse(s));
        }

        [Fact]
        public void ParseThrowsOnTextAfterTheValue()
        {
            Assert.Throws<FormatException>(() => JsonText.Parse("{} {}"));
        }

        [Fact]
        public void GetFollowsKeysAndStopsAtMissingOnes()
        {
            var v = JsonText.Parse("{\"a\":{\"b\":\"c\"}}");
            Assert.Equal("c", JsonText.Text(v, "a", "b"));
            Assert.Null(JsonText.Get(v, "a", "x", "y"));
            Assert.Null(JsonText.Text(v, "a"));
        }
    }
}
