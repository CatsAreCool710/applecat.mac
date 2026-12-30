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

/// <summary>The system can ask AppleCat to quit for a logout as well as for Command+Q.</summary>
internal static class Closing
{
    private const string QuitHint = "mac_quit_hint";

    public static void Start(Preferences preferences, bool isNew)
    {
        if (isNew)
        {
            preferences.KeepsRunning = true;
            preferences.OfSystem[QuitHint] = "on";
        }
    }

    public static string Closed(Preferences preferences, bool hasWindows)
    {
        var text = hasWindows ? "Main window closed" : "AppleCat is still running, in the Dock";
        return preferences.OfSystem.Remove(QuitHint) ? text + ". Command+Q quits AppleCat" : text;
    }

    public static bool Asks(bool logout, bool asksBeforeExit, bool losesChanges) =>
        losesChanges || (!logout && asksBeforeExit);
}
