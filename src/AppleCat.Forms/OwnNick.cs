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

/// <summary>The own nick beside the message box. It is for the mouse, as the menus have what it does.</summary>
/// <param name="Text">The nick, and that the user is away.</param>
/// <param name="Tip">The same with the network.</param>
public sealed record OwnNick(string Text, string Tip)
{
    /// <summary>What a screen reader calls it.</summary>
    public string Name => $"Your nick, {Text}";

    /// <summary>Nothing when it isn't wanted, or there is no network to have a nick on.</summary>
    public static OwnNick? Of(Conversation? shown)
    {
        if (shown?.Network is not { IsConnected: true, App.Preferences.ShowsNickButton: true } network)
        {
            return null;
        }

        var text = network.IsAway ? $"{network.Nick} (away)" : network.Nick;
        return new(text, $"You are {text} on {network.Title}");
    }
}
