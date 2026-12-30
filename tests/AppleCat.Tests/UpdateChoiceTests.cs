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

public sealed class UpdateChoiceTests
{
    [Fact]
    public void Only_another_process_from_this_app_holds_up_the_update()
    {
        var path = Path.GetFullPath("AppleCat.app");
        Assert.False(Updater.InUse(path, 1, [(path, 1), (null, 2), (Path.GetFullPath("other.app"), 3)]));
        Assert.True(Updater.InUse(path, 1, [(path, 1), (path, 2)]));
        Assert.True(Updater.InUse(path, 1, [(Path.Combine(path, "..", "AppleCat.app"), 2)]));
    }

    [Fact]
    public void A_link_to_the_running_app_is_the_same_app()
    {
        var folder = Directory.CreateTempSubdirectory("applecat-copies-");
        try
        {
            var app = folder.CreateSubdirectory("AppleCat.app").FullName;
            if (OperatingSystem.IsWindows())
            {
                // DataFolder.Real uses full paths only in the Windows tests.
                Assert.True(Updater.InUse(app, 1, [(Path.Combine(folder.FullName, ".", "AppleCat.app"), 2)]));
                return;
            }

            var link = Directory.CreateSymbolicLink(Path.Combine(folder.FullName, "alias.app"), app);
            Assert.True(Updater.InUse(app, 1, [(link.FullName, 2)]));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
