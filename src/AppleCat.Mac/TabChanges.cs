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

namespace AppleCat.Mac;

/// <summary>Which tabs to draw and where the keyboard goes if its tab goes away.</summary>
internal sealed record TabChanges(List<Conversation> Order, List<Conversation> Draw, bool Moves, Conversation? Next)
{
    public static TabChanges For(List<Conversation> before, Conversation? previous, List<Conversation> after, Conversation? open, Conversation? focused, bool hidden)
    {
        if (hidden)
        {
            return new([], [], focused is not null, null);
        }

        // Moving between buffers usually leaves the list exactly as it was.
        if (before.SequenceEqual(after))
        {
            List<Conversation> changed = [];
            if (previous != open)
            {
                if (previous is not null && before.Contains(previous))
                {
                    changed.Add(previous);
                }

                if (open is not null && after.Contains(open))
                {
                    changed.Add(open);
                }
            }

            return new(before, changed, false, null);
        }

        var kept = before.ToHashSet();
        var draw = after.Where(c => !kept.Contains(c) || (previous != open && (c == previous || c == open))).ToList();
        var at = focused is not null && !after.Contains(focused) ? before.IndexOf(focused) : -1;
        return new(after, draw, at >= 0, at >= 0 && after.Count > 0 ? after[Math.Min(at, after.Count - 1)] : null);
    }
}
