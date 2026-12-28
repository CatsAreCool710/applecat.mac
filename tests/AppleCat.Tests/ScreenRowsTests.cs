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
using AppleCat.Forms;

namespace AppleCat.Tests;

/// <summary>What the list of messages counts to know where the user is in it.</summary>
public sealed class ScreenRowsTests
{
    [Fact]
    public void Rows_of_different_heights_are_counted_as_rows()
    {
        // A picture 200 high, then lines of 20. The screen begins in the middle of the picture.
        (int, double, double)[] rows = [(0, -120, 20), (1, -100, 200), (2, 100, 20), (3, 120, 20)];
        Assert.Equal(new ScreenRows(8.25, 0.25), ScreenRows.Of(10, rows, 50));
        Assert.Equal(new ScreenRows(8, 0.5), ScreenRows.Of(10, rows, 100));
        Assert.Equal(new ScreenRows(6.5, 2), ScreenRows.Of(10, rows, 130));

        // In any order, and one without a height yet doesn't count.
        Assert.Equal(new ScreenRows(6.5, 2), ScreenRows.Of(10, rows.Reverse().Append((9, 10, 0)), 130));
        Assert.Equal(new ScreenRows(10, 0), ScreenRows.Of(10, [], 130));
    }

    [Fact]
    public void A_distance_from_the_bottom_is_a_number_of_rows()
    {
        double?[] heights = [20, 200, 40, null];
        Assert.Equal((0, 0.5, 1.5, 2.5), (ScreenRows.In(0.4, heights), ScreenRows.In(10, heights), ScreenRows.In(120, heights), ScreenRows.In(240, heights)));
        Assert.Equal((3, double.PositiveInfinity), (ScreenRows.In(260, heights), ScreenRows.In(300, heights)));
        Assert.True(ScrollRules.IsAtEnd(ScreenRows.In(220, heights)));
        Assert.False(ScrollRules.IsAtEnd(ScreenRows.In(230, heights)));
    }

    [Fact]
    public void The_way_to_the_first_unread_message_says_since_when() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var time = new DateTimeOffset(2026, 5, 4, 14, 5, 0, TimeSpan.Zero);
        var line = new ChatLine(app.App.Wording) { Time = time, Kind = LineKind.Message, Sender = "ann", Text = "hi" };
        Assert.Equal("Jump to first unread, from " + time.ToLocalTime().ToString("t", System.Globalization.CultureInfo.CurrentCulture), ScreenRows.ToUnread(line));
        Assert.Equal("Jump to first unread", ScreenRows.ToUnread(null));
    });

    [Fact]
    public void How_the_list_moves_is_in_the_settings() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        static T Find<T>(Pages pages, string name)
            where T : Field => pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields).OfType<T>().First(f => f.Name.StartsWith(name, StringComparison.Ordinal));
        var pages = SettingsPages.Make(new(app.App, []) { Traits = WindowTraits.Card }, new Answers());
        Find<TextField>(pages, "Show Jump to latest").Value = "0";
        Find<CheckField>(pages, "Show Jump to first unread").Value = false;
        Find<CheckField>(pages, "Draw with the graphics card").Value = false;
        pages.Accept();
        var p = app.App.Preferences;
        Assert.Equal((0, false, false), (p.JumpsToLatestAfter, p.JumpsToUnread, p.UsesGraphicsCard));

        // A Mac always draws that way.
        Assert.DoesNotContain(SettingsPages.Make(new(app.App, []), new Answers()).All.SelectMany(a => a.Tabs).SelectMany(t => t.Fields), f => f.Name.StartsWith("Draw with", StringComparison.Ordinal));
    });
}
