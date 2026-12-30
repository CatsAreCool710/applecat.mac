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

public sealed class OpeningTests
{
    [Fact]
    public void Files_stay_here_even_when_links_go_to_another_folder()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var here = folder.CreateSubdirectory("here").FullName;
            var there = folder.CreateSubdirectory("there").FullName;
            var file = Path.Combine(here, "sample.applecat");
            const string Link = "irc://example.org/cats";
            (string Text, bool IsFile)[] items = [(Link, false), (file, true)];
            var other = DataFolder.ForLinks(here, there, here);
            Assert.Equal(DataFolder.Real(there), other);
            var open = DataFolder.ToOpen(items, other);
            Assert.Equal([file], open.Here);
            Assert.Equal([Link], open.Away);

            var usual = DataFolder.ToOpen(items, DataFolder.ForLinks(here, null, here));
            Assert.Equal([Link, file], usual.Here);
            Assert.Empty(usual.Away);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
