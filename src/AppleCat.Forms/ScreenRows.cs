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
using AppleCat.Core;

namespace AppleCat.Forms;

/// <summary>
/// How much of a list is on the screen, in rows. They all differ in height, so it takes where each
/// one is, and a part of a row counts as that part.
/// </summary>
/// <param name="Below">How many rows are further down than what is seen.</param>
/// <param name="Visible">How many rows are seen.</param>
public readonly record struct ScreenRows(double Below, double Visible)
{
    /// <param name="count">How many rows the list has.</param>
    /// <param name="drawn">Rows that are on the screen or near it: which one, where its top is, counted from the top of the screen, and how high it is.</param>
    /// <param name="height">How high the screen of the list is.</param>
    public static ScreenRows Of(int count, IEnumerable<(int At, double Top, double Height)> drawn, double height)
    {
        ArgumentNullException.ThrowIfNull(drawn);
        var (last, hidden, visible) = (-1, 0.0, 0.0);
        foreach (var (at, top, its) in drawn)
        {
            var seen = Math.Min(top + its, height) - Math.Max(top, 0);
            if (its <= 0 || seen <= 0)
            {
                continue;
            }

            visible += seen / its;
            if (at > last)
            {
                (last, hidden) = (at, Math.Max(0, top + its - height) / its);
            }
        }

        return last < 0 ? new(count, 0) : new(count - 1 - last + hidden, visible);
    }

    /// <summary>How many rows a distance from the bottom is.</summary>
    /// <param name="distance">How much of the list is below the screen.</param>
    /// <param name="heights">How high the rows are, from the last one up. Null for one that isn't known, which is far away.</param>
    public static double In(double distance, IEnumerable<double?> heights)
    {
        ArgumentNullException.ThrowIfNull(heights);
        var rows = 0.0;
        foreach (var height in heights)
        {
            // Less than one point is only how the system rounds.
            if (distance < 1)
            {
                return rows;
            }

            if (height is not > 0)
            {
                break;
            }

            rows += Math.Min(1, distance / height.Value);
            distance -= height.Value;
        }

        return distance < 1 ? rows : double.PositiveInfinity;
    }

    /// <summary>What the button to the first unread message says, with since when there is something to read.</summary>
    public static string ToUnread(ChatLine? first) =>
        first is null ? "Jump to first unread" : "Jump to first unread, from " + first.Time.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
}
