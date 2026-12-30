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

using System.Globalization;
using AppleCat.Mac;
using Xunit;

namespace AppleCat.Tests;

public class SystemTimeTests
{
    private static readonly DateTime _evening = new(2026, 12, 29, 21, 5, 7);

    [Theory]
    [InlineData("en-US", "HH", "21:05", "21:05:07")]
    [InlineData("en-US", "h a", "9:05 PM", "9:05:07 PM")]
    [InlineData("en-GB", "h a", "9:05 pm", "9:05:07 pm")]
    [InlineData("en-GB", "HH", "21:05", "21:05:07")]
    [InlineData("en-US", "HH 'h'", "21:05", "21:05:07")]
    [InlineData("en-US", "", "9:05 PM", "9:05:07 PM")]
    public void Times_have_the_hours_of_the_system(string region, string pattern, string brief, string whole)
    {
        var culture = SystemTime.Of(CultureInfo.GetCultureInfo(region), pattern);
        string Text(string format) => _evening.ToString(format, culture).Replace('\u202F', ' ');
        Assert.Equal((brief, whole), (Text("t"), Text("T")));
        Assert.EndsWith(brief, Text("f"), StringComparison.Ordinal);
        Assert.Equal(region, culture.Name);
    }
}
