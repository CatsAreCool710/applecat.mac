// AppleCat, an accessible IRC client for macOS
// Copyright (C) 2026 Jeremiah Ticket
//
// This program is free software: you can redistribute it and/or modify it under
// the terms of the GNU General Public License as published by the Free Software
// Foundation, either version 3 of the License, or (at your option) any later
// version.
//
// This program is distributed in the hope that it will be useful, but WITHOUT ANY
// WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
// PARTICULAR PURPOSE. See the GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License along with
// this program. If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-or-later

using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Mac;

namespace AppleCat.Tests;

public sealed class RotorTests
{
    [Theory]
    [InlineData(StepTo.Link, true)]
    [InlineData(StepTo.Link, false)]
    [InlineData(StepTo.Mention, true)]
    [InlineData(StepTo.Mention, false)]
    public void The_rotor_and_the_keys_find_the_same_message(StepTo kind, bool back) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var here = app.Network.OpenChat("ann");
        var lines = new[] { Line(app, "one"), Line(app, "me", mention: true), Line(app, "https://example.org/cats"), Line(app, "four") };
        var from = back ? lines.Length : 0;
        var at = Stepping.Find(here, lines, from, back, kind).At;
        Assert.True(at > 0);
        Assert.Equal(at, RotorSearch.Find(here, lines, from, back, kind));
        Assert.Equal(-1, RotorSearch.Find(here, lines, at, back, kind));
    });

    [Fact]
    public void The_unread_rotor_only_finds_a_message_still_in_the_list() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var here = app.Network.OpenChat("ann");
        var first = Line(app, "first");
        here.Lines.Add(first);
        here.MissedFrom(first);
        ChatLine? selected = null;
        app.App.LineAsked += (_, line) => selected = line;
        Assert.True(app.App.Finding.GoToFirstUnread(here));
        var at = RotorSearch.Find(here, here.Lines, here.Lines.Count, true, null);
        Assert.True(at >= 0);
        Assert.Same(selected, here.Lines[at]);
        Assert.Equal(-1, RotorSearch.Find(here, [], 0, true, null));
    });

    private static ChatLine Line(TestApp app, string text, bool mention = false) =>
        new(app.App.Wording) { Sender = "ann", Kind = LineKind.Message, Level = Levels.Msgs, Text = text, Time = DateTimeOffset.UtcNow, IsMention = mention };
}
