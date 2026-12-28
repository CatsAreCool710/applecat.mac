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
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Mac;

namespace AppleCat.Tests;

/// <summary>What people have saved goes on working when AppleCat is updated. The core looks after the names that are its own.</summary>
public sealed class SavedNamesTests
{
    /// <summary>The list among the tests, wherever they were built to.</summary>
    internal static string List { get; } = Find(new DirectoryInfo(AppContext.BaseDirectory));

    [Fact]
    public void No_action_that_people_have_a_key_for_goes_away() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        IClientActions actions = new ChatActions(app.App, new TestWindow(app.App) { Updates = new TestUpdates(), Switches = [.. new[] { "start_at_login", "open_irc_links" }.Select(n => new SystemSwitch(n, n, () => false, _ => null))] });
        SavedNames.Check(List, "key ", actions.Actions.Select(a => "key " + a.Name));
    });

    [Fact]
    public void What_macOS_keeps_is_found_again() =>
        SavedNames.Check(List, "macOS ", ["macOS keychain " + SavedPlaces.Keychain, "macOS keychain " + SavedPlaces.KeychainKey, "macOS defaults " + SavedPlaces.LinksFolder]);

    private static string Find(DirectoryInfo folder) =>
        Path.Combine(folder.FullName, "saved-names.txt") is var file && File.Exists(file) ? file
            : Find(folder.Parent ?? throw new FileNotFoundException("The list of names isn't above the tests"));
}
