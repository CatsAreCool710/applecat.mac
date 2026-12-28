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

namespace AppleCat.Tests;

public sealed class ConversationTreeTests
{
    [Fact]
    public void Conversations_of_a_network_can_be_put_away() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var tree = new ConversationTree();
        var server = app.Network.Server;
        Assert.Equal(new(1, null), tree.PlaceOf(server));
        var chat = app.Network.OpenChat("ann");
        app.Network.OpenChat("bob");
        Assert.Equal(new(1, true), tree.PlaceOf(server));
        Assert.Equal(new(2, null), tree.PlaceOf(chat));
        Assert.Equal(3, tree.Rows(app.App.Conversations).Count);
        Assert.Same(chat, tree.RowOf(chat));
        Assert.False(tree.IsOld());

        tree.Open(app.Network, false);
        Assert.Equal([server], tree.Rows(app.App.Conversations));
        Assert.Equal(false, tree.PlaceOf(server).IsOpen);
        Assert.Same(server, tree.RowOf(chat));
        Assert.Equal(server.Spoken, tree.Spoken(server));
        Assert.True(tree.IsOld());

        tree.Open(app.Network, true);
        Assert.Equal(3, tree.Rows(app.App.Conversations).Count);
    });

    [Fact]
    public void A_network_that_is_put_away_has_the_color_of_what_is_new_in_it() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var tree = new ConversationTree();
        var server = app.Network.Server;
        var chat = app.Network.OpenChat("ann");
        server.Unread = 1;
        chat.Unread = 1;
        Assert.Equal(ActivityKind.Message, tree.ActivityOf(server));
        Assert.Equal(ActivityKind.Private, tree.ActivityOf(chat));

        tree.Open(app.Network, false);
        Assert.Equal(ActivityKind.Private, tree.ActivityOf(server));
        chat.IsMuted = true;
        Assert.Equal(ActivityKind.Message, tree.ActivityOf(server));
    });

    [Fact]
    public void Private_messages_and_mentions_wait() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var chat = app.Network.OpenChat("ann");
        Assert.Equal(0, MorePages.WaitingIn(app.App.Conversations));
        chat.Unread = 2;
        app.Network.Server.Unread = 5;
        Assert.Equal(2, MorePages.WaitingIn(app.App.Conversations));
        app.Network.Server.Mentions = 1;
        Assert.Equal(3, MorePages.WaitingIn(app.App.Conversations));
        chat.IsMuted = true;
        Assert.Equal(1, MorePages.WaitingIn(app.App.Conversations));
    });
}
