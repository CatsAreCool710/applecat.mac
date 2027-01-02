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

using System.Text.Json;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Irc.Net;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;

namespace AppleCat.Tests;

/// <summary>Answers what is asked in the way the test says.</summary>
internal class Answers : IDialogs
{
    public List<string> Said { get; } = [];

    public List<string> Asked { get; } = [];

    public List<string> Agreements { get; } = [];

    /// <summary>What is done with the next forms. True to agree.</summary>
    public Queue<Func<Pages, bool>> Next { get; } = [];

    public Queue<bool> Agrees { get; } = [];

    /// <summary>Windows that nothing waits for.</summary>
    public List<Pages> Opened { get; } = [];

    public List<string> Copied { get; } = [];

    public bool HasWebPages { get; init; }

    public async Task<bool> ShowAsync(Func<IDialogs, Pages> make)
    {
        var pages = make(this);
        Asked.Add(pages.Title);
        var isAgreed = Next.Count > 0 && Next.Dequeue()(pages);
        if (isAgreed)
        {
            Assert.Null(pages.Check());
            if (pages.MayAccept is { } may && !await may())
            {
                return false;
            }

            pages.Accept();
        }

        return isAgreed;
    }

    public void Open(Func<IDialogs, Pages> make) => Opened.Add(make(this));

    /// <summary>What is chosen the next time that files are asked for.</summary>
    public IReadOnlyList<string> Files { get; set; } = [];

    public Task<IReadOnlyList<string>> OpenFilesAsync(string title) => Task.FromResult(Files);

    public virtual void Copy(string text, string said)
    {
        Copied.Add(text);
        Said.Add(said);
    }

    public virtual void Browse(string address) => Asked.Add(address);

    public void OpenPath(string folder) => Asked.Add(folder);

    public Func<bool, Task>? WhenAsked { get; set; }

    public async Task<bool> AgreesAsync(string question, bool isRisky = false, string yes = "")
    {
        Asked.Add(question);
        Agreements.Add(yes);
        if (isRisky)
        {
            Risky.Add(question);
        }

        if (WhenAsked is not null)
        {
            await WhenAsked(isRisky);
        }

        return Agrees.Count > 0 && Agrees.Dequeue();
    }

    /// <summary>Those questions that Enter alone doesn't agree to.</summary>
    public List<string> Risky { get; } = [];

    /// <summary>The next answers to questions with two choices. Null for neither.</summary>
    public Queue<bool?> Chooses { get; } = [];

    public Task<bool?> ChooseAsync(string title, string question, string first, string second)
    {
        Asked.Add(question);
        return Task.FromResult(Chooses.Count > 0 ? Chooses.Dequeue() : null);
    }

    /// <summary>The next answer to whether to save something. Null to go back.</summary>
    public bool? Saves { get; set; }

    public Task<bool?> AskToSaveAsync(string question)
    {
        Asked.Add(question);
        return Task.FromResult(Saves);
    }

    public List<string> ShownFiles { get; } = [];

    public void ShowFile(string path) => ShownFiles.Add(path);

    public Task TellAsync(string problem)
    {
        Said.Add(problem);
        return Task.CompletedTask;
    }

    /// <summary>The file that is chosen when one is asked for.</summary>
    public string? OpensFile { get; set; }

    public Task<string?> OpenFileAsync(string title, params string[] types) => Task.FromResult(OpensFile);

    /// <summary>Where a file goes the next time that it is asked, and what it would have been called.</summary>
    public Func<string, string?> SavesTo { get; set; } = static _ => null;

    public Task<string?> SaveFileAsync(string title, string name) => Task.FromResult(SavesTo(name));

    /// <summary>The folder that is chosen the next time.</summary>
    public string? Folder { get; set; }

    public Task<string?> OpenFolderAsync(string title) => Task.FromResult(Folder);

    public Task<KeyChord?> AskKeysAsync(string title) => Task.FromResult<KeyChord?>(null);

    public void Say(string text) => Said.Add(text);
}

public sealed class FormTests
{
    [Fact]
    public void Nick_and_message_actions_have_shortcuts_but_are_not_in_the_menu_bar() => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-scripts-").FullName;
        try
        {
            await using var t = new TestApp(folder: folder);
            var chat = t.App.Current = t.Network.OpenChat("ann");
            chat.Add(new(t.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Level = Levels.Public, Sender = "ann", Text = "Hello there" });
            using var actions = new ChatActions(t.App, new TestWindow(t.App));
            t.App.Client = actions;
            Directory.CreateDirectory(t.App.Extensions.ScriptFolder);
            File.WriteAllText(Path.Combine(t.App.Extensions.ScriptFolder, "own.js"), """
                applecat.action("greet_nick", { title: "Greet", menu: "nick", run: ({ nick }) => applecat.print("Hello " + nick) });
                applecat.action("greet_writer", { title: "Greet writer", menu: "message", run: ({ nick }) => applecat.print("Writer " + nick) });
                """);
            Assert.Null(t.App.Extensions.Load("own", isPlugin: false));
            Assert.DoesNotContain(actions.Menus.SelectMany(m => m.Actions), a => a?.Id is "greet_nick" or "greet_writer");
            foreach (var (name, key, expected) in new[] { ("greet_nick", "F8", "Hello ann"), ("greet_writer", "F9", "Writer ann") })
            {
                Assert.True(await Commands.TypedAsync(t.App, chat, $"/bind {name} {key}"));
                Assert.True(actions.Press(KeyChord.Parse(key)!.Value));
                Assert.Equal(expected, chat.Lines[^1].PlainText);
                Assert.True(await Commands.TypedAsync(t.App, chat, "/" + name));
                Assert.Equal(expected, chat.Lines[^1].PlainText);
                Assert.Equal(2, chat.Lines.Count(l => l.PlainText == expected));
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    private static IEnumerable<Field> FieldsOf(Pages pages) => pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields);

    private static T Find<T>(Pages pages, string name)
        where T : Field => FieldsOf(pages).OfType<T>().First(f => f.Name.StartsWith(name, StringComparison.Ordinal));

    private static ButtonAction Button(Pages pages, string name) =>
        FieldsOf(pages).OfType<ButtonsField>().SelectMany(b => b.Buttons).First(b => Field.Plain(b.Label) == name);

    private static readonly JsonSerializerOptions Numbers = new() { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

    private static string Text<T>(T value) => JsonSerializer.Serialize(value, Numbers);

    [Fact]
    public void A_sound_profile_stays_selected_until_removal_is_confirmed() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        SoundProfiles.Save(t.App.Preferences, "coffee");
        var dialogs = new Answers();
        var pages = SettingsPages.Make(new(t.App, []), dialogs);
        var profiles = pages.All.Single(g => g.Title == "Sounds").Tabs.Single(f => f.Title == "Profiles");
        var list = Assert.Single(profiles.Fields.OfType<ListField>());
        var remove = profiles.Fields.OfType<ButtonsField>().SelectMany(f => f.Buttons).Single(b => Field.Plain(b.Label) == "Remove");
        var selected = list.Selected;
        Assert.Contains("coffee", list.Rows[selected], StringComparison.Ordinal);
        dialogs.Agrees.Enqueue(false);
        await remove.Run();
        Assert.Equal(selected, list.Selected);
        Assert.Contains("coffee", Assert.Single(dialogs.Asked), StringComparison.Ordinal);
        dialogs.Agrees.Enqueue(true);
        await remove.Run();
        Assert.DoesNotContain(list.Rows, s => s.Contains("coffee", StringComparison.Ordinal));
        pages.OnClosed();
    });

