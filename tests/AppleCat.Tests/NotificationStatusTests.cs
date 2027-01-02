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

public sealed class NotificationStatusTests
{
    [Fact]
    public void A_no_of_the_user_is_told_from_one_that_nobody_was_asked_for()
    {
        var (soon, later) = (TimeSpan.FromMilliseconds(80), TimeSpan.FromSeconds(5));
        Assert.Equal(NotificationAnswer.Allowed, NotificationAnswers.Of(null, true, later));
        Assert.Equal(NotificationAnswer.Allowed, NotificationAnswers.Of(true, true, soon));
        Assert.Equal(NotificationAnswer.Refused, NotificationAnswers.Of(null, false, later));
        Assert.Equal(NotificationAnswer.NotAsked, NotificationAnswers.Of(null, false, soon));
        Assert.Equal(NotificationAnswer.Blocked, NotificationAnswers.Of(false, false, soon));
        Assert.StartsWith("macOS doesn't let AppleCat", NotificationStatus.Describe(null, false, false, wasAsked: true), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, false, "Until macOS allows notifications")]
    [InlineData(false, true, "Until macOS allows notifications")]
    [InlineData(true, false, "The number on the icon in the Dock isn't shown, because badges are off")]
    public void The_status_says_why_the_icon_has_no_number(bool? allowed, bool badges, string expected)
    {
        Assert.StartsWith(expected, NotificationStatus.OfNumber(allowed, badges), StringComparison.Ordinal);
        Assert.Null(NotificationStatus.OfNumber(true, badges: true));
        Assert.Contains("UNAuthorizationOptions.Alert | UNAuthorizationOptions.Badge", MessageActionTests.Read("Notifications.cs"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, false, false, "macOS hasn't been asked")]
    [InlineData(false, true, true, "macOS doesn't let AppleCat")]
    [InlineData(true, false, false, "macOS lets AppleCat show notifications, but")]
    [InlineData(true, false, true, "macOS lets AppleCat show notifications")]
    [InlineData(true, true, false, "macOS lets AppleCat show notifications")]
    [InlineData(true, true, true, "macOS lets AppleCat show notifications")]
    public void The_status_says_when_both_banners_and_the_list_are_off(bool? allowed, bool banners, bool inList, string expected)
    {
        var text = NotificationStatus.Describe(allowed, banners, inList);
        Assert.StartsWith(expected, text, StringComparison.Ordinal);
        if (allowed is true && (banners || inList))
        {
            Assert.Equal(expected, text);
        }
    }
}
