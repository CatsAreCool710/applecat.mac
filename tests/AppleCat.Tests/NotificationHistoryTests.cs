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
using AppleCat.Mac;

namespace AppleCat.Tests;

public sealed class NotificationHistoryTests
{
    [Fact]
    public void A_sheet_hides_the_current_chat_until_it_closes() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var chat = t.Network.OpenChat("ann");
        t.App.Current = chat;
        t.App.IsActive = true;
        t.App.Preferences.ShowsNotifications = true;
        t.App.Preferences.NotifiesInFront = true;
        var alert = new Alert(AlertKind.Reaction, chat, new ChatLine(t.App.Wording) { Kind = LineKind.Message, Level = Levels.Public, Time = t.App.Clock.GetUtcNow(), Text = "hello" }, false);
        Assert.False(NotificationHistory.ShouldShow(alert));
        t.App.HasDialog = true;
        Assert.True(NotificationHistory.ShouldShow(alert));
        Assert.False(NotificationHistory.ShouldShow(alert with { IsSeen = true }));
        t.App.Preferences.PopsUpSpoken = false;
        Assert.False(NotificationHistory.ShouldShow(alert with { IsSpoken = true }));
        t.App.Preferences.PopsUpSpoken = true;
        Assert.True(NotificationHistory.ShouldShow(alert with { IsSpoken = true }));
        var history = new NotificationHistory();
        history.Show(alert, () => "sheet");
        Assert.Empty(history.Clean());
        t.App.Preferences.NotifiesInFront = false;
        Assert.False(NotificationHistory.ShouldShow(alert));
        Assert.True(NotificationHistory.ShouldShow(alert with { Kind = AlertKind.Test, IsSeen = true }));
        t.App.HasDialog = false;
        t.App.LookedAgain();
        Assert.Equal(["sheet"], history.Clean());
    });

    [Fact]
    public void Closing_a_chat_removes_the_notification_but_a_last_reply_still_belongs_to_it() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var history = new NotificationHistory();
        var chat = t.Network.OpenChat("ann");
        t.App.IsActive = false;
        var alert = new Alert(AlertKind.Reaction, chat, new ChatLine(t.App.Wording) { Kind = LineKind.Message, Level = Levels.Public, Time = t.App.Clock.GetUtcNow(), Text = "hello" }, false);
        history.Show(alert, () => "first");
        Assert.Empty(history.Clean());
        await t.Network.CloseAsync(chat);
        Assert.Equal(["first"], history.Clean());
        Assert.False(history.IsShown(chat, "first"));
        history.Show(alert with { Kind = AlertKind.Test }, () => "second");
        Assert.Empty(history.Clean());
        Assert.Same(alert, history.Take("first"));
        Assert.True(history.IsShown(chat, "second"));
        Assert.Null(history.Take("first"));
        Assert.Equal(["second"], history.Clear());
    });
}
