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

namespace AppleCat.Mac;

/// <summary>
/// The switch for opening irc: links in AppleCat. macOS asks the user about it first, so how it went is
/// told when that is answered.
/// </summary>
/// <param name="read">Whether they open here now.</param>
/// <param name="ask">Asks macOS. Gives why not, or null.</param>
/// <param name="tell">Tells the user how it went.</param>
internal sealed class LinkSwitch(Func<bool> read, Func<Task<string?>> ask, Action<string> tell)
{
    private bool _isAsking;

    public bool Read() => read();

    /// <summary>For a window of settings, which has nothing to say while macOS asks.</summary>
    public string? Write(bool isOn)
    {
        if (!isOn)
        {
            return "To open irc: links in another program, choose it in that program's settings";
        }

        if (!_isAsking)
        {
            _isAsking = true;
            _ = AskAsync();
        }

        return null;
    }

    /// <summary>For the command, which has to say something at once.</summary>
    public string? WriteAloud(bool isOn) => Write(isOn) ?? "Asking macOS whether AppleCat may open irc: links";

    private async Task AskAsync()
    {
        var problem = await ask();
        _isAsking = false;
        tell(problem is null ? "irc: links open in AppleCat now"
            : $"irc: links don't open in AppleCat, because macOS didn't allow it ({problem.Trim().TrimEnd('.')}). To be asked again, type /open_irc_links");
    }
}
