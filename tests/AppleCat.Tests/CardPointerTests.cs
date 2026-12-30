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

using AppleCat.Mac;
using Microsoft.Extensions.Time.Testing;

namespace AppleCat.Tests;

public sealed class CardPointerTests
{
    [Fact]
    public void The_pointer_can_cross_the_gap_and_read_the_card()
    {
        var clock = new FakeTimeProvider();
        var closed = 0;
        var pointer = new CardPointer(() => closed++) { Later = (time, run) => clock.CreateTimer(_ => run(), null, time, Timeout.InfiniteTimeSpan) };
        pointer.Source(true);
        pointer.Source(false);
        clock.Advance(TimeSpan.FromMilliseconds(299));
        Assert.Equal(0, closed);
        pointer.Card(true);
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(0, closed);
        pointer.Card(false);
        clock.Advance(TimeSpan.FromMilliseconds(299));
        Assert.Equal(0, closed);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(1, closed);
    }

    [Fact]
    public void Moving_back_and_leaving_again_starts_a_new_wait()
    {
        var clock = new FakeTimeProvider();
        var closed = 0;
        var pointer = new CardPointer(() => closed++) { Later = (time, run) => clock.CreateTimer(_ => run(), null, time, Timeout.InfiniteTimeSpan) };
        pointer.Source(true);
        pointer.Card(true);
        pointer.Source(false);
        clock.Advance(TimeSpan.FromSeconds(1));
        pointer.Card(false);
        clock.Advance(TimeSpan.FromMilliseconds(200));
        pointer.Source(true);
        pointer.Source(false);
        clock.Advance(TimeSpan.FromMilliseconds(200));
        pointer.Source(false);
        Assert.Equal(0, closed);
        clock.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(1, closed);
    }
}
