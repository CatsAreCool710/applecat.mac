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

public sealed class StartupTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_folder_with_spaces_works_both_ways(bool together)
    {
        var place = Path.Combine(Path.GetTempPath(), "two cats");
        var start = Start.Read(together ? ["--data=" + place] : ["--data", place]);
        Assert.True(start.IsChosen);
        Assert.Equal(Path.GetFullPath(place), start.Folder);
        Assert.Empty(start.Links);
    }

    [Theory]
    [InlineData("--data")]
    [InlineData("--data=")]
    [InlineData("--data", " ")]
    [InlineData("--data", "--link", "irc://example.org")]
    [InlineData("--dta", "somewhere")]
    [InlineData("--data=one", "--data", "two")]
    public void A_mistake_never_opens_the_usual_folder(params string[] args)
    {
        var error = Assert.Throws<FormatException>(() => Start.Read(args));
        Assert.Contains(args[0].Split('=')[0], error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_start_for_one_time_makes_nothing_yet()
    {
        var start = Start.Read(["--temp"]);
        Assert.True(start is { IsChosen: true, Options: { IsTemporary: true, Folder: null } });
        Assert.True(Start.Read(["--help"]).Options.AsksForHelp);
        Assert.True(Start.Read(["--quit"]).Options.Quits);
    }

    [Fact]
    public void The_systems_arguments_and_links_leave_the_folder_alone()
    {
        var start = Start.Read(["-psn_123", "-NSDocumentRevisionsDebugMode", "YES", "--link", "irc://example.org", "--link", "ircs://example.org", "--data", "elsewhere"]);
        Assert.False(start.IsChosen);
        Assert.Equal(Start.Folder([]), start.Folder);
        Assert.Equal(["irc://example.org", "ircs://example.org"], start.Links);

        start = Start.Read(["-NSDocumentRevisionsDebugMode", "YES", "-c", "Stormux", "--join=stormux", "-AppleLanguages", "(en)", "--quiet"]);
        Assert.True(start.Options is { Connect: "Stormux", Channel: "stormux", IsQuiet: true });
        Assert.Empty(start.Links);

        // Others write links, so nothing after one is an option.
        start = Start.Read(["irc://example.org", "--data", "elsewhere", "--link", "irc://example.net"]);
        Assert.False(start.IsChosen);
        Assert.Equal(["irc://example.org"], start.Links);
    }
}
