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

/// <summary>Windows and menu items for what only commands could do.</summary>
public sealed class CommandPagesTests
{
    private static IEnumerable<T> Fields<T>(Pages pages) => pages.All[0].Tabs[0].Fields.OfType<T>();

    private static ButtonAction Button(Pages pages, string label) => Fields<ButtonsField>(pages).SelectMany(b => b.Buttons).Single(b => Field.Plain(b.Label) == label);

    private static async Task WithServerAsync(Func<TestApp, ScriptedServer, TestWindow, ChatActions, Task> test)
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await server.Send(":me!u@h JOIN #cats");
        await app.Until(() => app.Network.Find("#cats")?.IsIn == true, "in #cats");
        app.App.Current = app.Conversation("#cats");
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        await test(app, server, window, actions);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void Who_was_taken_for_a_spammer_can_be_cleared(int minutes) => OneThread.Run(() => WithServerAsync(async (app, server, window, actions) =>
    {
        (app.App.Preferences.GuardsSpam, app.App.Preferences.HidesSpam, app.App.Preferences.SpamIgnoreMinutes) = (true, true, minutes);
        const string Said = "please look at my lovely cats";
        await server.Send(":ann!n@home JOIN #cats", $":ann!n@home PRIVMSG #cats :{Said}", $":ann!n@home PRIVMSG #cats :{Said}", $":ann!n@home PRIVMSG #cats :{Said}");
        await app.Until(() => app.Network.Spam.Caught.Count == 1, "it was caught");
        Assert.Equal(minutes > 0 ? 1 : 0, app.Network.IgnoredEntries.Count);
        actions.All.Single(a => a.Id == "spam_caught").Run();
        var pages = Assert.Single(window.Opened);
        var list = Assert.Single(Fields<ListField>(pages));
        Assert.Same(list, pages.StartField);
        Assert.EndsWith($", ann in #cats: {Said}. Written 3 times", Assert.Single(list.Rows), StringComparison.Ordinal);

        // More that comes meanwhile is above it, and the one that was selected stays so.
        await server.Send(":bob!b@home JOIN #cats", ":bob!b@home PRIVMSG #cats :buy buy buy buy", ":bob!b@home PRIVMSG #cats :buy buy buy buy", ":bob!b@home PRIVMSG #cats :buy buy buy buy");
        await app.Until(() => list.Rows.Count == 2, "the next one");
        Assert.Equal(1, list.Selected);
        await Button(pages, "It wasn't spam").Run();
        Assert.Equal("ann is known now" + (minutes > 0 ? " and no longer ignored" : ""), window.Said[^1]);
        Assert.Contains("bob", Assert.Single(list.Rows), StringComparison.Ordinal);
        Assert.DoesNotContain(app.Network.IgnoredEntries, i => i.Mask.Contains("!n@", StringComparison.Ordinal));
        Assert.Equal(minutes > 0 ? 1 : 0, app.Network.IgnoredEntries.Count);

        // From now on, nothing of theirs is.
        await server.Send($":ann!n@home PRIVMSG #cats :{Said} once more", $":ann!n@home PRIVMSG #cats :{Said}", $":ann!n@home PRIVMSG #cats :{Said}", $":ann!n@home PRIVMSG #cats :{Said}");
        await app.Until(() => app.Conversation("#cats").Lines.Count(l => l.Text == Said) == 5, "all of it is shown");
        Assert.Equal(2, app.Network.Spam.Caught.Count);

        await Button(pages, "Clear the list").Run();
        Assert.Empty(list.Rows);
        Assert.Empty(app.Network.Spam.Caught);
        Assert.False(Button(pages, "It wasn't spam").CanRun!());
        pages.OnClosed();
    }));

    [Fact]
    public void A_channel_can_be_rejoined_from_its_menus() => OneThread.Run(() => WithServerAsync(async (app, server, window, actions) =>
    {
        BufferTests.In(actions.BufferMenu(), "Rejoin").Run!();
        Assert.Equal("PART #cats", await server.Expect("PART"));
        await server.Send(":me!u@h PART #cats");
        await server.Expect("JOIN #cats");
        await server.Send(":me!u@h JOIN #cats");
        var cats = app.Conversation("#cats");
        await app.Until(() => cats.IsIn, "back in #cats");
        BufferTests.In(actions.ConversationMenu(cats), "Rejoin").Run!();
        await server.Expect("PART");
        await server.Send(":me!u@h PART #cats");
        await server.Expect("JOIN #cats");
        await server.Send(":me!u@h JOIN #cats", ":op!o@h KICK #cats me :out");
        await app.Until(() => cats.Lines.Any(l => l.Text.Contains("out", StringComparison.Ordinal)) && !cats.IsIn, "kicked");

        // After a kick, there is nothing to leave.
        var parts = server.Received.Count(r => r.StartsWith("PART", StringComparison.Ordinal));
        BufferTests.In(actions.BufferMenu(), "Rejoin").Run!();
        await server.Expect("JOIN #cats");
        Assert.Equal(parts, server.Received.Count(r => r.StartsWith("PART", StringComparison.Ordinal)));
        app.App.Current = app.Network.Server;
        Assert.DoesNotContain(actions.BufferMenu(), e => e.Title == "Rejoin");
    }));

    [Fact]
    public void The_real_name_and_modes_change_while_connected() => OneThread.Run(() => WithServerAsync(async (app, server, window, actions) =>
    {
        await server.Send(":me MODE me :+iw");
        await app.Until(() => app.Network.OwnModeText.Contains("iw", StringComparison.Ordinal), "the modes");
        void Ask(string name, string modes) => window.Next.Enqueue(pages =>
        {
            Assert.Contains("Your modes: +iw", Assert.Single(Fields<NoteField>(pages)).Text, StringComparison.Ordinal);
            var fields = Fields<TextField>(pages).ToList();
            Assert.NotNull(fields[1].WhyNot!("x"));
            (fields[0].Value, fields[1].Value) = (name.Length > 0 ? name : fields[0].Value, modes);
            return true;
        });
        var change = actions.All.Single(a => a.Id == "real_name");
        Ask("Ann of the cats", "-w");
        change.Run();
        Assert.Equal("SETNAME :Ann of the cats", await server.Expect("SETNAME"));
        Assert.Equal("MODE me -w", await server.Expect("MODE me -w"));
        await app.Until(() => window.Said.LastOrDefault() == "Real name sent", "it was told");
        Ask("", "");
        change.Run();
        await app.Until(() => window.Said[^1] == "Nothing changed", "nothing was sent");
        Assert.Single(server.Received, r => r.StartsWith("SETNAME", StringComparison.Ordinal));
    }));
}
