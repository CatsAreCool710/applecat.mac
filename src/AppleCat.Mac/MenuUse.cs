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

using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>Menus about AppleCat still work while someone is reading a guide or a message.</summary>
internal sealed class MenuUse(Func<bool> isFree, Func<bool> isFront, Action present)
{
    public static bool IsSettings(Pages pages) => pages.Kind.StartsWith("SettingsPages.", StringComparison.Ordinal) && pages.Title == "Settings";

    public bool Allows(string id) => isFree() && (isFront() || id is
        "settings" or "networks" or "network_settings" or "away" or "change_nick" or "do_not_disturb"
        or "speech" or "speech_background" or "backup" or "scripts" or "help" or "commands" or "shortcuts"
        or "setup" or "update" or "whats_new");

    public void Run(string id, Action run)
    {
        // Another window can have come up while the menu was going away.
        if (!Allows(id))
        {
            return;
        }

        if (!isFront() && id is "networks" or "network_settings" or "change_nick" or "backup" or "setup" or "update")
        {
            present();
        }

        run();
    }
}
