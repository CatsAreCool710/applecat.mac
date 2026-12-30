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

internal static class RotorSearch
{
    public static int Find(Conversation where, IReadOnlyList<ChatLine> lines, int from, bool isBack, StepTo? kind)
    {
        if (kind is { } step)
        {
            return Stepping.Find(where, lines, from, isBack, step).At;
        }

        if (where.Buffer.FirstUnread is { } unread)
        {
            for (var i = 0; i < lines.Count; i++)
            {
                if (lines[i] == unread)
                {
                    return i;
                }
            }
        }

        return -1;
    }
}
