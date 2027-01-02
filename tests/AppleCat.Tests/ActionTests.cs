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

    public Func<string, string?>? ReadPicture { get; init; }

    string? IDialogs.WhyNotPicture(string file) => ReadPicture is { } read ? read(file) : Backdrop.WhyNot(file);

    public IReadOnlyList<AppleCat.Irc.Text.TextSpan> Parts { get; private set; } = [];

    public List<string> Did { get; } = [];

    public Conversation? Shown => app.Current;

    public Func<string?>? MissingDevice { get; init; }

    public WindowTraits Traits { get; set; } = (WindowTraits)(-1);

    public ChatLine? Selected { get; set; }

    public IReadOnlyList<ChatLine> Several { get; set; } = [];

    public SettingsHost Host => new(app, []) { UpdatesItself = Updates is not null };

    public IProgramUpdates? Updates { get; init; }

    public IEditing? Editing { get; init; }

    public IReadOnlyList<SystemSwitch> Switches { get; init; } = [];

    public bool IsFullScreen { get; set; }

    public bool CanStayOnTop { get; init; } = true;

    public bool CanOwnWindow { get; init; } = true;

    public bool IsOwnWindow { get; init; }

    public Conversation? Chosen { get; set; }

    public void CloseWindow() => Did.Add("close window");
    public void SayFormatting() => Did.Add("say formatting");

    public void ToggleOwnWindow(Conversation conversation) => Did.Add("own window " + conversation.Name);

    public string Input { get; set; } = "";

    public Task SendAsync()
    {
        Did.Add("send " + Input);
        return Task.CompletedTask;
    }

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

    public (ChatLine? Line, string Problem) MoveTo(StepTo kind, bool isBack)
    {
        var (at, problem) = Stepping.Find(Shown!, Shown!.Lines, Selected is null ? Shown.Lines.Count : Shown.Lines.IndexOf(Selected), isBack, kind);
        return at < 0 ? (null, problem) : (Selected = Shown.Lines[at], "");
    }

    public void GoToLine(ChatLine line) => Selected = line;

    public void LoadOlder() => Did.Add("load older");

    public void Insert(string text) => Input += text;

    public void InsertAsIs(string text) => Input += text;

    public void Format(char code, string name, string value = "") => Did.Add("format " + name + value);

    public void ShowMessageMenu() => Did.Add("menu");

    public void ShowText(string title, string text, bool startsAtEnd = false, IReadOnlyList<AppleCat.Irc.Text.TextSpan>? parts = null)
    {
        Parts = parts ?? [];
        Did.Add($"{title}: {text}");
    }

    /// <summary>The last window that nothing waits for.</summary>
    public Pages? LastPages { get; private set; }

    public void ShowPages(Pages pages)
    {
        LastPages = pages;
        Did.Add($"{pages.Title}: {string.Join('\n', pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields).OfType<ListField>().SelectMany(l => l.Rows))}");
    }

    public void ShowSearch(Conversation where, string text) => Did.Add("search");

    public void ShowChannels(ChatNetwork network, string text) => Did.Add("channels");

    public override void Copy(string text, string said) => Did.Add("copy " + text);

    public override void Browse(string address) => Did.Add("browse " + address);

    public Task ShowSettingsAsync(string page = "") => Task.CompletedTask;

    public Task SetUpAsync() => Task.CompletedTask;

    public void ShowAbout() => Did.Add("about");

    public Task BackUpAsync() => Task.CompletedTask;

    public Task RestoreAsync() => Task.CompletedTask;

    public Task RestoreAsync(string path, string password) => Task.CompletedTask;

    public Task InstallAsync(string package)
    {
        Did.Add("install " + package);
        return Task.CompletedTask;
    }

    public Task ExitAsync() => Task.CompletedTask;
}

public sealed class ActionTests
{
    [Theory]
    [InlineData(false, "same")]
    [InlineData(false, "confirm")]
    [InlineData(true, "same")]
    [InlineData(true, "confirm")]
    [InlineData(true, "nick")]
    public void A_network_must_still_match_the_link_after_each_question(bool asksNick, string change) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var other = app.App.AddNetwork(new NetworkConfig { Name = "Other", Host = "irc.test" });
        var link = AppleCat.Irc.Protocol.IrcLink.Parse("irc://irc.test/cats")!;
        var plan = await ChatActions.ChooseNetworkAsync(app.App, link, (_, _) => Task.FromResult<int?>(1));
        Assert.Same(other, plan?.Network);
        var questions = new List<string>();
        async Task<bool> Yes(string step)
        {
            questions.Add(step);
            await Task.Yield();
            if (change == step)
            {
                other.Config.Host = "another.test";
            }

            return true;
        }