    [Fact]
    public void People_sounds_and_aliases_say_when_they_are_empty() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var dialogs = new Answers();
        var pages = SettingsPages.Make(new(t.App, []), dialogs);
        Assert.NotEmpty(Find<ListField>(pages, "People with").Empty);
        Assert.NotEmpty(Find<ListField>(pages, "Aliases").Empty);
        Assert.NotEmpty(Find<ListField>(pages, "Keyboard shortcuts").Empty);
        dialogs.Next.Enqueue(people =>
        {
            Assert.NotEmpty(Find<ListField>(people, "Sounds for people").Empty);
            return false;
        });
        await Button(pages, "Manage people sounds…").Run();
        Assert.Empty(dialogs.Next);
        pages.OnClosed();
    });

    [Fact]
    public void Stop_ends_the_timer_that_is_shown_there() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        foreach (var name in new[] { "tea", "cake", "cats" })
        {
            app.App.StartTimer(name, "/speak " + name, TimeSpan.FromHours(1), 1, app.Network.Server);
        }

        var dialogs = new Answers();
        TimerPages.Open(dialogs, app.App, app.Network.Server);
        var pages = Assert.Single(dialogs.Opened);
        var list = Find<ListField>(pages, "Timers");

        // It ended while the window was open.
        app.App.Timers.RemoveAt(0);
        list.Selected = 1;
        dialogs.Agrees.Enqueue(true);
        dialogs.Agrees.Enqueue(true);
        await Button(pages, "Stop").Run();
        Assert.Equal("cats", Assert.Single(app.App.Timers).Name);
        Assert.Contains("cats", Assert.Single(list.Rows), StringComparison.Ordinal);

        app.App.Timers.Clear();
        await Button(pages, "Stop").Run();
        Assert.Equal(["cake is stopped", "cats has ended already"], dialogs.Said);
    });

    [Fact]
    public void Channel_tools_offer_the_ban_type_of_the_network() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.Network.Config.Own["ban_type"] = "nick";
        var dialogs = new Answers();
        ChannelPages.Open(dialogs, app.Network.Open("#cats", ConversationKind.Channel));
        var pages = Assert.Single(dialogs.Opened);
        Assert.Equal((int)BanKind.Nick, Find<ChoiceField>(pages, "Ban by").Value);
        pages.OnClosed();
    });

    [Fact]
    public void Invite_follows_the_mode_of_the_channel() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #cats");
        await server.Send(":me!u@h JOIN #cats", ":s 353 me = #cats :me @ann", ":s 366 me #cats :End");
        await app.Until(() => app.Network.Find("#cats") is { People.Count: 2 }, "the people are there");
        var channel = app.Conversation("#cats");
        var dialogs = new Answers();
        ChannelPages.Open(dialogs, channel);
        var pages = Assert.Single(dialogs.Opened);
        var invite = Button(pages, "Invite");
        var buttons = FieldsOf(pages).OfType<ButtonsField>().Single(b => b.Buttons.Contains(invite));
        var changes = 0;
        buttons.Changed += () => changes++;
        Assert.True(invite.CanRun!());
        Assert.False(Button(pages, "Kick").CanRun!());
        await server.Send(":s 324 me #cats +tn", ":ann!u@h MODE #cats +i");
        await app.Until(() => channel.HasMode('i') && changes > 0, "invites restricted");
        Assert.False(invite.CanRun!());
        await server.Send(":ann!u@h MODE #cats +o me");
        await app.Until(() => channel.IsOperator, "op");
        Assert.True(invite.CanRun!());
        pages.OnClosed();
    });

    [Fact]
    public void Channel_tools_can_be_used_as_soon_as_the_user_is_an_operator() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #cats");
        await server.Send(":me!u@h JOIN #cats", ":s 353 me = #cats :me @ann", ":s 366 me #cats :End");
        await app.Until(() => app.Network.Find("#cats") is { People.Count: 2 }, "the people are there");
        var dialogs = new Answers();
        ChannelPages.Open(dialogs, app.Conversation("#cats"));
        var pages = Assert.Single(dialogs.Opened);
        var apply = FieldsOf(pages).OfType<ButtonsField>().First(b => b.Buttons.Any(a => a.Label == "_Apply modes"));
        var refreshed = 0;
        apply.Changed += () => refreshed++;
        Assert.False(Find<CheckField>(pages, "Moderated").IsEnabled);

        await server.Send(":ann!u@h MODE #cats +o me");
        await app.Until(() => app.Conversation("#cats").IsOperator, "op");
        Assert.True(Find<CheckField>(pages, "Moderated").IsEnabled);
        Assert.Equal(1, refreshed);
        await server.Send(":ann!u@h MODE #cats +v me");
        await app.Until(() => app.Conversation("#cats").People.Any(p => p is { Nick: "me", Status: "@+" or "@" } && p.Member.Status.Length > 0), "voice");
        Assert.Equal(1, refreshed);

        await server.Send(":ann!u@h MODE #cats -o me");
        await app.Until(() => !app.Conversation("#cats").IsOperator, "no longer op");
        Assert.False(Find<CheckField>(pages, "Moderated").IsEnabled);
    });

    [Fact]
    public void Setup_changes_the_nick_only_where_it_was_the_usual_one() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "One", Host = "one.test", Nick = "" });
        var second = app.App.AddNetwork(new NetworkConfig { Name = "Two", Host = "two.test", Nick = "" });
        var dialogs = new Answers();
        var host = new SettingsHost(app.App, []);
        async Task ChooseAsync(string value)
        {
            dialogs.Next.Enqueue(pages =>
            {
                Find<TextField>(pages, "Nick").Value = value;
                return true;
            });
            await MorePages.SetUpAsync(dialogs, host).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }

        await ChooseAsync("ann");
        Assert.Equal(("ann", "ann"), (app.Network.Config.Nick, second.Config.Nick));
        var other = app.App.AddNetwork(new NetworkConfig { Name = "Other", Host = "other.test", Nick = "elsewhere" });
        await ChooseAsync("alice");
        Assert.Equal(("alice", "alice", "elsewhere"), (app.Network.Config.Nick, second.Config.Nick, other.Config.Nick));
        Assert.Equal("alice", Find<TextField>(SettingsPages.FirstSteps(host, dialogs), "Nick").Value);
    });

    [Theory]
    [InlineData("zoë", true)]
    [InlineData("ann!", false)]
    public void Setup_asks_before_using_a_nick_most_networks_refuse(string nick, bool agrees) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var dialogs = new Answers();
        dialogs.Agrees.Enqueue(agrees);
        dialogs.Next.Enqueue(pages =>
        {
            Find<TextField>(pages, "Nick").Value = nick;
            return true;
        });
        await MorePages.SetUpAsync(dialogs, new(app.App, [])).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Contains($"Most networks refuse {nick} as a nick. Use it anyway?", dialogs.Asked);
        Assert.Equal(agrees ? nick : "me", app.Network.Config.Nick);
    });

    [Fact]
    public void Setup_marks_a_nick_that_cannot_be_used() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var pages = SettingsPages.FirstSteps(new(app.App, []), new Answers());
        var nick = Find<TextField>(pages, "Nick");
        nick.Value = "-ann";
        Assert.Same(nick, pages.Check()?.Field);
    });

    /// <summary>A window that is closing takes what comes up in it along.</summary>
    [Fact]
    public void What_the_system_refused_is_told_after_the_settings_are_closed() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var dialogs = new Answers();
        var host = new SettingsHost(app.App, []) { Switches = [new("start", "_Start at login", () => false, _ => "It can't"), new("links", "_Links", () => false, _ => null)] };
        bool Change(Pages pages)
        {
            Find<CheckField>(pages, "Start at login").Value = true;
            Find<CheckField>(pages, "Links").Value = true;
            return true;
        }

        dialogs.Next.Enqueue(Change);
        await MorePages.ShowSettingsAsync(dialogs, host, "");
        Assert.Equal(["It can't"], dialogs.Said);

        // It is only kept here, so that it isn't told in a window that is closing.
        dialogs.Said.Clear();
        var pages = SettingsPages.FirstSteps(host, dialogs);
        Change(pages);
        pages.Accept();
        Assert.Equal(["It can't"], pages.Problems);
        Assert.Empty(dialogs.Said);

        dialogs.Next.Enqueue(Change);
        await MorePages.SetUpAsync(dialogs, host);
        Assert.Equal(["It can't"], dialogs.Said);
    });

    [Fact]
    public void Presets_on_a_page_keep_the_users_own_formats_and_follow_the_settings()
    {
        var formats = new SpeechFormats { Message = "{message} by {nick}" };
        var form = new Form("Speech");
        form.Presets(new Answers(), "Read _as", "_Formats…", SpeechFormats.Speech, () => formats, f => formats = f);
        var field = form.Fields.OfType<ChoiceField>().Single();
        Assert.Equal(0, field.Value);
        for (var i = 1; i < field.Choices.Count; i++)
        {
            field.Value = i;
            Assert.True(SpeechFormats.Is(SpeechFormats.Speech, formats, null, SpeechFormats.Speech.Presets[i - 1].Formats), field.Choices[i]);
        }

        field.Value = 0;
        Assert.Equal("{message} by {nick}", formats.Message);

        // For a network, what is the same as in the settings stays blank.
        var settings = new SpeechFormats { Message = "{nick} said {message}" };
        formats = new();
        form = new Form("Speech");
        form.Presets(new Answers(), "Read _as", "_Formats…", SpeechFormats.Speech, () => formats, f => formats = f, settings);
        field = form.Fields.OfType<ChoiceField>().Single();
        Assert.Equal((1, "Same as in the settings"), (field.Value, field.Choices[1]));
        field.Value = 2;
        Assert.Equal(SpeechFormats.InUse(SpeechFormats.Speech.All[0], SpeechFormats.Speech.Presets[0].Formats), SpeechFormats.InUse(SpeechFormats.Speech.All[0], formats, settings));
        field.Value = 1;
        Assert.Equal("", formats.Message);
    }

    [Fact]
    public async Task Custom_brings_back_the_users_own_formats()
    {
        var formats = new SpeechFormats { Message = "{message} by {nick}", Action = "{nick} does {message}" };
        var (dialogs, form) = (new Answers(), new Form("Speech"));
        form.Formats(dialogs, "_Formats…", SpeechFormats.Speech, () => formats, f => formats = f);
        dialogs.Next.Enqueue(pages =>
        {
            var preset = Find<ChoiceField>(pages, "Preset");
            var texts = FieldsOf(pages).OfType<TextField>().Where(t => !t.IsReadOnly).ToList();
            var before = texts.Select(t => t.Value).ToList();
            var custom = preset.Choices.Count - 1;
            Assert.Equal(custom, preset.Value);
            for (var i = 0; i < custom; i++)
            {
                preset.Value = i;
            }

            Assert.NotEqual(before, texts.Select(t => t.Value));
            preset.Value = custom;
            Assert.Equal(before, texts.Select(t => t.Value));
            Assert.Equal(custom, preset.Value);
            return true;
        });
        await form.Fields.OfType<ButtonsField>().Single().Buttons[0].Run();
        Assert.Equal(("{message} by {nick}", "{nick} does {message}"), (formats.Message, formats.Action));
    }

    [Theory]
    [InlineData(LogSplit.Conversation)]
    [InlineData(LogSplit.Network)]
    [InlineData(LogSplit.None)]
    public void A_custom_log_name_starts_from_the_last_choice(LogSplit way) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var pages = SettingsPages.Make(new(app.App, []), new Answers());
        var split = Find<ChoiceField>(pages, "Separate log files for each");
        var period = Find<ChoiceField>(pages, "Start a new file");
        var folders = Find<ChoiceField>(pages, "Folders");
        var name = Find<TextField>(pages, "File name pattern");
        foreach (var when in Enum.GetValues<LogPeriod>())
        {
            split.Value = (int)way;
            period.Value = (int)when;
            folders.Value = (int)LogFolders.None;
            split.Value = 3;
            Assert.Equal(LogStyle.NameFor(way, when, LogFolders.None), name.Value);
        }

        name.Value = "mine/{network}-other.log";
        split.Value = 0;
        split.Value = 3;
        Assert.Equal("mine/{network}-other.log", name.Value);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_desktops_high_contrast_is_explained_without_changing_the_setting(bool strong) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var pages = SettingsPages.Make(new(app.App, []) { SystemHighContrast = strong }, new Answers());
        var fields = pages.All.SelectMany(g => g.Tabs).SelectMany(f => f.Fields);
        Assert.Equal(strong, fields.OfType<NoteField>().Any(n => n.Text.Contains("desktop has turned on high contrast", StringComparison.Ordinal)));
        Assert.False(Find<CheckField>(pages, "High contrast").Value);
        pages.Accept();
        Assert.False(app.App.Preferences.HasHighContrast);
        pages.OnClosed();
    });

    [Fact]
    public void Settings_that_are_only_looked_at_stay_the_same() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var p = app.App.Preferences;
        p.SoundVolume = 33;
        p.NickColumnWidth = 123;
        p.LineHeight = 160;
        p.HistoryDays = 12;
        p.LogName = "{network}/{year}-odd";
        p.CopyFormat = "{nick} wrote {message}";
        p.Colors["nick"] = "orange";
        p.CtcpReplies = p.CtcpReplies.SetItem("SOURCE", "irc.example.org");
        p.Voice = "Somewhere else";
        var before = Text(app.App.Settings);
        var pages = SettingsPages.Make(
            new(app.App, [])
            {
                Traits = WindowTraits.ThickFocus | WindowTraits.LargeTargets | WindowTraits.Frame | WindowTraits.OnTop | WindowTraits.TitleBar | WindowTraits.SeeThrough,
                Voice = new(static () => ["Ann", "Ben"], static (_, _, _, _) => { }),
                Tray = "tray",
                Attention = "Flash",
                Waiting = "Count",
                HasSpelling = true,
            },
            new Answers());
        Assert.Null(pages.Check());
        pages.Accept();
        Assert.Equal(before, Text(app.App.Settings));
    });

    [Theory]
    [InlineData("", "Absent")]
    [InlineData("Absent", "")]
    [InlineData("Absent", "Other")]
    public void Day_and_night_keep_empty_and_missing_themes(string day, string night) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var p = app.App.Preferences;
        (p.DayColorTheme, p.NightColorTheme) = (day, night);
        p.ColorTheme = ColorThemes.List(app.App.DataFolder)[1];
        var current = p.ColorTheme;
        var pages = SettingsPages.Make(new(app.App, []), new Answers());
        static string Label(string name) => name.Length == 0 ? "Stay with the one in use" : $"{name} (not there)";
        var dayChoice = Find<ChoiceField>(pages, "Color theme for day");
        var nightChoice = Find<ChoiceField>(pages, "Color theme for night");
        Assert.Equal(Label(day), dayChoice.Choices[dayChoice.Value]);
        Assert.Equal(Label(night), nightChoice.Choices[nightChoice.Value]);
        pages.Accept();
        Assert.Equal((day, night, current), (p.DayColorTheme, p.NightColorTheme, p.ColorTheme));
        dayChoice.Value = 1;
        pages.Accept();
        Assert.Equal((ColorThemes.List(app.App.DataFolder)[0].Name, night), (p.DayColorTheme, p.NightColorTheme));
    });

    [Fact]
    public void Sizes_between_the_choices_are_shown_and_the_nearest_is_available() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var p = app.App.Preferences;
        (p.MessageSize, p.LineHeight) = (101, 103);
        var pages = SettingsPages.Make(new(app.App, []) { Traits = WindowTraits.SeeThrough }, new Answers());
        var size = Find<ChoiceField>(pages, "Text size of messages");
        var height = Find<ChoiceField>(pages, "Line height");
        static string Percent(int value) => (value / 100.0).ToString("P0", System.Globalization.CultureInfo.CurrentCulture);
        Assert.Equal(Percent(101), size.Choices[size.Value]);
        Assert.Equal(Percent(103), height.Choices[height.Value]);
        size.Value = size.Choices.ToList().IndexOf(Percent(100));
        Find<ChoiceField>(pages, "Space").Value = (int)Density.Relaxed;
        var wanted = new Preferences();
        Densities.Apply(wanted, Density.Relaxed);
        Assert.Equal(Percent(wanted.LineHeight), height.Choices[height.Value]);
        pages.Accept();
        Assert.Equal((100, wanted.LineHeight), (p.MessageSize, p.LineHeight));
    });

    [Fact]
    public void Alias_changes_need_a_selection_and_removals_are_announced() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Settings.Aliases = new() { ["hi"] = "/me waves" };
        var answers = new Answers();
        var pages = SettingsPages.Make(new(app.App, []), answers);
        var list = Find<ListField>(pages, "Aliases");
        list.Removed!();
        Assert.Empty(list.Rows);
        Assert.Equal("Removed hi", Assert.Single(answers.Said));
        var aliases = pages.All.Single(g => g.Title == "Aliases").Tabs[0];
        var change = aliases.Fields.OfType<ButtonsField>().SelectMany(b => b.Buttons).Single(b => Field.Plain(b.Label) == "Change…");
        await change.Run().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal("No alias selected", answers.Said[^1]);
        Assert.Empty(answers.Asked);
    });

    [Fact]
    public void Checking_for_friends_does_not_require_system_notifications() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var pages = SettingsPages.Make(new(app.App, []), new Answers());
        Find<CheckField>(pages, "Show system notifications").Value = false;
        Assert.False(Find<CheckField>(pages, "When friends come online").IsEnabled);
        foreach (var field in new[] { "On servers that don't tell", "And ask whether friends" })
        {
            var minutes = Find<TextField>(pages, field);
            Assert.True(minutes.IsEnabled);
            minutes.Value = "9";
        }

        pages.Accept();
        Assert.Equal((9, 9), (app.App.Preferences.FriendCheckMinutes, app.App.Preferences.FriendWhoisMinutes));
    });

    [Fact]
    public void Resetting_the_accent_also_stops_following_the_system() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var answers = new Answers();
        answers.Next.Enqueue(pages =>
        {
            Find<ListField>(pages, "Colors").Selected = ChatColors.Every.ToList().FindIndex(c => c.Name == "accent");
            Assert.Equal("", Find<TextField>(pages, "Color name").Value);
            Press(pages, "Reset to default");
            return true;
        });
        var changed = await ColorPages.ChangeAsync(answers, new() { FollowsSystemAccent = true }, isSystemDark: false)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.False(changed!.FollowsSystemAccent);
    });

    [Fact]
    public void Failing_to_remove_a_sound_theme_keeps_the_choice() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var folder = Directory.CreateDirectory(Path.Combine(app.App.DataFolder, "themes", "mine"));
        await File.WriteAllTextAsync(Path.Combine(folder.FullName, "theme.txt"), "Name: Mine\nAuthor: Ann\n", TestContext.Current.CancellationToken);
        app.App.Preferences.SoundTheme = "mine";
        var answers = new Answers();
        var pages = SettingsPages.Make(new(app.App, []), answers);
        var themes = pages.All.Single(g => g.Title == "Sounds").Tabs.Single(f => f.Title == "Themes");
        var list = Assert.Single(themes.Fields.OfType<ListField>());
        Assert.Equal(1, list.Selected);
        var remove = themes.Fields.OfType<ButtonsField>().SelectMany(b => b.Buttons).Single(b => Field.Plain(b.Label) == "Remove");
        folder.Delete(recursive: true);
        answers.Agrees.Enqueue(true);
        await remove.Run().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.NotEmpty(answers.Said);
        pages.Accept();
        Assert.Equal("mine", app.App.Preferences.SoundTheme);
    });

    [Fact]
    public void Ok_keeps_changes_from_commands_and_takes_the_fields_I_edited() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var p = app.App.Preferences;
        p.MessageSize = 100;
        p.NotifiesMentions = true;
        p.CommandKeys["Ctrl+F7"] = "/me waves";
        app.App.Settings.Aliases = new() { ["first"] = "/me waves" };
        var answers = new Answers();
        var pages = SettingsPages.Make(new(app.App, []), answers);
        var aliases = Find<ListField>(pages, "Aliases");
        aliases.Removed!();
        Find<ListField>(pages, "Keyboard shortcuts").Removed!();
        Find<TextField>(pages, "And ask whether friends").Value = "14";

        p.MessageSize = 135;
        p.NotifiesMentions = false;
        p.FriendCheckMinutes = 7;
        p.LogName = "current.log";
        p.MentionWords = ["new"];
        p.Colors["link"] = "#223344";
        p.SoundTheme = "elsewhere";
        p.Keys["join"] = "Ctrl+F12";
        p.CommandKeys["Ctrl+F10"] = "/me smiles";
        app.App.Settings.Aliases["second"] = "/me smiles";
        pages.Accept();

        Assert.Equal(135, p.MessageSize);
        Assert.False(p.NotifiesMentions);
        Assert.Equal((7, 14), (p.FriendCheckMinutes, p.FriendWhoisMinutes));
        Assert.Equal("current.log", p.LogName);
        Assert.Equal(["new"], p.MentionWords);
        Assert.Equal("#223344", p.Colors["link"]);
        Assert.Equal("elsewhere", p.SoundTheme);
        Assert.Equal("Ctrl+F12", p.Keys["join"]);
        Assert.Equal("/me smiles", p.CommandKeys["Ctrl+F10"]);
        Assert.False(p.CommandKeys.ContainsKey("Ctrl+F7"));
        Assert.Equal("/me smiles", app.App.Settings.Aliases["second"]);
        Assert.False(app.App.Settings.Aliases.ContainsKey("first"));
    });

    [Fact]
    public void The_limits_agreed_elsewhere_stay_unless_they_were_edited() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var pages = SettingsPages.Make(new(app.App, []), new Answers());
        Find<TextField>(pages, "Keep those events").Value = "5";
        Find<TextField>(pages, "Largest history").Value = "00";
        var latest = new HistoryLimits(90, 20, 300, 30);
        var change = await app.App.WouldForgetAsync(latest);
        Assert.Null(await app.App.KeepLessAsync(change));
        Assert.True(await pages.MayAccept!().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        pages.Accept();
        var wanted = latest with { EventDays = 5 };
        Assert.Equal(wanted, HistoryLimits.Of(app.App.Preferences));
        Assert.Equal(wanted, app.App.Settings.AgreedLimits);
    });

    [Fact]
    public void An_edit_after_the_system_answers_counts_even_at_the_old_position() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.Voice = "Bea";
        var voices = new TaskCompletionSource<IReadOnlyList<string>>();
        var state = new TaskCompletionSource<bool?>();
        bool? changed = null;
        var host = new SettingsHost(app.App, [])
        {
            Voice = new(static () => [], (_, _, _, _) => { }) { More = () => voices.Task },
            Switches = [new("links", "_Links", () => false, v => { changed = v; return null; }) { Looking = state.Task }],
        };
        var pages = SettingsPages.Make(host, new Answers());
        var voice = Find<ChoiceField>(pages, "Voice");
        var links = Find<CheckField>(pages, "Links");
        Assert.Equal(1, voice.Value);
        voices.SetResult(["Anna", "Bea"]);
        state.SetResult(true);
        await Task.Yield();
        Assert.Equal(2, voice.Value);
        Assert.True(links.Value);
        voice.Value = 1;
        links.Value = false;
        pages.Accept();
        Assert.Equal("Anna", app.App.Preferences.Voice);
        Assert.False(changed);
    });

    [Theory]
    [InlineData("/me waves")]
    [InlineData("/me smiles")]
    public void Changing_the_case_of_an_alias_does_not_leave_two(string command) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Settings.Aliases = new() { ["hi"] = "/me waves" };
        var answers = new Answers();
        answers.Next.Enqueue(asking =>
        {
            Find<TextField>(asking, "Name").Value = "Hi";
            Find<TextField>(asking, "Command").Value = command;
            return true;
        });
        var pages = SettingsPages.Make(new(app.App, []), answers);
        await Find<ListField>(pages, "Aliases").Chosen!().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        pages.Accept();
        var alias = Assert.Single(app.App.Settings.Aliases);
        Assert.Equal(("Hi", command), (alias.Key, alias.Value));
        Assert.Single(Find<ListField>(SettingsPages.Make(new(app.App, []), answers), "Aliases").Rows);
    });

    [Fact]
    public void The_keyboard_knows_what_each_field_is_for() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var host = new SettingsHost(app.App, []);
        var answers = new Answers();
        static TextPurpose Of(Pages pages, string label) => Find<TextField>(pages, label).Purpose;
        answers.Next.Enqueue(network =>
        {
            Assert.Equal(TextPurpose.UserName, Of(network, "Nick"));
            Assert.Equal(TextPurpose.Name, Of(network, "Real name"));
            Assert.Equal(TextPurpose.UserName, Of(network, "Username (ident)"));
            return false;
        });
        await NetworkPages.EditAsync(answers, app.App, app.Network).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        answers.Next.Enqueue(form =>
        {
            Assert.Equal(TextPurpose.Email, Of(form, "Email"));
            return false;
        });
        await AccountPages.RegisterAsync(answers, app.Network).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Empty(answers.Next);
        Assert.False(app.Network.IsConnected);
        Assert.Equal(TextPurpose.UserName, Of(SettingsPages.FirstSteps(host, answers), "Nick"));
        var settings = SettingsPages.Make(host, answers);
        Assert.Equal(TextPurpose.UserName, Of(settings, "Your usual nick"));
        Assert.Equal(TextPurpose.Url, Of(settings, "Address of the site"));
        Assert.Equal(TextPurpose.Url, Of(settings, "Address of another site"));
        Assert.Equal(TextPurpose.Number, Of(settings, "Seconds before connecting again"));
        Assert.Equal(TextPurpose.Text, Of(settings, "Quit message"));
    });

    [Fact]
    public void Settings_are_changed_with_ok_and_not_before() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var p = app.App.Preferences;
        var pages = SettingsPages.Make(new(app.App, []), new Answers());
        Find<CheckField>(pages, "Mentions").Value = !p.SpeaksMentions;
        var zooms = FieldsOf(pages).OfType<ChoiceField>().Where(f => f.Name == "Zoom").ToList();
        zooms[1].Value = 9;
        Assert.Equal(9, zooms[0].Value);
        Find<TextField>(pages, "Highlight words").Value = "cat\n\n dog ";
        var spoke = p.SpeaksMentions;
        Assert.Empty(p.MentionWords);
        pages.Accept();
        Assert.Equal(!spoke, p.SpeaksMentions);
        Assert.Equal(3, p.TextScale);
        Assert.Equal(["cat", "dog"], p.MentionWords);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Voices_arrive_after_Settings_open_without_changing_the_choice(bool changes) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.Voice = "Bea";
        var found = new TaskCompletionSource<IReadOnlyList<string>>();
        var host = new SettingsHost(app.App, []) { Voice = new(static () => [], (_, _, _, _) => { }) { More = () => found.Task } };
        var pages = SettingsPages.Make(host, new Answers());
        var voice = Find<ChoiceField>(pages, "Voice");
        Assert.Equal(["Default", "Bea"], voice.Choices);
        Assert.Equal(1, voice.Value);
        if (changes)
        {
            voice.Value = 0;
        }

        found.SetResult(["Anna", "Bea"]);
        await Task.Yield();
        Assert.Equal(["Default", "Anna", "Bea"], voice.Choices);
        Assert.Equal(changes ? 0 : 2, voice.Value);
        pages.Accept();
        Assert.Equal(changes ? "" : "Bea", app.App.Preferences.Voice);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_settings_open_while_the_desktop_is_looking_for_links(bool first) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var about = new TaskCompletionSource<bool?>();
        var changed = false;
        var host = new SettingsHost(app.App, [])
        {
            Switches = [new("links", "_Links", () => false, _ => { changed = true; return null; }) { Looking = about.Task }],
        };
        var pages = first ? SettingsPages.FirstSteps(host, new Answers()) : SettingsPages.Make(host, new Answers());
        var links = Find<CheckField>(pages, "Links");
        Assert.False(links.IsEnabled);
        about.SetResult(true);
        await Task.Yield();
        Assert.True(links.IsEnabled);
        Assert.True(links.Value);
        pages.Accept();
        Assert.False(changed);
    });

    [Fact]
    public void The_list_of_devices_keeps_a_choice_while_it_is_being_read() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.SoundDevice = "Headset";
        var list = new TaskCompletionSource<IReadOnlyList<string>?>();
        var host = new SettingsHost(app.App, []) { Devices = static () => ["Speakers", "Headset"], MoreDevices = () => list.Task };
        var pages = SettingsPages.Make(host, new Answers());
        var devices = Find<ChoiceField>(pages, "Play sounds on");
        Assert.False(devices.IsEnabled);
        Assert.Equal("Headset", devices.Choices[devices.Value]);
        devices.Value = 1;
        list.SetResult(["Desk", "Speakers"]);
        await Task.Yield();
        Assert.True(devices.IsEnabled);
        Assert.Equal("Speakers", devices.Choices[devices.Value]);
        Assert.Contains("Headset (not connected)", devices.Choices);
        pages.Accept();
        Assert.Equal("Speakers", app.App.Preferences.SoundDevice);
    });

    [Fact]
    public void An_unplugged_device_keeps_its_saved_name() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.SoundDevice = "Headset";
        var host = new SettingsHost(app.App, []) { Devices = static () => [], MoreDevices = static () => Task.FromResult<IReadOnlyList<string>?>(["Speakers"]) };
        var pages = SettingsPages.Make(host, new Answers());
        var devices = Find<ChoiceField>(pages, "Play sounds on");
        Assert.Equal("Headset (not connected)", devices.Choices[devices.Value]);
        pages.Accept();
        Assert.Equal("Headset", app.App.Preferences.SoundDevice);
    });

    [Fact]
    public void A_person_gets_a_sound_that_was_imported() => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-tests-");
        await using var app = new TestApp(folder: folder.FullName);
        var file = Path.Combine(folder.FullName, "Tea is ready.wav");
        await File.WriteAllBytesAsync(file, [82, 73, 70, 70, 0, 0, 0, 0]);
        var answers = new Answers { Files = [file] };
        var played = new List<string>();
        var pages = SettingsPages.Make(new(app.App, []) { Play = (sound, files, _) => played.Add(files.GetValueOrDefault(sound, sound.ToString())) }, answers);
        var mine = "";
        answers.Next.Enqueue(manage =>
        {
            Button(manage, "Import…").Run().Wait();
            mine = Assert.Single(Find<ListField>(manage, "Sounds for people").Rows);
            return false;
        });
        await Button(pages, "Manage people sounds…").Run();

        // Their form starts with the sounds of the user, and can play them.
        answers.Next.Enqueue(asked =>
        {
            Find<TextField>(asked, "Nick").Value = "ann";
            var sounds = Find<ListField>(asked, "Sound");
            sounds.Selected = 0;
            Assert.Equal(mine, sounds.Rows[0]);
            sounds.Chosen!();
            Find<ChoiceField>(asked, "Where").Value = 3;
            Assert.NotNull(asked.Check());
            Find<TextField>(asked, "Channels").Value = "#cats, #dogs";
            return true;
        });
        await Button(pages, "Add…").Run();
        Assert.EndsWith(".wav", Assert.Single(played), StringComparison.Ordinal);
        var people = Find<ListField>(pages, "People with");
        Assert.Contains("#cats", Assert.Single(people.Rows), StringComparison.Ordinal);

        // It can't go while someone has it, and a new name reaches them.
        answers.Next.Enqueue(manage =>
        {
            var sounds = Find<ListField>(manage, "Sounds for people");
            Assert.Equal(mine + ", for ann", Assert.Single(sounds.Rows));
            Button(manage, "Remove").Run().Wait();
            Assert.Contains("ann has this sound", answers.Said[^1], StringComparison.Ordinal);
            answers.Next.Enqueue(asked =>
            {
                Find<TextField>(asked, "Name").Value = "tea";
                return true;
            });
            Button(manage, "Rename…").Run().Wait();
            Assert.Equal("tea, for ann", Assert.Single(sounds.Rows));
            return false;
        });
        await Button(pages, "Manage people sounds…").Run();
        people.Toggled!();
        Assert.Empty(app.App.Preferences.SoundsOfPeople);
        pages.Accept();
        var its = Assert.Single(app.App.Preferences.SoundsOfPeople);
        Assert.Equal(("ann", "tea", "#cats,#dogs", true), (its.Who, its.Sound, its.Channels, its.IsPaused));
        folder.Delete(recursive: true);
    });

    [Fact]
    public void The_next_ten_have_a_choice_and_leave_saved_shortcuts_alone() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var p = t.App.Preferences;
        p.MoreConversationKeys = NumberKeys.AltShift;
        p.OtherMessageKeys = NumberKeys.CtrlShift;
        var dialogs = new Answers();
        var pages = SettingsPages.Make(new(t.App, []), dialogs);
        var next = Find<ChoiceField>(pages, "Buffers 11 to 20");
        Assert.Equal((int)NumberKeys.AltShift, next.Value);
        Assert.DoesNotContain("Ctrl+Alt", next.Choices);
        var recent = Find<ChoiceField>(pages, "The newest messages");
        next.Value = recent.Value;
        Assert.Equal((int)NumberKeys.AltShift, recent.Value);
        pages.Accept();
        Assert.Equal(NumberKeys.Ctrl, p.MoreConversationKeys);
        Assert.Equal(NumberKeys.AltShift, p.MessageKeys);
        pages.OnClosed();

        p.CommandKeys["Ctrl+9, A"] = "/echo nine";
        var again = SettingsPages.Make(new(t.App, []), dialogs);
        Assert.Equal((int)NumberKeys.None, Find<ChoiceField>(again, "Buffers 11 to 20").Value);
        Assert.Equal("/echo nine", p.CommandKeys["Ctrl+9, A"]);
        again.OnClosed();
    });

    [Fact]
    public void Two_uses_of_the_number_keys_never_have_the_same_ones() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var answers = new Answers();
        var pages = SettingsPages.Make(new(app.App, []), answers);
        var (to, of) = (Find<ChoiceField>(pages, "Go to buffers"), Find<ChoiceField>(pages, "The newest messages"));
        var (first, second) = (to.Value, of.Value);
        to.Value = second;
        Assert.Equal((second, first), (to.Value, of.Value));
        Assert.Single(answers.Said);
        (to.Value, of.Value) = ((int)NumberKeys.None, (int)NumberKeys.None);
        Assert.Equal(((int)NumberKeys.None, (int)NumberKeys.None), (to.Value, of.Value));
    });

    [Theory]
    [InlineData("abc", false)]
    [InlineData("", true)]
    [InlineData("99999", false)]
    [InlineData("42", true)]
    public void A_bad_number_no_longer_in_use_does_not_stop_the_form(string text, bool hidden)
    {
        var number = 8;
        var after = false;
        var pages = Pages.Of("Settings", form =>
        {
            var field = form.Number("Limit", number, 1, 50, v => number = v);
            field.Value = text;
            field.IsShown = !hidden;
            field.IsEnabled = hidden;
            form.Check("Keep", false, v => after = v).Value = true;
        });
        Assert.Null(pages.Check());
        pages.Accept();
        Assert.Equal(text == "42" ? 42 : 8, number);
        Assert.True(after);
    }

    [Fact]
    public void Turned_off_text_and_lines_must_still_be_right_to_be_kept()
    {
        var word = "old";
        List<string> lines = ["one"];
        var pages = Pages.Of("Settings", form =>
        {
            var field = form.Text("Word", word, v => word = v, Parts.Word);
            field.Value = "two words";
            field.IsShown = false;
            var list = form.Lines("Lines", lines, v => lines = v, t => t.Length == 0 ? "No lines" : null);
            list.Value = "";
            list.IsEnabled = false;
        });
        Assert.Null(pages.Check());
        pages.Accept();
        Assert.Equal("old", word);
        Assert.Equal(["one"], lines);
    }

    [Fact]
    public void A_wrong_text_is_found_only_where_it_is_shown() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var pages = SettingsPages.Make(new(app.App, []), new Answers());
        var ports = Find<TextField>(pages, "DCC ports");
        ports.Value = "many";
        Assert.Same(ports, pages.Check()?.Field);
        ports.Value = "";
        var pattern = Find<TextField>(pages, "File name pattern");
        pattern.Value = "";
        Assert.False(pattern.IsShown);
        Assert.Null(pages.Check());
        Find<ChoiceField>(pages, "Separate log files").Value = 3;
        Assert.True(pattern.IsShown);
        Assert.Same(pattern, pages.Check()?.Field);
    });

    [Fact]
    public void Levels_can_be_typed_or_chosen() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var answers = new Answers();
        var pages = SettingsPages.Make(new(app.App, []), answers);
        var hidden = Find<TextField>(pages, "Hidden levels");
        hidden.Value = "JOINS nonsense";
        Assert.NotNull(pages.Check());
        hidden.Value = "JOINS";
        answers.Next.Enqueue(asked =>
        {
            var list = Find<ListField>(asked, "Levels to choose");
            list.Selected = LevelText.Each.IndexOf(Levels.Parts);
            list.Toggled!();
            Assert.EndsWith("on", list.Rows[list.Selected], StringComparison.Ordinal);
            return true;
        });
        var choose = FieldsOf(pages).OfType<ButtonsField>().SelectMany(b => b.Buttons).First(b => b.Spoken == "Choose hidden levels");
        await choose.Run();
        pages.Accept();
        Assert.Equal(Levels.Joins | Levels.Parts, app.App.Preferences.HiddenLevels);
    });

    [Fact]
    public void A_key_that_is_taken_moves_when_the_user_agrees() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App) { Keys = KeyChord.Parse("Ctrl+F") };
        var actions = new ChatActions(app.App, window);
        var pages = SettingsPages.Make(new(app.App, actions.All) { Menus = actions.Menus }, window);
        var list = Find<ListField>(pages, "Keyboard shortcuts");
        Assert.DoesNotContain(list.Rows, r => r.StartsWith("Connect", StringComparison.Ordinal));
        list.Selected = list.Rows.ToList().FindIndex(r => r.StartsWith("Join channel: ", StringComparison.Ordinal));

        // The user presses the keys of the search, doesn't want to take them, and then does.
        window.Next.Enqueue(asked =>
        {
            Assert.Equal("join", Find<TextField>(asked, "Action").Value);
            Button(asked, "Press it…").Run().Wait();
            return true;
        });
        window.Next.Enqueue(asked => Find<TextField>(asked, "Shortcut").Value == "Ctrl+F");
        window.Agrees.Enqueue(false);
        window.Agrees.Enqueue(true);
        await list.Chosen!();
        Assert.StartsWith("Join channel: Ctrl+F", list.Rows[list.Selected], StringComparison.Ordinal);
        pages.Accept();
        app.App.ApplyPreferences();
        Assert.Equal("Ctrl+F", actions.KeysOf(actions.All.First(a => a.Id == "join")).ToString());
        Assert.Null(actions.KeysOf(actions.All.First(a => a.Id == "search")));
    });

    [Fact]
    public void A_shortcut_is_added_from_the_list_of_everything() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.Keys["terminal/status"] = "Alt+X";
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var pages = SettingsPages.Make(new(app.App, actions.All) { Menus = actions.Menus }, window);
        var list = Find<ListField>(pages, "Keyboard shortcuts");
        window.Next.Enqueue(asked =>
        {
            window.Next.Enqueue(all =>
            {
                var found = Find<ListField>(all, "Actions and commands");
                Assert.Contains("Bold, Edit menu, Ctrl+B", found.Rows);
                var place = Find<ChoiceField>(all, "Show");
                place.Value = place.Choices.ToList().IndexOf("Commands");
                Assert.DoesNotContain(found.Rows, r => r.StartsWith("Bold", StringComparison.Ordinal));
                Find<TextField>(all, "Find").Value = "/slap";
                Assert.StartsWith("/slap: ", found.Rows[0], StringComparison.Ordinal);
                return true;
            });
            Button(asked, "Choose from a list…").Run().Wait();
            var does = Find<TextField>(asked, "Action");
            Assert.StartsWith("/slap", does.Value, StringComparison.Ordinal);
            does.Value = "/slap ann";
            Assert.NotNull(asked.Check());
            var keys = Find<TextField>(asked, "Shortcut");
            keys.Value = "Ctrl+F, S";
            Assert.Equal("Ctrl+F is a shortcut, so Ctrl+F, S can't be one", asked.Check()?.Text);
            keys.Value = "ctrl+s, s";
            return true;
        });
        await FieldsOf(pages).OfType<ButtonsField>().First(b => b.Buttons.Any(o => o.Label == "Reset a_ll…")).Buttons[0].Run();
        Assert.Equal("/slap ann: Ctrl+S, S", list.Rows[list.Selected]);
        list.Removed!();
        Assert.DoesNotContain(list.Rows, r => r.StartsWith("/slap", StringComparison.Ordinal));
        window.Agrees.Enqueue(true);
        await Button(pages, "Reset all…").Run();
        pages.Accept();
        Assert.Equal("Alt+X", Assert.Single(app.App.Preferences.Keys).Value);
    });

    [Fact]
    public void Shortcuts_are_bound_changed_and_reset()
    {
        AppAction Of(string id, string keys) => new(id, id.ToUpperInvariant(), keys, () => { });
        AppAction[] actions = [Of("networks", "Ctrl+N"), Of("search", "Ctrl+F"), Of("lag", "")];
        var preferences = new Preferences { CommandKeys = { ["F7"] = "/away Lunch" } };
        var keys = new ShortcutEdits(actions, preferences);
        string Now() => string.Join("; ", keys.All);
        Assert.Equal("NETWORKS: Ctrl+N; SEARCH: Ctrl+F; /away Lunch: F7", Now());
        Assert.Equal(["networks", "/back now", null, null], new[] { "Networks", " /back now ", "back", "" }.Select(keys.Read));

        // What had the keys loses them. More keys for an action are listed by its name too.
        keys.Bind("lag", "Ctrl+N");
        keys.Bind("search", "F3");
        Assert.Equal("SEARCH: Ctrl+F; LAG: Ctrl+N; SEARCH: F3; /away Lunch: F7", Now());
        Assert.Equal("/search", keys.OfCommands["F3"]);

        // Changing one gives its old keys back.
        keys.Bind("/back", "F7", keys.All[3]);
        keys.Bind("search", "F4", keys.All[0]);
        Assert.Equal("SEARCH: F4; LAG: Ctrl+N; SEARCH: F3; /back: F7", Now());
        Assert.True(keys.All[0].CanReset);
        keys.Bind("search", "Ctrl+F", keys.All[0]);
        Assert.False(keys.OfActions.ContainsKey("search"));
        keys.Remove(keys.All[0]);
        Assert.Equal("LAG: Ctrl+N; SEARCH: F3; /back: F7", Now());

        // A command keeps keys that an action usually has, also as the first of two.
        keys.Bind("/clear", "Ctrl+F");
        keys.ResetAll();
        Assert.Equal("NETWORKS: Ctrl+N; /clear: Ctrl+F; SEARCH: F3; /back: F7", Now());
        keys.Bind("/clear", "Ctrl+N, C");
        keys.ResetAll();
        Assert.DoesNotContain("NETWORKS", Now(), StringComparison.Ordinal);
        Assert.Equal("/away Lunch", preferences.CommandKeys["F7"]);
    }

    [Fact]
    public void How_to_connect_is_set_for_all_networks_and_for_one() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var p = app.App.Preferences;
        var pages = SettingsPages.Make(new(app.App, []), new Answers());
        var address = Find<TextField>(pages, "Proxy address");
        Assert.False(address.IsShown);
        Assert.Null(pages.Check());
        Find<CheckField>(pages, "Use a proxy").Value = true;
        Assert.True(address.IsShown);
        Assert.Same(address, pages.Check()?.Field);
        address.Value = "proxy.example.org";
        Find<TextField>(pages, "Proxy password").Value = " not trimmed ";
        Find<ChoiceField>(pages, "IP version").Value = 3;
        Find<ChoiceField>(pages, "Channels to join again").Value = 1;
        var local = Find<TextField>(pages, "Local address");
        local.Value = "home";
        Assert.Same(local, pages.Check()?.Field);
        local.Value = " 192.0.2.7 ";
        Assert.Null(pages.Check());
        pages.Accept();
        Assert.Equal((true, "proxy.example.org", AddressKind.PreferIPv4, RejoinKind.Saved, "192.0.2.7"), (p.UsesProxy, p.ProxyHost, p.AddressKind, p.Rejoins, p.LocalAddress));
        Assert.Equal(" not trimmed ", app.Secrets.Find(Secrets.UsualProxy));
        Assert.DoesNotContain("trimmed", Text(app.App.Settings), StringComparison.Ordinal);

        // The network starts with what is so everywhere, and only keeps what differs there.
        var answers = new Answers();
        answers.Next.Enqueue(network =>
        {
            Assert.Equal((3, 1, "192.0.2.7"), (Find<ChoiceField>(network, "IP version").Value, Find<ChoiceField>(network, "Channels to join again").Value, Find<TextField>(network, "Local address").Value));
            Find<ChoiceField>(network, "IP version").Value = 2;
            var way = Find<ChoiceField>(network, "Proxy");
            Assert.False(Find<TextField>(network, "Proxy address").IsShown);
            way.Value = (int)ProxyUse.On;
            Assert.True(Find<TextField>(network, "Proxy address").IsShown);
            way.Value = (int)ProxyUse.Off;
            return true;
        });
        await NetworkPages.EditAsync(answers, app.App, app.Network);
        Assert.Equal("ip_version", Assert.Single(app.Network.Config.Own).Key);
        Assert.Equal((ProxyUse.Off, AddressKind.IPv6), (app.Network.Config.ProxyUse, app.Network.Preferences.AddressKind));
    });

    [Fact]
    public void The_nick_for_while_away_has_no_spaces() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var pages = SettingsPages.Make(new(app.App, []), new Answers());
        Find<TextField>(pages, "Nick while I'm away").Value = " $N |away ";
        pages.Accept();
        Assert.Equal("$N|away", app.App.Preferences.AwayNick);
        var answers = new Answers();
        answers.Next.Enqueue(network =>
        {
            Find<TextField>(network, "Nick while I'm away").Value = "$N _afk";
            return true;
        });
        await NetworkPages.EditAsync(answers, app.App, app.Network);
        Assert.Equal("$N_afk", app.Network.Config.AwayNick);
    });

    [Fact]
    public void A_network_that_is_only_looked_at_stays_the_same() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig
        {
            Name = "Net",
            Host = "irc.example.org",
            Nick = "me",
            Bouncer = BouncerKind.Soju,
            BouncerUser = "me",
            BouncerNetwork = "x",
            BouncerNetworkId = "7",
            Channels = [new() { Name = "#cats", HasKey = true }],
        });
        var answers = new Answers();
        var before = Text(app.Network.Config);
        answers.Next.Enqueue(_ => true);
        await NetworkPages.EditAsync(answers, app.App, app.Network);
        Assert.Equal(before, Text(app.Network.Config));
    });

    /// <summary>It was split in two each time that the page was saved.</summary>
    [Fact]
    public void A_semicolon_in_a_command_after_joining_stays_one() => OneThread.Run(async () =>
    {
        const string Commands = "/me waves ;;), /msg ann hi; /topic";
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "irc.example.org", Nick = "me", Channels = [new() { Name = "#cats" }] });
        string Kept() => app.Secrets.Find(Secrets.ChannelCommand(app.Network.Config.Id, "#cats")) ?? "";

        // Typed once, and then only looked at.
        foreach (var before in new[] { "", Commands, Commands })
        {
            var answers = new Answers();
            var opening = Task.CompletedTask;
            answers.Next.Enqueue(network =>
            {
                answers.Next.Enqueue(channel =>
                {
                    var field = Find<TextField>(channel, "Commands to run after joining");
                    Assert.Equal(before, field.Value);
                    field.Value = Commands;
                    return true;
                });
                opening = Find<ListField>(network, "Channels").Chosen!();
                return true;
            });
            await NetworkPages.EditAsync(answers, app.App, app.Network);

            // What goes wrong in there is only told by it.
            await opening;
            Assert.Equal(["Edit Net", "Edit channel"], answers.Asked);
            Assert.Equal((Commands, 2), (Kept(), NetworkDraft.ReadCommands(Kept()).Count));
        }
    });

    /// <summary>A setting on two pages went back when only one of them was changed.</summary>
    [Fact]
    public void Every_check_box_and_choice_of_the_settings_counts_wherever_it_is() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        Pages Open() => SettingsPages.Make(new SettingsHost(app.App, []) { Traits = WindowTraits.ThickFocus | WindowTraits.LargeTargets | WindowTraits.Frame | WindowTraits.OnTop }, new Answers());
        static string Of(Field field) => field switch { CheckField check => check.Value.ToString(), ChoiceField choice => $"{choice.Value} of {choice.Choices.Count}", _ => "" };
        var count = FieldsOf(Open()).Count();
        var lost = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var pages = Open();
            var field = FieldsOf(pages).ElementAt(i);
            if (field is not (CheckField or ChoiceField { Choices.Count: > 1 }) || !field.IsEnabled || !field.IsShown)
            {
                continue;
            }

            void Turn(Field one)
            {
                if (one is CheckField check)
                {
                    check.Value = !check.Value;
                }
                else if (one is ChoiceField choice)
                {
                    choice.Value = (choice.Value + 1) % choice.Choices.Count;
                }
            }

            Turn(field);
            var wanted = Of(field);
            if (pages.Check() is not null)
            {
                continue;
            }

            pages.Accept();
            if (Of(FieldsOf(Open()).ElementAt(i)) != wanted)
            {
                lost.Add(field.Name);
            }
        }

        // This one is only for looking at one folder after the other.
        Assert.Equal(["Folders"], lost);
    });

    [Fact]
    public void Accepting_another_setting_leaves_a_choice_of_the_other_program_alone() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var setting = Options.OfSystem("alerts", "notify_through", "", "auto", "none", "desktop");
        app.App.Preferences.OfSystem[setting.Name] = "bell";
        var host = new SettingsHost(app.App, []) { NotifyFields = [new("_Through", setting, "Auto", "Nothing", "Desktop")] };
        var pages = SettingsPages.Make(host, new Answers());
        Assert.Equal(0, Find<ChoiceField>(pages, "Through").Value);
        pages.Accept();
        Assert.Equal("bell", app.App.Preferences.OfSystem[setting.Name]);
        pages = SettingsPages.Make(host, new Answers());
        Find<ChoiceField>(pages, "Through").Value = 2;
        pages.Accept();
        Assert.Equal("desktop", app.App.Preferences.OfSystem[setting.Name]);
    });

    /// <summary>Such as a device that isn't there.</summary>
    [Fact]
    public void A_setting_of_the_system_says_why_it_refuses() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var setting = Options.Find(Options.Program, "cmdchars")[0];
        var pages = SettingsPages.Make(new SettingsHost(app.App, []) { SoundFields = [new("_Special", setting)] }, new Answers());
        var field = Find<TextField>(pages, "Special");
        field.Value = "a b";
        Assert.Equal((field, setting.Write(new Preferences(), "a b")), (pages.Check()?.Field, pages.Check()?.Text));
        Assert.NotNull(pages.Check()?.Text);
    });

    private static void Press(Pages pages, string label) =>
        Assert.True(FieldsOf(pages).OfType<ButtonsField>().SelectMany(b => b.Buttons).Single(b => Field.Plain(b.Label) == label).Run().IsCompletedSuccessfully);

    [Fact]
    public void A_network_can_have_several_servers_with_their_own_passwords() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "irc.example.org", Nick = "me", OtherServers = ["irc2.example.org 6697", "irc3.example.org"] });
        var (network, answers) = (app.Network, new Answers());
        var id = network.Config.Id;
        app.Secrets.Keep(Secrets.Server(id), "one");
        answers.Next.Enqueue(pages =>
        {
            var list = Find<ListField>(pages, "Other servers, tried in turn when that one can't be reached");
            Assert.Equal(["irc2.example.org 6697", "irc3.example.org 6697"], list.Rows);

            // What was typed with the address counts more than the fields after it.
            answers.Next.Enqueue(asked =>
            {
                Find<TextField>(asked, "Server address").Value = "irc4.example.org:+7000";
                Find<TextField>(asked, "Password (if required)").Value = "four";
                Find<ChoiceField>(asked, "IP version").Value = 1;
                return true;
            });
            Press(pages, "Add server…");
            Assert.Equal("irc4.example.org 7000, only IPv4, with a password", list.Rows[list.Selected]);
            list.Selected = 0;
            Press(pages, "Remove server");
            list.Selected = 1;
            Press(pages, "Make it the first");
            Assert.Equal(("irc4.example.org", "7000", "four"), (Find<TextField>(pages, "Server address").Value, Find<TextField>(pages, "Port").Value, Find<TextField>(pages, "Server password (if required)").Value));
            Assert.Equal(["irc3.example.org 6697", "irc.example.org 6697, with a password"], list.Rows);

            // Looking for problems twice changes nothing.
            Assert.Null(pages.Check());
            return true;
        });
        await NetworkPages.EditAsync(answers, app.App, network);
        var c = network.Config;
        Assert.Equal(["irc4.example.org", "irc3.example.org", "irc.example.org"], c.Servers.Select(s => s.Host));
        Assert.Equal((7000, AddressKind.IPv4), (c.Port, c.Servers[0].AddressKind));
        Assert.Equal(["four", "", "one"], c.Servers.Select(s => app.Secrets.Find(NetworkEdits.PasswordName(c, s)) ?? ""));
        Assert.Null(app.Secrets.Find(Secrets.OtherServer(id, "irc2.example.org", 6697)));
    });

    /// <summary>Its password is kept by address and port, so the second one took it away.</summary>
    [Theory]
    [InlineData("0", false)]
    [InlineData("65536", false)]
    [InlineData("66670", false)]
    [InlineData("", true)]
    [InlineData("6697", true)]
    public void Changing_the_first_server_never_drops_the_old_one(string typed, bool changes) => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "one.test", Nick = "me", OtherServers = ["two.test 7000"] });
        var answers = new Answers();
        answers.Next.Enqueue(pages =>
        {
            Field? focus = null;
            pages.Going += field => focus = field;
            var port = Find<TextField>(pages, "Port");
            var host = Find<TextField>(pages, "Server address");
            var others = Find<ListField>(pages, "Other servers");
            port.Value = typed;
            Press(pages, "Make it the first");
            Assert.Equal(changes ? "two.test" : "one.test", host.Value);
            Assert.Equal(changes ? "7000" : typed, port.Value);
            Assert.StartsWith(changes ? "one.test" : "two.test", Assert.Single(others.Rows), StringComparison.Ordinal);
            if (!changes)
            {
                Assert.Same(port, focus);
                Assert.Contains("65535", Assert.Single(answers.Said), StringComparison.Ordinal);
            }

            return changes;
        });
        await NetworkPages.EditAsync(answers, app.App, app.Network).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(2, app.Network.Config.Servers.Length);
        Assert.Contains(app.Network.Config.Servers, entry => entry.Host == "one.test" && entry.Port == 6697);
    });

    [Fact]
    public void A_choice_must_be_in_the_list()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChoiceField("Choose", ["one"], -1));
        var choice = new ChoiceField("Choose", ["one"], 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => choice.Fill(["two"], -1));
        Assert.Equal("one", Assert.Single(choice.Choices));
    }

    [Theory]
    [InlineData("", "Chosen parts")]
    [InlineData("future", "future")]
    public void A_network_keeps_the_ban_type_that_was_left_alone(string own, string shown) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.BanType = BanKind.Custom;
        app.App.Preferences.BanParts = BanParts.Nick | BanParts.Domain;
        if (own.Length > 0)
        {
            app.Network.Config.Own["ban_type"] = own;
        }

        var answers = new Answers();
        answers.Next.Enqueue(pages =>
        {
            var choice = Find<ChoiceField>(pages, "Ban by default");
            Assert.Equal(shown, choice.Choices[choice.Value]);
            return true;
        });
        await NetworkPages.EditAsync(answers, app.App, app.Network).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(own, app.Network.Config.Own.GetValueOrDefault("ban_type", ""));
    });

    [Fact]
    public void Editing_a_network_keeps_a_new_friend_and_channel() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var answers = new Answers();
        answers.Next.Enqueue(pages =>
        {
            app.Network.Config.Friends.Add("ann");
            app.Network.Config.Channels.Add(new() { Name = "#cats" });
            Find<TextField>(pages, "Spoken name").Value = "Our network";
            return true;
        });
        await NetworkPages.EditAsync(answers, app.App, app.Network).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal("Our network", app.Network.Config.SpokenName);
        Assert.Equal("ann", Assert.Single(app.Network.Config.Friends));
        Assert.Equal("#cats", Assert.Single(app.Network.Config.Channels).Name);
    });

    [Fact]
    public void The_first_server_keeps_its_own_address_and_ip_version() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig
        {
            Name = "Net",
            Host = "one.test",
            Nick = "me",
            ServerOptions = "-4 -host 192.0.2.1",
            OtherServers = ["two.test 7000 -6 -host 2001:db8::1"],
        });
        var answers = new Answers();
        answers.Next.Enqueue(pages =>
        {
            var kind = Find<ChoiceField>(pages, "First server's IP version");
            var local = Find<TextField>(pages, "First server's local address");
            Assert.Equal(((int)AddressKind.IPv4, "192.0.2.1"), (kind.Value, local.Value));
            local.Value = "192.0.2.10";
            Press(pages, "Make it the first");
            Assert.Equal(((int)AddressKind.IPv6, "2001:db8::1"), (kind.Value, local.Value));
            kind.Value = (int)AddressKind.Any;
            local.Value = "not an address";
            Assert.Same(local, pages.Check()?.Field);
            local.Value = "";
            return true;
        });
        await NetworkPages.EditAsync(answers, app.App, app.Network).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var servers = app.Network.Config.Servers;
        Assert.Equal("two.test", servers[0].Host);
        Assert.Equal("", servers[0].Options);
        Assert.Equal("-4 -host 192.0.2.10", servers[1].Options);
    });

    [Fact]
    public void Spoken_levels_can_be_changed_for_one_network() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.SpokenLevels = Levels.Parts;
        var answers = new Answers();
        answers.Next.Enqueue(pages =>
        {
            var levels = Find<TextField>(pages, "Spoken levels");
            Assert.Equal(LevelText.Write(Levels.Parts), levels.Value);
            levels.Value = "JOINS";
            return true;
        });
        await NetworkPages.EditAsync(answers, app.App, app.Network).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal((Levels.Joins, Levels.Parts), (app.Network.Config.AlsoSpoken, app.Network.Config.Unspoken));
        Assert.Equal(Levels.Parts, app.App.Preferences.SpokenLevels);
    });

    [Fact]
    public void Swapping_servers_checks_the_local_address_first() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "one.test", Nick = "me", OtherServers = ["two.test 7000"] });
        var answers = new Answers();
        answers.Next.Enqueue(pages =>
        {
            var local = Find<TextField>(pages, "First server's local address");
            local.Value = "not an address";
            Field? focus = null;
            pages.Going += field => focus = field;
            Press(pages, "Make it the first");
            Assert.Equal("one.test", Find<TextField>(pages, "Server address").Value);
            Assert.Equal("not an address", local.Value);
            Assert.Same(local, focus);
            Assert.StartsWith("two.test", Assert.Single(Find<ListField>(pages, "Other servers").Rows), StringComparison.Ordinal);
            return false;
        });
        await NetworkPages.EditAsync(answers, app.App, app.Network).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    });

    [Fact]
    public void The_same_server_twice_is_refused_and_the_one_there_is_chosen() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "irc.example.org", Nick = "me", OtherServers = ["irc2.example.org 6697", "irc3.example.org"] });
        var (network, answers) = (app.Network, new Answers());
        var password = NetworkEdits.PasswordName(network.Config, network.Config.Servers[2]);
        app.Secrets.Keep(password, "three");
        answers.Next.Enqueue(pages =>
        {
            var list = Find<ListField>(pages, "Other servers, tried in turn when that one can't be reached");
            foreach (var (typed, port, wrong) in new[]
            {
                ("IRC3.example.org", "6697", "IRC3.example.org is in the list already with that port. Cancel, and edit that one"),
                ("irc3.example.org:+6697", "7000", "irc3.example.org is in the list already with that port. Cancel, and edit that one"),
                ("irc.example.org", "6697", "irc.example.org with that port is the first server already. It is in the fields above the list"),
                ("irc3.example.org", "7000", null),
            })
            {
                answers.Next.Enqueue(asked =>
                {
                    (Find<TextField>(asked, "Server address").Value, Find<TextField>(asked, "Port").Value) = (typed, port);
                    Assert.Equal(wrong, asked.Check()?.Text);
                    return false;
                });
                list.Selected = 0;
                Press(pages, "Add server…");
                Assert.Equal(2, list.Rows.Count);
                Assert.Equal(wrong?.Contains("list already", StringComparison.Ordinal) == true ? 1 : 0, list.Selected);
            }

            // One that is only edited is itself.
            answers.Next.Enqueue(_ => true);
            list.Selected = 1;
            Press(pages, "Edit server…");

            // The first one, in the fields above.
            Find<TextField>(pages, "Server address").Value = "irc3.example.org";
            Assert.StartsWith("irc3.example.org is among the other servers", pages.Check()?.Text, StringComparison.Ordinal);
            Find<TextField>(pages, "Server address").Value = "irc.example.org";
            return true;
        });
        await NetworkPages.EditAsync(answers, app.App, network);
        Assert.Equal("three", app.Secrets.Find(password));
        Assert.Equal(3, network.Config.Servers.Length);
    });

    /// <summary>Adding one that was there took its key and commands away.</summary>
    [Theory]
    [InlineData("#CATS[")]
    [InlineData("#cats{")]
    public void A_channel_that_is_in_the_list_is_refused_and_chosen(string typed) => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "irc.example.org", Nick = "me", Channels = [new() { Name = "#dogs" }, new() { Name = "#cats[", HasKey = true }] });
        var (id, answers) = (app.Network.Config.Id, new Answers());
        app.Secrets.Keep(Secrets.ChannelKey(id, "#cats["), "secret");
        app.Secrets.Keep(Secrets.ChannelCommand(id, "#cats["), "/topic");
        answers.Next.Enqueue(pages =>
        {
            var list = Find<ListField>(pages, "Channels");
            foreach (var button in new[] { "Add…", "Edit…" })
            {
                answers.Next.Enqueue(asked =>
                {
                    Find<TextField>(asked, "Channel").Value = typed;
                    Assert.Equal("#cats[ is in the list already. Cancel, and edit that one", asked.Check()?.Text);
                    return false;
                });
                list.Selected = 0;
                Press(pages, button);
                Assert.Equal(1, list.Selected);
            }

            // The same one can be written another way, which keeps what it has.
            answers.Next.Enqueue(asked =>
            {
                Find<TextField>(asked, "Channel").Value = typed;
                return true;
            });
            Press(pages, "Edit…");
            Assert.Equal(["#dogs", typed + ", with a key, with commands"], list.Rows);
            return true;
        });
        await NetworkPages.EditAsync(answers, app.App, app.Network);
        Assert.Equal(["#dogs", typed], app.Network.Config.Channels.Select(c => c.Name));
        Assert.Equal(("secret", "/topic"), (app.Secrets.Find(Secrets.ChannelKey(id, typed)), app.Secrets.Find(Secrets.ChannelCommand(id, typed))));
    });

    [Fact]
    public void A_channel_that_is_only_kept_open_keeps_its_key_when_it_is_added() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "irc.example.org", Nick = "me", Channels = [new() { Name = "#cats", HasKey = true, IsLeft = true, Bots = "bot" }] });
        var (id, answers) = (app.Network.Config.Id, new Answers());
        app.Secrets.Keep(Secrets.ChannelKey(id, "#cats"), "secret");
        app.Secrets.Keep(Secrets.ChannelCommand(id, "#cats"), "/topic");
        answers.Next.Enqueue(pages =>
        {
            var list = Find<ListField>(pages, "Channels");
            Assert.Empty(list.Rows);
            answers.Next.Enqueue(asked =>
            {
                Find<TextField>(asked, "Channel").Value = "#cats";
                return true;
            });
            Press(pages, "Add…");
            Assert.Equal(["#cats, with a key, with commands"], list.Rows);
            return true;
        });
        await NetworkPages.EditAsync(answers, app.App, app.Network);
        var its = Assert.Single(app.Network.Config.Channels);
        Assert.Equal((false, true, "bot"), (its.IsLeft, its.HasKey, its.Bots));
        Assert.Equal(("secret", "/topic"), (app.Secrets.Find(Secrets.ChannelKey(id, "#cats")), app.Secrets.Find(Secrets.ChannelCommand(id, "#cats"))));
    });

    [Fact]
    public void Ignoring_someone_once_more_asks_before_the_entry_there_is_replaced() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var answers = new Answers();
        app.Network.SetIgnored("ann", isIgnored: true, "JOINS");
        PeoplePages.Open(answers, app.Network);
        var pages = answers.Opened[^1];
        foreach (var isAgreed in new[] { false, true })
        {
            answers.Next.Enqueue(asked =>
            {
                Find<TextField>(asked, "Nick or mask").Value = "Ann";
                return true;
            });
            answers.Agrees.Enqueue(isAgreed);
            Press(pages, "Add…");
            Assert.StartsWith("There is an entry for this already:\n\nann, JOINS", answers.Asked[^1], StringComparison.Ordinal);
            Assert.Equal(isAgreed ? "Ann" : "ann", Assert.Single(app.Network.IgnoredEntries).Mask);
        }
    });

    [Fact]
    public void A_channel_can_be_kept_without_joining_it_and_has_commands_for_a_bot() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "irc.example.org", Nick = "me", Channels = [new() { Name = "#cats" }, new() { Name = "#dogs" }] });
        var (network, answers) = (app.Network, new Answers());
        answers.Next.Enqueue(pages =>
        {
            var list = Find<ListField>(pages, "Channels");
            list.Selected = 0;
            answers.Next.Enqueue(asked =>
            {
                Find<TextField>(asked, "Key (optional)").Value = "secret";
                Find<CheckField>(asked, "Join when connecting").Value = false;
                Find<TextField>(asked, "Commands to run after joining, with ; between them").Value = "msg $0 op PASSWORD";
                Find<TextField>(asked, "Only when one of these bots is there, nicks or masks (blank for always, @ in front for an op)").Value = "bot";
                return true;
            });
            Press(pages, "Edit…");
            Assert.Equal(["#cats, with a key, with commands, not joined when connecting", "#dogs"], list.Rows);
            return true;
        });
        await NetworkPages.EditAsync(answers, app.App, network);
        var c = network.Config;
        Assert.Equal([("#cats", true, "bot"), ("#dogs", false, "")], c.Channels.Select(one => (one.Name, one.HasKey, one.Bots)));
        Assert.Equal((false, true), (NetworkEdits.JoinsOnConnect(c, "#cats"), NetworkEdits.JoinsOnConnect(c, "#dogs")));
        Assert.Equal("secret", app.Secrets.Find(Secrets.ChannelKey(c.Id, "#cats")));
        Assert.Contains("PASSWORD", app.Secrets.Find(Secrets.ChannelCommand(c.Id, "#cats")), StringComparison.Ordinal);
        Assert.DoesNotContain("PASSWORD", Text(app.App.Settings), StringComparison.Ordinal);
    });

    [Fact]
    public void A_network_needs_an_address_and_keeps_its_passwords_apart() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var answers = new Answers();
        answers.Next.Enqueue(pages =>
        {
            Find<TextField>(pages, "Nick").Value = "ann";
            Assert.Same(Find<TextField>(pages, "Server address"), pages.Check()?.Field);
            Find<TextField>(pages, "Server address").Value = "irc.example.org";
            Assert.False(Find<TextField>(pages, "Password").IsShown);
            Find<ChoiceField>(pages, "Login method").Value = 1;
            Assert.True(Find<TextField>(pages, "Password").IsShown);
            Assert.NotNull(pages.Check());
            Find<TextField>(pages, "Password").Value = " not trimmed ";
            return true;
        });
        var added = await NetworkPages.AddAsync(answers, app.App);
        Assert.Equal("irc.example.org", added?.Config.Host);
        Assert.Equal(" not trimmed ", app.Secrets.Find(Secrets.Account(added!.Config.Id)));
        Assert.DoesNotContain("trimmed", Text(app.App.Settings), StringComparison.Ordinal);
    });

    [Fact]
    public void Removing_a_network_asks_only_about_what_it_has() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "work_chat", Host = "irc.example.org", Nick = "me" });
        var answers = new Answers();
        var title = app.Network.Title;

        // Nothing is saved, so it is just yes or no.
        Assert.Null(await NetworkPages.AgreesToRemoveAsync(answers, app.App, app.Network));
        answers.Agrees.Enqueue(true);
        Assert.False(await NetworkPages.AgreesToRemoveAsync(answers, app.App, app.Network));
        Assert.Equal([$"Remove {title}?", $"Remove {title}?"], answers.Asked);

        // With history, that can go too.
        app.App.History.Add(app.Network.Config.Id, "bob", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "bob", "hi"));
        answers.Next.Enqueue(pages =>
        {
            // An underscore is a letter of the name, and not the one to press.
            Assert.Contains(FieldsOf(pages), f => Field.Plain(f.Label).StartsWith($"Remove {title}?", StringComparison.Ordinal));
            Assert.Contains(FieldsOf(pages), f => f.Label.Contains("history", StringComparison.Ordinal));
            return true;
        });
        Assert.False(await NetworkPages.AgreesToRemoveAsync(answers, app.App, app.Network));
    });

    private static async Task<Pages> BouncerAsync(TestApp app, ScriptedServer server, Answers answers, string mode)
    {
        _ = app.Network.ConnectAsync();
        await server.Accept("batch labeled-response soju.im/bouncer-networks soju.im/bouncer-networks-notify");
        await app.Until(() => app.Network.IsConnected, "connected");
        (app.Network.Config.Bouncer, app.Network.Config.BouncerNetwork) = (BouncerKind.Soju, "Net");
        var details = System.Collections.Immutable.ImmutableSortedDictionary<string, string>.Empty
            .Add("name", "Net").Add("host", "one.test").Add("state", "connected").Add("tls", mode);
        app.Network.Handle(new BouncerNetworkEvent(new BouncerNetwork("7", details), IsRemoved: false));
        BouncerPages.Open(answers, app.Network);
        await server.Expect("PING applecat-networks");
        await server.Send(":s PONG s applecat-networks");
        return Assert.Single(answers.Opened);
    }

    [Theory]
    [InlineData("0", "6667", false)]
    [InlineData("1", "6697", false)]
    [InlineData("0", "6667", true)]
    public void Changing_the_bouncer_nick_leaves_an_unset_port_alone(string mode, string shown, bool changes) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config()) { Server = server };
        var answers = new Answers();
        var pages = await BouncerAsync(app, server, answers, mode);
        answers.Next.Enqueue(asking =>
        {
            var port = Find<TextField>(asking, "Port");
            Assert.Equal(shown, port.Value);
            if (changes)
            {
                port.Value = "7000";
            }

            Find<TextField>(asking, "Nick").Value = "ann";
            return true;
        });
        var change = Button(pages, "Edit…").Run();
        if (change.IsCompleted)
        {
            await change;
        }

        var sent = await server.Expect("BOUNCER CHANGENETWORK 7 ");
        await server.Send(":s BOUNCER CHANGENETWORK 7");
        await change.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Contains("nickname=ann", sent, StringComparison.Ordinal);
        Assert.Equal(changes, sent.Contains("port=", StringComparison.Ordinal));
        if (changes)
        {
            Assert.Contains("port=7000", sent, StringComparison.Ordinal);
        }

        pages.OnClosed();
    });

    [Fact]
    public void A_semicolon_on_one_line_for_a_bouncer_stays_in_that_command() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config()) { Server = server };
        var answers = new Answers();
        var pages = await BouncerAsync(app, server, answers, "1");
        answers.Next.Enqueue(asking =>
        {
            Find<TextField>(asking, "Commands, one per line").Value = "/msg bot hello; there\n/msg me ready";
            return true;
        });
        var list = Find<ListField>(pages, "Networks");
        list.Menu!().Single(m => Field.Plain(m.Title) == "Commands on connect…").Run!();
        var sent = await server.Expect("PRIVMSG BouncerServ :network update ");
        await server.Expect("PING applecat-networks");
        await server.Send(":s PONG s applecat-networks");
        Assert.Equal("PRIVMSG BouncerServ :network update \"Net\" -connect-command \"PRIVMSG bot :hello; there\" -connect-command \"PRIVMSG me :ready\"", sent);
        pages.OnClosed();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Removing_a_network_tells_if_its_history_stayed(bool fails) => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-remove-");
        try
        {
            var path = Path.Combine(folder.FullName, "history.db");
            await using var app = new TestApp(history: new HistoryStore(path));
            var id = app.Network.Config.Id;
            app.App.History.Add(id, "bob", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "bob", "hello"));
            Assert.Single(await app.App.KeptAsync());
            if (fails)
            {
                using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False");
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "CREATE TRIGGER full BEFORE DELETE ON lines BEGIN SELECT RAISE(ABORT, 'full'); END";
                command.ExecuteNonQuery();
            }

            var answers = new Answers();
            var removing = Task.CompletedTask;
            answers.Next.Enqueue(pages =>
            {
                answers.Next.Enqueue(ask =>
                {
                    Find<CheckField>(ask, "Also delete its history").Value = true;
                    return true;
                });
                removing = Button(pages, "Remove…").Run();
                return false;
            });
            Assert.Null(await NetworkPages.ChooseAsync(answers, app.App));
            await removing.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.DoesNotContain(app.App.Networks, n => n.Config.Id == id);
            if (fails)
            {
                var answer = Assert.Single(answers.Said);
                Assert.StartsWith("Removed Net. Its history couldn't be deleted", answer, StringComparison.Ordinal);
                Assert.Contains("full", answer, StringComparison.Ordinal);
                Assert.Contains("/deletehistory", answer, StringComparison.Ordinal);
            }
            else
            {
                Assert.Empty(await app.App.KeptAsync());
                Assert.Contains("Removed Net and its history", answers.Said);
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    [Fact]
    public void A_removed_network_goes_from_the_list_too() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var answers = new Answers();
        ListField? list = null;
        var removing = Task.CompletedTask;
        answers.Next.Enqueue(pages =>
        {
            list = Find<ListField>(pages, "Networks");
            Assert.StartsWith("Net, not connected", list.Rows[0], StringComparison.Ordinal);
            answers.Agrees.Enqueue(true);
            removing = Button(pages, "Remove…").Run();
            return false;
        });
        Assert.Null(await NetworkPages.ChooseAsync(answers, app.App));
        await removing;
        Assert.DoesNotContain(list!.Rows, r => r.StartsWith("Net,", StringComparison.Ordinal));
    });

    [Theory]
    [InlineData("Settings")]
    [InlineData("Network")]
    [InlineData("Buffer")]
    public void How_to_speak_formatting_is_chosen_for_each_place(string where) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var answers = new Answers();
        var chat = app.Network.OpenChat("ann");
        static bool Choose(Pages pages)
        {
            var field = Find<ChoiceField>(pages, "Say formatting");
            Assert.Equal(["Off", "Struck out only", "All"], field.Choices);
            Assert.Equal((int)SpeechFormatting.StruckOut, field.Value);
            field.Value = (int)SpeechFormatting.All;
            return true;
        }

        if (where == "Settings")
        {
            var pages = SettingsPages.Make(new(app.App, []), answers);
            Choose(pages);
            pages.Accept();
        }
        else if (where == "Network")
        {
            answers.Next.Enqueue(Choose);
            await NetworkPages.EditAsync(answers, app.App, app.Network);
        }
        else
        {
            answers.Next.Enqueue(Choose);
            await ConversationPages.ShowAsync(answers, chat);
        }

        Assert.Equal(where == "Settings" ? SpeechFormatting.All : SpeechFormatting.StruckOut, app.App.Preferences.SpokenFormatting);
        Assert.Equal(where == "Buffer" ? SpeechFormatting.StruckOut : SpeechFormatting.All, app.Network.Preferences.SpokenFormatting);
        Assert.Equal(SpeechFormatting.All, chat.SpokenFormatting);
    });

    [Fact]
    public void A_conversation_that_is_only_looked_at_stays_the_same() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var chat = app.Network.OpenChat("ann");
        var before = Text(app.App.Settings);
        var answers = new Answers();
        answers.Next.Enqueue(_ => true);
        await ConversationPages.ShowAsync(answers, chat);
        Assert.Equal(before, Text(app.App.Settings));
        answers.Next.Enqueue(pages =>
        {
            Find<ChoiceField>(pages, "Speech").Value = (int)SpokenHere.Nothing;
            return true;
        });
        await ConversationPages.ShowAsync(answers, chat);
        Assert.False(chat.Speaks);
        Assert.Equal(SpokenHere.Nothing, chat.Speech);
    });

    [Theory]
    [InlineData("ctrl + shift + a", "Ctrl+Shift+A")]
    [InlineData("Ctrl++", "Ctrl+Plus")]
    [InlineData("alt+;", "Alt+Semicolon")]
    [InlineData("F9", "F9")]
    [InlineData("Ctrl+PageUp", "Ctrl+Page up")]
    [InlineData("Ctrl+Cat", null)]
    [InlineData("F25", null)]
    [InlineData("", null)]
    public void Keys_are_read_as_they_are_written(string text, string? expected)
    {
        Assert.Equal(expected, KeyChord.Parse(text)?.ToString());
        if (expected is not null)
        {
            Assert.Equal(KeyChord.Parse(text), KeyChord.Parse(expected));
        }
    }

    [Fact]
    public void Keys_have_their_numbers_and_some_are_reserved()
    {
        Assert.Equal(1, KeyChord.Parse("Alt+1")!.Value.ConversationNumber);
        Assert.Equal(0, KeyChord.Parse("Alt+Q")!.Value.ConversationNumber);
        Assert.Equal(0, KeyChord.Parse("Alt+;")!.Value.ConversationNumber);

        // The usual ones for these are others on a Mac.
        var before = KeyStyle.Numbers;
        KeyStyle.Numbers = before with { More = NumberKeys.AltShift };
        Assert.Equal(11, KeyChord.Parse("Alt+Shift+1")!.Value.ConversationNumber);
        Assert.Equal(20, KeyChord.Parse("Alt+Shift+0")!.Value.ConversationNumber);
        KeyStyle.Numbers = before;
        Assert.Equal(10, KeyChord.Parse("Ctrl+0")!.Value.MessageNumber);
        Assert.False(KeyChord.Parse("Ctrl+C")!.Value.IsUsable);
        Assert.False(KeyChord.Parse("A")!.Value.IsUsable);
        Assert.False(KeyChord.Parse("Ctrl+Alt+A")!.Value.IsUsable);
        Assert.True(KeyChord.Parse("F9")!.Value.IsUsable);
    }

    [Theory]
    [InlineData(4, -1, "", "", '\u0003', "04", "Red")]
    [InlineData(4, 1, "", "", '\u0003', "04,01", "Red on black")]
    [InlineData(4, -1, "orange", "", '\u0004', "FFA500", "orange")]
    [InlineData(4, 1, "#FF8800", "#000010", '\u0004', "FF8800,000010", "#FF8800 on #000010")]
    public void A_color_to_write_with_has_its_code(int text, int back, string exactText, string exactBack, char code, string value, string said) =>
        Assert.Equal((code, value, said), ColorPages.Compose(text, back, exactText, exactBack));

    [Fact]
    public void Any_color_can_be_changed_and_reset() => OneThread.Run(async () =>
    {
        var answers = new Answers();
        var preferences = new Preferences { ColorTheme = ColorThemes.Own[0], Colors = { ["link"] = "#112233" } };
        Pages? asked = null;
        answers.Next.Enqueue(p =>
        {
            asked = p;
            var list = Find<ListField>(p, "Colors");
            Assert.Equal(ChatColors.Every.Length, list.Rows.Count);
            var name = Find<TextField>(p, "Color name");
            list.Selected = ChatColors.Every.ToList().FindIndex(c => c.Name == "link");
            Assert.Equal("#112233", name.Value);
            _ = Button(p, "Reset to default").Run();
            Assert.EndsWith("from the color theme", list.Rows[list.Selected], StringComparison.Ordinal);
            Find<ChoiceField>(p, "Show").Value = 3;
            Assert.Equal(16, list.Rows.Count);
            list.Selected = 4;
            name.Value = "nothing";
            Assert.NotNull(p.WhyNot!());
            Assert.Equal("nothing", name.Value);
            name.Value = "orange";
            Assert.Null(p.WhyNot());
            return true;
        });
        var changed = await ColorPages.ChangeAsync(answers, preferences, isSystemDark: false);
        Assert.Equal(new Dictionary<string, string> { ["irc4"] = "#FFA500" }, changed!.Colors);

        // Only what comes back is new.
        Assert.Equal("#112233", preferences.Colors["link"]);
        Assert.Null(await ColorPages.ChangeAsync(answers, preferences, isSystemDark: false));
    });

    [Fact]
    public void An_emoji_is_found_by_its_name() => OneThread.Run(async () =>
    {
        var answers = new Answers();
        answers.Next.Enqueue(p =>
        {
            Find<TextField>(p, "Find").Value = "no such thing";
            Assert.NotNull(p.WhyNot!());
            Find<TextField>(p, "Find").Value = "wave";
            var list = Find<ListField>(p, "Emoji");
            list.Selected = list.Rows.ToList().FindIndex(r => r == "waving hand");
            return true;
        });
        Assert.Equal(SkinTones.Apply("\U0001F44B", SkinTone.Dark), await EmojiPages.AskAsync(answers, "Emoji", SkinTone.Dark));

        // The next time it is the first.
        answers.Next.Enqueue(p => Find<ListField>(p, "Emoji").Rows[0] == "waving hand");
        Assert.Equal("\U0001F44B", await EmojiPages.AskAsync(answers, "Emoji", SkinTone.None));
    });

    [Fact]
    public void A_color_is_made_lighter_and_said_with_its_contrast() => OneThread.Run(async () =>
    {
        var answers = new Answers();
        Preferences? saved = null;
        answers.Next.Enqueue(p =>
        {
            var list = Find<ListField>(p, "Colors");
            var about = Find<TextField>(p, "The selected color, in words");
            Assert.True(about.IsReadOnly);
            Assert.Contains(ColorWords.Contrast(WindowColors.Of(new(), false).Text, WindowColors.Of(new(), false).Back), about.Value, StringComparison.Ordinal);
            list.Selected = ChatColors.Every.ToList().FindIndex(c => c.Name == "link");
            var name = Find<TextField>(p, "Color name");
            name.Value = "#000080";
            Assert.EndsWith("dark blue", list.Rows[list.Selected], StringComparison.Ordinal);
            _ = Button(p, "Lighter").Run();
            Assert.Equal("#1F1F8F", name.Value);
            _ = Button(p, "Darker").Run();
            Assert.Equal("#1B1B7E", name.Value);
            Assert.Equal(2, answers.Said.Count(t => t.EndsWith(name.Value, StringComparison.Ordinal) || t.EndsWith("#1F1F8F", StringComparison.Ordinal)));
            name.Value = "#FFFF00";
            Assert.Contains("too little to read", about.Value, StringComparison.Ordinal);

            // What isn't a color yet can't be kept as a theme.
            name.Value = "nothing";
            _ = Button(p, "Save as a theme…").Run();
            Assert.Null(saved);
            Find<TextField>(p, "Color name").Value = "#1B1B7E";
            _ = Button(p, "Save as a theme…").Run();
            return true;
        });
        var changed = await ColorPages.ChangeAsync(answers, new(), isSystemDark: false, save: (_, its) =>
        {
            saved = its;
            return Task.CompletedTask;
        });
        Assert.Equal("#1B1B7E", saved!.Colors["link"]);
        Assert.Equal("#1B1B7E", changed!.Colors["link"]);
    });

    [Fact]
    public void Color_themes_are_saved_changed_used_and_removed() => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-tests-");
        await using var app = new TestApp(folder: folder.FullName);
        app.App.Preferences.Colors["accent"] = "#FF8800";
        var answers = new Answers();
        var pages = SettingsPages.Make(new(app.App, []), answers);
        var used = Find<ChoiceField>(pages, "Color theme");
        Assert.StartsWith("None", used.Choices[0], StringComparison.Ordinal);
        used.Value = 1;
        answers.Next.Enqueue(p =>
        {
            // Those that come with AppleCat stay as they are.
            var list = Find<ListField>(p, "Color themes");
            var words = Find<TextField>(p, "What it looks like");
            Assert.EndsWith(", in use", list.Rows[list.Selected], StringComparison.Ordinal);
            Assert.False(Button(p, "Remove").CanRun!());
            var before = words.Value;
            list.Selected = (list.Selected + 1) % list.Rows.Count;
            Assert.NotEqual(before, words.Value);
            Name("Mine");
            _ = Button(p, "Save current colors as…").Run();
            Assert.StartsWith("Mine", list.Rows[list.Selected], StringComparison.Ordinal);
            Assert.True(Button(p, "Remove").CanRun!());

            // One of the user's own is changed where it is.
            answers.Next.Enqueue(colors =>
            {
                Assert.Equal("Colors of Mine", colors.Title);
                Find<ListField>(colors, "Colors").Selected = ChatColors.Every.ToList().FindIndex(c => c.Name == "link");
                Find<TextField>(colors, "Color name").Value = "#112233";
                return true;
            });
            _ = Button(p, "Change colors…").Run();
            _ = Button(p, "Use").Run();
            return false;
        });
        await Button(pages, "Manage color themes…").Run();
        var mine = ColorThemes.Find(folder.FullName, "Mine")!;
        Assert.Equal("#FF8800", mine.Colors["accent"]);
        Assert.Equal("#FAF4E8", mine.Colors["background"]);
        Assert.Equal("#112233", mine.Colors["link"]);

        // It is chosen with OK, and there at once.
        Assert.Equal("Mine", used.Choices[used.Value]);
        Assert.Null(app.App.Preferences.ColorTheme);
        Assert.Null(pages.Check());
        pages.Accept();
        Assert.Equal("Mine", app.App.Preferences.ColorTheme!.Name);
        Assert.Equal("#FF8800", app.App.Preferences.Colors["accent"]);

        // One that comes with AppleCat gives a new one.
        answers.Agrees.Enqueue(true);
        answers.Next.Enqueue(p =>
        {
            var list = Find<ListField>(p, "Color themes");
            _ = Button(p, "Remove").Run();
            Assert.DoesNotContain(list.Rows, r => r.StartsWith("Mine", StringComparison.Ordinal));
            list.Selected = 0;
            answers.Next.Enqueue(_ => true);
            Name("Mine too");
            _ = Button(p, "Change colors…").Run();
            Assert.StartsWith("Mine too", list.Rows[list.Selected], StringComparison.Ordinal);
            return false;
        });
        await Button(pages, "Manage color themes…").Run();
        Assert.Null(ColorThemes.Find(folder.FullName, "Mine"));
        Assert.NotNull(ColorThemes.Find(folder.FullName, "Mine too"));
        Assert.Equal(0, used.Value);
        folder.Delete(recursive: true);

        void Name(string name) => answers.Next.Enqueue(p =>
        {
            Find<TextField>(p, "Name").Value = name;
            return true;
        });
    });

    [Fact]
    public void Day_and_night_can_have_color_themes_of_their_own() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var p = app.App.Preferences;
        var pages = SettingsPages.Make(new(app.App, []), new Answers());
        var (one, both) = (Find<ChoiceField>(pages, "Color theme"), Find<CheckField>(pages, "One color theme for day"));
        var (day, night) = (Find<ChoiceField>(pages, "Color theme for day"), Find<ChoiceField>(pages, "Color theme for night"));
        var words = Find<TextField>(pages, "What it looks like");
        Assert.False(both.Value);
        Assert.False(day.IsShown);
        var usual = words.Value;
        Assert.Equal(ColorThemeExample.Words(p, app.App.IsSystemDark), usual);
        one.Value = 3;
        both.Value = true;
        Assert.True(day.IsShown && night.IsShown && !one.IsShown);
        Assert.Equal((3, 3), (day.Value, night.Value));

        // The example shows the one for now.
        var third = words.Value;
        (app.App.IsSystemDark ? day : night).Value = 1;
        Assert.Equal(third, words.Value);
        (app.App.IsSystemDark ? night : day).Value = 2;
        Assert.NotEqual(third, words.Value);
        Assert.Null(pages.Check());
        pages.Accept();
        var (now, other) = (ColorThemes.List(app.App.DataFolder)[1].Name, ColorThemes.List(app.App.DataFolder)[0].Name);
        Assert.Equal(app.App.IsSystemDark ? (other, now) : (now, other), (p.DayColorTheme, p.NightColorTheme));
        Assert.Equal(now, p.ColorTheme!.Name);

        // And back to one for both.
        pages = SettingsPages.Make(new(app.App, []), new Answers());
        Find<CheckField>(pages, "One color theme for day").Value = false;
        pages.Accept();
        Assert.False(ColorThemes.HasDayAndNight(p));
        Assert.Equal(now, p.ColorTheme!.Name);
    });

    [Fact]
    public void The_accent_color_is_chosen_from_a_list() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var p = app.App.Preferences;
        var before = Accents.System;
        try
        {
            // Nothing to follow is nothing to choose.
            Accents.System = null;
            Assert.DoesNotContain("Same as the system", Find<ChoiceField>(SettingsPages.Make(new(app.App, []), new Answers()), "Accent color").Choices);
            Accents.System = Rgb.From(0x336699);
            Assert.Equal("system", Choose("Same as the system"));
            Assert.Equal("theme", Choose("That of the color theme"));
            Assert.Equal(Accents.All[2].Name, Choose(char.ToUpperInvariant(Accents.All[2].Name[0]) + Accents.All[2].Name[1..]));

            var pages = SettingsPages.Make(new(app.App, []), new Answers());
            var (accent, typed) = (Find<ChoiceField>(pages, "Accent color"), Find<TextField>(pages, "Accent color name"));
            Assert.False(typed.IsShown);
            accent.Value = accent.Choices.Count - 1;
            Assert.True(typed.IsShown);
            Assert.NotEmpty(typed.Value);
            typed.Value = "nothing";
            Assert.NotNull(pages.Check());
            typed.Value = "#123456";
            Assert.Null(pages.Check());
            pages.Accept();
            Assert.Equal("#123456", Accents.Read(p));
            pages = SettingsPages.Make(new(app.App, []), new Answers());
            Assert.Equal("#123456", Find<TextField>(pages, "Accent color name").Value);
        }
        finally
        {
            Accents.System = before;
        }

        string Choose(string label)
        {
            var pages = SettingsPages.Make(new(app.App, []), new Answers());
            var accent = Find<ChoiceField>(pages, "Accent color");
            accent.Value = accent.Choices.ToList().IndexOf(label);
            pages.Accept();
            return Accents.Read(p);
        }
    });

    [Fact]
    public void A_nick_gets_a_color_of_its_own() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var answers = new Answers();
        answers.Next.Enqueue(p =>
        {
            Assert.Equal("Color of ann", p.Title);
            var color = Find<TextField>(p, "Color name");
            Assert.Contains("blank for automatic", color.Name, StringComparison.Ordinal);
            color.Value = "nothing";
            Assert.NotNull(p.Check());
            color.Value = "purple";
            return true;
        });
        await NickColorPages.AskAsync(answers, app.Network, "ann");
        Assert.Equal("ann: purple", answers.Said[^1]);
        Assert.NotNull(app.Network.ColorOf("ann"));

        // It is in the window with the ignored, and changed and removed there.
        PeoplePages.Open(answers, app.Network);
        var pages = answers.Opened[^1];
        var kinds = Find<ChoiceField>(pages, "List");
        kinds.Value = kinds.Choices.ToList().IndexOf("Nick colors");
        var list = Find<ListField>(pages, "Entries");
        Assert.StartsWith("ann", Assert.Single(list.Rows), StringComparison.Ordinal);
        answers.Next.Enqueue(p =>
        {
            Find<TextField>(p, "Nick").Value = "bob";
            Assert.NotNull(p.Check());
            var color = Find<TextField>(p, "Color name");
            Assert.DoesNotContain("blank", color.Name, StringComparison.Ordinal);
            color.Value = "#336699";
            return true;
        });
        await Button(pages, "Add…").Run();
        Assert.Equal(2, list.Rows.Count);
        Assert.StartsWith("bob", list.Rows[list.Selected], StringComparison.Ordinal);
        answers.Next.Enqueue(p =>
        {
            _ = Button(p, "Automatic").Run();
            return true;
        });
        await Button(pages, "Change…").Run();
        Assert.Null(app.Network.ColorOf("bob"));
        list.Selected = 0;
        await Button(pages, "Remove").Run();
        Assert.Null(app.Network.ColorOf("ann"));
        Assert.Empty(app.Network.Config.NickColors);
    });

    [Fact]
    public void Colors_in_lists_can_be_read_on_every_row() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var network = app.Network;
        Rgb[] tried = [Rgb.Black, Rgb.White, Rgb.From(0xFFFF00), Rgb.From(0x000080), Rgb.From(0x808080), Rgb.From(0xFF0000)];
        Rgb[] more = [Rgb.From(0xDCDCDC), Rgb.From(0xECECEC)];
        foreach (var theme in ColorThemes.Own.Prepend(null))
        {
            foreach (var (isDark, isHigh) in new[] { (false, false), (true, false), (false, true), (true, true) })
            {
                var preferences = new Preferences { ColorTheme = theme, HasHighContrast = isHigh };
                var colors = WindowColors.Of(preferences, isDark);
                var rows = colors.IsDark ? new RowColors(preferences, colors) : new RowColors(preferences, colors, more);
                Rgb[] behind = colors.IsDark ? [colors.Back, colors.Selected] : [colors.Back, colors.Selected, .. more];
                foreach (var kind in Enum.GetValues<ActivityKind>())
                {
                    Check(rows.Of(kind), isHigh ? ReadableColors.Strong : ReadableColors.Enough);
                }

                foreach (var color in tried)
                {
                    network.SetNickColor("ann", ChatColors.Write(color));
                    Check(rows.OfNick(network, "ann"), isHigh ? ReadableColors.Strong : ReadableColors.Enough);
                    network.Config.Color = ChatColors.Write(color);
                    Check(rows.MarkOf(network.Server), ReadableColors.Mark);
                }

                void Check(Rgb? color, double least) => Assert.All(behind, b => Assert.True(color is not { } its || ReadableColors.Contrast(b, its) >= least, $"{theme?.Name}, dark {isDark}, high {isHigh}: {color} on {b}"));
            }
        }

        Assert.Null(new RowColors(new() { ColorsActivity = false }, WindowColors.Of(new(), false)).Of(ActivityKind.Mention));
        Assert.Null(new RowColors(new(), WindowColors.Of(new(), false)).OfNick(network, "nobody"));
        network.Config.Color = "";
        Assert.Null(new RowColors(new(), WindowColors.Of(new(), false)).MarkOf(network.Server));
    });

    [Fact]
    public void The_long_pages_and_the_test_and_reset_buttons_have_letters() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var pages = SettingsPages.Make(new(app.App, []), new Answers(), reset: _ => { });
        var fields = pages.All.SelectMany(x => x.Tabs).SelectMany(t => t.Fields);
        string[] expected =
        [
            "Lag in the status", "Space before nicks", "Longest line", "Emoji in color", "Larger emoji", "Mark the words",
            "Marks beside", "Buttons on the message", "Leave out the signs", "Show a quit", "Name at most", "And so many who are back",
            "Send a test notification", "Reset settings",
        ];
        var labels = fields.SelectMany(f => f is ButtonsField b ? b.Buttons.Select(x => x.Label) : [f.Label]).Concat(pages.Extras.Select(b => b.Label)).ToList();
        var missing = expected.Where(e => !labels.Exists(l => Field.Plain(l).StartsWith(e, StringComparison.Ordinal) && l.Contains('_', StringComparison.Ordinal)));
        Assert.Empty(missing);
        Assert.Contains(pages.Extras, e => e.Label == "Reset settings… (Alt+_1)");
        Assert.False(pages.Pressed!(new("1", KeyModifiers.Alt)));
        pages.OnClosed();
    });

    [Fact]
    public void No_two_things_in_a_form_have_the_same_access_key() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(checksForUpdates: true);
        static char? KeyOf(string label)
        {
            var at = label.Replace("__", "..", StringComparison.Ordinal).IndexOf('_', StringComparison.Ordinal);
            return at < 0 ? null : char.ToUpperInvariant(label[at + 1]);
        }

        var answers = new Answers();
        var host = new SettingsHost(app.App, []) { Attention = "Show the _dock", Waiting = "Count _on the icon" };
        List<Pages> all = [SettingsPages.Make(host, answers, reset: _ => { }), SettingsPages.FirstSteps(new(app.App, []), answers), ConversationPages.Make(answers, app.Network.Server)];
        answers.Next.Enqueue(p =>
        {
            all.Add(p);
            return false;
        });
        await NetworkPages.EditAsync(answers, app.App, app.Network);
        foreach (var show in new Func<Task>[]
        {
            () => ColorThemePages.ManageAsync(answers, app.App.DataFolder, new(), "", false),
            () => ColorPages.ChangeAsync(answers, new(), false, save: static (_, _) => Task.CompletedTask),
            () => NickColorPages.ChangeAsync(answers, app.Network, ""),
            () => NickColorPages.ChangeAsync(answers, app.Network, "ann"),
        })
        {
            answers.Next.Enqueue(p =>
            {
                all.Add(p);
                return false;
            });
            await show();
        }

        PeoplePages.Open(answers, app.Network);
        var chat = app.Network.OpenChat("ann");
        var channel = app.Network.Open("#cats", ConversationKind.Channel);
        var line = new ChatLine(app.App.Wording) { Kind = LineKind.Message, Sender = "ann", Text = "see https://example.org/cats", Time = DateTimeOffset.UtcNow };
        Assert.Null(app.App.Bookmarks.Add(chat, line, "later"));
        await BookmarkPages.ShowAsync(answers, app.App, _ => { });
        await FoundPages.ShowAsync(answers, app.App, chat, isLinks: true, _ => { }, _ => { });
        await FoundPages.ShowAsync(answers, app.App, chat, isLinks: false, _ => { }, _ => { });
        LayoutPages.Open(answers, app.App);
        FilePages.Open(answers, app.App);
        HistoryPages.Open(answers, app.App);
        RawPages.Open(answers, app.App);
        LaterPages.Open(answers, app.App);
        TimerPages.Open(answers, app.App, chat);
        MorePages.ShowDebugReport(answers, app.App);
        ChannelPages.Open(answers, channel);
        OperatorPages.Open(answers, chat);
        BouncerPages.Open(answers, app.Network, () => { });
        app.Network.Config.Bouncer = BouncerKind.Znc;
        BouncerPages.Open(answers, app.Network, () => { });
        all.AddRange(answers.Opened);
        all.Add(MorePages.CommandHelp(app.App));
        List<string> twice = [];
        foreach (var pages in all)
        {
            foreach (var (title, tabs) in pages.All)
            {
                foreach (var form in tabs)
                {
                    IEnumerable<Field> fields = [.. pages.Above?.Fields ?? [], .. form.Fields, .. pages.Below?.Fields ?? []];
                    var labels = fields.SelectMany(f => f is ButtonsField b ? b.Buttons.Select(x => x.Label) : [f.Label])
                        .Concat(pages.Extras.Select(e => e.Label)).Append(pages.IsReading ? "_Close" : pages.Ok);
                    twice.AddRange(labels.Where(l => KeyOf(l) is not null).GroupBy(KeyOf).Where(g => g.Count() > 1)
                        .Select(g => $"{pages.Title}, {title}, {form.Title}: {string.Join(" / ", g)}"));
                }
            }

            pages.OnClosed();
        }

        Assert.True(twice.Count == 0, string.Join("\n", twice));
    });
}

