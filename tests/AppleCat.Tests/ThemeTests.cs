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

public sealed class ThemeTests
{
    private static string Read(string file)
    {
        var at = AppContext.BaseDirectory;
        while (at is not null && !Directory.Exists(Path.Combine(at, "applecat.core", "src")))
        {
            at = Path.GetDirectoryName(at);
        }

        Assert.SkipWhen(at is null, "The tests run without the files they were made from");
        return File.ReadAllText(Path.Combine(at!, "src", "AppleCat.Mac", file));
    }

    [Fact]
    public void The_selection_mark_stands_out_on_selected_and_other_rows()
    {
        foreach (var theme in ColorThemes.Own.Prepend(null))
        {
            foreach (var dark in new[] { false, true })
            {
                foreach (var strong in new[] { false, true })
                {
                    var colors = WindowColors.Of(new Preferences { ColorTheme = theme, HasHighContrast = strong }, dark);
                    Assert.All([colors.Back, colors.Selected], row => Assert.True(
                        ReadableColors.Contrast(row, colors.Accent) >= 3, $"{theme?.Name}: {colors.Accent} on {row}"));
                }
            }
        }
    }

    [Fact]
    public void The_selection_has_a_mark_even_without_the_keyboard()
    {
        var rows = Read("RowsView.cs");
        Assert.Contains("if (!Emphasized)", rows, StringComparison.Ordinal);
        Assert.Contains("Theme.SelectionWidth", rows, StringComparison.Ordinal);
        Assert.Contains("SelectionWidth = p.HasThickFocus ? 6 : 4", Read("Theme.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_display_change_updates_every_window_even_when_the_colors_stay()
    {
        var main = Read("MainWindow.cs");
        Assert.Contains("NSWorkspace.DisplayOptionsDidChangeNotification", main, StringComparison.Ordinal);
        var look = main[main.IndexOf("private void OnSystemLook()", StringComparison.Ordinal)..];
        var update = look[..look.IndexOf("if (was != Theme.Colors)", StringComparison.Ordinal)];
        Assert.Contains("foreach (var window in All)", update, StringComparison.Ordinal);
        Assert.Contains("window._window.AlphaValue =", update, StringComparison.Ordinal);
    }

    [Fact]
    public void The_controls_keep_the_look_of_the_system_until_there_are_colors_for_them()
    {
        Assert.False(Theme.Follows(new()));
        Assert.False(Theme.Follows(new() { Theme = ThemeChoice.Dark }));
        Assert.False(Theme.Follows(new() { Colors = { ["link"] = "#112233" } }));
        Assert.True(Theme.Follows(new() { HasHighContrast = true }));
        Assert.True(Theme.Follows(new() { Colors = { [ChatColors.Window[0].Name] = "#112233" } }));
        Assert.All(ColorThemes.Own, t => Assert.True(Theme.Follows(new() { ColorTheme = t })));
    }

    [Theory]
    [InlineData(false, ReadableColors.Enough)]
    [InlineData(true, ReadableColors.Strong)]
    public void Text_in_messages_can_be_read_on_each_of_their_backgrounds(bool hasHighContrast, double least)
    {
        foreach (var theme in ColorThemes.Own.Prepend(null))
        {
            foreach (var isDark in new[] { false, true })
            {
                var preferences = new Preferences { ColorTheme = theme, HasHighContrast = hasHighContrast, ShadesRows = true };
                var colors = WindowColors.Of(preferences, isDark);
                foreach (var (isMention, own) in new[] { (false, colors.Shade), (true, colors.Mention) })
                {
                    var hardest = Theme.Hardest(preferences, colors, isMention);
                    foreach (var isTime in new[] { false, true })
                    {
                        var text = Theme.InMessages(preferences, colors, hardest, isTime);
                        Assert.All([colors.Back, colors.Selected, own], b => Assert.True(ReadableColors.Contrast(b, text) >= least, $"{theme?.Name}: {text} on {b}, {ReadableColors.Contrast(b, text)}"));
                    }
                }
            }
        }
    }

    [Fact]
    public void The_accent_color_of_the_system_leaves_the_controls_to_the_system()
    {
        var before = Accents.System;
        try
        {
            Accents.System = Rgb.From(0x336699);
            Assert.False(Theme.Follows(new() { FollowsSystemAccent = true }));
            Assert.True(Theme.Follows(new() { FollowsSystemAccent = true, ColorTheme = ColorThemes.Own[0] }));
            Assert.True(Theme.Follows(new() { Colors = { ["accent"] = "#112233" } }));
        }
        finally
        {
            Accents.System = before;
        }
    }

    /// <summary>The system's own lists, selected rows, tabs and windows have these colors.</summary>
    [Theory]
    [InlineData(false, new[] { 0xFFFFFF, 0xECECEC, 0xDCDCDC })]
    [InlineData(true, new[] { 0x1E1E1E, 0x323232, 0x464646 })]
    public void Colors_in_lists_can_be_read_where_the_system_draws_them(bool isDark, int[] behind) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        foreach (var isStrong in new[] { false, true })
        {
            // While the system increases the contrast, the controls are still its own.
            var preferences = new Preferences { HasHighContrast = isStrong };
            var rows = Theme.RowsOf(preferences, WindowColors.Of(preferences, isDark), isPainted: false);
            var least = isStrong ? ReadableColors.Strong : ReadableColors.Enough;
            foreach (var kind in Enum.GetValues<ActivityKind>())
            {
                Check(rows.Of(kind), least);
            }

            foreach (var color in new[] { "#FFFF00", "#000080", "#808080", "#FFFFFF", "#000000" })
            {
                app.Network.SetNickColor("ann", color);
                app.Network.Config.Color = color;
                Check(rows.OfNick(app.Network, "ann"), least);
                Check(rows.MarkOf(app.Network.Server), ReadableColors.Mark);
            }
        }

        void Check(Rgb? color, double least) => Assert.All(behind, b => Assert.True(color is not { } its || ReadableColors.Contrast(Rgb.From(b), its) >= least, $"{color} on {b:X6}"));
    });
}
