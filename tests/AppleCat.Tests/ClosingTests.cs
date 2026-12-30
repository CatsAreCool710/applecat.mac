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
using AppleCat.Mac;

namespace AppleCat.Tests;

public sealed class ClosingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Closing_a_new_window_keeps_running_and_explains_how_to_quit_once(bool quitsFirst)
    {
        var folder = Directory.CreateTempSubdirectory("applecat-close-");
        try
        {
            var store = new SettingsStore(folder.FullName);
            var settings = store.Load();
            Closing.Start(settings.Preferences, isNew: true);
            Assert.True(settings.Preferences.KeepsRunning);

            if (quitsFirst)
            {
                store.Save(settings);
                settings = store.Load();
                Closing.Start(settings.Preferences, isNew: false);
            }

            Assert.Contains("Command+Q", Closing.Closed(settings.Preferences, hasWindows: false), StringComparison.Ordinal);
            Assert.Equal("Main window closed", Closing.Closed(settings.Preferences, hasWindows: true));
            store.Save(settings);
            settings = store.Load();
            Closing.Start(settings.Preferences, isNew: false);
            Assert.True(settings.Preferences.KeepsRunning);
            Assert.Equal("AppleCat is still running, in the Dock", Closing.Closed(settings.Preferences, hasWindows: false));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Existing_settings_keep_their_choice_when_closing(bool stays)
    {
        var preferences = new Preferences { KeepsRunning = stays };
        Closing.Start(preferences, isNew: false);
        Assert.Equal(stays, preferences.KeepsRunning);
        Assert.Equal("Main window closed", Closing.Closed(preferences, hasWindows: true));
    }

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(false, false, true, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, true, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, true, true, true)]
    public void Logging_out_asks_only_about_changes_that_would_be_lost(bool logout, bool usual, bool lost, bool asks) =>
        Assert.Equal(asks, Closing.Asks(logout, usual, lost));
}