        var may = await ChatActions.MayFollowAsync(other, link, () => Yes("confirm"), asksNick ? () => Yes("nick") : null)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(change == "same", may);
        Assert.Equal(asksNick && change != "confirm" ? ["confirm", "nick"] : ["confirm"], questions);
    });

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void A_channel_link_asks_which_matching_network_to_use(bool agrees, bool changes) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var other = app.App.AddNetwork(new NetworkConfig { Name = "Other", Host = "irc.test", Nick = "me" });
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        window.Next.Enqueue(pages =>
        {
            var list = Assert.Single(pages.All[0].Tabs[0].Fields.OfType<ListField>());
            Assert.Equal(["Net", "Other"], list.Rows);
            list.Selected = 1;
            if (changes)
            {
                other.Config.Host = "another.test";
            }

            return agrees;
        });

        await actions.OpenLinkAsync("irc://irc.test/cats");
        Assert.Empty(window.Next);
        Assert.Equal("Open #cats on Net or on Other?", window.Asked[0]);
        if (agrees && !changes)
        {
            Assert.Equal("Connect to Other and join #cats?", window.Asked[1]);
            Assert.Equal("Connect and join", Assert.Single(window.Agreements));
        }
        else
        {
            Assert.Single(window.Asked);
        }

        Assert.All(app.App.Networks, n => Assert.False(n.IsConnected));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Typing_while_a_message_is_loading_keeps_the_current_selection(bool types) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var here = app.App.Current = app.Network.Server;
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        var reads = 0;
        app.App.Written = () => types && ++reads > 1 ? "typing" : "before";
        const string Text = "a word https://example.org/";
        app.App.History.Add(app.Network.Config.Id, "ann", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", Text));
        actions.All.Single(a => a.Id == "links_window").Run();
        await app.Until(() => window.Opened.Count > 0, "the links");
        var pages = Assert.Single(window.Opened);
        var buttons = pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields).OfType<ButtonsField>().SelectMany(b => b.Buttons);
        await buttons.Single(b => b.Label == "_Go to message").Run();
        await app.Until(() => window.Selected is not null || (app.Network.Find("ann") is { } there && Finding.HasStarted(there)), "the result");
        pages.OnClosed();
        if (types)
        {
            Assert.Same(here, app.App.Current);
            Assert.Null(window.Selected);
            Assert.DoesNotContain("That message isn't there any more", window.Said);
        }
        else
        {
            Assert.Equal("ann", app.App.Current?.Name);
            Assert.Equal(Text, window.Selected?.Text);
        }
    });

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
    public void Reading_as_text_keeps_the_words_and_their_marks_even_if_speech_leaves_them_out() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.SpokenEmoji = SpokenEmoji.None;
        app.App.Preferences.SpokenLinks = SpokenLinks.Site;
        var chat = app.App.Current = app.Network.OpenChat("ann");
        const string words = "hello \U0001F408 https://example.org/path";
        chat.Lines.Add(Line(app, "ann", "\u0002" + words));
        chat.Lines.Add(Line(app, "bob", "\u001efive\u001e six"));
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        Assert.Single(actions.All, a => a.Id == "read_as_text").Run();
        var lines = Assert.Single(window.Did);
        Assert.Contains(words + "\n", lines, StringComparison.Ordinal);
        Assert.EndsWith("five six", lines, StringComparison.Ordinal);
        Assert.Equal(words, Assert.Single(window.Parts, p => p.Style.Bold).Text);
        Assert.Equal("five", Assert.Single(window.Parts, p => p.Style.Strikethrough).Text);
        Assert.Equal($"{chat.Title}: " + string.Concat(window.Parts.Select(p => p.Text)), lines);
    });

    [Fact]
    public void The_number_of_a_buffer_that_is_open_says_its_name() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        var dogs = app.Network.Open("#dogs", ConversationKind.Channel);
        var own = app.App.AddWindow("pets", Levels.None)!;
        app.App.Hold(own, cats);
        app.App.Hold(own, dogs);
        app.App.Current = cats;
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        var number = app.App.Numbered.ToList().IndexOf(own) + 1;
        app.Listener.Take();
        Assert.True(actions.Press(Keys("Alt+" + number)));
        Assert.Equal("! " + own.Spoken, Assert.Single(app.Listener.Take()));

        // It is where the user is, and no answer to keep on screen.
        Assert.Empty(window.Said);
    });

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
        Assert.True(actions.Press(Keys("Ctrl+Shift+O")));
        Assert.Contains("load older", window.Did);
        Assert.False(actions.Press(Keys("Ctrl+Shift+F12")));
        Assert.True(actions.Press(Keys("Ctrl+Shift+Slash")));
        Assert.Contains(window.Opened[^1].All.SelectMany(p => p.Tabs[0].Fields).OfType<ListField>().SelectMany(l => l.Rows), r => r.Contains("Ctrl+Shift+Tab", StringComparison.Ordinal));
    });

    [Fact]
    public void Colors_and_emoji_are_chosen_for_the_message_box() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        app.App.Current = app.Network.OpenChat("ann");
        window.Next.Enqueue(p =>
        {
            var fields = p.All[0].Tabs[0].Fields;
            var list = fields.OfType<ListField>().Single();
            Assert.Equal(99, list.Rows.Count);
            Assert.Equal("Red, 4", list.Rows[4]);
            list.Selected = 4;
            return true;
        });
        Assert.True(actions.Press(Keys("Ctrl+K")));
        Assert.Contains("format Red04", window.Did);
        window.Next.Enqueue(p =>
        {
            p.All[0].Tabs[0].Fields.OfType<TextField>().Single().Value = "tada";
            return true;
        });
        Assert.True(actions.Press(Keys("Ctrl+Shift+J")));
        Assert.Equal("\U0001F389", window.Input);
        Assert.Equal(["Bold", "Italic", "Underline", "Strikethrough", "Color", "Emoji"], actions.FormatBar.Select(b => b.Action.Name));
    });

    [Fact]
    public void Details_of_a_person_are_in_their_menu() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        actions.PersonMenu(chat, "ann").First(e => Field.Plain(e.Title) == "Details").Run!();
        Assert.Contains(window.Did, d => d.StartsWith("ann: ann", StringComparison.Ordinal));
    });

    private sealed class Editor : IEditing
    {
        public List<EditCommand> Done { get; } = [];

        public bool CanEdit(EditCommand command) => command != EditCommand.Redo;

        public void Edit(EditCommand command) => Done.Add(command);
    }

    [Fact]
    public void Status_says_once_that_a_device_is_not_connected() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        string? problem = "Headset is not connected";
        var window = new TestWindow(app.App) { MissingDevice = () => Interlocked.Exchange(ref problem, null) };
        using var actions = new ChatActions(app.App, window);
        var status = actions.All.Single(a => a.Id == "status");
        status.Run();
        Assert.Contains("Headset is not connected", window.Said.Last(), StringComparison.Ordinal);
        status.Run();
        Assert.DoesNotContain("Headset is not connected", window.Said.Last(), StringComparison.Ordinal);
    });

    [Fact]
    public void The_menu_and_setting_call_it_quitting() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        var quit = Assert.Single(actions.All, a => a.Id == "exit");
        Assert.Equal("Quit", Field.Plain(quit.Title));
        Assert.Equal("Ctrl+Q", quit.UsualKeys);
        var pages = SettingsPages.Make(new(app.App, actions.All), window);
        var flags = pages.All.SelectMany(g => g.Tabs).SelectMany(t => t.Fields).OfType<CheckField>().ToArray();
        Assert.DoesNotContain(flags, f => f.Name.Contains("exit", StringComparison.OrdinalIgnoreCase));
        var ask = Assert.Single(flags, f => f.Name == "Ask before quitting while connected");
        ask.Value = !app.App.Preferences.AsksBeforeExit;
        pages.Accept();
        Assert.Equal(ask.Value, app.App.Preferences.AsksBeforeExit);
    });

    [Fact]
    public void The_menu_can_send_what_is_in_the_box() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        var send = Assert.Single(actions.Menus[1].Actions.OfType<AppAction>(), a => a.Id == "send");
        Assert.Null(actions.KeysOf(send));
        Assert.False(send.CanRun());
        window.Input = "hello";
        Assert.True(send.CanRun());
        send.Run();
        Assert.Equal("send hello", Assert.Single(window.Did));
    });

    [Fact]
    public void The_usual_editing_is_in_a_menu_with_its_keys_and_leaves_them_to_the_fields() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var editor = new Editor();
        using var actions = new ChatActions(app.App, new TestWindow(app.App) { Editing = editor });
        var menu = actions.Menus[1].Actions.OfType<AppAction>().ToList();
        Assert.Equal(["undo", "redo", "cut", "copy_text", "copy_link", "paste", "select_all"], menu.Take(7).Select(a => a.Id));
        Assert.Equal("Ctrl+C", actions.KeysOf(menu[3])?.ToString());
        Assert.False(menu[1].CanRun());
        menu[3].Run();
        Assert.Equal([EditCommand.Copy], editor.Done);
        Assert.False(actions.Press(Keys("Ctrl+C")));
        Assert.Single(editor.Done);
    });

    [Fact]
    public void No_menu_shows_an_underscore() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var actions = new ChatActions(app.App, new TestWindow(app.App) { Editing = new Editor() });
        var ann = app.Network.OpenChat("ann");
        ann.Lines.Add(new(app.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Level = Levels.Public, Sender = "ann", Text = "see https://example.org/cats" });
        static IEnumerable<string> All(IEnumerable<MenuEntry> menu) => menu.SelectMany(m => (m.Entries is { } its ? All(its) : []).Prepend(m.Title));
        List<string> titles = [.. actions.Menus.Select(m => m.Title), .. actions.All.SelectMany(a => new[] { a.Title, a.Group, actions.TitleOf(a) })];
        foreach (var open in new[] { ann, app.Network.Server })
        {
            app.App.Current = open;
            titles.AddRange(All([.. actions.BufferMenu(), .. actions.ConversationMenu(open), .. actions.PersonMenu(open, "ann"), .. actions.PeopleMenu(open, ["ann", "bob"]), .. actions.MessageMenu(ann.Lines[^1])]));
        }

        // One is before the access key, and more than one would be to see.
        Assert.True(titles.Count > 300);
        Assert.Empty(titles.Where(t => t.Count(c => c == '_') > 1).Distinct());
    });

    [Fact]
    public void Each_menu_uses_its_letters_once() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config()) { Server = server };
        _ = t.Network.ConnectAsync();
        await server.Accept();
        await t.Until(() => t.Network.IsConnected, "connected");
        var window = new TestWindow(t.App) { Editing = new Editor() };
        using var actions = new ChatActions(t.App, window);
        var chat = t.Network.OpenChat("ann");
        var channel = t.Network.Open("#cats", ConversationKind.Channel);
        await t.Network.CloseAsync(t.Network.OpenChat("bob"));
        t.App.Preferences.FoldsMessagesAt = 100;
        var line = Line(t, "ann", "see https://example.org/cats " + new string('a', 120));
        line.Preview = new("https://example.org/cats", "Cat") { Image = new byte[] { 1 } };
        chat.Lines.Add(line);
        Assert.True(line.IsFolded);
        List<string> twice = [];
        void Inspect(IReadOnlyList<MenuEntry> entries)
        {
            if (BufferTests.Doubled(entries) is { Length: > 0 } duplicates)
            {
                twice.Add(duplicates);
            }
        }

        Inspect([.. actions.Menus.Select(m => new MenuEntry(m.Title))]);
        foreach (var current in new[] { chat, channel, t.Network.Server })
        {
            t.App.Current = current;
            Inspect(actions.BufferMenu());
            Inspect(actions.ConversationMenu(current));
            Inspect(actions.PersonMenu(current, "ann"));
            Inspect(actions.PeopleMenu(current, ["ann", "bob"]));
            Inspect(actions.MessageMenu(line));
        }

        Assert.True(twice.Count == 0, string.Join('\n', twice.Distinct()));
    });

    [Fact]
    public void No_usual_keys_are_given_twice() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var actions = new ChatActions(app.App, new TestWindow(app.App) { Editing = new Editor() });
        Assert.Empty(actions.All.Where(a => a.UsualKeys.Length > 0).GroupBy(a => KeyChord.Parse(a.UsualKeys)).Where(g => g.Key is null || g.Count() > 1).SelectMany(g => g).Select(a => a.Id));
        Assert.All(actions.All.Where(a => a.UsualKeys.Length > 0), a => Assert.NotNull(actions.KeysOf(a)));
        Assert.Equal(8, actions.Menus.Count);

        // That of what is open has no more than fits it, which BufferTests looks at.
        foreach (var (title, entries) in actions.Menus.Where(m => m.Title != ChatActions.BufferMenuTitle))
        {
            // A group is a menu of its own, with its name in the one around it.
            var all = entries.OfType<AppAction>().ToList();
            var titles = all.Select(a => (In: a.Group, a.Title)).Concat(all.Where(a => a.Group.Length > 0).Select(a => (In: "", Title: a.Group)).Distinct());
            var twice = titles.Where(t => t.Title.Contains('_', StringComparison.Ordinal))
                .GroupBy(t => (t.In, char.ToUpperInvariant(t.Title[t.Title.IndexOf('_', StringComparison.Ordinal) + 1]))).Where(g => g.Count() > 1);
            Assert.Equal("", string.Join('\n', twice.Select(g => $"{title}: {string.Join(" / ", g.Select(t => t.Title))}")));

            // What is in one is together, or its menu would be there twice.
            Assert.Distinct(entries.Select(a => a?.Group ?? "").Where((g, i) => g.Length > 0 && (i == 0 || entries[i - 1]?.Group != g)));
        }
    });

    [Fact]
    public void What_the_user_puts_on_a_number_goes_first() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        IClientActions actions = new ChatActions(app.App, new TestWindow(app.App));
        Assert.Null(actions.BindCommand("Alt+1", "/echo waves"));
        Assert.True(((ChatActions)actions).Press(Keys("Alt+1")));
        Assert.Contains(app.App.Current!.Lines, l => l.PlainText.Contains("waves", StringComparison.Ordinal));
    });

    [Fact]
    public void A_conversation_moves_past_the_next_one() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var (ann, bob) = (app.Network.OpenChat("ann"), app.Network.OpenChat("bob"));
        app.App.Current = ann;
        var number = app.App.Numbered.ToList().IndexOf(ann);
        Assert.True(actions.Press(Keys("Ctrl+Shift+Page down")));
        Assert.Equal((number + 1, number), (app.App.Numbered.ToList().IndexOf(ann), app.App.Numbered.ToList().IndexOf(bob)));
        Assert.Contains($"ann, {number + 2}", window.Said[^1], StringComparison.Ordinal);
        Assert.True(actions.Press(Keys("Ctrl+Shift+Page up")));
        Assert.Equal(number, app.App.Numbered.ToList().IndexOf(ann));
    });

    [Fact]
    public void The_menu_of_a_nick_gives_them_a_sound() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        window.Next.Enqueue(asked => asked.StartField is ListField { Rows.Count: > 0 });
        actions.PersonMenu(chat, "ann").First(m => m.Title == "Sou_nd…").Run!();
        var its = Assert.Single(app.App.Preferences.SoundsOfPeople);
        Assert.Equal(("ann", "private"), (its.Who, its.Sound));
        window.Next.Enqueue(_ => true);
        actions.PersonMenu(chat, "ann").First(m => m.Title == "Sou_nd…").Run!();
        Assert.Single(app.App.Preferences.SoundsOfPeople);
    });

    [Fact]
    public void A_nick_and_the_middle_button_do_what_the_settings_say() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        app.App.Preferences.NickClick = NickAction.Mention;
        actions.ChooseNick("bob");
        Assert.Equal("bob", window.Input.Trim());
        app.App.Preferences.NickClick = NickAction.Chat;
        actions.ChooseNick("bob");
        Assert.Equal("go bob", window.Did[^1]);
        app.App.Preferences.MiddleClick = MiddleClick.OwnWindow;
        actions.MiddleClick(chat);
        Assert.Equal("own window ann", window.Did[^1]);
        app.App.Preferences.MiddleClick = MiddleClick.Close;
        actions.MiddleClick(app.Network.Server);
        Assert.DoesNotContain(app.Network.Server, app.App.Conversations);
        actions.MiddleClick(chat);
        Assert.DoesNotContain(chat, app.App.Conversations);
    });

    [Fact]
    public void Resetting_a_key_with_no_usual_action_gives_close_its_own_keys_back() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        using var actions = new ChatActions(t.App, new TestWindow(t.App));
        IClientActions client = actions;
        t.App.Client = client;
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/bind close F9"));
        Assert.Equal("close", client.ActionWith("F9")?.Name);
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/bind -reset F9"));
        Assert.Null(client.ActionWith("F9"));
        Assert.Equal("close", client.ActionWith("Ctrl+W")?.Name);
        Assert.DoesNotContain("close", t.App.Preferences.Keys.Keys);
    });

    [Theory]
    [InlineData("none", "")]
    [InlineData("default", "Ctrl+W")]
    [InlineData("F8", "F8")]
    [InlineData("Ctrl+F12", "Ctrl+F12")]
    [InlineData("Ctrl+F12, C, D", "Ctrl+F12, C, D")]
    public void Rebinding_an_action_replaces_the_longer_keys_too(string what, string expected) => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        using var actions = new ChatActions(t.App, new TestWindow(t.App));
        IClientActions client = actions;
        t.App.Client = client;
        var before = t.App.Preferences.CommandKeys;
        before["terminal/Ctrl+F12, C"] = "/close";
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/bind close Ctrl+F12, C"));
        Assert.Equal("/close", t.App.Preferences.CommandKeys["Ctrl+F12, C"]);
        Assert.False(await Commands.TypedAsync(t.App, t.Network.Server, "/bind close Ctrl+C"));
        Assert.Equal("/close", t.App.Preferences.CommandKeys["Ctrl+F12, C"]);
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/bind close " + what));
        Assert.False(t.App.Preferences.CommandKeys.ContainsKey("Ctrl+F12, C"));
        Assert.Equal("/close", t.App.Preferences.CommandKeys["terminal/Ctrl+F12, C"]);
        Assert.Equal(expected, client.Actions.Single(a => a.Name == "close").Keys);
        if (!what.StartsWith("Ctrl+F12", StringComparison.Ordinal))
        {
            Assert.False(actions.Press(Keys("Ctrl+F12")));
        }
    });

    [Fact]
    public void The_desktop_shows_and_changes_only_its_own_shortcuts() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var p = t.App.Preferences;
        p.Keys["terminal/close"] = "F9";
        p.CommandKeys["terminal/Ctrl+F12, C"] = "/close";
        p.CommandKeys["terminal/F8"] = "/say ours";
        using var actions = new ChatActions(t.App, new TestWindow(t.App));
        IClientActions client = actions;
        t.App.Client = client;
        Assert.Null(client.Bind("close", ""));
        Assert.Empty(client.Actions.Single(a => a.Name == "close").Keys);
        Assert.DoesNotContain(new ShortcutEdits(actions.All, p).All, s => s.Keys.StartsWith("terminal/", StringComparison.Ordinal));
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/bind F8 /say theirs"));
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/bind -reset -all -yes"));
        Assert.Equal("F9", p.Keys["terminal/close"]);
        Assert.Equal("/say ours", p.CommandKeys["terminal/F8"]);
        Assert.Equal("/say theirs", p.CommandKeys["F8"]);
        Assert.Equal("/close", p.CommandKeys["terminal/Ctrl+F12, C"]);
    });

    [Theory]
    [InlineData("Escape")]
    [InlineData("Alt+F4")]
    public void Keys_that_can_only_cancel_or_quit_cannot_finish_a_shortcut(string last)
    {
        var keys = $"Ctrl+F12, {last}";
        Assert.Equal($"{last} can't come after other keys", KeyChord.WhyNot(keys));
        Assert.Null(KeyChord.Sequence(keys));
    }

    [Fact]
    public void Shift_plus_says_which_shortcut_replaced_zoom() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        using var actions = new ChatActions(t.App, new TestWindow(t.App));
        t.App.Client = actions;
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/bind Ctrl+Shift+Plus /echo success"));
        Assert.Contains(OperatingSystem.IsMacOS() ? "Command+Plus" : "Ctrl+Plus", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.Contains("zoom_in", t.App.Announcer.Last, StringComparison.Ordinal);
        Assert.True(actions.Press(Keys("Ctrl+Plus")));
        Assert.Contains("success", t.App.Current!.Lines[^1].PlainText, StringComparison.Ordinal);
    });

    [Fact]
    public void A_saved_shift_plus_reaches_its_command() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        t.App.Preferences.CommandKeys["Ctrl+Shift+Plus"] = "/echo pressed";
        using var actions = new ChatActions(t.App, new TestWindow(t.App));
        t.App.Client = actions;
        Assert.True(actions.Press(Keys("Ctrl+Plus")));
        Assert.Contains("pressed", t.App.Current!.Lines[^1].PlainText, StringComparison.Ordinal);
        Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/bind -delete Ctrl+Shift+Plus"));
        Assert.Empty(t.App.Preferences.CommandKeys);
    });

    [Fact]
    public void The_menu_clears_the_messages_even_with_an_alias_called_clear() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        using var actions = new ChatActions(t.App, new TestWindow(t.App));
        var here = t.Network.Server;
        t.App.Current = here;
        t.App.Settings.Aliases["clear"] = "/echo typed";
        Assert.True(await Commands.TypedAsync(t.App, here, "/clear"));
        Assert.Contains(here.Lines, l => l.PlainText.Contains("typed", StringComparison.Ordinal));
        actions.All.First(a => a.Id == "clear").Run();
        Assert.Empty(here.Lines);
    });

    [Fact]
    public void A_shortcut_can_be_bound_with_a_command() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        IClientActions actions = new ChatActions(app.App, new TestWindow(app.App));
        Assert.Null(actions.Bind("join", "Ctrl+Shift+J"));
        Assert.Equal("Ctrl+Shift+J", actions.Actions.First(a => a.Name == "join").Keys);
        Assert.NotNull(actions.Bind("join", "Ctrl+C"));

        // What it was for before goes without.
        Assert.Null(actions.BindCommand("Ctrl+Shift+J", "/me waves"));
        Assert.Equal("", actions.Actions.First(a => a.Name == "join").Keys);
        Assert.Equal("/me waves", app.App.Preferences.CommandKeys["Ctrl+Shift+J"]);
        Assert.Equal("join", actions.ResetKeys("Ctrl+J")?.Name);
        Assert.Equal("join", actions.ActionWith("Ctrl+J")?.Name);
    });

    [Fact]
    public void A_shortcut_is_not_taken_from_something_else_by_one_that_starts_with_it() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var its = new ChatActions(app.App, new TestWindow(app.App));
        IClientActions actions = its;
        AppAction Of(string id) => its.All.First(a => a.Id == id);
        Assert.Null(actions.Bind("join", "F9"));
        Assert.Equal("F9 is a shortcut, so F9, C can't be one. To free it, type /bind -delete F9", actions.BindCommand("F9, C", "/echo hello"));
        Assert.Contains("F9 is a shortcut", actions.Bind("lag", "F9, L"), StringComparison.Ordinal);
        Assert.Equal("F9", actions.Actions.First(a => a.Name == "join").Keys);

        // Its own keys don't count. The menu shows those of several keys too.
        Assert.Null(actions.Bind("join", "F9, J"));
        Assert.Equal("F9, J", actions.Actions.First(a => a.Name == "join").Keys);
        Assert.Equal(Of("join").Title + " (F9, J)", its.TitleOf(Of("join")));
        Assert.Contains("F9, J is a shortcut", actions.Bind("lag", "F9"), StringComparison.Ordinal);
        Assert.Equal(Of("lag").Title, its.TitleOf(Of("lag")));
    });

    [Fact]
    public void Mentions_are_gone_through_from_where_the_user_reads() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        Assert.True(actions.Press(Keys("Alt+Shift+Up")));
        Assert.Equal("No earlier mention here", window.Said[^1]);
        for (var i = 0; i < 5; i++)
        {
            chat.Add(new(app.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Level = Levels.Public, Sender = "ann", Text = $"bird {i}", IsMention = i is 1 or 4 });
        }

        // The newest one counts too, as long as nothing is selected.
        string? Press(string keys)
        {
            Assert.True(actions.Press(Keys(keys)));
            return window.Selected?.Text;
        }

        Assert.Equal(["bird 4", "bird 1", "bird 1"], new[] { "Alt+Shift+Up", "Alt+Shift+Up", "Alt+Shift+Up" }.Select(Press));
        Assert.Equal("No earlier mention here", window.Said[^1]);
        Assert.Equal("bird 4", Press("Alt+Shift+Down"));
        Assert.Contains("bird 4", window.Said[^1], StringComparison.Ordinal);
        Press("Alt+Shift+Down");
        Assert.Equal("No later mention here", window.Said[^1]);
    });

    [Fact]
    public void One_shortcut_can_be_two_keys() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var actions = new ChatActions(app.App, new TestWindow(app.App));

        // Ctrl+K is for something else until that is given up.
        Assert.Contains("/bind -delete Ctrl+K", ((IClientActions)actions).BindCommand("Ctrl+K, W", "/echo waves"), StringComparison.Ordinal);
        Assert.Null(((IClientActions)actions).Bind(((IClientActions)actions).ActionWith("Ctrl+K")!.Name, ""));
        Assert.Null(((IClientActions)actions).BindCommand("Ctrl+K, W", "/echo waves"));
        Assert.True(actions.Press(Keys("Ctrl+K")));
        Assert.True(actions.Press(Keys("W")));
        Assert.Contains("waves", app.App.Current!.Lines[^1].PlainText, StringComparison.Ordinal);

        // By itself the second key is only a letter.
        Assert.False(actions.Press(Keys("W")));
    });

    [Fact]
    public void Several_messages_are_copied_together_and_the_menu_is_about_all() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        ChatLine[] lines = [Line(app, "ann", "one"), Line(app, "ann", "two")];
        chat.Lines.Add(lines[0]);
        chat.Lines.Add(lines[1]);
        (window.Selected, window.Several) = (lines[1], lines);
        var menu = actions.MessageMenu(lines[1]);
        Assert.Equal(["_Copy 2 messages", "Copy only what was _said"], menu.Select(m => m.Title));
        menu[1].Run!();
        Assert.Equal("copy one" + Environment.NewLine + "two", window.Did[^1]);
        actions.CopySelected(lines[1]);
        Assert.Equal(2, window.Did[^1].Split(Environment.NewLine).Length);
        window.Several = [];
        actions.CopySelected(lines[1]);
        Assert.Single(window.Did[^1].Split(Environment.NewLine));
        Assert.DoesNotContain(actions.MessageMenu(lines[1]), m => m.Title.Contains("2 messages", StringComparison.Ordinal));
    });

    [Fact]
    public void The_menu_of_several_nicks_is_about_all_of_them() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await server.Send(":me!m@host JOIN #cats", ":server 353 me = #cats :@me ann bob", ":server 366 me #cats :End");
        await app.Until(() => app.Network.Find("#cats")?.IsOperator == true, "op");
        var cats = app.Conversation("#cats");
        var menu = actions.PeopleMenu(cats, ["ann", "bob"]);
        Assert.Equal("_Mention 2 nicks", menu[0].Title);
        menu.Single(m => m.Title == "_Copy nicks").Run!();
        Assert.Equal("copy ann, bob", window.Did[^1]);
        menu.Single(m => m.Title == "I_gnore").Run!();
        Assert.True(app.Network.HasIgnored("ann") && app.Network.HasIgnored("bob"));
        Assert.Contains(menu.Single(m => m.Title == "_Operator").Entries!, m => m.Title == "_Kick…");
        Assert.Contains(actions.PeopleMenu(cats, ["ann"]), m => m.Title == "_Whois");
        Assert.Empty(actions.PeopleMenu(cats, []));
    });

    [Theory]
    [InlineData("link")]
    [InlineData("menu")]
    [InlineData("unfold")]
    public void Pressing_a_message_uses_that_one_even_when_the_box_has_focus(string what) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        app.App.Preferences.FoldsMessagesAt = 100;
        var first = Line(app, "ann", what switch
        {
            "link" => "see https://example.org/first",
            "menu" => "come to #cats",
            _ => string.Join(' ', Enumerable.Repeat("apple", 40)),
        });
        chat.Lines.Add(first);
        chat.Lines.Add(Line(app, "ann", "see https://example.org/last"));
        Assert.Null(window.Selected);
        Assert.Equal(what == "unfold", first.IsFolded);
        actions.ChooseMessage(first);
        if (what == "link")
        {
            Assert.Equal("browse https://example.org/first", Assert.Single(window.Did));
        }
        else if (what == "menu")
        {
            Assert.Equal("menu", Assert.Single(window.Did));
            Assert.Same(first, window.Selected);
        }
        else
        {
            Assert.False(first.IsFolded);
            Assert.Empty(window.Did);
        }
    });

    [Theory]
    [InlineData("view")]
    [InlineData("list")]
    [InlineData("menu")]
    public void A_channel_in_a_message_is_joined_on_its_own_network(string from) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config()) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "connected");
        var other = app.App.AddNetwork(new NetworkConfig { Name = "Other", Host = "127.0.0.1", Nick = "me" });
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        var line = Line(app, "ann", from == "list" ? "come to #dogs or #cats" : "come to #cats");
        chat.Lines.Add(window.Selected = line);

        if (from == "menu")
        {
            var button = actions.MessageMenu(line).Single(m => m.Title == "Open #cats");
            app.App.Current = other.Server;
            button.Run!();
        }
        else if (from == "view")
        {
            actions.View(line);
            app.App.Current = other.Server;
            await Assert.Single(window.Opened).All[0].Tabs[0].Fields.OfType<ButtonsField>().Single().Buttons.Single(b => b.Label == "Open _link").Run();
        }
        else
        {
            window.Next.Enqueue(dialog =>
            {
                app.App.Current = other.Server;
                dialog.All[0].Tabs[0].Fields.OfType<ListField>().Single().Selected = 1;
                return true;
            });
            Assert.True(actions.Press(Keys("Ctrl+L")));
        }

        Assert.Same(other.Server, app.App.Current);
        Assert.Contains("JOIN #cats", await server.Rest(app));
    });

    [Theory]
    [InlineData("Ctrl+K")]
    [InlineData("Ctrl+Shift+J")]
    public void A_choice_of_color_or_emoji_cannot_change_another_buffer(string key) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        app.App.Current = app.Network.OpenChat("ann");
        window.Next.Enqueue(p =>
        {
            var fields = p.All[0].Tabs[0].Fields;
            if (key == "Ctrl+K")
            {
                fields.OfType<ListField>().Single().Selected = 4;
            }
            else
            {
                fields.OfType<TextField>().Single().Value = "tada";
            }

            app.App.Current = app.Network.OpenChat("bob");
            return true;
        });
        Assert.True(actions.Press(Keys(key)));
        Assert.Empty(window.Input);
        Assert.Empty(window.Did);
        Assert.Contains("The buffer changed, so nothing was put in", window.Said);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_picture_after_the_first_can_be_chosen_or_left_alone(bool agrees) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        app.App.Client = actions;
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        var line = Line(app, "ann", "pictures");
        LinkPreview Picture(byte n) => new("https://example.org/" + n, "Picture " + n) { Image = new byte[] { n } };
        line.Preview = Picture(1);
        line.MorePictures = [Picture(2), Picture(3)];
        chat.Lines.Add(window.Selected = line);
        List<string> rows = [];
        window.Next.Enqueue(p =>
        {
            var list = p.All[0].Tabs[0].Fields.OfType<ListField>().Single();
            rows.AddRange(list.Rows);
            list.Selected = 2;
            return agrees;
        });
        actions.MessageMenu(line).Single(m => m.Title == "Show _picture").Run!();
        Assert.Equal(3, rows.Count);
        Assert.Equal("Picture 3, 1 byte", rows[2]);
        Assert.Equal(agrees ? "Picture 3" : null, window.LastPages?.Title);
    });

    [Fact]
    public void Pictures_of_later_links_can_be_hidden_without_opening_an_old_choice() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        app.App.Client = actions;
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        var line = Line(app, "ann", "pictures");
        line.MorePictures =
        [
            new("https://example.org/left", "", PictureText: "Sleeping cat") { Image = new byte[] { 1 } },
            new("https://example.org/right", "") { Image = new byte[] { 2 } },
        ];
        chat.Lines.Add(window.Selected = line);
        var menu = actions.MessageMenu(line);
        var hide = Assert.Single(menu, m => m.Title == "Hide pict_ure");
        List<string> rows = [];
        window.Next.Enqueue(p =>
        {
            var list = p.All[0].Tabs[0].Fields.OfType<ListField>().Single();
            rows.AddRange(list.Rows);
            list.Selected = 1;
            hide.Run!();
            return true;
        });
        menu.Single(m => m.Title == "Show _picture").Run!();
        Assert.Equal(2, rows.Count);
        Assert.Contains("Sleeping cat", rows[0], StringComparison.Ordinal);
        Assert.Contains("https://example.org/right", rows[1], StringComparison.Ordinal);
        Assert.Null(window.LastPages);
        Assert.Contains("The picture is no longer there", window.Said);
        Assert.Empty(PicturePages.Below(line));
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
    public void A_link_that_may_be_fake_is_asked_about() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        app.App.Preferences.UnwantedSites = ["example.net"];
        await actions.BrowseAsync("https://example.org/a");
        await actions.BrowseAsync("https://example.net/a");
        Assert.Single(window.Asked);
        Assert.Equal(["browse https://example.org/a"], window.Did);
        window.Agrees.Enqueue(true);
        await actions.BrowseAsync("https://example.net/a");
        Assert.Equal("browse https://example.net/a", window.Did[^1]);
    });

    [Fact]
    public void A_link_for_an_unusual_program_is_asked_about() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);

        // With and without the question about fake ones, from a message, a page and a command.
        foreach (var guards in new[] { true, false })
        {
            app.App.Preferences.GuardsLinks = guards;
            await actions.BrowseAsync("gemini://cats.test/a");
            await actions.OpenTargetAsync("ftp://cats.test/a.txt");
            actions.OpenFromPage("ftp://cats.test/a.txt");
        }

        Assert.Equal(6, window.Risky.Count);
        Assert.Equal("This ftp link goes to cats.test and opens in another program. Open it?", window.Asked[^1]);
        Assert.Empty(window.Did);
        window.Agrees.Enqueue(true);
        await actions.BrowseAsync("gemini://cats.test/a");
        app.App.Preferences.TrustedSites = ["cats.test"];
        await actions.BrowseAsync("ftp://cats.test/a.txt");
        Assert.Equal(["browse gemini://cats.test/a", "browse ftp://cats.test/a.txt"], window.Did);
        Assert.Equal(7, window.Asked.Count);
    });

    [Fact]
    public void Links_to_servers_and_people_open_only_as_what_they_are() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);

        // The question about the network is the one of AppleCat itself, and no other program gets the link.
        await actions.BrowseAsync("ircs://irc.example.org/cats");
        Assert.Single(window.Asked);
        await actions.BrowseAsync("irc:///cats");
        Assert.Equal("That link can't be opened, because it names no server", window.Said[^1]);
        await actions.BrowseAsync("file:///etc/passwd");
        Assert.Equal("That link can't be opened", window.Said[^1]);
        Assert.Empty(window.Did);
        await actions.BrowseAsync("mailto:ann@cats.test?subject=hi&attach=/etc/passwd");
        Assert.Equal(["browse mailto:ann@cats.test"], window.Did);
        Assert.Single(window.Asked);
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

    [Fact]
    public void Going_back_to_the_last_buffer_has_a_sound_of_its_own() => OneThread.Run(async () =>
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var app = new TestApp(clock: clock);
        using var actions = new ChatActions(app.App, new TestWindow(app.App));
        app.App.Preferences.LimitsSounds = false;
        app.App.IsActive = true;
        foreach (var sound in new[] { "switched_private", "switched_back" })
        {
            Assert.True(await Commands.TypedAsync(app.App, app.Network.Server, $"/set sound.{sound} on"));
        }

        var ann = app.Network.OpenChat("ann");
        SoundEvent[] Heard(Action does)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            app.Sounds.Clear();
            does();
            return [.. app.Sounds];
        }

        void Do(string id) => actions.All.Single(a => a.Id == id).Run();
        app.App.Current = ann;
        app.App.Current = app.Network.Server;
        Assert.Equal([SoundEvent.SwitchedPrivate], Heard(() => Do("last_query")));
        Assert.Same(ann, app.App.Current);
        Assert.Equal([SoundEvent.SwitchedBack], Heard(() => Do("last_window")));
        Assert.Same(app.Network.Server, app.App.Current);
        Do("last_query");
        Assert.Equal([SoundEvent.SwitchedBack], Heard(() => Do("last_query")));
        Assert.Same(app.Network.Server, app.App.Current);
    });
}

