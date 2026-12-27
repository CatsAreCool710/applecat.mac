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

/// <summary>A window that isn't there.</summary>
internal sealed class TestWindow(ChatApp app) : Answers, IChatWindow
{
    public KeyChord? Keys { get; init; }

    public List<string> Did { get; } = [];

    public Conversation? Shown => app.Current;

    public ChatLine? Selected { get; set; }

    public bool IsFullScreen { get; set; }

    public bool CanStayOnTop { get; init; } = true;

    public bool CanOwnWindow { get; init; } = true;

    public void ToggleOwnWindow(Conversation conversation) => Did.Add("own window " + conversation.Name);

    public string Input { get; set; } = "";

    public bool IsInMessages { get; set; }

    Task<KeyChord?> IDialogs.AskKeysAsync(string title) => Task.FromResult(Keys);

    public void Go(Conversation? conversation, bool focusesBox = false, string? said = null)
    {
        if (conversation is not null)
        {
            app.Current = conversation;
            Did.Add("go " + conversation.Name);
        }
    }

    public void FocusBox() => Did.Add("box");

    public void FocusMessages() => Did.Add("messages");

    public void MoveArea(int by) => Did.Add("area " + by);

    public ChatLine? MoveMessage(int by) => Selected = Shown?.Lines.LastOrDefault();

    public void GoToLine(ChatLine line) => Selected = line;

    public void Insert(string text) => Input += text;

    public void Format(char code, string name, string value = "") => Did.Add("format " + name + value);

    public void ShowMessageMenu() => Did.Add("menu");

    public void ShowText(string title, string text, bool startsAtEnd = false) => Did.Add($"{title}: {text}");

    public void ShowPages(Pages pages) =>
        Did.Add($"{pages.Title}: {string.Join('\n', pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields).OfType<ListField>().SelectMany(l => l.Rows))}");

    public void ShowSearch(Conversation where, string text) => Did.Add("search");

    public void ShowChannels(ChatNetwork network, string text) => Did.Add("channels");

    public override void Copy(string text, string said) => Did.Add("copy " + text);

    public override void Browse(string address) => Did.Add("browse " + address);

    public Task ShowSettingsAsync(string page = "") => Task.CompletedTask;

    public Task SetUpAsync() => Task.CompletedTask;

    public void ShowAbout() => Did.Add("about");

    public Task BackUpAsync() => Task.CompletedTask;

    public Task RestoreAsync() => Task.CompletedTask;

    public Task InstallAsync(string package)
    {
        Did.Add("install " + package);
        return Task.CompletedTask;
    }

    public Task ExitAsync() => Task.CompletedTask;
}

public sealed class ActionTests
{
    private static KeyChord Keys(string text) => KeyChord.Parse(text)!.Value;

    private static ChatLine Line(TestApp app, string sender, string text, string? id = null) => new(app.App.Wording)
    {
        Time = DateTimeOffset.UtcNow,
        Kind = LineKind.Message,
        Level = Levels.Public,
        Sender = sender,
        Text = text,
        MessageId = id,
    };

