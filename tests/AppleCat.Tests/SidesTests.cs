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

using System.Text.RegularExpressions;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Forms;

namespace AppleCat.Tests;

/// <summary>Where the lists are, and what goes in a narrow window.</summary>
public sealed class SidesTests
{
    private static (double, double) Fit(double width, bool hides = true, bool keepsTree = false, bool keepsPeople = false, double scale = 1) =>
        Sides.Fit(width, 250, 200, 240, scale, hides, keepsTree, keepsPeople);

    [Fact]
    public void Lists_get_narrower_and_then_go()
    {
        var both = 240 + (2 * SplitLook.Between);
        Assert.Equal((250, 200), Fit(both + 450));
        Assert.Equal((185, 150), Fit(both + 335));
        Assert.Equal((120, 100), Fit(both + 220));
        Assert.Equal((219, 0), Fit(both + 219));
        Assert.Equal((0, 0), Fit(both + 119));
        Assert.Equal((250, 200), Fit(0));
        Assert.Equal((0, 0), Fit(both + 239, scale: 2));
    }

    [Fact]
    public void One_that_the_user_is_in_stays()
    {
        var both = 240 + (2 * SplitLook.Between);
        Assert.Equal((0, 100), Fit(both, keepsPeople: true));
        Assert.Equal((120, 0), Fit(both, keepsTree: true));
        Assert.Equal((120, 100), Fit(both, hides: false));
    }

    [Theory]
    [InlineData(Side.Left, Side.Right)]
    [InlineData(Side.Right, Side.Left)]
    [InlineData(Side.Left, Side.Left)]
    [InlineData(Side.Right, Side.Right)]
    public void The_nick_list_is_next_to_the_messages(Side tree, Side people)
    {
        var b = SplitLook.Between;
        var at = Sides.Lay(1000, 250, 200, tree, people);
        Assert.Equal(1000 - 450 - (2 * b), at.Area);
        var row = new[] { (at.TreeAt, 250), (at.TreeSizerAt, b), (at.PeopleAt, 200), (at.PeopleSizerAt, b), (at.AreaAt, at.Area) }.Order().ToList();
        Assert.Equal(1000, row.Aggregate(0, (sum, part) =>
        {
            Assert.Equal(sum, part.Item1);
            return sum + part.Item2;
        }));
        Assert.True(tree != people || Math.Abs(at.PeopleAt - at.AreaAt) < Math.Abs(at.TreeAt - at.AreaAt) + 1000);
        Assert.Equal((1000, 0), (Sides.Lay(1000, 0, 0, tree, people).Area, Sides.Lay(1000, 0, 0, tree, people).AreaAt));
    }

    [Fact]
    public void A_step_moves_the_edge_the_way_it_points()
    {
        Assert.Equal((270, 230), (Sides.Step(250, 1, Side.Left), Sides.Step(250, 1, Side.Right)));
        var preferences = new Preferences();
        Sides.Keep(preferences, isTree: true, 10);
        Sides.Keep(preferences, isTree: false, 5000);
        Assert.Equal((Sides.LeastTree, 1000), (preferences.TreeWidth, preferences.NickListWidth));
    }

    private static Pages Other() => new("One");

    [Fact]
    public void Dialogs_keep_their_size_by_what_makes_them() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        DialogSizes.App = app.App;
        try
        {
            Pages One(string title) => Pages.Reading(title, _ => { });
            Assert.Equal(One("a secret").Kind, One("One").Kind);
            Assert.DoesNotContain("secret", One("a secret").Kind, StringComparison.Ordinal);
            Assert.DoesNotContain('/', One("One").Kind);
            Assert.NotEqual(One("One").Kind, Other().Kind);
            Assert.Equal((520, 360), DialogSizes.Of(One("a"), (520, 360)));

            // Opened and closed as it was, nothing is kept.
            DialogSizes.Keep(One("a"), (520, 360), (520, 360), (520, 360));
            Assert.Empty(app.App.Settings.DialogSizes);
            DialogSizes.Keep(One("a"), (520, 360), (520, 360), (700, 400));
            Assert.Equal((700, 400), DialogSizes.Of(One("b"), (520, 360)));
            Assert.Equal((520, 360), DialogSizes.Of(Other(), (520, 360)));
            app.App.Preferences.TextScale = 2;
            Assert.Equal((1400, 800), DialogSizes.Of(One("b"), (520, 360)));
            app.App.Preferences.KeepsDialogSizes = false;
            Assert.Equal((520, 360), DialogSizes.Of(One("b"), (520, 360)));
        }
        finally
        {
            DialogSizes.App = null;
        }
    });

    [Fact]
    public void The_own_nick_is_shown_while_connected() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        Assert.Null(OwnNick.Of(app.Network.Server));
        Assert.Null(OwnNick.Of(null));
    });

    /// <summary>The message box uses the menu AppKit offers. Its delegate is a property on NSTextView.</summary>
    [Fact]
    public void Send_is_added_once_to_the_message_box_menu()
    {
        var at = AppContext.BaseDirectory;
        while (at is not null && !Directory.Exists(Path.Combine(at, "applecat.core", "src")))
        {
            at = Path.GetDirectoryName(at);
        }

        Assert.SkipWhen(at is null, "The tests run without the files they were made from");
        var folder = Path.Combine(at!, "src", "AppleCat.Mac");
        var text = File.ReadAllText(Path.Combine(folder, "WriteBox.cs"));
        Assert.Contains("View.MenuForEvent = (_, menu, _, _) => WithSend(menu, Send)", text, StringComparison.Ordinal);
        Assert.Contains("menu.ItemWithTitle(\"Send\") is null", text, StringComparison.Ordinal);
        Assert.Contains("Views.Later(send), _ => !string.IsNullOrEmpty(View.Value)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("override NSMenu? MenuForEvent", File.ReadAllText(Path.Combine(folder, "Dropping.cs")), StringComparison.Ordinal);
    }

    /// <summary>What can be dragged is for the mouse. This looks at the text of the program, as no window opens in the tests.</summary>
    [Fact]
    public void Tab_never_stops_at_an_edge()
    {
        var at = AppContext.BaseDirectory;
        while (at is not null && !Directory.Exists(Path.Combine(at, "applecat.core", "src")))
        {
            at = Path.GetDirectoryName(at);
        }

        Assert.SkipWhen(at is null, "The tests run without the files they were made from");
        var folder = Path.Combine(at!, "src", "AppleCat.Mac");
        var all = File.ReadAllText(Path.Combine(folder, "SplitArea.cs"));
        var sizer = all[all.IndexOf("class SplitSizer", StringComparison.Ordinal)..];
        Assert.Contains("override bool AcceptsFirstResponder() => false;", sizer, StringComparison.Ordinal);
        Assert.Contains("override bool CanBecomeKeyView => false;", sizer, StringComparison.Ordinal);
        Assert.DoesNotContain("MakeFirstResponder", sizer, StringComparison.Ordinal);
        Assert.DoesNotContain("Sizer", Regex.Match(File.ReadAllText(Path.Combine(folder, "SideArea.cs")), "NSView> Order => .*").Value, StringComparison.Ordinal);
        Assert.DoesNotContain("sizer", Regex.Match(File.ReadAllText(Path.Combine(folder, "SplitArea.cs")), "NSView> Order => .*").Value, StringComparison.OrdinalIgnoreCase);
    }
}
