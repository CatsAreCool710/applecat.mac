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

/// <summary>The menu that the icon of AppleCat has outside of its windows.</summary>
public sealed partial class ChatActions
{
    /// <summary>How many buffers are in the menu of the icon.</summary>
    public const int MostInIconMenu = 8;

    /// <summary>
    /// The buffers used last and Do not disturb, for the icon in a dock, panel or tray. The key of an
    /// entry stays the same while its title changes, such as with what is unread.
    /// </summary>
    /// <param name="comesForward">Brings AppleCat to the front, for an entry that goes somewhere.</param>
    public IReadOnlyList<(object Key, MenuEntry Entry)> IconMenu(Action comesForward)
    {
        var buffers = _app.RecentBuffers(MostInIconMenu);
        var quiet = _all.First(a => a.Id == "do_not_disturb");
        return
        [
            .. buffers.Select(b => ((object)b, new MenuEntry(Field.Escape(IconTitle(b, buffers)), () =>
            {
                // It can be closed by the time it is chosen.
                comesForward();
                if (_app.AllConversations.Contains(b))
                {
                    _window.Go(b, focusesBox: true);
                }
            }))),
            .. buffers.Count > 0 ? [(MenuEntry.Line, MenuEntry.Line)] : Array.Empty<(object, MenuEntry)>(),
            (quiet, new MenuEntry(quiet.Title, quiet.Run, quiet.IsOn!())),
        ];
    }

    /// <summary>Such as "#cats, 3 unread", with the network where two of them have the same name.</summary>
    private static string IconTitle(Conversation buffer, IReadOnlyList<Conversation> all) =>
        buffer.Title + (all.Any(o => o != buffer && o.Title.Equals(buffer.Title, StringComparison.OrdinalIgnoreCase)) ? ", " + buffer.Network.Title : "")
        + (buffer.Mentions > 0 ? ", " + Wording.Count(buffer.Mentions, "mention", "mentions") : "") + (buffer.Unread > 0 ? $", {buffer.Unread} unread" : "");
}
