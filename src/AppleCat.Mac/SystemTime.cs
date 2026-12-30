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

namespace AppleCat.Mac;

/// <summary>
/// Whether times have 24 hours, as System Settings has it. .NET only looks at the region, where a
/// Mac has a switch of its own for this.
/// </summary>
internal static class SystemTime
{
    /// <summary>Has all times of the program follow the system from now on.</summary>
    /// <param name="pattern">How the system writes an hour, such as HH or h a.</param>
    /// <returns>Whether times look different now.</returns>
    public static bool Follow(string pattern)
    {
        var before = CultureInfo.CurrentCulture;

        // Only the default. A culture that is set for the thread would stay with everything that waits meanwhile.
        CultureInfo.DefaultThreadCurrentCulture = Of(before, pattern);
        return CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern != before.DateTimeFormat.ShortTimePattern;
    }

    /// <summary>The same language and region with the hours of the system.</summary>
    public static CultureInfo Of(CultureInfo culture, string pattern)
    {
        // What is in quotes is text, such as the h that some regions write after the hour.
        var letters = string.Concat(pattern.Split('\'').Where((_, i) => i % 2 == 0));
        var has24 = letters.Contains('H', StringComparison.Ordinal) || letters.Contains('k', StringComparison.Ordinal);
        var has12 = letters.Contains('h', StringComparison.Ordinal) || letters.Contains('K', StringComparison.Ordinal);
        if (has24 == has12 || has24 == culture.DateTimeFormat.ShortTimePattern.Contains('H', StringComparison.Ordinal))
        {
            return culture;
        }

        var own = (CultureInfo)culture.Clone();
        (own.DateTimeFormat.ShortTimePattern, own.DateTimeFormat.LongTimePattern) = has24 ? ("HH:mm", "HH:mm:ss") : ("h:mm tt", "h:mm:ss tt");
        return own;
    }
}
