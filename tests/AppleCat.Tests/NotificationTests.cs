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

public sealed class NotificationTests
{
    [Theory]
    [InlineData(true, "reply", "yes", "Known")]
    [InlineData(true, "open", "", "Known")]
    [InlineData(false, "reply", "yes", "Copy")]
    [InlineData(false, "reply", "", "Show")]
    [InlineData(false, "open", "", "Show")]
    [InlineData(false, "", "", "Ignore")]
    [InlineData(true, "", "", "Ignore")]
    public void A_reply_to_a_forgotten_notification_is_copied(bool known, string action, string text, string expected) =>
        Assert.Equal(expected, NotificationChoice.OnResponse(known, action, text).ToString());

    [Fact]
    public async Task Only_notifications_from_an_earlier_start_in_this_folder_are_removed()
    {
        var root = Directory.CreateTempSubdirectory("applecat-alerts-");
        try
        {
            var home = root.CreateSubdirectory("home").FullName;
            var other = root.CreateSubdirectory("other").FullName;
            var before = await NotificationIds.OpenAsync(home);
            var second = await NotificationIds.OpenAsync(other);
            var one = before.Next();
            var two = before.Next();
            Assert.NotEqual(one, two);

            var now = await NotificationIds.OpenAsync(home);
            var after = now.Next();
            Assert.Equal([one, two], now.Earlier([one, after, second.Next(), two]));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
