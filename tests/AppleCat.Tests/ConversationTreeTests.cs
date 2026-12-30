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
    public void The_menu_can_collapse_a_network_and_expand_it_again() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        using var actions = new ChatActions(app.App, new TestWindow(app.App));
        var tree = new ConversationTree();
        var server = app.Network.Server;
        IReadOnlyList<MenuEntry> Menu() => actions.ConversationMenu(server, tree, (c, open) => tree.Open(c.Network, open));

        Assert.DoesNotContain(Menu(), e => Field.Plain(e.Title) is "Expand" or "Collapse");
        var chat = app.Network.OpenChat("ann");
        var menu = Menu();
        Assert.Equal("", BufferTests.Doubled(menu));
        menu.Single(e => Field.Plain(e.Title) == "Collapse").Run!();
        Assert.Equal([server], tree.Rows(app.App.Conversations));
        menu = Menu();
        Assert.Equal("", BufferTests.Doubled(menu));
        menu.Single(e => Field.Plain(e.Title) == "Expand").Run!();
        Assert.Equal([server, chat], tree.Rows(app.App.Conversations));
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
    public void Only_unread_ones_can_be_in_the_list_and_none_goes_from_under_the_user() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var tree = new ConversationTree();
        var (server, ann, bob) = (app.Network.Server, app.Network.OpenChat("ann"), app.Network.OpenChat("bob"));
        var changes = 0;
        var watch = new ListWatch(app.App, () => changes++);
        watch.Look();
        app.App.Current = ann;
        app.App.Preferences.TreeFilter = TreeFilter.Unread;
        app.App.ApplyPreferences();
        Assert.Equal([server, ann], tree.Rows(app.App.Conversations));

        // The one that was open goes from the list as soon as another is.
        app.App.Current = bob;
        Assert.Equal([server, bob], tree.Rows(app.App.Conversations));
        changes = 0;
        app.App.Current = ann;
        Assert.NotEqual(0, changes);
        Assert.Equal([server, ann], tree.Rows(app.App.Conversations));

        changes = 0;
        bob.Unread = 1;
        Assert.Equal(1, changes);
        var all = tree.Rows(app.App.Conversations);
        Assert.Equal([server, ann, bob], all);
        bob.Unread = 0;
        Assert.Equal(2, changes);
        Assert.Equal(all, tree.Rows(app.App.Conversations, staying: all));
        Assert.Equal([server, ann], tree.Rows(app.App.Conversations));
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
