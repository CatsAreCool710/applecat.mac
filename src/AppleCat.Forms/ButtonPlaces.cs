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

namespace AppleCat.Forms;

/// <summary>A part of what is shown, counted from the top left.</summary>
public readonly record struct RowPart(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    public bool Meets(RowPart other) => X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;
}

/// <summary>
/// Where the buttons on the message under the mouse go. They lie over the list and not in its rows,
/// so they move nothing, and go where that message has no words.
/// </summary>
public static class ButtonPlaces
{
    /// <summary>How large a button is. The smaller ones fit beside a single line of a longer message.</summary>
    private static readonly double[] Sizes = [26, 22, 19, 16];

    private const double Space = 6;

    /// <summary>The icon of a button, among <see cref="Icons"/>.</summary>
    public static string IconOf(MessageButton button) => button switch
    {
        MessageButton.Reply => "reply",
        MessageButton.React => "react",
        MessageButton.Copy => "copy",
        _ => "more",
    };

    /// <summary>Which buttons to show, how large and where, or null when words are everywhere. When not all fit, it is the one for everything.</summary>
    /// <param name="all">Those that the message has.</param>
    /// <param name="row">Where the message is.</param>
    /// <param name="taken">Where there are words or pictures.</param>
    public static (IReadOnlyList<MessageButton> Buttons, double Size, double X, double Y)? Find(IReadOnlyList<MessageButton> all, RowPart row, IReadOnlyCollection<RowPart> taken)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(taken);
        foreach (var some in all.Count == 0 ? [] : new[] { all, [MessageButton.More] })
        {
            foreach (var size in Sizes)
            {
                if (Room(row, some.Count * size, size, taken) is var (x, y))
                {
                    return (some, size, x, y);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Where something fits into a row, as high as it can be. It is at the right side, or at the left
    /// when the words begin at the right.
    /// </summary>
    private static (double X, double Y)? Room(RowPart row, double width, double height, IReadOnlyCollection<RowPart> taken) =>
        width + Space > row.Width || height > row.Height + 0.5 ? null
            : Room(row, width, height, taken, row.Right - Space - width) ?? Room(row, width, height, taken, row.X + Space);

    private static (double X, double Y)? Room(RowPart row, double width, double height, IReadOnlyCollection<RowPart> taken, double left)
    {
        foreach (var top in taken.Select(t => t.Bottom).Append(row.Y).Where(t => t >= row.Y && t + height <= row.Bottom + 0.5).Order())
        {
            // Not right beside the last word either.
            var there = new RowPart(left - Space, top + 0.5, width + (2 * Space), height - 1);
            if (!taken.Any(there.Meets))
            {
                return (left, top);
            }
        }

        return null;
    }
}
