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

public sealed class LaterTests
{
    private static T Of<T>(Pages pages)
        where T : Field => pages.All.SelectMany(p => p.Tabs).SelectMany(f => f.Fields).OfType<T>().First();

    private static TextField[] Texts(Pages pages) => [.. pages.All.SelectMany(p => p.Tabs).SelectMany(f => f.Fields).OfType<TextField>()];

    private static ButtonAction Button(Pages pages, string label) => Of<ButtonsField>(pages).Buttons.Single(a => a.Label == label);

    private static AppAction Action(ChatActions actions, string id) => actions.All.Single(a => a.Id == id);

    [Theory]
    [InlineData("Good morning", "Good morning https://example.org/link ", "https://example.org/link ")]
    [InlineData("Good morning", "Another message", "Another message")]
    [InlineData("Good morning ", "Good morning  next", " next")]
    public void Sending_later_keeps_what_came_to_the_box_in_the_meantime(string before, string during, string after) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Current = app.Network.Open("#cats", ConversationKind.Channel);
        var window = new TestWindow(app.App) { Input = before };
        using var actions = new ChatActions(app.App, window);
        window.Next.Enqueue(asked =>
        {
            Texts(asked)[1].Value = "2h";
            window.Input = during;
            return true;
        });
        Action(actions, "send_later").Run();
        Assert.Equal("Good morning", Assert.Single(app.App.Later.All).Text);
        Assert.Equal(after, window.Input);
    });

    [Fact]
    public void What_is_in_the_message_box_can_go_out_later() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App) { Input = "Good morning" };
        using var actions = new ChatActions(app.App, window);
        app.App.Current = app.Network.Server;
        Assert.False(Action(actions, "send_later").CanRun());
        var cats = app.App.Current = app.Network.Open("#cats", ConversationKind.Channel);

        // Cancel leaves it where it is.
        window.Next.Enqueue(_ => false);
        Action(actions, "send_later").Run();
        Assert.Equal(("Good morning", 0), (window.Input, app.App.Later.All.Count));

        window.Next.Enqueue(asked =>
        {
            var texts = Texts(asked);
            Assert.Equal("Good morning", texts[0].Value);
            Assert.NotNull(asked.Check());
            texts[1].Value = "yesterday";
            Assert.NotNull(asked.Check());
            texts[1].Value = "2h";
            return true;
        });
        Action(actions, "send_later").Run();
        var message = Assert.Single(app.App.Later.All);
        Assert.Equal(("Good morning", cats.Name, ""), (message.Text, message.Name, window.Input));
        Assert.Contains(window.Said, s => s.StartsWith("Goes to #cats", StringComparison.Ordinal));
    });

    [Fact]
    public void What_cannot_wait_is_asked_for_again_with_what_was_typed() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var dialogs = new Answers();
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        dialogs.Next.Enqueue(asked =>
        {
            (Texts(asked)[0].Value, Texts(asked)[1].Value) = ("/part", "2h");
            return true;
        });
        dialogs.Next.Enqueue(asked =>
        {
            Assert.Equal(["/part", "2h"], Texts(asked).Select(t => t.Value));
            return false;
        });
        Assert.False(await LaterPages.AddAsync(dialogs, app.App, cats, ""));
        Assert.Empty(app.App.Later.All);
    });

    [Fact]
    public void Keeping_a_scheduled_message_leaves_it_selected() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var dialogs = new Answers();
        var chat = t.Network.OpenChat("ann");
        Assert.Null(t.App.Later.Add(chat, "coffee", t.App.Clock.GetUtcNow().AddHours(1)));
        Assert.Null(t.App.Later.Add(chat, "tea", t.App.Clock.GetUtcNow().AddHours(2)));
        LaterPages.Open(dialogs, t.App);
        var pages = Assert.Single(dialogs.Opened);
        var list = Of<ListField>(pages);
        list.Selected = 1;
        dialogs.Agrees.Enqueue(false);
        await Button(pages, "_Remove").Run();
        Assert.Equal(2, t.App.Later.All.Count);
        Assert.Contains("tea", Assert.Single(dialogs.Asked), StringComparison.Ordinal);
        Assert.Equal(1, list.Selected);
        dialogs.Agrees.Enqueue(true);
        list.Removed!();
        Assert.Equal("coffee", Assert.Single(t.App.Later.All).Text);
        pages.OnClosed();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_cannot_be_changed_comes_back_to_the_editor(bool gone) => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var dialogs = new Answers();
        var chat = t.Network.OpenChat("ann");
        Assert.Null(t.App.Later.Add(chat, "coffee", t.App.Clock.GetUtcNow().AddHours(1)));
        LaterPages.Open(dialogs, t.App);
        var pages = Assert.Single(dialogs.Opened);
        var words = gone ? "a cup of tea" : "/part";
        dialogs.Next.Enqueue(asked =>
        {
            Texts(asked)[0].Value = words;
            Texts(asked)[1].Value = "2h";
            if (gone)
            {
                Assert.True(t.App.Later.Remove(Assert.Single(t.App.Later.All)));
            }

            return true;
        });
        dialogs.Agrees.Enqueue(true);
        dialogs.Next.Enqueue(asked =>
        {
            Assert.Equal([words, "2h"], Texts(asked).Select(t => t.Value));
            Texts(asked)[0].Value = "tea";
            return true;
        });
        await Button(pages, "_Edit…").Run();
        Assert.Empty(dialogs.Next);
        if (gone)
        {
            Assert.Contains(dialogs.Asked, s => s.Contains(words, StringComparison.Ordinal));
        }

        Assert.Equal("tea", Assert.Single(t.App.Later.All).Text);
        pages.OnClosed();
    });

    [Fact]
    public void A_changed_message_stays_when_the_question_was_about_earlier_words() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var dialogs = new Answers();
        var chat = t.Network.OpenChat("ann");
        Assert.Null(t.App.Later.Add(chat, "coffee", t.App.Clock.GetUtcNow().AddHours(1)));
        LaterPages.Open(dialogs, t.App);
        var pages = Assert.Single(dialogs.Opened);
        dialogs.WhenAsked = risky =>
        {
            Assert.True(risky);
            Assert.Null(t.App.Later.Edit(Assert.Single(t.App.Later.All), "tea"));
            return Task.CompletedTask;
        };
        dialogs.Agrees.Enqueue(true);
        await Button(pages, "_Remove").Run();
        Assert.Contains("coffee", Assert.Single(dialogs.Asked), StringComparison.Ordinal);
        Assert.Equal("tea", Assert.Single(t.App.Later.All).Text);
        Assert.Contains("changed", dialogs.Said[^1], StringComparison.Ordinal);
        pages.OnClosed();
    });

    [Fact]
    public void Those_that_wait_can_be_changed_and_removed() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var dialogs = new Answers();
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        var now = app.App.Clock.GetUtcNow();
        LaterPages.Open(dialogs, app.App);
        var pages = dialogs.Opened.Single();
        var list = Of<ListField>(pages);
        Assert.Empty(list.Rows);
        Assert.False(Button(pages, "_Remove").CanRun!());

        // It follows what happens elsewhere, and stays at the same message.
        Assert.Null(app.App.Later.Add(cats, "second", now.AddHours(2)));
        Assert.Null(app.App.Later.Add(cats, "first", now.AddHours(1)));
        Assert.EndsWith(": second", list.Rows[list.Selected], StringComparison.Ordinal);

        // The time stays when it isn't changed.
        var second = app.App.Later.All[1];
        var at = second.At;
        dialogs.Next.Enqueue(asked =>
        {
            Texts(asked)[0].Value = "changed";
            return true;
        });
        await Button(pages, "_Edit…").Run();
        Assert.Equal(("changed", at), (second.Text, second.At));

        dialogs.Next.Enqueue(asked =>
        {
            Texts(asked)[1].Value = "10m";
            return true;
        });
        await Button(pages, "_Edit…").Run();
        Assert.Equal(second, app.App.Later.All[0]);
        Assert.Equal(0, list.Selected);

        // Not connected, it can't go out, and stays.
        await Button(pages, "_Send now").Run();
        Assert.StartsWith("Can't send it", dialogs.Said[^1], StringComparison.Ordinal);
        Assert.Equal(2, app.App.Later.All.Count);

        dialogs.Agrees.Enqueue(true);
        dialogs.Agrees.Enqueue(true);
        await Button(pages, "_Remove").Run();
        Assert.Equal("first", Assert.Single(app.App.Later.All).Text);
        await Button(pages, "_Remove").Run();
        Assert.Empty(list.Rows);
        Assert.False(Button(pages, "_Edit…").CanRun!());
    });

    [Fact]
    public void Keys_go_from_message_to_message_of_a_person_and_with_a_link() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        var cats = app.App.Current = app.Network.Open("#cats", ConversationKind.Channel);
        void Add(string who, string text) => cats.Lines.Add(new ChatLine(app.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Level = Levels.Public, Sender = who, Text = text });
        Add("ann", "one");
        Add("bob", "see https://example.org/cats");
        Add("ann", "two");
        Action(actions, "person_up").Run();
        Assert.Equal("two", window.Selected?.Text);
        Action(actions, "person_up").Run();
        Assert.Equal("one", window.Selected?.Text);
        Action(actions, "person_up").Run();
        Assert.Equal("No earlier message of ann here", window.Said[^1]);
        Action(actions, "link_down").Run();
        Assert.Equal("bob", window.Selected?.Sender);
        Action(actions, "link_down").Run();
        Assert.Equal("No later link here", window.Said[^1]);
        Action(actions, "person_down").Run();
        Assert.Equal("No later message of bob here", window.Said[^1]);
    });
}