    [Fact]
    public void Keys_go_to_conversations_and_say_messages() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        chat.Lines.Add(Line(app, "ann", "hello"));
        var number = app.App.Numbered.ToList().IndexOf(chat) + 1;
        Assert.True(actions.Press(Keys("Alt+" + number)));
        Assert.Same(chat, app.App.Current);
        Assert.False(actions.Press(Keys("Alt+L")));
        app.Listener.Take();
        Assert.True(actions.Press(Keys("Ctrl+1")));
        Assert.Contains(app.Listener.Take(), s => s.Contains("hello", StringComparison.Ordinal));
        Assert.True(actions.Press(Keys("Ctrl+1")));
        Assert.Contains(window.Did, d => d.StartsWith("copy", StringComparison.Ordinal));
        Assert.True(actions.Press(Keys("Ctrl+B")));
        Assert.Contains("format Bold", window.Did);
        Assert.False(actions.Press(Keys("Ctrl+Shift+F12")));
        Assert.True(actions.Press(Keys("Ctrl+Slash")));
        Assert.Contains("Ctrl+Shift+Tab", window.Did[^1], StringComparison.Ordinal);
    });

    [Fact]
    public void No_usual_keys_are_given_twice() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var actions = new ChatActions(app.App, new TestWindow(app.App));
        Assert.Empty(actions.All.Where(a => a.UsualKeys.Length > 0).GroupBy(a => KeyChord.Parse(a.UsualKeys)).Where(g => g.Key is null || g.Count() > 1).SelectMany(g => g).Select(a => a.Id));
        Assert.All(actions.All.Where(a => a.UsualKeys.Length > 0), a => Assert.NotNull(actions.KeysOf(a)));
        Assert.Equal(8, actions.Menus.Count);
        foreach (var (title, entries) in actions.Menus)
        {
            var twice = entries.OfType<AppAction>().Where(a => a.Title.Contains('_', StringComparison.Ordinal))
                .GroupBy(a => char.ToUpperInvariant(a.Title[a.Title.IndexOf('_', StringComparison.Ordinal) + 1])).Where(g => g.Count() > 1);
            Assert.Equal("", string.Join('\n', twice.Select(g => $"{title}: {string.Join(" / ", g.Select(a => a.Title))}")));
        }
    });

    [Fact]
    public void A_shortcut_can_be_bound_with_a_command() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        IClientActions actions = new ChatActions(app.App, new TestWindow(app.App));
        Assert.Null(actions.Bind("join", "Ctrl+Shift+J"));
        Assert.Equal("Ctrl+Shift+J", actions.Actions.First(a => a.Name == "join").Keys);
        Assert.NotNull(actions.Bind("join", "Ctrl+C"));
        Assert.NotNull(actions.BindCommand("Ctrl+Shift+J", "/me waves"));
        Assert.Null(actions.BindCommand("F9", "/me waves"));
        Assert.Equal("/me waves", app.App.Preferences.CommandKeys["F9"]);
    });

    [Fact]
    public void Enter_opens_the_link_of_a_message_and_never_joins() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        chat.Lines.Add(window.Selected = Line(app, "ann", "see https://example.org/a"));
        actions.ChooseMessage();
        Assert.Contains("browse https://example.org/a", window.Did);
        chat.Lines.Add(window.Selected = Line(app, "ann", "come to #cats"));
        actions.ChooseMessage();
        Assert.Equal("menu", window.Did[^1]);
        Assert.Contains(actions.MessageMenu(window.Selected), m => m.Title.Contains("#cats", StringComparison.Ordinal));
    });

    [Fact]
    public void A_link_from_elsewhere_asks_first() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        await actions.OpenLinkAsync("ircs://irc.example.org/cats");
        Assert.Single(window.Asked);
        Assert.Single(app.App.Networks);
    });

    [Fact]
    public void Every_menu_says_what_it_does() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        var line = Line(app, "ann", "hello", "id1");
        chat.Lines.Add(line);
        MenuEntry[] all = [.. actions.MessageMenu(line), .. actions.PersonMenu(chat, "ann"), .. actions.ConversationMenu(chat), .. actions.ConversationMenu(app.Network.Server)];
        Assert.All(all.Where(m => m != MenuEntry.Line), m => Assert.True(m.Title.Length > 0 && (m.Run is null) != (m.Entries is null)));
        actions.PersonMenu(chat, "ann").First(m => m.Title == "_Friend").Run!();
        Assert.Contains("ann", app.Network.Config.Friends);
        Assert.True(actions.PersonMenu(chat, "ann").First(m => m.Title == "_Friend").IsOn);
    });
}

/// <summary>By itself, because it changes what the keys are called for the whole program.</summary>
[CollectionDefinition(nameof(KeyStyleTests), DisableParallelization = true)]
[Collection(nameof(KeyStyleTests))]
public sealed class KeyStyleTests
{
    [Fact]
    public void A_system_can_have_other_names_and_keys() => OneThread.Run(async () =>
    {
        var (names, taken, usual) = (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Usual);
        try
        {
            KeyStyle.Names = ("Command", "Option");
            KeyStyle.Taken = new HashSet<string> { "Ctrl+M" };
            KeyStyle.Usual = new Dictionary<string, string> { ["messages"] = "Ctrl+Shift+M", ["channel-modes"] = "Ctrl+Alt+M" };
            var keys = KeyChord.Parse("Command+Option+Up")!.Value;
            Assert.Equal("Ctrl+Alt+Up", keys.ToString());
            Assert.Equal("Command+Option+Up", keys.Shown);
            Assert.Equal("Command+M is reserved", KeyChord.Parse("Cmd+M")!.Value.Problem);
            await using var app = new TestApp();
            IClientActions actions = new ChatActions(app.App, new TestWindow(app.App));
            Assert.Equal("Command+Shift+M", actions.Actions.First(a => a.Name == "messages").Keys);
            Assert.Null(actions.Bind("join", "Option+F9"));
            Assert.Equal("Alt+F9", app.App.Preferences.Keys["join"]);
        }
        finally
        {
            (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Usual) = (names, taken, usual);
        }
    });
}
