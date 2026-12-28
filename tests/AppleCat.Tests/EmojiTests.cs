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

public sealed class EmojiTests
{
    [Fact]
    public void An_emoji_gets_the_color_of_the_text_and_keeps_its_eyes()
    {
        // A yellow face, a dark eye, white, and nothing.
        byte[] points = [0, 200, 255, 255, 20, 40, 60, 255, 255, 255, 255, 255, 0, 0, 0, 0];
        EmojiInk.Tint(points, new Rgb(10, 20, 30));
        for (var i = 0; i < points.Length; i += 4)
        {
            Assert.Equal((30, 20, 10), (points[i], points[i + 1], points[i + 2]));
        }

        Assert.True(points[7] > 2 * points[3], $"{points[7]} and {points[3]}");
        Assert.InRange(points[11], 30, 60);
        Assert.Equal(0, points[15]);
    }
}
