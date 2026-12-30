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

/// <summary>
/// What the windows of all systems have in common when conversations are beside each other. Which they
/// are is in <see cref="Splits"/>, and drawing them is up to the window.
/// </summary>
public static class SplitLook
{
    /// <summary>Less than this isn't enough to read in, at the usual size of text.</summary>
    public const double LeastWidth = 240;
    public const double LeastHeight = 180;

    /// <summary>What is between two of them, for the mouse.</summary>
    public const int Between = 6;

    /// <summary>
    /// Whether they are below each other, whether there is room for only one, and whether they are in two
    /// rows. Where they are too narrow for their places beside each other, they are below each other after all.
    /// </summary>
    /// <param name="isGrid">The user wants three or four in two rows.</param>
    /// <param name="width">The room for all of them.</param>
    /// <param name="height">The same from top to bottom.</param>
    /// <param name="scale">The zoom. With larger text there has to be more room.</param>
    public static (bool IsBelow, bool IsAlone, bool IsGrid) Fit(int count, bool isBelow, double width, double height, double scale, bool isGrid = false)
    {
        if (count < 2 || width <= 0 || height <= 0)
        {
            return (isBelow, false, isGrid);
        }

        if (isGrid && width >= LeastWidth * scale * 2 && height >= LeastHeight * scale * 2)
        {
            return (false, false, true);
        }

        var (isWide, isHigh) = (width >= LeastWidth * scale * count, height >= LeastHeight * scale * count);
        var isBelowNow = isBelow ? isHigh || !isWide : !isWide;
        return (isBelowNow, !(isBelowNow ? isHigh : isWide), false);
    }

    /// <summary>
    /// The size of one while the mouse makes it larger or smaller. Neither it nor the next one gets too
    /// small to read in. One that is smaller already doesn't grow by that.
    /// </summary>
    /// <param name="now">How large it is, and the next one.</param>
    /// <param name="wanted">Where the mouse would have it.</param>
    /// <param name="needed">What it needs in any case, and the next one.</param>
    public static double Dragged((double One, double Next) now, double wanted, (double One, double Next) needed, bool isBelow, double scale)
    {
        var (both, seen) = (now.One + now.Next, (isBelow ? LeastHeight : LeastWidth) * scale);
        double Least(double size, double least) => Math.Min(Math.Max(least, Math.Min(seen, size)), both / 2);
        return Math.Clamp(wanted, Least(now.One, needed.One), both - Least(now.Next, needed.Next));
    }

    /// <summary>How many points each gets of the room, which is without what is between them.</summary>
    /// <param name="least">What each needs at least. Where that is more than there is, each gets its part of it.</param>
    public static IReadOnlyList<int> Divide(IReadOnlyList<double> shares, int room, IReadOnlyList<int> least)
    {
        ArgumentNullException.ThrowIfNull(shares);
        ArgumentNullException.ThrowIfNull(least);
        var needed = least.Sum();
        var lows = needed <= room ? [.. least] : least.Select(l => (int)((long)l * room / needed)).ToArray();
        var sum = shares.Sum();
        var sizes = shares.Select((s, i) => Math.Max(lows[i], (int)Math.Round(room * s / sum))).ToArray();
        for (var rest = room - sizes.Sum(); rest != 0 && sizes.Length > 0; rest = room - sizes.Sum())
        {
            // What rounding and those with the least took comes from the one that has the most to spare.
            var free = sizes.Select((s, i) => s - lows[i]).ToArray();
            var at = Array.IndexOf(free, free.Max());
            sizes[at] = Math.Max(lows[at], sizes[at] + rest);
        }

        return sizes;
    }

    /// <summary>
    /// Where three or four are in two rows: two beside each other in each, and the last of three with its row
    /// for itself. What is between the columns comes after them, and then what is between the rows.
    /// </summary>
    /// <param name="left">What those on the left have of the width, in percent.</param>
    /// <param name="first">What the first row has of the height.</param>
    /// <param name="least">What the columns need at least, and the rows.</param>
    public static IReadOnlyList<(int X, int Y, int Width, int Height)> Grid(int count, double left, double first, int width, int height, (IReadOnlyList<int> Columns, IReadOnlyList<int> Rows) least)
    {
        var wide = Divide([left, 100 - left], Math.Max(0, width - Between), least.Columns);
        var high = Divide([first, 100 - first], Math.Max(0, height - Between), least.Rows);
        (int, int, int, int) Cell(int at) => (at % 2 == 0 ? 0 : wide[0] + Between, at < 2 ? 0 : high[0] + Between, count == 3 && at == 2 ? width : wide[at % 2], high[at / 2]);
        return [.. Enumerable.Range(0, count).Select(Cell), (wide[0], 0, Between, count == 3 ? high[0] : height), (0, high[0], width, Between)];
    }

