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

using AppleCat.Core.Tests;
using AppleCat.Mac;

namespace AppleCat.Tests;

public sealed class TabTests
{
    [Fact]
    public void Closing_a_tab_leaves_the_keyboard_at_the_same_place_or_the_last_one() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var a = t.Network.OpenChat("ann");
        var b = t.Network.OpenChat("bob");
        var c = t.Network.OpenChat("cat");
        var middle = TabChanges.For([a, b, c], a, [a, c], a, b, false);
        Assert.True(middle.Moves);
        Assert.Same(c, middle.Next);
        Assert.Same(b, TabChanges.For([a, b, c], a, [a, b], a, c, false).Next);
        Assert.False(TabChanges.For([a, b, c], a, [b, a], a, b, false).Moves);
        Assert.False(TabChanges.For([a, b], a, [a], a, null, false).Moves);
        var empty = TabChanges.For([a], a, [], null, a, false);
        Assert.True(empty.Moves);
        Assert.Null(empty.Next);
    });

    [Fact]
    public void Only_new_and_changed_tabs_are_drawn_and_hidden_ones_are_released() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var a = t.Network.OpenChat("ann");
        var b = t.Network.OpenChat("bob");
        var c = t.Network.OpenChat("cat");
        var hidden = TabChanges.For([a, b], a, [a, b, c], b, a, true);
        Assert.Empty(hidden.Order);
        Assert.Empty(hidden.Draw);
        Assert.True(hidden.Moves);
        Assert.Null(hidden.Next);
        Assert.Equal([a, b, c], TabChanges.For([], a, [a, b, c], b, null, false).Draw);
        Assert.Empty(TabChanges.For([a, b], a, [b, a], a, b, false).Draw);
        Assert.Equal([c], TabChanges.For([a, b], a, [a, b, c], a, a, false).Draw);
        Assert.Equal([a, c], TabChanges.For([a, b, c], a, [a, b, c], c, a, false).Draw);
        Assert.Equal([c], TabChanges.For([a, b], a, [b, c], c, null, false).Draw);
    });
}
