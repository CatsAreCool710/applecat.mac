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

using System.Collections.Immutable;
using AppleCat.Core;

namespace AppleCat.Forms;

/// <summary>
/// A small AppleCat in the colors that some preferences have: conversations, messages, the message box
/// and a button. It is only to look at, and <see cref="ColorThemeExample.Words"/> says the same in words.
/// </summary>
public sealed class ThemeField(Func<Preferences> look) : Field("")
{
    /// <summary>What to show it with. A large text or line height of the user's would leave room for one message.</summary>
    public Preferences Look
    {
        get
        {
            var its = new Settings { Preferences = look() }.Copy().Preferences;
            (its.MessageSize, its.LineHeight, its.Spacing, its.FoldsMessagesAt, its.ShowsAvatars) = (100, 100, MessageSpacing.Tight, 0, false);
            return its;
        }
    }

    /// <summary>The conversations in it, one with each kind of news. The second is open.</summary>
    public static ImmutableArray<(string Text, ActivityKind Activity)> Conversations { get; } =
        [("Network", ActivityKind.None), ("#cats", ActivityKind.None), ("3 #music", ActivityKind.Message), ("1 @ marmalade", ActivityKind.Private), ("2 @ #yarn", ActivityKind.Mention)];

    /// <summary>Which of them is open.</summary>
    public const int Open = 1;

    public void Refresh() => OnChanged();
}