    /// <summary>What the header of one says: a channel or person with its network.</summary>
    public static string TitleOf(Conversation? conversation) =>
        conversation is null ? "" : conversation.IsTalk ? $"{conversation.Title}, {conversation.Network.Title}" : conversation.Title;

    /// <summary>What the parts of one are called by while there are others, or empty. Two of the same name have their network too.</summary>
    public static string NameOf(Splits splits, Conversation? conversation)
    {
        ArgumentNullException.ThrowIfNull(splits);
        return !splits.IsSplit || conversation is null ? ""
            : splits.All.Any(s => s.Shown is { } other && other != conversation && other.Title == conversation.Title) ? TitleOf(conversation) : conversation.Title;
    }

    /// <summary>The name of a part, with the conversation it is of when there are others.</summary>
    public static string Name(string part, string of) => string.IsNullOrEmpty(of) ? part : $"{part}, {of}";

    /// <summary>What waits in a conversation, to say as the user comes into it: "2 mentions, 5 unread". Empty when nothing does.</summary>
    public static string UnreadOf(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        List<string> all = [];
        if (conversation.Mentions > 0)
        {
            all.Add(Wording.Count(conversation.Mentions, "mention", "mentions"));
        }

        if (conversation.Unread > 0)
        {
            all.Add($"{conversation.Unread} unread");
        }

        return string.Join(", ", all);
    }

    /// <summary>What the message box is called: what is written in it, and to whom where that isn't clear by itself.</summary>
    public static string BoxName(Conversation? shown, string of)
    {
        if (shown?.ReplyingTo is { } line)
        {
            var where = shown.TalkName != shown.Title ? " in " + shown.TalkName : "";
            return Name($"Reply to {line.Sender}{where}", of);
        }

        return Name(shown?.IsPart == true ? $"Message to {shown.TalkName}" : "Message", of);
    }

    /// <summary>What is between one and the next.</summary>
    /// <param name="isGrid">They are on the screen in two rows. The first is then between the columns, and the second between the rows.</param>
    public static string SizeOf(Splits splits, int at, bool isGrid = false) => PartOf(splits, at, isGrid) is { } part ? $"{part}, {PercentAt(splits, at, isGrid)}%" : "";

    /// <summary>The same without how large it is.</summary>
    public static string? PartOf(Splits splits, int at, bool isGrid = false)
    {
        ArgumentNullException.ThrowIfNull(splits);
        return isGrid ? at switch { 0 => "Width of the buffers on the left", 1 => "Height of the first row", _ => null }
            : at < splits.All.Count ? $"Size of {splits.All[at].Shown?.Title}" : null;
    }

    public static int PercentAt(Splits splits, int at, bool isGrid = false)
    {
        ArgumentNullException.ThrowIfNull(splits);
        return isGrid && at == 1 ? (int)Math.Round(splits.FirstRow) : splits.PercentOf(splits.All[at]);
    }

    /// <summary>Gives the first row, or those on the left, so many percent.</summary>
    /// <returns>What to say then.</returns>
    public static string ResizeGrid(Splits splits, int at, double percent)
    {
        ArgumentNullException.ThrowIfNull(splits);
        if (at == 1)
        {
            splits.ResizeRows(percent);
        }
        else
        {
            splits.Resize(splits.All[0], (int)Math.Round(percent));
        }

        return $"{PercentAt(splits, at, isGrid: true)}%";
    }

    /// <summary>Gives one so many steps of five percent more or less, and takes them from the one after it. The others keep what they have.</summary>
    /// <returns>What to say then.</returns>
    public static string Step(Splits splits, int at, int by, bool isGrid = false)
    {
        ArgumentNullException.ThrowIfNull(splits);
        if (isGrid)
        {
            return ResizeGrid(splits, at, PercentAt(splits, at, isGrid) + (5 * by));
        }

        var sum = splits.All.Sum(s => s.Share);
        var shares = splits.All.Select(s => 100 * s.Share / sum).ToList();
        var both = shares[at] + shares[at + 1];
        if (both > 20)
        {
            shares[at] = Math.Clamp(Math.Round(shares[at]) + (5 * by), 10, both - 10);
            shares[at + 1] = both - shares[at];
            splits.Resize(shares);
        }

        return $"{splits.PercentOf(splits.All[at])}%";
    }
}
