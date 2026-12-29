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

/// <summary>Where the lists and what is between them and the messages are, from the left. A list without a width isn't there.</summary>
public readonly record struct SidePlaces(int Tree, int TreeAt, int TreeSizerAt, int People, int PeopleAt, int PeopleSizerAt, int Area, int AreaAt);

/// <summary>The lists beside the messages: at which side they are, and how much room they get.</summary>
public static class Sides
{
    public const int LeastTree = 80;
    public const int LeastPeople = 60;
    private const int Most = 1000;

    /// <summary>What a list can still be read in, at the usual size of text.</summary>
    private const double ReadableTree = 120;
    private const double ReadablePeople = 100;

    /// <summary>
    /// The width of each list, or 0 for one that isn't there. They get narrower first. When that isn't
    /// enough, the nick list goes, and then the list of buffers, but none that the user is in.
    /// </summary>
    /// <param name="middle">What the messages keep, whatever the lists would like.</param>
    /// <param name="scale">The zoom. With larger text there has to be more room.</param>
    public static (double Tree, double People) Fit(double width, double tree, double people, double middle, double scale, bool hides, bool keepsTree = false, bool keepsPeople = false)
    {
        if (width <= 0)
        {
            return (tree, people);
        }

        var room = width - middle - (2 * SplitLook.Between);
        var (leastTree, leastPeople) = (Math.Min(tree, ReadableTree * scale), Math.Min(people, ReadablePeople * scale));
        bool IsTooMuch() => hides && leastTree + leastPeople > room;
        if (IsTooMuch() && !keepsPeople)
        {
            (people, leastPeople) = (0, 0);
        }

        if (IsTooMuch() && !keepsTree)
        {
            (tree, leastTree) = (0, 0);
        }

        var (wanted, least) = (tree + people, leastTree + leastPeople);
        if (wanted <= room || wanted <= least)
        {
            return (tree, people);
        }

        var part = Math.Clamp((room - least) / (wanted - least), 0, 1);
        return (Math.Floor(leastTree + ((tree - leastTree) * part)), Math.Floor(leastPeople + ((people - leastPeople) * part)));
    }

    /// <summary>Puts them at their sides. On the same one, the nick list is next to the messages.</summary>
    public static SidePlaces Lay(int width, int tree, int people, Side treeSide, Side peopleSide)
    {
        var (left, right) = (0, Math.Max(0, width));
        (int At, int SizerAt) Put(int size, Side side)
        {
            if (size <= 0)
            {
                return (0, 0);
            }

            if (side == Side.Left)
            {
                var at = left;
                left += size + SplitLook.Between;
                return (at, at + size);
            }

            right -= size + SplitLook.Between;
            return (right + SplitLook.Between, right);
        }

        var its = Put(tree, treeSide);
        var theirs = Put(people, peopleSide);
        return new(tree, its.At, its.SizerAt, people, theirs.At, theirs.SizerAt, Math.Max(0, right - left), left);
    }

    public static Side SideOf(Preferences preferences, bool isTree)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        return isTree ? preferences.TreeSide : preferences.NickListSide;
    }

    /// <summary>Keeps the width that the user gave a list.</summary>
    public static void Keep(Preferences preferences, bool isTree, double width)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        if (isTree)
        {
            preferences.TreeWidth = (int)Math.Clamp(width, LeastTree, Most);
        }
        else
        {
            preferences.NickListWidth = (int)Math.Clamp(width, LeastPeople, Most);
        }
    }

    /// <summary>The width after so many steps of the arrow keys, which move the edge the way that they point.</summary>
    public static double Step(double width, int by, Side side) => width + (20 * by * (side == Side.Left ? 1 : -1));

    /// <summary>What the edge of a list is called.</summary>
    public static string NameOf(bool isTree) => $"Width of the {(isTree ? "buffer list" : "nick list")}";
}
