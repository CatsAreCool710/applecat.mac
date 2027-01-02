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

/// <summary>Status windows that are closed or are one for all networks, and channels that share a buffer.</summary>
public sealed class ClosedStatusTests
{
    private static string Titles(IEnumerable<MenuEntry> menu) => string.Join(", ", menu.Where(e => e != MenuEntry.Line).Select(e => Field.Plain(e.Title)));

    private static async Task Press(ChatActions actions, string id)
    {
        actions.All.First(a => a.Id == id).Run();
        await Task.Yield();
    }

    [Fact]
    public void Without_its_status_window_a_network_has_its_buffers_at_the_top() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (server, changes) = (app.Network.Server, 0);
        var other = app.App.AddNetwork(new NetworkConfig { Name = "Other", Host = "irc.example.org", Nick = "me" });
        (app.Network.IsShown, other.IsShown) = (true, true);
        var (cats, dogs) = (app.Network.Open("#cats", ConversationKind.Channel), other.Open("#dogs", ConversationKind.Channel));
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        var tree = new ConversationTree();
        var watch = new ListWatch(app.App, () => changes++);
        watch.Look();

        // Put away, it would hide them where nothing can open it.
        tree.Open(app.Network, false);
        Assert.Equal([server, other.Server, dogs], tree.Rows(app.App.Conversations));
        app.App.Current = server;
        await Press(actions, "close");
        Assert.NotEqual(0, changes);
        Assert.Equal([cats, other.Server, dogs], tree.Rows(app.App.Conversations));
        Assert.Equal((new TreePlace(1, null), new TreePlace(1, true), new TreePlace(2, null)), (tree.PlaceOf(cats), tree.PlaceOf(other.Server), tree.PlaceOf(dogs)));
        Assert.Same(cats, tree.RowOf(cats));
        Assert.StartsWith($"#cats ({app.Network.Title})", MorePages.NameOf(cats), StringComparison.Ordinal);
        Assert.StartsWith("#dogs (not", MorePages.NameOf(dogs), StringComparison.Ordinal);

        // What was at the server is at the channel now.
        app.App.Current = cats;
        Assert.Equal("Connect, Channel list, Status window, Network settings…", Titles(BufferTests.In(actions.ConversationMenu(cats), "Server").Entries!));
        Assert.DoesNotContain("Server", Titles(actions.ConversationMenu(dogs)).Split(", "));
        Assert.Contains("Connect", Titles(BufferTests.In(actions.BufferMenu(), "Connection").Entries!), StringComparison.Ordinal);
        foreach (var menu in new[] { actions.BufferMenu(), actions.ConversationMenu(cats), actions.ConversationMenu(other.Server) })
        {
            Assert.Equal("", BufferTests.Doubled(menu));
        }

