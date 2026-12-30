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

/// <summary>Buffers with several channels in them, and the menu of what is open.</summary>
public sealed class BufferTests
{
    private static string Plain(MenuEntry entry) => Field.Plain(entry.Title);

    internal static MenuEntry In(IReadOnlyList<MenuEntry> menu, params string[] path)
    {
        var at = menu.Single(e => Plain(e) == path[0]);
        return path.Length == 1 ? at : In(at.Entries!, path[1..]);
    }

    [Fact]
    public void The_menu_has_what_makes_sense_for_what_is_open() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var actions = new ChatActions(app.App, new TestWindow(app.App));
        var own = app.App.AddWindow("pets", Levels.None)!;
        (string Name, Conversation Where, string[] Has, string[] Lacks)[] all =
        [
            ("server", app.Network.Server, ["New buffer…", "Join channel…", "Connection", "Server features", "Server settings…", "Network settings…", "Order and view", "Close"],
                ["Say topic", "Channel tools…", "Whois", "Encryption…", "Pinned", "Leave and close", "Change buffer…"]),
            ("channel", app.Network.Open("#cats", ConversationKind.Channel), ["Join channel…", "Encryption…", "Mute", "Order and view", "Channel settings…", "Close"],
                ["Connection", "Server features", "Network settings…", "Whois", "Pinned", "Change buffer…", "Type to"]),
            ("chat", app.Network.OpenChat("bob"), ["Encryption…", "Chat settings…", "Close"], ["Connection", "Say topic", "Channel tools…", "Leave but keep open", "Change buffer…"]),
            ("own buffer", own, ["New buffer…", "Order and view", "Buffer settings…", "Close"], ["Connection", "Say topic", "Encryption…", "Whois", "Channel settings…"]),
        ];
        // So that there is something to open again, and its letter is looked at too.
        await app.Network.CloseAsync(app.Network.OpenChat("ann"));
        foreach (var (name, where, has, lacks) in all)
        {
            app.App.Current = where;
            var menu = actions.BufferMenu();
            var there = menu.Where(e => e != MenuEntry.Line).Select(Plain).ToList();
            Assert.True(!has.Except(there).Any(), $"The menu of a {name} lacks {string.Join(", ", has.Except(there))}. It has {string.Join(", ", there)}");
            Assert.True(!lacks.Intersect(there).Any(), $"The menu of a {name} has {string.Join(", ", lacks.Intersect(there))}");
            Assert.Distinct(there);
            Assert.NotEqual(MenuEntry.Line, menu[0]);
            Assert.NotEqual(MenuEntry.Line, menu[^1]);
            Assert.DoesNotContain(menu.Zip(menu.Skip(1)), pair => pair.First == MenuEntry.Line && pair.Second == MenuEntry.Line);
            Assert.Contains("Reopen closed buffer", there);
            Assert.Equal("", Doubled(menu));
            var order = In(menu, "Order and view").Entries!.Select(Plain).ToList();
            Assert.Contains("Protect from closing", order);
            Assert.Equal((where.IsTalk, where.Kind != ConversationKind.Server), (order.Contains("Pinned"), order.Contains("Change buffer…")));
        }
    });

    /// <summary>The letters that two entries of a menu have.</summary>
    internal static string Doubled(IReadOnlyList<MenuEntry> menu) => string.Join('\n', menu
        .Select(e => (e.Title, At: e.Title.Replace("__", "  ", StringComparison.Ordinal).IndexOf('_', StringComparison.Ordinal))).Where(e => e.At >= 0)
        .GroupBy(e => char.ToUpperInvariant(e.Title[e.At + 1])).Where(g => g.Count() > 1).Select(g => string.Join(" / ", g.Select(e => e.Title)))
        .Concat(menu.Where(e => e.Entries is not null).Select(e => Doubled(e.Entries!)).Where(d => d.Length > 0)));

    [Fact]
    public void The_icon_has_the_buffers_used_last_and_do_not_disturb() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        var ann = app.Network.OpenChat("ann_b");
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        app.App.Current = ann;
        app.App.Current = cats;
        app.App.Current = app.Network.Server;
        var came = 0;
        var menu = actions.IconMenu(() => came++);
        var chat = menu.Single(e => e.Key == ann).Entry;
        Assert.Equal("ann__b", chat.Title);
        Assert.Equal((MenuEntry.Line, false), (menu[^2].Entry, menu[^1].Entry.IsOn));
        chat.Run!();
        Assert.Equal((1, ann), (came, app.App.Current));

        // It goes nowhere when that was closed while the menu was open.
        var gone = actions.IconMenu(() => came++).Single(e => e.Key == cats).Entry;
        await app.Network.CloseAsync(cats);
        gone.Run!();
        Assert.Equal((2, ann), (came, app.App.Current));

        menu[^1].Entry.Run!();
        Assert.True(app.App.Quiet.IsOn);
        Assert.True(actions.IconMenu(() => { })[^1].Entry.IsOn);
        Assert.Equal(menu[^1].Key, actions.IconMenu(() => { })[^1].Key);

        // The names of the buffers can be kept out of it.
        app.App.Preferences.IconMenuBuffers = 0;
        Assert.Equal(menu[^1].Key, Assert.Single(actions.IconMenu(() => { })).Key);
    });

    [Fact]
    public void Without_a_network_the_menu_can_still_open() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        await app.App.RemoveNetworkAsync(app.Network, false);
        app.App.Current = null;
        var entry = new ChatActions(app.App, new TestWindow(app.App)).BufferMenu()[0];
        Assert.Equal(("New buffer…", false), (Plain(entry), entry.CanRun));
    });

    [Fact]
    public void A_buffer_of_the_users_has_the_channels_they_choose() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var (cats, dogs) = (app.Network.Open("#cats", ConversationKind.Channel), app.Network.Open("#dogs", ConversationKind.Channel));
        app.App.Current = dogs;
        window.Next.Enqueue(asked =>
        {
            var fields = asked.All.SelectMany(p => p.Tabs).SelectMany(f => f.Fields).ToList();
            var list = fields.OfType<ListField>().First();
            var name = fields.OfType<TextField>().First();
            name.Value = " ";
            Assert.NotNull(asked.Check());
            name.Value = "pets";
            foreach (var channel in new[] { "#cats", "#dogs" })
            {
                list.Selected = list.Rows.ToList().FindIndex(r => r.StartsWith(channel, StringComparison.Ordinal));
                Assert.EndsWith(", off", list.Rows[list.Selected], StringComparison.Ordinal);
                list.Toggled?.Invoke();
                Assert.EndsWith(", on", list.Rows[list.Selected], StringComparison.Ordinal);
            }

            return true;
        });
        In(actions.BufferMenu(), "New buffer…").Run!();
        var own = Assert.Single(app.App.Windows);
        Assert.Equal([cats, dogs], own.Parts);
        Assert.Equal(cats, app.App.Current);
        Assert.DoesNotContain(cats, app.App.Conversations);

        // What is about the channel is in a menu with its name, and the rest is about the whole buffer.
        var menu = actions.BufferMenu();
        Assert.Equal("", Doubled(menu));
        Assert.NotNull(In(menu, "#cats", "Channel settings…").Run);
        Assert.NotNull(In(menu, "Buffer settings…").Run);
        Assert.DoesNotContain(menu, e => Plain(e) is "Pinned" or "Channel settings…" or "Mute");
        Assert.True(In(menu, "Type to", "#cats").IsOn);
        In(menu, "Type to", "#dogs").Run!();
        Assert.Equal(dogs, app.App.Current);

        Assert.True(actions.Press(actions.KeysOf(actions.All.First(a => a.Id == "next_channel"))!.Value));
        Assert.Equal(cats, app.App.Current);

        window.Next.Enqueue(asked =>
        {
            var list = asked.All.SelectMany(p => p.Tabs).SelectMany(f => f.Fields).OfType<ListField>().First();
            list.Selected = list.Rows.ToList().FindIndex(r => r.StartsWith("#dogs", StringComparison.Ordinal));
            list.Toggled?.Invoke();
            return true;
        });
        In(actions.BufferMenu(), "Order and view", "Change buffer…").Run!();
        Assert.Equal([cats], own.Parts);
        Assert.Contains(dogs, app.App.Conversations);
        Assert.True(actions.Press(actions.KeysOf(actions.All.First(a => a.Id == "next_channel"))!.Value));
        Assert.Equal("There is no other channel in this buffer", window.Said[^1]);

        In(actions.ConversationMenu(dogs), "Put in buffer", "pets").Run!();
        Assert.Equal([cats, dogs], own.Parts);
        Assert.Equal("#dogs is in pets", window.Said[^1]);
    });

    [Fact]
    public void Channels_with_the_same_name_say_which_network_they_are_on() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var other = app.App.AddNetwork(new NetworkConfig { Name = "Other", Host = "irc.example.org", Nick = "me" });
        var one = app.Network.Open("#cats", ConversationKind.Channel);
        var two = other.Open("#cats", ConversationKind.Channel);
        var dogs = other.Open("#dogs", ConversationKind.Channel);
        var own = app.App.AddWindow("pets", Levels.None)!;
        app.App.Hold(own, one);
        app.App.Hold(own, two);
        app.App.Hold(own, dogs);
        app.App.Current = one;
        using var actions = new ChatActions(app.App, new TestWindow(app.App));
        var menu = actions.BufferMenu();
        foreach (var part in new[] { one, two, dogs })
        {
            var name = part == dogs ? "#dogs" : $"#cats on {part.Network.Title}";
            Assert.Equal("Message to " + name, SplitLook.BoxName(part, ""));
            Assert.EndsWith(". To " + name, MorePages.SpokenOf(part), StringComparison.Ordinal);
            Assert.NotNull(In(menu, "Type to", name).Run);
            part.ReplyingTo = new(app.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Level = Levels.Public, Sender = "ann", Text = "hi" };
            Assert.Equal(part == dogs ? "Reply to ann" : "Reply to ann in " + name, SplitLook.BoxName(part, ""));
        }
    });

    [Fact]
    public void Writing_goes_on_when_another_channel_of_the_buffer_is_typed_to() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (cats, dogs) = (app.Network.Open("#cats", ConversationKind.Channel), app.Network.Open("#dogs", ConversationKind.Channel));
        var own = app.App.AddWindow("pets", Levels.None)!;
        app.App.Hold(own, cats);
        app.App.Hold(own, dogs);
        var box = new WritingTests.TestBox();
        var writing = new Writing(app.App, new TestWindow(app.App), box);
        writing.Show(cats);
        writing.GoOnWith("hello");
        writing.Keep();
        writing.Show(dogs);
        Assert.Equal(("hello", ""), (box.Text, cats.Draft));
        writing.Show(app.Network.Server);
        Assert.Equal(("", "hello"), (box.Text, dogs.Draft));

        Assert.Equal("Message to #cats", SplitLook.BoxName(cats, ""));
        Assert.Equal("Message", SplitLook.BoxName(own, ""));
        Assert.Contains("#cats", MorePages.TitleOf(cats), StringComparison.Ordinal);
        Assert.Contains(" in pets", MorePages.TitleOf(cats), StringComparison.Ordinal);
        Assert.EndsWith(". To #cats", MorePages.SpokenOf(cats), StringComparison.Ordinal);
    });

    [Fact]
    public void A_change_in_the_list_is_told_for_channels_that_come_into_a_buffer() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var changes = 0;
        var watch = new ListWatch(app.App, () => changes++);
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        var own = app.App.AddWindow("pets", Levels.None)!;
        watch.Look();
        app.App.Hold(own, cats);
        Assert.NotEqual(0, changes);
        changes = 0;
        app.App.Release(cats);
        Assert.NotEqual(0, changes);
    });

    [Fact]
    public void Closing_one_leaves_the_user_at_the_channel_they_typed_to() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.Network.IsShown = true;
        var dogs = app.Network.Open("#dogs", ConversationKind.Channel);
        app.App.Current = dogs;
        await Commands.TypedAsync(app.App, dogs, "/buffer new pets #dogs");
        var told = 0;
        app.App.PropertyChanged += (_, e) => told += e.PropertyName == nameof(ChatApp.Current) ? 1 : 0;
        app.App.CloseWindow(app.App.Windows[0]);
        Assert.Equal((dogs, true), (app.App.Current, told > 0));
        Assert.Same(dogs, app.App.Splits.Here.Shown);
    });

    [Theory]
    [InlineData(JoinedClosing.Ask)]
    [InlineData(JoinedClosing.KeepOpen)]
    public void Closing_from_the_list_also_follows_the_setting(JoinedClosing how) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #cats");
        await server.Send(":me!u@h JOIN #cats", ":s 353 me = #cats :me @ann", ":s 366 me #cats :End");
        await app.Until(() => app.Network.Find("#cats") is { IsIn: true }, "joined");
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        app.App.Client = actions;
        var cats = app.Conversation("#cats");
        app.App.Current = app.Network.Server;
        Assert.Contains("Leave and close", actions.ConversationMenu(cats).Select(Plain));
        app.App.Preferences.JoinedClosing = how;
        var menu = actions.ConversationMenu(cats);
        Assert.DoesNotContain("Leave and close", menu.Select(Plain));
        In(menu, "Close").Run!();
        if (how == JoinedClosing.Ask)
        {
            Assert.DoesNotContain(await server.Rest(app), line => line.StartsWith("PART ", StringComparison.Ordinal));
            Assert.Contains("Leave #cats?", Assert.Single(window.Asked), StringComparison.Ordinal);
            Assert.True(cats.IsIn);
        }
        else
        {
            Assert.StartsWith("PART #cats", await server.Expect("PART #cats"), StringComparison.Ordinal);
            await server.Send(":me!u@h PART #cats");
            await app.Until(() => !cats.IsIn, "left");
        }

        Assert.Same(cats, app.Network.Find("#cats"));
    });

    [Fact]
    public void What_was_closed_comes_back_and_closing_by_hand_can_ask() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #cats");
        await server.Send(":me!u@h JOIN #cats", ":s 353 me = #cats :me @ann", ":s 366 me #cats :End");
        await app.Until(() => app.Network.Find("#cats") is { IsIn: true }, "we are in it");
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        app.App.Client = actions;
        AppAction Of(string id) => actions.All.First(a => a.Id == id);
        string[] Menu() => [.. actions.BufferMenu().Select(e => Field.Plain(e.Title))];
        var cats = app.Conversation("#cats");
        app.App.Current = cats;
        Assert.False(Of("reopen").CanRun());
        Assert.DoesNotContain("Reopen closed buffer", Menu());
        Assert.Contains("Leave and close", Menu());

        // Asked first, nothing happens after no.
        app.App.Preferences.JoinedClosing = JoinedClosing.Ask;
        Assert.Contains("Close", Menu());
        Of("close").Run();
        await app.Until(() => window.Asked.Count == 1, "it is asked");
        Assert.Equal("Leave #cats?\n\nYou are in #cats. Closing it leaves the channel.", window.Asked[0]);
        Assert.Same(cats, app.Network.Find("#cats"));

        window.Agrees.Enqueue(true);
        Of("close").Run();
        Assert.StartsWith("PART #cats", await server.Expect("PART #cats"), StringComparison.Ordinal);
        await server.Send(":me!u@h PART #cats");
        await app.Until(() => app.Network.Find("#cats") is null, "it is closed");
        Assert.Contains("Reopen closed buffer", Menu());
        Of("reopen").Run();
        await server.Expect("JOIN #cats");
        Assert.Equal("#cats", app.App.Current?.Name);
        Assert.False(Of("reopen").CanRun());

        Of("close_window").Run();
        Assert.Equal("close window", window.Did[^1]);
    });

    [Fact]
    public void What_the_key_for_closing_closes_is_a_setting() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        var answers = new Answers();
        string?[] Keys() => [.. new[] { "close", "close_window" }.Select(id => actions.KeysOf(actions.All.First(a => a.Id == id))?.ToString())];
        Assert.Equal(["Ctrl+W", null], Keys());
        async Task ChooseAsync(int value)
        {
            answers.Next.Enqueue(pages =>
            {
                pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields).OfType<ChoiceField>().Single(f => f.Name == "Ctrl+W closes").Value = value;
                return true;
            });
            await MorePages.ShowSettingsAsync(answers, new SettingsHost(app.App, actions.All) { Menus = actions.Menus }, "");
        }

        await ChooseAsync(1);
        Assert.Equal([null, "Ctrl+W"], Keys());

        // Keys that the user chose stay as long as this isn't changed.
        app.App.Preferences.Keys["close"] = "Ctrl+F9";
        app.App.ApplyPreferences();
        await ChooseAsync(1);
        Assert.Equal(["Ctrl+F9", "Ctrl+W"], Keys());
        await ChooseAsync(0);
        Assert.Equal(["Ctrl+W", null], Keys());
    });
}
