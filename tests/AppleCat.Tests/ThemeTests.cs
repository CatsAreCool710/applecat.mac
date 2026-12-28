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
using AppleCat.Mac;

namespace AppleCat.Tests;

public sealed class ThemeTests
{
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
}