public sealed class LineComposerTests
{
    [Theory]
    [InlineData("so \u0002good\u0002", "so good")]
    [InlineData("/me is *very* glad", "is *very* glad")]
    [InlineData("nothing special", "")]
    [InlineData("/msg ann *hi*", "")]
    [InlineData("/", "")]
    [InlineData("", "")]
    public void Only_what_is_formatted_has_a_preview(string text, string expected) =>
        Assert.Equal(expected, string.Concat(new LineComposer(new() { ShowsEmphasis = true }, hasColors: true, Rgb.White).Preview(text).Select(p => p.Text)));

    [Fact]
    public void Each_layout_puts_the_nick_where_it_belongs()
    {
        static (string Time, string Head, string Text)[] In(MessageLayout layout)
        {
            var preferences = new Preferences { Layout = layout, NickMarks = NickMarks.Angle };
            var composer = new LineComposer(preferences, hasColors: false, Rgb.White);
            return [.. SampleLines.For(preferences).Where(l => l.Kind == LineKind.Message).Select(l => composer.Compose(l, Irc.Protocol.ServerRules.Default))
                .Select(c => (c.Time, string.Concat(c.Head.Select(p => p.Text)), string.Concat(c.Text.Select(p => p.Text))))];
        }

        Assert.All(In(MessageLayout.Line), l => Assert.True(l.Head.Length == 0 && l.Text.Contains('<', StringComparison.Ordinal)));
        Assert.All(In(MessageLayout.Columns), l => Assert.True(l.Head.Length > 0 && l.Text.Length > 0));
        Assert.All(In(MessageLayout.Custom), l => Assert.True(l.Time.Length == 0 && l.Head.Length == 0));
        Assert.Contains(In(MessageLayout.Grouped), l => l.Head.Length > 0);
    }

    [Fact]
    public void A_shape_comes_before_the_nick_and_strong_contrast_makes_nicks_stronger()
    {
        static Piece Nick(Preferences preferences, Rgb background)
        {
            var line = SampleLines.For(preferences).First(l => l is { Kind: LineKind.Message, IsOwn: false });
            var (_, _, text) = new LineComposer(preferences, hasColors: true, background).Compose(line, Irc.Protocol.ServerRules.Default);
            return text.First(p => p.Text.Contains(line.Sender, StringComparison.Ordinal));
        }

        var plain = Nick(new() { ColorsNicks = true }, Rgb.White);
        var strong = Nick(new() { ColorsNicks = true, ShowsNickShapes = true, HasHighContrast = true }, Rgb.White);
        Assert.Equal($"{ReadableColors.ShapeOf(plain.Text)} {plain.Text}", strong.Text);
        Assert.True(ReadableColors.Contrast(strong.Look.Front!.Value, Rgb.White) >= ReadableColors.Strong);
    }
}