/// <summary>By itself, because it changes what the keys are called for the whole program.</summary>
[CollectionDefinition(nameof(KeyStyleTests), DisableParallelization = true)]
[Collection(nameof(KeyStyleTests))]
public sealed class KeyStyleTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_next_ten_buffers_leave_the_letters_for_menus(bool mac) => OneThread.Run(async () =>
    {
        var before = (KeyStyle.Numbers, KeyStyle.Names, KeyStyle.HasAltGr);
        try
        {
            await using var t = new TestApp();
            var p = t.App.Preferences;
            if (mac)
            {
                KeyStyle.Names = ("Command", "Option");
                KeyStyle.HasAltGr = false;
            }

            p.MoreConversationKeys = mac ? NumberKeys.CtrlAlt : NumberKeys.AltShift;
            p.OtherMessageKeys = mac ? NumberKeys.AltShift : NumberKeys.CtrlShift;
            var window = new TestWindow(t.App);
            using var actions = new ChatActions(t.App, window);
            bool Press(string text) => actions.Press(KeyChord.Parse(text)!.Value);
            for (var i = 1; i <= 30; i++)
            {
                t.Network.OpenChat($"nick{i}");
            }

            var prefix = mac ? "Command+Option+" : "Alt+Shift+";
            Assert.False(Press("Alt+S"));
            Assert.False(Press("Alt+Q"));
            Assert.False(Press("Alt+;"));
            foreach (var n in Enumerable.Range(1, 20))
            {
                Assert.True(Press((n > 10 ? prefix : "Alt+") + n % 10));
                Assert.Same(t.App.Numbered.ElementAt(n - 1), t.App.Current);
            }

            Assert.True(Press(mac ? "Command+Slash" : "Ctrl+Shift+Slash"));
            var page = Assert.Single(window.Opened);
            var rows = page.All.SelectMany(p => p.Tabs[0].Fields).OfType<ListField>().SelectMany(l => l.Rows).ToList();
            Assert.Contains(prefix + "1 to " + prefix + "0: Buffers 11 to 20", rows);
            Assert.DoesNotContain(rows, s => s.Contains("21 to 30", StringComparison.Ordinal));
            page.OnClosed();

            // Applying or loading a saved shortcut leaves the user's choice in place.
            p.Keys["bold"] = mac ? "Ctrl+Alt+7" : "Alt+Shift+7";
            t.App.ApplyPreferences();
            Assert.Equal(NumberKeys.None, p.MoreConversationKeys);
            Assert.True(Press(prefix + "7"));
            Assert.Equal("format Bold", window.Did[^1]);
            Assert.False(Press(prefix + "8"));
        }
        finally
        {
            (KeyStyle.Numbers, KeyStyle.Names, KeyStyle.HasAltGr) = before;
        }
    });

    [Fact]
    public void Control_slash_lists_commands_unless_someone_chose_other_keys() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var window = new TestWindow(t.App);
        using var actions = new ChatActions(t.App, window);
        Assert.True(actions.Press(KeyChord.Parse("Ctrl+Slash")!.Value));
        Assert.Equal("Commands", Assert.Single(window.Opened).Title);
        window.Opened[0].OnClosed();
        Assert.True(actions.Press(KeyChord.Parse("Ctrl+Shift+Slash")!.Value));
        Assert.Equal("Keyboard shortcuts", window.Opened[^1].Title);
        window.Opened[^1].OnClosed();
        t.App.Preferences.Keys["shortcuts"] = "Ctrl+Slash";
        t.App.Preferences.Keys["commands"] = "Ctrl+Shift+Slash";
        t.App.ApplyPreferences();
        Assert.True(actions.Press(KeyChord.Parse("Ctrl+Slash")!.Value));
        Assert.Equal("Keyboard shortcuts", window.Opened[^1].Title);
        window.Opened[^1].OnClosed();
    });

    [Fact]
    public void An_absent_buffer_is_named_as_a_buffer() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var window = new TestWindow(t.App);
        using var actions = new ChatActions(t.App, window);
        Assert.True(actions.Press(KeyChord.Parse("Alt+7")!.Value));
        Assert.Equal("There is no buffer 7", window.Said[^1]);
    });

    [Fact]
    public void Command_and_option_are_also_a_choice_on_the_mac() => OneThread.Run(async () =>
    {
        var before = KeyStyle.Names;
        try
        {
            KeyStyle.Names = ("Command", "Option");
            await using var t = new TestApp();
            t.App.Preferences.MoreConversationKeys = NumberKeys.CtrlAlt;
            var pages = SettingsPages.Make(new(t.App, []), new Answers());
            var held = pages.All.SelectMany(g => g.Tabs).SelectMany(f => f.Fields).OfType<ChoiceField>().Single(c => c.Name.StartsWith("Buffers 11 to 20", StringComparison.Ordinal));
            Assert.Equal("Command+Option", held.Choices[held.Value]);
            pages.OnClosed();
        }
        finally
        {
            KeyStyle.Names = before;
        }
    });

    [Fact]
    public void Number_keys_do_what_the_settings_say() => OneThread.Run(async () =>
    {
        var before = KeyStyle.Numbers;
        try
        {
            await using var app = new TestApp();
            var window = new TestWindow(app.App);
            var p = app.App.Preferences;
            (p.ConversationKeys, p.MessageKeys, p.OtherMessageKeys) = (NumberKeys.Ctrl, NumberKeys.Alt, NumberKeys.None);
            (p.MessageOnce, p.MessageTwice) = (MessageAction.Copy, MessageAction.Reply);
            var actions = new ChatActions(app.App, window);
            var chat = app.Network.OpenChat("ann");
            chat.Lines.Add(new(app.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Level = Levels.Public, Sender = "ann", Text = "hello" });
            Assert.True(actions.Press(KeyChord.Parse("Ctrl+" + (app.App.Numbered.ToList().IndexOf(chat) + 1))!.Value));
            Assert.Same(chat, app.App.Current);
            Assert.True(actions.Press(KeyChord.Parse("Alt+1")!.Value));
            Assert.Contains(window.Did, d => d.StartsWith("copy", StringComparison.Ordinal));
            Assert.Null(chat.ReplyingTo);
            Assert.True(actions.Press(KeyChord.Parse("Alt+1")!.Value));
            Assert.NotNull(chat.ReplyingTo);
            Assert.False(actions.Press(KeyChord.Parse("Ctrl+Shift+1")!.Value));
        }
        finally
        {
            KeyStyle.Numbers = before;
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_mac_explains_fn_and_lists_the_other_keys(bool web) => OneThread.Run(async () =>
    {
        var before = (KeyStyle.Names, KeyStyle.HasAltGr);
        try
        {
            KeyStyle.Names = ("Command", "Option");
            KeyStyle.HasAltGr = false;
            await using var app = new TestApp();
            var window = new TestWindow(app.App) { HasWebPages = web };
            using var actions = new ChatActions(app.App, window);
            Assert.True(actions.Press(KeyChord.Parse("Command+Slash")!.Value));
            var page = Assert.Single(window.Opened);
            var fields = page.All.SelectMany(p => p.Tabs[0].Fields).ToList();
            var text = web ? Assert.IsType<WebField>(fields[0]).Body
                : Assert.IsType<NoteField>(fields[0]).Text + string.Join(' ', fields.OfType<ListField>().SelectMany(l => l.Rows));
            Assert.Contains("Fn (Globe)", text, StringComparison.Ordinal);
            foreach (var key in new[] { "Command+Option+N", "Command+Option+P", "Command+Option+V", "Command+Option+R", "F6", "Shift+F6", "F4", "F12" })
            {
                Assert.Contains(key, text, StringComparison.Ordinal);
            }

            page.OnClosed();
        }
        finally
        {
            (KeyStyle.Names, KeyStyle.HasAltGr) = before;
        }
    });

    [Fact]
    public void The_second_mac_keys_leave_custom_commands_and_sequences_alone() => OneThread.Run(async () =>
    {
        var before = (KeyStyle.Names, KeyStyle.HasAltGr);
        try
        {
            KeyStyle.Names = ("Command", "Option");
            KeyStyle.HasAltGr = false;
            await using var app = new TestApp();
            app.App.Current = app.Network.Server;
            var window = new TestWindow(app.App);
            using var actions = new ChatActions(app.App, window);
            app.App.Client = actions;
            bool Press(string text) => actions.Press(KeyChord.Parse(text)!.Value);
            Assert.True(Press("Command+Option+N"));
            Assert.True(Press("Command+Option+P"));
            Assert.True(Press("F6"));
            Assert.True(Press("Shift+F6"));
            Assert.Equal(["area 1", "area -1", "area 1", "area -1"], window.Did);
            Assert.True(Press("Command+Option+V"));
            Assert.True(Press("Command+Option+R"));
            Assert.Contains("View message: not available", window.Said);

            window.Did.Clear();
            var p = app.App.Preferences;
            p.Keys["bold"] = "Ctrl+Alt+N";
            p.CommandKeys["Ctrl+Alt+P, C"] = "/echo second";
            p.CommandKeys["Ctrl+Alt+V"] = "/echo first";
            p.Keys["repeat"] = "F9";
            app.App.ApplyPreferences();
            Assert.True(Press("Command+Option+N"));
            Assert.True(Press("Command+Option+P"));
            Assert.True(actions.HasBegun);
            Assert.True(Press("C"));
            Assert.Contains("second", app.Network.Server.Lines[^1].PlainText, StringComparison.Ordinal);
            Assert.True(Press("Command+Option+V"));
            Assert.Contains("first", app.Network.Server.Lines[^1].PlainText, StringComparison.Ordinal);
            Assert.False(Press("Command+Option+R"));
            Assert.Equal(["format Bold"], window.Did);
            Assert.True(Press("Command+Slash"));
            var page = Assert.Single(window.Opened);
            var rows = page.All.SelectMany(p => p.Tabs[0].Fields).OfType<ListField>().SelectMany(l => l.Rows);
            Assert.DoesNotContain("Command+Option+P: Previous pane", rows);
            Assert.DoesNotContain("Command+Option+R: Repeat last speech", rows);
            page.OnClosed();
        }
        finally
        {
            (KeyStyle.Names, KeyStyle.HasAltGr) = before;
        }
    });

    [Fact]
    public void F3_still_finds_on_the_mac_unless_someone_chose_something_else() => OneThread.Run(async () =>
    {
        var before = (KeyStyle.Names, KeyStyle.Usual);
        try
        {
            KeyStyle.Names = ("Command", "Option");
            KeyStyle.Usual = new Dictionary<string, string>
            {
                ["find_older"] = "Ctrl+G",
                ["find_newer"] = "Ctrl+Shift+G",
                ["go_to"] = "Ctrl+Alt+G",
                ["lag"] = "",
            };
            await using var app = new TestApp();
            app.App.Current = app.Network.Server;
            var window = new TestWindow(app.App);
            using var actions = new ChatActions(app.App, window);
            foreach (var key in new[] { "Command+G", "Command+Shift+G", "F3", "Shift+F3" })
            {
                window.Asked.Clear();
                Assert.True(actions.Press(KeyChord.Parse(key)!.Value));
                Assert.StartsWith("Find in ", Assert.Single(window.Asked), StringComparison.Ordinal);
            }

            app.App.Preferences.Keys["bold"] = "F3";
            app.App.Preferences.Keys["italic"] = "Ctrl+G";
            app.App.ApplyPreferences();
            Assert.True(actions.Press(KeyChord.Parse("F3")!.Value));
            Assert.True(actions.Press(KeyChord.Parse("Command+G")!.Value));
            Assert.Equal(["format Bold", "format Italic"], window.Did);
        }
        finally
        {
            (KeyStyle.Names, KeyStyle.Usual) = before;
        }
    });

    [Fact]
    public void Command_l_goes_to_a_line_and_command_g_finds_in_a_script() => OneThread.Run(async () =>
    {
        var before = KeyStyle.Names;
        var folder = Directory.CreateTempSubdirectory("applecat-editor-");
        try
        {
            KeyStyle.Names = ("Command", "Option");
            await using var app = new TestApp(folder: folder.FullName);
            Directory.CreateDirectory(app.App.Extensions.ScriptFolder);
            File.WriteAllText(app.App.Extensions.ScriptPath("own"), "// cat\n// dog\n");
            var dialogs = new Answers();
            ScriptEditor.Open(dialogs, app.App, "own");
            var pages = Assert.Single(dialogs.Opened);
            try
            {
                var fields = pages.All.Single().Tabs.Single().Fields;
                var go = fields.OfType<ButtonsField>().Single().Buttons.Single(b => b.Label.StartsWith("_Go", StringComparison.Ordinal));
                Assert.Equal("Command+L", go.Keys?.Shown);
                foreach (var key in new[] { "Command+L", "Command+G", "Command+Shift+G", "F3", "Shift+F3" })
                {
                    Assert.True(pages.Pressed!(KeyChord.Parse(key)!.Value));
                    Assert.Equal(key == "Command+L" ? "Go to line" : "Find in the script", dialogs.Asked[^1]);
                }
            }
            finally
            {
                pages.OnClosed();
            }
        }
        finally
        {
            KeyStyle.Names = before;
            folder.Delete(recursive: true);
        }
    });

    [Fact]
    public void Closing_an_own_window_on_the_mac_leaves_the_channel_open() => OneThread.Run(async () =>
    {
        var before = KeyStyle.Names;
        try
        {
            KeyStyle.Names = ("Command", "Option");
            using var server = new ScriptedServer();
            await using var app = new TestApp(server.Config("#cats")) { Server = server };
            _ = app.Network.ConnectAsync();
            await server.Accept();
            await server.Expect("JOIN #cats");
            await server.Send(":me!u@h JOIN #cats", ":s 353 me = #cats :me @ann", ":s 366 me #cats :End");
            await app.Until(() => app.Network.Find("#cats") is { IsIn: true }, "we are in it");
            var cats = app.Conversation("#cats");
            app.App.Current = cats;
            var window = new TestWindow(app.App) { IsOwnWindow = true };
            using var actions = new ChatActions(app.App, window);
            var keys = KeyChord.Parse("Command+W")!.Value;
            Assert.True(actions.Press(keys));
            Assert.Equal(["close window"], window.Did);
            Assert.DoesNotContain(await server.Rest(app), line => line.StartsWith("PART ", StringComparison.Ordinal));
            Assert.Same(cats, app.Network.Find("#cats"));
            Assert.True(cats.IsIn);

            using var main = new ChatActions(app.App, new TestWindow(app.App));
            Assert.Equal(keys, main.KeysOf(main.All.Single(a => a.Id == "close")));

            app.App.Preferences.Keys["bold"] = "Ctrl+W";
            app.App.ApplyPreferences();
            Assert.True(actions.Press(keys));
            Assert.Equal("format Bold", window.Did[^1]);
        }
        finally
        {
            KeyStyle.Names = before;
        }
    });

    [Theory]
    [InlineData("Enter", "Return")]
    [InlineData("Backspace", "Delete")]
    [InlineData("Delete", "Forward Delete")]
    public void What_the_mac_calls_a_key_changes_only_how_it_is_shown(string saved, string shown)
    {
        var before = KeyStyle.Names;
        try
        {
            foreach (var modifier in new[] { KeyModifiers.None, KeyModifiers.Ctrl })
            {
                var chord = new KeyChord(saved, modifier);
                KeyStyle.Names = ("Ctrl", "Alt");
                Assert.Equal(chord, KeyChord.Parse(chord.Shown));
                Assert.Equal(chord.ToString(), chord.Shown);
                KeyStyle.Names = ("Command", "Option");
                Assert.Equal((modifier == KeyModifiers.Ctrl ? "Command+" : "") + shown, chord.Shown);
                Assert.Equal(chord, KeyChord.Parse(chord.Shown));
            }

            Assert.Equal("Enter a name with Command+Return", KeyStyle.In("Enter a name with Ctrl+Enter"));
            Assert.Equal($"F9, {saved}", KeyChord.Sequence($"F9, {shown}"));
            var action = new AppAction("test", "Test", "", () => { });
            var changed = new Dictionary<string, string> { [action.Id] = "Ctrl+" + saved };
            Assert.Equal("Command+" + shown, new KeyMap([action], changed).KeysOf(action)?.Shown);
            changed[action.Id] = $"F9, {saved}";
            Assert.Equal((changed[action.Id], "/test"), Assert.Single(KeyMap.Longer(changed)));
        }
        finally
        {
            KeyStyle.Names = before;
        }
    }

    [Fact]
    public void The_mac_bind_command_knows_both_delete_keys() => OneThread.Run(async () =>
    {
        var before = KeyStyle.Names;
        try
        {
            KeyStyle.Names = ("Command", "Option");
            await using var app = new TestApp();
            var window = new TestWindow(app.App);
            using var actions = new ChatActions(app.App, window);
            app.App.Client = actions;
            app.App.Current = app.Network.Server;
            async Task Bind(string text) => Assert.True(await Commands.TypedAsync(app.App, app.Network.Server, "/bind " + text));
            await Bind("Command+Delete /say first");
            await Bind("Command+Forward Delete /say second");
            await Bind("F9, Forward Delete /say third");
            Assert.Equal("/say first", app.App.Preferences.CommandKeys["Ctrl+Backspace"]);
            Assert.Equal("/say second", app.App.Preferences.CommandKeys["Ctrl+Delete"]);
            Assert.Equal("/say third", app.App.Preferences.CommandKeys["F9, Delete"]);
            await Bind("-delete Command+Delete");
            Assert.False(app.App.Preferences.CommandKeys.ContainsKey("Ctrl+Backspace"));
            Assert.Equal("/say second", app.App.Preferences.CommandKeys["Ctrl+Delete"]);
            Assert.True(actions.Press(KeyChord.Parse("Command+Slash")!.Value));
            var rows = window.Opened[^1].All.SelectMany(p => p.Tabs[0].Fields).OfType<ListField>().SelectMany(l => l.Rows).ToList();
            Assert.Contains(rows, r => r.Contains("Return", StringComparison.Ordinal));
            Assert.DoesNotContain(rows, r => r.Contains("Enter", StringComparison.Ordinal));
        }
        finally
        {
            KeyStyle.Names = before;
        }
    });

    [Fact]
    public void Newly_reserved_keys_keep_the_shortcuts_people_saved()
    {
        var before = (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Kept);
        try
        {
            KeyStyle.Names = ("Command", "Option");
            KeyStyle.Taken = KeyStyle.Kept = new HashSet<string> { "Ctrl+Grave" };
            var chord = KeyChord.Parse("Command+Grave")!.Value;
            Assert.Equal("Command+Grave is reserved", chord.Problem);
            Assert.Null(KeyChord.Sequence(chord.Shown));
            var action = new AppAction("test", "Test", "F9", () => { });
            var saved = new Dictionary<string, string> { [action.Id] = "Ctrl+Grave" };
            Assert.Same(action, new KeyMap([action], saved).Find(chord));
            saved[action.Id] += ", F9";
            Assert.Equal(("Ctrl+Grave, F9", "/test"), Assert.Single(KeyMap.Longer(saved)));
            saved[action.Id] = "Ctrl+K, Ctrl+Grave";
            Assert.Equal(("Ctrl+K, Ctrl+Grave", "/test"), Assert.Single(KeyMap.Longer(saved)));
            Assert.Null(KeyChord.Sequence("Command+K, Command+Grave"));
        }
        finally
        {
            (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Kept) = before;
        }
    }

    [Fact]
    public void A_command_on_a_newly_reserved_key_can_be_removed() => OneThread.Run(async () =>
    {
        var before = (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Kept);
        try
        {
            KeyStyle.Names = ("Command", "Option");
            KeyStyle.Taken = KeyStyle.Kept = new HashSet<string> { "Ctrl+Grave" };
            await using var app = new TestApp();
            using var actions = new ChatActions(app.App, new TestWindow(app.App));
            app.App.Client = actions;
            app.App.Preferences.CommandKeys["Ctrl+Grave"] = "/say first";
            app.App.ApplyPreferences();
            Task<bool> Type(string text) => Commands.TypedAsync(app.App, app.Network.Server, "/bind " + text);
            Assert.True(await Type("-delete Command+Grave"));
            Assert.Empty(app.App.Preferences.CommandKeys);
            app.App.Preferences.CommandKeys["Ctrl+K, Ctrl+Grave"] = "/say first";
            app.App.ApplyPreferences();
            Assert.True(await Type("-delete Command+K, Command+Grave"));
            Assert.Empty(app.App.Preferences.CommandKeys);
            Assert.False(await Type("Command+Grave /say second"));
            Assert.Empty(app.App.Preferences.CommandKeys);
        }
        finally
        {
            (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Kept) = before;
        }
    });

    [Fact]
    public void A_mac_has_no_insert_key_for_shortcuts()
    {
        var before = KeyStyle.Names;
        try
        {
            KeyStyle.Names = ("Command", "Option");
            Assert.Null(KeyChord.Sequence("Option+Insert"));
            Assert.Null(KeyChord.Sequence("Command+K, Option+Insert"));
        }
        finally
        {
            KeyStyle.Names = before;
        }
    }

    [Fact]
    public void A_system_can_have_other_names_and_keys() => OneThread.Run(async () =>
    {
        var (names, taken, usual) = (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Usual);
        try
        {
            KeyStyle.Names = ("Command", "Option");
            KeyStyle.Taken = new HashSet<string> { "Ctrl+M" };
            KeyStyle.Usual = new Dictionary<string, string> { ["messages"] = "Ctrl+Shift+M", ["channel_modes"] = "Ctrl+Alt+M" };
            var keys = KeyChord.Parse("Command+Option+Up")!.Value;
            Assert.Equal("Ctrl+Alt+Up", keys.ToString());
            Assert.Equal("Command+Option+Up", keys.Shown);
            Assert.Equal("Control+Shift+Tab", KeyChord.Parse("Ctrl+Shift+Tab")!.Value.Shown);
            Assert.Equal("Command+M is reserved", KeyChord.Parse("Cmd+M")!.Value.Problem);
            Assert.Equal("Ctrl+Shift+Tab", KeyChord.Sequence("Control+Shift+Tab"));
            Assert.Null(KeyChord.Sequence("Control+B"));
            Assert.NotNull(KeyChord.WhyNot("Command+Option+B"));
            KeyStyle.HasAltGr = false;
            Assert.Null(KeyChord.WhyNot("Command+Option+B"));
            await using var app = new TestApp();
            IClientActions actions = new ChatActions(app.App, new TestWindow(app.App));
            Assert.Equal("Command+Shift+M", actions.Actions.First(a => a.Name == "messages").Keys);
            Assert.Null(actions.Bind("join", "Option+F9"));
            Assert.Equal("Alt+F9", app.App.Preferences.Keys["join"]);
        }
        finally
        {
            (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Usual) = (names, taken, usual);
            KeyStyle.HasAltGr = true;
        }
    });
}