        await Press(actions, "status_window");
        Assert.Same(server, app.App.Current);
        Assert.EndsWith(" status - AppleCat", MorePages.TitleOf(server), StringComparison.Ordinal);
        tree.Open(app.Network, true);
        Assert.Equal([server, cats, other.Server, dogs], tree.Rows(app.App.Conversations));
    });

    [Fact]
    public void One_status_window_has_the_servers_of_all_networks() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var other = app.App.AddNetwork(new NetworkConfig { Name = "Other", Host = "irc.example.org", Nick = "me" });
        (app.Network.IsShown, other.IsShown) = (true, true);
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        app.App.Preferences.UsesStatusWindow = true;
        app.App.ApplyPreferences();
        var status = app.App.StatusWindow!;
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        var tree = new ConversationTree();
        Assert.Equal([status, cats], tree.Rows(app.App.Conversations));
        Assert.Equal(new(1, null), tree.PlaceOf(status));
        Assert.Equal($"Status (not connected to {app.Network.Title} and Other)", MorePages.NameOf(status));

        app.App.Current = other.Server;
        var menu = actions.ConversationMenu(status);
        Assert.True(BufferTests.In(menu, "Type to", "Other").IsOn);
        Assert.Contains("Server settings…, Network settings…", Titles(menu), StringComparison.Ordinal);
        Assert.DoesNotContain("Change buffer…", Titles(menu), StringComparison.Ordinal);
        Assert.Equal("", BufferTests.Doubled(menu));
        var here = actions.BufferMenu();
        Assert.True(BufferTests.In(here, "Type to", "Other").IsOn);
        Assert.Contains("Server settings…", Titles(here), StringComparison.Ordinal);
        Assert.Equal("", BufferTests.Doubled(here));

        await Press(actions, "next_channel");
        Assert.Same(app.Network.Server, app.App.Current);

        // Nothing is put in it, and it isn't offered for that.
        Assert.DoesNotContain("Status", Titles(BufferTests.In(actions.ConversationMenu(cats), "Put in buffer").Entries!), StringComparison.Ordinal);
        await Press(actions, "close");
        Assert.Equal([cats], app.App.Conversations);
        await Press(actions, "status_window");
        Assert.Equal([status, cats], app.App.Conversations);
    });

    [Fact]
    public void A_channel_takes_others_into_its_buffer() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (cats, dogs) = (app.Network.Open("#cats", ConversationKind.Channel), app.Network.Open("#dogs", ConversationKind.Channel));
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        void Turn(string channel, string name = "") => window.Next.Enqueue(asked =>
        {
            var fields = asked.All.SelectMany(p => p.Tabs).SelectMany(f => f.Fields).ToList();
            Assert.Equal("", fields.OfType<TextField>().First().Value);
            Assert.Null(asked.Check());
            fields.OfType<TextField>().First().Value = name;
            var list = fields.OfType<ListField>().First();
            list.Selected = list.Rows.ToList().FindIndex(r => r.StartsWith(channel, StringComparison.Ordinal));
            list.Toggled?.Invoke();
            return true;
        });
        app.App.Current = cats;
        Turn("#dogs");
        await Press(actions, "change_window");
        var made = Assert.Single(app.App.Windows);
        Assert.Equal([cats, dogs], made.Parts);
        Assert.Equal("#cats and #dogs", made.Name);

        var told = 0;
        app.App.PropertyChanged += (_, e) => told += e.PropertyName == nameof(ChatApp.Current) ? 1 : 0;

        // With one left there is no use for it.
        Turn("#dogs");
        await Press(actions, "change_window");
        Assert.Empty(app.App.Windows);
        Assert.False(cats.IsPart || dogs.IsPart);
        Assert.NotEqual(0, told);

        BufferTests.In(actions.ConversationMenu(dogs), "Put in buffer", "#cats").Run!();
        Assert.Equal("#dogs and #cats are in one buffer", window.Said[^1]);
        Assert.Same(cats.Buffer, dogs.Buffer);

        // One with a name of its own is the user's, and stays.
        Turn("#dogs", "pets");
        await Press(actions, "change_window");
        Assert.Equal(("pets", cats), (Assert.Single(app.App.Windows).Name, Assert.Single(app.App.Windows[0].Parts)));
    });

    [Fact]
    public void A_name_alone_makes_a_buffer_of_the_users() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        var window = new TestWindow(app.App);
        window.Next.Enqueue(_ => true);
        await OwnBufferPages.ChangeAsync(window, app.App, cats);
        Assert.Empty(app.App.Windows);
        window.Next.Enqueue(asked =>
        {
            asked.All.SelectMany(p => p.Tabs).SelectMany(f => f.Fields).OfType<TextField>().First().Value = "pets";
            return true;
        });
        await OwnBufferPages.ChangeAsync(window, app.App, cats);
        Assert.Equal(("pets", cats), (Assert.Single(app.App.Windows).Name, Assert.Single(app.App.Windows[0].Parts)));
    });

    [Fact]
    public void A_buffer_for_a_network_that_is_not_connected_stays_for_it() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var other = app.App.AddNetwork(new NetworkConfig { Name = "Other", Host = "other.test", Nick = "me", ConnectAtStart = false });
        Assert.False(other.IsShown);
        var own = app.App.AddWindow("pets", Levels.Joins)!;
        app.App.BindWindow(own, other);
        var window = new TestWindow(app.App);
        window.Next.Enqueue(pages =>
        {
            var from = Assert.Single(pages.All[0].Tabs[0].Fields.OfType<ChoiceField>(), c => c.Name == "From");
            Assert.Equal("Other", from.Choices[from.Value]);
            pages.All[0].Tabs[0].Fields.OfType<TextField>().First().Value = "cats";
            return true;
        });
        await OwnBufferPages.ChangeAsync(window, app.App, own);
        Assert.Equal(("cats", other.Config.Id), (own.Name, own.Window!.Network));

        // It changes when that is what was chosen.
        window.Next.Enqueue(pages =>
        {
            pages.All[0].Tabs[0].Fields.OfType<ChoiceField>().Single(c => c.Name == "From").Value = 0;
            return true;
        });
        await OwnBufferPages.ChangeAsync(window, app.App, own);
        Assert.Equal("", own.Window.Network);
    });

    [Fact]
    public void A_protected_buffer_is_not_closed_by_hand() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        foreach (var where in new[] { cats, app.Network.Server })
        {
            app.App.Current = where;
            await Press(actions, "protected");
            Assert.Equal("Protected from closing", window.Said[^1]);
            Assert.True(BufferTests.In(actions.BufferMenu(), "Order and view", "Protect from closing").IsOn);
            await Press(actions, "close");
            BufferTests.In(actions.ConversationMenu(where), "Close").Run!();
            Assert.Contains(where, app.App.Conversations);
        }

        BufferTests.In(actions.ConversationMenu(cats), "Protect from closing").Run!();
        Assert.Equal("Not protected from closing", window.Said[^1]);
        BufferTests.In(actions.ConversationMenu(cats), "Close").Run!();
        Assert.DoesNotContain(cats, app.App.Conversations);
    });
}
