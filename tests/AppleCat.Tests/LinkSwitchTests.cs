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

using AppleCat.Mac;

namespace AppleCat.Tests;

public sealed class LinkSwitchTests
{
    private readonly List<string> _told = [];
    private TaskCompletionSource<string?> _answer = new();
    private int _asked;

    private LinkSwitch Make() => new(() => false, () =>
    {
        _asked++;
        return _answer.Task;
    }, _told.Add);

    [Fact]
    public void Nothing_is_said_to_be_on_or_off_before_macOS_has_answered()
    {
        var links = Make();
        Assert.Equal("Asking macOS whether AppleCat may open irc: links", links.WriteAloud(true));
        Assert.Null(links.Write(true));
        Assert.Equal(1, _asked);
        Assert.Empty(_told);
        _answer.SetResult(null);
        Assert.Equal(["irc: links open in AppleCat now"], _told);
    }

    [Fact]
    public void A_no_is_told_and_can_be_asked_about_again()
    {
        var links = Make();
        Assert.Null(links.Write(true));
        _answer.SetResult("The user said no.");
        Assert.Equal("irc: links don't open in AppleCat, because macOS didn't allow it (The user said no). To be asked again, type /open_irc_links", Assert.Single(_told));
        _answer = new();
        Assert.NotNull(links.WriteAloud(true));
        Assert.Equal(2, _asked);
    }

    [Fact]
    public void Only_another_program_can_take_the_links_back()
    {
        Assert.StartsWith("To open irc: links in another program", Make().WriteAloud(false), StringComparison.Ordinal);
        Assert.Equal(0, _asked);
    }
}
