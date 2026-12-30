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

using System.Net;
using System.Security.Cryptography;
using System.Text;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Irc.Session;
using AppleCat.Mac;

namespace AppleCat.Tests;

/// <summary>Windows that go on working while they are open: lists that load, are searched and change.</summary>
public sealed class OpenWindowTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-windows-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>A window that stays until the test closes it, with the keyboard where the test says.</summary>
    private sealed class Held : Answers, IDialogs
    {
        private readonly TaskCompletionSource<bool> _answer = new();

        public Pages Pages { get; private set; } = null!;

        public Field? Focus { get; set; }

        Task<bool> IDialogs.ShowAsync(Func<IDialogs, Pages> make)
        {
            Pages = make(this);
            Pages.FindFocus = () => Focus;
            return _answer.Task;
        }

        public void End(bool isAgreed)
        {
            Pages.OnClosed();
            _answer.TrySetResult(isAgreed);
        }

        public T Find<T>(string name)
            where T : Field => All.OfType<T>().First(f => f.Name.StartsWith(name, StringComparison.Ordinal));

        public IEnumerable<Field> All => new[] { Pages.Above, Pages.Below }.OfType<Form>().Concat(Pages.All.SelectMany(p => p.Tabs)).SelectMany(t => t.Fields);

        public Task Press(string name) => All.OfType<ButtonsField>().SelectMany(b => b.Buttons).First(b => Field.Plain(b.LabelNow?.Invoke() ?? b.Label) == name).Run();

        public string Notes => string.Join('|', All.OfType<NoteField>().Select(n => n.Text));
    }

    // Keep the history reader on an earlier request while the user types or changes a choice.
    private static async Task WhileReadingAsync(TestApp t, Action change)
    {
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var token = TestContext.Current.CancellationToken;
        var limit = TimeSpan.FromSeconds(10);
        var reading = t.App.History.FindAsync(t.Network.Config.Id, "ann", _ =>
        {
            entered.TrySetResult();
            return release.Wait(limit, token);
        }, null, 0, 0, 1);
        try
        {
            await entered.Task.WaitAsync(limit, token);
            change();
        }
        finally
        {
            release.Set();
            await reading.WaitAsync(limit, token);
        }
    }

    [Fact]
    public void Finding_the_earlier_words_leaves_the_keyboard_on_the_new_ones() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        t.App.History.Add(t.Network.Config.Id, "ann", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "cat"));
        var held = new Held();
        var done = MorePages.SearchAsync(held, t.App, t.Network.OpenChat("ann"), "");
        var words = held.Find<TextField>("Search for");
        var list = held.Find<ListField>("Messages");
        var focused = new List<bool>();
        list.Filled += focused.Add;
        held.Focus = words;
        words.Value = "cat";
        Task search = Task.CompletedTask;
        await WhileReadingAsync(t, () =>
        {
            search = words.Entered!();
            words.Value = "dog";
        });
        await search.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Single(list.Rows);
        Assert.Equal([false], focused);
        held.End(false);
        Assert.Null(await done.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    });

    [Fact]
    public void Changing_the_place_twice_only_counts_the_latest_links() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        foreach (var nick in new[] { "ann", "bob" })
        {
            t.App.History.Add(t.Network.Config.Id, nick, new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, nick, $"https://example.org/{nick}"));
        }

        var dialogs = new Answers();
        await FoundPages.ShowAsync(dialogs, t.App, t.Network.OpenChat("ann"), true, _ => { }, _ => { })
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var pages = Assert.Single(dialogs.Opened);
        var fields = pages.All[0].Tabs[0].Fields;
        var place = Assert.Single(fields.OfType<ChoiceField>());
        var list = Assert.Single(fields.OfType<ListField>());
        Assert.Single(list.Rows);
        var results = new List<int>();
        list.Filled += _ => results.Add(list.Rows.Count);
        await WhileReadingAsync(t, () =>
        {
            place.Value = 1;
            place.Value = 0;
        });
        await t.Until(() => dialogs.Said.Contains("1 link"), "the latest links");
        Assert.DoesNotContain(2, results);
        Assert.Equal(["1 link"], dialogs.Said);
        Assert.Contains("/ann", Assert.Single(list.Rows), StringComparison.Ordinal);
        pages.OnClosed();
    });

    [Fact]
    public void Keeping_a_timer_leaves_it_selected() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        t.App.StartTimer("tea", "/echo tea", TimeSpan.FromHours(1), 1, t.Network.Server);
        var dialogs = new Answers();
        TimerPages.Open(dialogs, t.App, t.Network.Server);
        var pages = Assert.Single(dialogs.Opened);
        var list = Assert.Single(pages.All[0].Tabs[0].Fields.OfType<ListField>());
        dialogs.Agrees.Enqueue(false);
        list.Removed!();
        Assert.Single(t.App.Timers);
        Assert.Equal(0, list.Selected);
        Assert.Contains("tea", Assert.Single(dialogs.Asked), StringComparison.Ordinal);
        dialogs.Agrees.Enqueue(true);
        list.Removed!();
        Assert.Empty(t.App.Timers);
        pages.OnClosed();
    });

    [Fact]
    public void Only_the_newest_search_counts_and_the_keyboard_stays_with_the_user() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        foreach (var (at, text) in new[] { "red cat", "blue cat", "red dog" }.Index())
        {
            app.App.History.Add(app.Network.Config.Id, "bob", new StoredLine(DateTimeOffset.UnixEpoch.AddDays(at), LineKind.Message, "bob", text));
        }

        var held = new Held();
        var done = MorePages.SearchAsync(held, app.App, app.Network.OpenChat("bob"), "");
        var (text1, list) = (held.Find<TextField>("Search for"), held.Find<ListField>("Messages"));
        List<bool> focused = [];
        list.Filled += focused.Add;
        held.Focus = text1;
        text1.Value = "cat";
        var first = text1.Entered!();
        text1.Value = "dog";
        await Task.WhenAll(first, text1.Entered!());
        Assert.Contains("red dog", Assert.Single(list.Rows), StringComparison.Ordinal);
        Assert.Equal(["1 message found"], held.Said);
        Assert.EndsWith("1 message found", held.Notes, StringComparison.Ordinal);
        Assert.Equal([true], focused);

        // Whoever goes on to something else meanwhile stays there.
        text1.Value = "cat";
        Task second;
        do
        {
            // Now and then it has found everything before anyone could go anywhere.
            focused.Clear();
            held.Focus = text1;
            second = text1.Entered!();
        }
        while (second.IsCompleted);
        held.Focus = held.Find<ChoiceField>("In");
        await second;
        Assert.Equal(2, list.Rows.Count);
        Assert.Equal([false], focused);
        text1.Value = "fish";
        await text1.Entered!();
        Assert.EndsWith("Nothing found", held.Notes, StringComparison.Ordinal);
        held.End(false);
        Assert.Null(await done);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_channel_list_drops_old_rows_while_refreshing(bool matches) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config()) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "connected");
        var held = new Held();
        var done = MorePages.ListChannelsAsync(held, app.Network, "");
        var list = held.Find<ListField>("Channels");
        await server.Expect("LIST");
        await server.Send(":s 322 me #cats 7 :Cats", ":s 322 me #birds 4 :Birds", ":s 323 me :End");
        await app.Until(() => list.Rows.Count == 2, "first list");
        list.Selected = 1;
        Assert.StartsWith("#birds,", list.Rows[list.Selected], StringComparison.Ordinal);
        await held.Press("Refresh");
        await server.Expect("LIST");
        held.Find<TextField>("Text").Value = matches ? "#" : "#cats";
        Assert.Equal("No channel selected", held.Pages.Check()?.Text);
        Assert.Empty(list.Rows);

        await server.Send(":s 322 me #cats 8 :Cats", ":s 322 me #dogs 6 :Dogs", ":s 322 me #birds 2 :Birds", ":s 323 me :End");
        await app.Until(() => list.Rows.Count > 0, "next list");
        Assert.StartsWith(matches ? "#birds," : "#cats,", list.Rows[list.Selected], StringComparison.Ordinal);
        Assert.Null(held.Pages.Check());
        held.End(true);
        await done.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await server.Expect(matches ? "JOIN #birds" : "JOIN #cats");
    });

    [Fact]
    public void All_the_channels_are_listed_and_counted() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config()) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "it is connected");
        var held = new Held();
        var done = MorePages.ListChannelsAsync(held, app.Network, "");
        Assert.Contains("Loading channels", held.Notes, StringComparison.Ordinal);
        await server.Expect("LIST");
        await server.Send([.. Enumerable.Range(1, 1200).Select(i => $":s 322 me #c{i} {i} :Topic {i}"), ":s 323 me :End"]);
        var list = held.Find<ListField>("Channels");
        await app.Until(() => list.Rows.Count > 0, "they are listed");
        Assert.Equal((1200, "1,200 channels", "1,200 channels"), (list.Rows.Count, held.Notes, held.Said[^1]));

        // The count comes once typing pauses.
        var text = held.Find<TextField>("Text");
        Assert.Same(list, text.Finds);
        var said = held.Said.Count;
        text.Value = "#c12";
        text.Value = "#c120";
        Assert.Equal(said, held.Said.Count);
        await app.Until(() => held.Said.Count > said, "the count is said");
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(held.Notes, Assert.Single(held.Said.Skip(said)));
        Assert.Equal(2, list.Rows.Count);

        // Nothing is said after the window has closed.
        text.Value = "";
        held.End(false);
        await done;
        await Task.Delay(800, TestContext.Current.CancellationToken);
        Assert.Equal(said + 1, held.Said.Count);
    });

    [Fact]
    public void Timers_that_have_ended_go_away() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.StartTimer("tea", "/speak Tea", TimeSpan.FromHours(1), 1, app.Network.Server);
        app.App.StartTimer("cake", "/speak Cake", TimeSpan.FromHours(1), 1, app.Network.Server);
        var dialogs = new Answers();
        TimerPages.Open(dialogs, app.App, app.Network.Server);
        var pages = Assert.Single(dialogs.Opened);
        var list = pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields).OfType<ListField>().Single();
        list.Selected = 1;
        app.App.Timers.RemoveAt(0);
        await app.Until(() => list.Rows.Count == 1, "the first has gone");
        Assert.StartsWith("cake", Assert.Single(list.Rows), StringComparison.Ordinal);
        Assert.Equal(0, list.Selected);
        pages.OnClosed();
    });

    [Fact]
    public void Answers_of_a_bouncer_leave_a_reader_alone() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        var config = server.Config();
        config.Bouncer = BouncerKind.Znc;
        await using var app = new TestApp(config) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "it is connected");
        var dialogs = new Answers();
        BouncerPages.Open(dialogs, app.Network);
        var pages = Assert.Single(dialogs.Opened);
        var list = pages.Below!.Fields.OfType<ListField>().Single();
        Field? focus = null;
        pages.FindFocus = () => focus;
        async Task Hear(string text)
        {
            await server.Send($":*status!znc@znc.in PRIVMSG me :{text}");
            await app.Until(() => list.Rows.Count > 0 && list.Rows[^1] == text, $"{text} is there");
        }

        await Hear("one");
        await Hear("two");
        Assert.Equal(1, list.Selected);
        focus = list;
        await Hear("three");
        Assert.Equal(1, list.Selected);

        // Once the first ones go, the same one stays selected.
        await server.Send([.. Enumerable.Range(4, 498).Select(i => $":*status!znc@znc.in PRIVMSG me :line {i}")]);
        await app.Until(() => list.Rows[^1] == "line 501", "all are there");
        Assert.Equal((500, "two"), (list.Rows.Count, list.Rows[list.Selected]));
        pages.OnClosed();
    });

    [Fact]
    public void The_description_of_an_open_list_can_appear_change_and_go_away()
    {
        var list = new ListContent("Files");
        var pages = ScriptPages.Of(list);
        var fields = pages.All.Single().Tabs.Single().Fields;
        list.About = "First 2,000 files_on_server";
        var about = Assert.Single(fields.OfType<NoteField>(), f => f.Text == list.About && f.IsShown);
        list.About = "All files";
        Assert.Equal(list.About, about.Text);
        list.About = "";
        Assert.False(about.IsShown);
        pages.OnClosed();
        list.About = "More";
        Assert.False(about.IsShown);
    }

    [Fact]
    public void Several_rows_of_a_list_are_used_together()
    {
        List<string> used = [];
        var content = new ListContent("Files")
        {
            TakesSeveral = true,
            HasFilter = true,
            Empty = "No files here",
            Buttons = [new("_Get", rows => used.Add(string.Join(' ', rows.Select(r => r.Key))))],
        };
        var pages = ScriptPages.Of(content);
        var fields = pages.All.Single().Tabs.Single().Fields;
        var (list, get) = (fields.OfType<ListField>().Single(), fields.OfType<ButtonsField>().Single().Buttons[0]);
        Assert.True(list.TakesSeveral);
        Assert.Equal("No files here", list.Empty);
        content.Set([new("a", "one"), new("b", "two"), new("c", "three")]);
        Assert.Equal("", list.Empty);
        list.Select(2, [0, 2]);
        get.Run();

        // The same rows stay selected wherever they go to.
        content.Set([new("z", "zero"), new("a", "one"), new("c", "three")]);
        Assert.Equal([1, 2], list.AllSelected);
        get.Run();
        content.Set([new("z", "zero"), new("a", "one")]);
        Assert.Equal([1], list.AllSelected);
        get.Run();
        Assert.Equal(["a c", "a c", "a"], used);
        list.Selected = 0;
        Assert.Equal([0], list.AllSelected);
        fields.OfType<TextField>().Single().Value = "nine";
        Assert.Equal("Nothing found", list.Empty);
        pages.OnClosed();
    }

    // ---- The editor.

    private TestApp WithScript(string text)
    {
        var app = new TestApp(folder: _folder);
        Directory.CreateDirectory(app.App.Extensions.ScriptFolder);
        File.WriteAllText(app.App.Extensions.ScriptPath("own"), text);
        return app;
    }

    [Fact]
    public void A_script_is_edited_checked_and_loaded() => OneThread.Run(async () =>
    {
        await using var app = WithScript("applecat.print(\"one\");\r\napplecat.print(\"two\");\r\n");
        app.App.Current = app.Network.Server;
        var path = app.App.Extensions.ScriptPath("own");
        var dialogs = new Answers();
        ScriptEditor.Open(dialogs, app.App, "own");
        var rises = 0;
        var pages = Assert.Single(dialogs.Opened);
        pages.Rising += () => rises++;
        ScriptEditor.Open(dialogs, app.App, "OWN");
        Assert.Equal((1, 1), (rises, dialogs.Opened.Count));
        var fields = pages.All.Single().Tabs.Single().Fields;
        var (text, place, state) = (fields.OfType<CodeField>().Single(), fields.OfType<NoteField>().Single(), fields.OfType<TextField>().Single());
        Assert.Equal("applecat.print(\"one\");\napplecat.print(\"two\");\n", text.Value);
        void Press(string key, KeyModifiers held = KeyModifiers.None) => Assert.True(pages.Pressed!(new(key, held)));

        // A mistake is saved all the same, and the cursor goes to it.
        text.Value += "const = 1;\n";
        Press("S", KeyModifiers.Ctrl);
        Assert.StartsWith("Saved. Line 3, column 7: ", dialogs.Said[^1], StringComparison.Ordinal);
        Assert.StartsWith("Line 3, column 7: ", state.Value, StringComparison.Ordinal);
        Assert.Equal((3, 7), text.Place);
        Assert.Equal("Line 3, column 7", place.Text);
        Assert.EndsWith("\r\nconst = 1;\r\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);

        text.Value = text.Value.Replace("const = 1;", "const a = 1;", StringComparison.Ordinal);
        Press("S", KeyModifiers.Ctrl);
        Assert.Equal(("Saved", "None"), (dialogs.Said[^1], state.Value));
        Press("F5");
        Assert.NotNull(app.App.Extensions.Find("own"));
        Assert.Equal(app.App.Extensions.Greeting("own"), dialogs.Said[^1]);

        // Another program changed it, and it isn't replaced without a yes.
        await File.WriteAllTextAsync(path, "// other", TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        dialogs.Agrees.Enqueue(false);
        text.Value += "// mine";
        Press("S", KeyModifiers.Ctrl);
        Assert.Equal("Another program changed own since you opened it. Replace it with what you have here?", dialogs.Asked[^1]);
        Assert.Equal("// other", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        dialogs.Agrees.Enqueue(true);
        Press("S", KeyModifiers.Ctrl);
        Assert.EndsWith("// mine", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.True(await pages.MayClose!());
        pages.OnClosed();
    });

    [Fact]
    public void Places_in_a_script_are_found() => OneThread.Run(async () =>
    {
        await using var app = WithScript("// One cat\n  let cat = 1;\n// done\n");
        var dialogs = new Answers();
        ScriptEditor.Open(dialogs, app.App, "own");
        var pages = dialogs.Opened[0];
        var text = pages.All.Single().Tabs.Single().Fields.OfType<CodeField>().Single();
        void Press(string key, KeyModifiers held = KeyModifiers.None) => Assert.True(pages.Pressed!(new(key, held)));
        void Type(string typed) => dialogs.Next.Enqueue(asked =>
        {
            asked.All.Single().Tabs.Single().Fields.OfType<TextField>().Single().Value = typed;
            return asked.Check() is null;
        });
        Type("CAT");
        Press("F", KeyModifiers.Ctrl);
        Assert.Equal((7, 3, "Line 1: // One cat"), (text.Start, text.Length, dialogs.Said[^1]));
        Press("F3");
        Assert.Equal("Line 2: let cat = 1;", dialogs.Said[^1]);
        Press("F3");
        Assert.Equal((1, 8), text.Place);
        Press("F3", KeyModifiers.Shift);
        Assert.Equal((2, 7), text.Place);
        Type("fish");
        Press("F", KeyModifiers.Ctrl);
        Assert.Equal("fish not found", dialogs.Said[^1]);
        Type("99");
        Press("G", KeyModifiers.Ctrl);
        Assert.Equal((4, 1), text.Place);
        Type("no");
        Press("G", KeyModifiers.Ctrl);
        Assert.Equal((4, 1), text.Place);

        // A new line begins as far in as the one before.
        text.GoTo(2, 99);
        Assert.Equal((2, 15), text.Place);
        Assert.Equal("\n  ", text.NewLine);
        text.GoTo(2, 2);
        Assert.Equal("\n ", text.NewLine);
        text.GoTo(1);
        Assert.Equal("\n", text.NewLine);
        Assert.False(pages.Pressed!(new("Tab", KeyModifiers.None)));
        pages.OnClosed();
    });

    private static (Pages Pages, CodeField Text, TextField Problems) Edit(TestApp app, Answers dialogs)
    {
        ScriptEditor.Open(dialogs, app.App, "own");
        var pages = dialogs.Opened[^1];
        var fields = pages.All.Single().Tabs.Single().Fields;
        return (pages, fields.OfType<CodeField>().Single(), fields.OfType<TextField>().Single());
    }

    [Theory]
    [InlineData(false, "\n")]
    [InlineData(false, "\r\n")]
    [InlineData(true, "\n")]
    public void An_unreadable_script_does_not_cost_the_draft(bool save, string ending) => OneThread.Run(async () =>
    {
        await using var app = WithScript("// script\n");
        var path = app.App.Extensions.ScriptPath("own");
        var draft = path + ".unsaved";
        File.WriteAllText(draft, "// kept" + ending);
        var dialogs = new Answers();
        using var locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
        var (pages, text, problems) = Edit(app, dialogs);
        locked.Dispose();
        try
        {
            if (save)
            {
                text.Value = "// new\n";
                dialogs.Agrees.Enqueue(false);
                Assert.True(pages.Pressed!(new("S", KeyModifiers.Ctrl)));
                Assert.Contains("couldn't be read", Assert.Single(dialogs.Asked), StringComparison.Ordinal);
                Assert.Equal("// script\n", File.ReadAllText(path));
            }
        }
        finally
        {
            pages.OnClosed();
        }

        if (!save)
        {
            Assert.True(File.Exists(draft));
            Assert.Equal("// kept" + ending, File.ReadAllText(draft));
            Assert.Contains("couldn't be read", problems.Value, StringComparison.Ordinal);
        }
    });

    [Fact]
    public void An_unreadable_draft_stays_beside_the_new_changes() => OneThread.Run(async () =>
    {
        await using var app = WithScript("// script\n");
        var draft = app.App.Extensions.ScriptPath("own") + ".unsaved";
        File.WriteAllText(draft, "// kept\n");
        var dialogs = new Answers();
        using var locked = File.Open(draft, FileMode.Open, FileAccess.Read, FileShare.None);
        var (pages, text, problems) = Edit(app, dialogs);
        try
        {
            Assert.Equal("// script\n", text.Value);
            text.Value = "// new\n";
            Assert.Contains("couldn't be read", problems.Value, StringComparison.Ordinal);
            Assert.Contains("own.js.unsaved", problems.Value, StringComparison.Ordinal);
            var problem = Assert.Throws<IOException>(() => File.ReadAllText(draft));
            Assert.Contains(problem.Message, problems.Value, StringComparison.Ordinal);
            await app.Until(() => File.Exists(draft + ".1"), "the new draft was kept separately");
        }
        finally
        {
            pages.OnClosed();
        }

        locked.Dispose();
        Assert.Equal("// kept\n", File.ReadAllText(draft));
        Assert.Equal("// new\n", File.ReadAllText(draft + ".1"));
    });

    [Fact]
    public void Saving_while_an_older_draft_becomes_readable_keeps_the_two_apart() => OneThread.Run(async () =>
    {
        await using var app = WithScript("// script\r\n");
        var path = app.App.Extensions.ScriptPath("own");
        var other = new ScriptDraft(path);
        other.Keep("// mine\r\n");
        var dialogs = new Answers();
        using var locked = File.Open(other.FileName, FileMode.Open, FileAccess.Read, FileShare.None);
        var (pages, text, problems) = Edit(app, dialogs);
        locked.Dispose();
        try
        {
            Assert.Contains("couldn't be read", problems.Value, StringComparison.Ordinal);
            Assert.True(pages.Pressed!(new("S", KeyModifiers.Ctrl)));
            Assert.Equal("// script\r\n", File.ReadAllText(path));
            text.Value = "// latest\n";
        }
        finally
        {
            pages.OnClosed();
        }

        Assert.Equal("// mine\r\n", File.ReadAllText(other.FileName));
        Assert.Equal("// latest\r\n", new ScriptDraft(path).Text);
        (pages, text, _) = Edit(app, dialogs);
        try
        {
            pages.Activated?.Invoke();
            Assert.Empty(dialogs.Asked);
            Assert.Equal("// latest\n", text.Value);
        }
        finally
        {
            pages.OnClosed();
        }
    });

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void An_older_draft_leaves_the_choice_of_what_to_edit(bool old, bool mine) => OneThread.Run(async () =>
    {
        await using var app = WithScript("// before\n");
        var path = app.App.Extensions.ScriptPath("own");
        var draft = path + ".unsaved";
        if (old)
        {
            File.WriteAllText(draft, "// mine\n");
            File.SetLastWriteTimeUtc(draft, DateTime.UtcNow.AddDays(-1));
        }
        else
        {
            new ScriptDraft(path).Keep("// mine\n");
        }

        File.WriteAllText(path, "// newer\n");
        if (!old)
        {
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-1));
        }

        var dialogs = new Answers();
        dialogs.Chooses.Enqueue(mine);
        var (pages, text, _) = Edit(app, dialogs);
        try
        {
            pages.Activated?.Invoke();
            Assert.Contains("changed", Assert.Single(dialogs.Asked), StringComparison.Ordinal);
            Assert.Equal(mine ? "// mine\n" : "// newer\n", text.Value);
            Assert.Equal("// newer\n", File.ReadAllText(path));
        }
        finally
        {
            pages.OnClosed();
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_newer_script_has_its_own_changes_next_time(bool save) => OneThread.Run(async () =>
    {
        await using var app = WithScript("// original\n");
        var path = app.App.Extensions.ScriptPath("own");
        var old = new ScriptDraft(path);
        old.Keep("// old change\n");
        File.WriteAllText(path, "// newer\n");
        var dialogs = new Answers();
        dialogs.Chooses.Enqueue(false);
        var (pages, text, _) = Edit(app, dialogs);
        try
        {
            pages.Activated?.Invoke();
            Assert.Equal("// newer\n", text.Value);
            if (save)
            {
                text.Value = "// saved\n";
                Assert.True(pages.Pressed!(new("S", KeyModifiers.Ctrl)));
                Assert.Equal("// saved\n", File.ReadAllText(path));
            }

            text.Value = "// latest\n";
        }
        finally
        {
            pages.OnClosed();
        }

        Assert.Equal("// old change\n", File.ReadAllText(old.FileName));
        dialogs.Asked.Clear();
        (pages, text, _) = Edit(app, dialogs);
        try
        {
            pages.Activated?.Invoke();
            Assert.Empty(dialogs.Asked);
            Assert.Equal("// latest\n", text.Value);
        }
        finally
        {
            pages.OnClosed();
        }
    });

    [Fact]
    public void A_draft_that_went_away_is_kept_again_on_exit() => OneThread.Run(async () =>
    {
        await using var app = WithScript("// script\n");
        var path = app.App.Extensions.ScriptPath("own");
        var draft = path + ".unsaved";
        new ScriptDraft(path).Keep("// kept\n");
        var (pages, text, _) = Edit(app, new Answers());
        try
        {
            Assert.Equal("// kept\n", text.Value);
            File.Delete(draft);
            Assert.Empty(ScriptEditor.KeepAll());
            Assert.Equal("// kept\n", new ScriptDraft(path).Text);
        }
        finally
        {
            pages.OnClosed();
        }
    });

    [Fact]
    public void When_there_is_no_time_to_ask_another_folder_can_keep_the_changes() => OneThread.Run(async () =>
    {
        await using var app = WithScript("// one\n");
        var (pages, text, _) = Edit(app, new Answers());
        try
        {
            var folder = app.App.Extensions.ScriptFolder;
            var elsewhere = Directory.CreateDirectory(Path.Combine(_folder, "elsewhere"));
            Directory.Move(folder, folder + "-aside");
            text.Value = "// two\n";
            Assert.Equal("own", Assert.Single(ScriptEditor.KeepAll()));
            ScriptEditor.KeepElsewhere(elsewhere.FullName);
            Assert.Equal("// two\n", File.ReadAllText(Assert.Single(elsewhere.GetFiles()).FullName));
        }
        finally
        {
            pages.OnClosed();
        }
    });

    [Fact]
    public void Ending_a_session_keeps_the_editor_open_if_the_disk_cannot_keep_its_changes() => OneThread.Run(async () =>
    {
        await using var app = WithScript("// script\n");
        var dialogs = new Answers();
        var (pages, text, _) = Edit(app, dialogs);
        try
        {
            var folder = app.App.Extensions.ScriptFolder;
            Directory.Move(folder, folder + "-aside");
            text.Value = "// mine\n";
            Assert.Equal("own", Assert.Single(ScriptEditor.KeepAll()));
            Assert.False(await pages.MayClose!());
            Assert.Equal("Save the changes to own?", Assert.Single(dialogs.Asked));
            Assert.Equal("// mine\n", text.Value);
        }
        finally
        {
            pages.OnClosed();
        }
    });

    [Fact]
    public void Changes_that_cannot_be_kept_are_asked_about_and_the_older_copy_stays() => OneThread.Run(async () =>
    {
        await using var app = WithScript("// one\n");
        var draft = app.App.Extensions.ScriptPath("own") + ".unsaved";
        var (dialogs, shown) = (new Answers(), 0);
        ScriptEditor.Open(dialogs, app.App, "own");
        var pages = dialogs.Opened[^1];
        var text = pages.All.Single().Tabs.Single().Fields.OfType<CodeField>().Single();
        text.Value = "// two\n";
        Assert.True(await ScriptEditor.MayCloseAllAsync(dialogs, () => shown++));
        Assert.Equal((0, "// two\n"), (shown, await File.ReadAllTextAsync(draft, TestContext.Current.CancellationToken)));

        // Take away the folder, so that neither the draft nor another file beside it can be written.
        var away = app.App.Extensions.ScriptFolder + "-aside";
        Directory.Move(app.App.Extensions.ScriptFolder, away);
        draft = Path.Combine(away, Path.GetFileName(draft));
        text.Value = "// three\n";
        dialogs.Agrees.Enqueue(false);
        Assert.False(await ScriptEditor.MayCloseAllAsync(dialogs, () => shown++));
        Assert.StartsWith("own has changes that aren't saved, and AppleCat couldn't keep them", dialogs.Asked[^1], StringComparison.Ordinal);
        Assert.Equal((1, "// two\n"), (shown, await File.ReadAllTextAsync(draft, TestContext.Current.CancellationToken)));
        dialogs.Agrees.Enqueue(true);
        Assert.True(await ScriptEditor.MayCloseAllAsync(dialogs, () => shown++));

        // While typing it is told once, and not at every pause.
        dialogs.Said.Clear();
        const string Told = "Your changes aren't saved, and AppleCat couldn't keep them for the next time. The disk may be full";
        text.Value = "// four\n";
        await app.Until(() => dialogs.Said.Contains(Told), "it is told");
        text.Value = "// five\n";
        await Task.Delay(2500, TestContext.Current.CancellationToken);
        Assert.Single(dialogs.Said, Told);

        // Nor does restoring a backup lose them.
        var answer = await ((IClientActions)new ChatActions(app.App, new TestWindow(app.App))).RestoreBackupAsync("cats.zip", "")!;
        Assert.Equal((false, "AppleCat stays open for the changes in the script editor"), (answer.IsDone, answer.Text));

        // Without changes there is nothing to lose.
        text.Value = "// one\n";
        Assert.Empty(ScriptEditor.NotKept());
        pages.OnClosed();
    });

    [Fact]
    public void Changes_that_were_not_saved_are_asked_about_and_kept() => OneThread.Run(async () =>
    {
        await using var app = WithScript("// one\n");
        var path = app.App.Extensions.ScriptPath("own");
        var dialogs = new Answers();
        (Pages Pages, CodeField Text, string State) Open()
        {
            ScriptEditor.Open(dialogs, app.App, "own");
            var fields = dialogs.Opened[^1].All.Single().Tabs.Single().Fields;
            return (dialogs.Opened[^1], fields.OfType<CodeField>().Single(), fields.OfType<TextField>().Single().Value);
        }

        // Back to it, then not saved.
        var (pages, text, _) = Open();
        text.Value = "// two\n";
        Assert.False(await pages.MayClose!());
        Assert.Equal("Save the changes to own?", dialogs.Asked[^1]);
        dialogs.Saves = false;
        Assert.True(await pages.MayClose!());
        pages.OnClosed();
        Assert.Equal("// one\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(path + ".unsaved"));

        // Saved, also with a mistake in it.
        (pages, text, _) = Open();
        text.Value = "const = 2;\n";
        dialogs.Saves = true;
        Assert.True(await pages.MayClose!());
        pages.OnClosed();
        Assert.Equal("const = 2;\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));

        // AppleCat ends, or something ends it.
        (pages, text, _) = Open();
        text.Value = "// three\n";
        await app.Until(() => File.Exists(path + ".unsaved"), "it is kept after a while");
        text.Value = "// four\n";
        ScriptEditor.KeepAll();
        pages.OnClosed();
        (pages, text, var state) = Open();
        Assert.Equal(("// four\n", "This has the changes from last time, which weren't saved"), (text.Value, state));
        Assert.True(pages.Pressed!(new("S", KeyModifiers.Ctrl)));
        Assert.False(File.Exists(path + ".unsaved"));
        Assert.True(await pages.MayClose!());
        pages.OnClosed();
    });

    // ---- Scripts and plugins.

    /// <summary>AppleCat's site, without a web server.</summary>
    private sealed class Site : HttpMessageHandler
    {
        public Dictionary<string, byte[]> Files { get; } = new() { ["plugins/index.json"] = """{ "items": [] }"""u8.ToArray() };

        public Func<Task>? BeforePackage { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = Catalog.Site.MakeRelativeUri(request.RequestUri!).ToString();
            if (path.EndsWith(ExtensionPackage.Ending, StringComparison.Ordinal) && BeforePackage is not null)
            {
                await BeforePackage().WaitAsync(cancellationToken);
            }

            return Files.TryGetValue(path, out var file)
                ? new HttpResponseMessage { Content = new ByteArrayContent(file) } : new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    [Fact]
    public void Watching_without_a_buffer_explains_what_is_missing() => OneThread.Run(async () =>
    {
        await using var app = WithScript("// own");
        app.App.Preferences.ExtensionCheck = UpdateCheck.Never;
        app.App.Current = null;
        var dialogs = new Answers();
        ExtensionPages.Open(dialogs, app.App);
        var pages = Assert.Single(dialogs.Opened);
        var list = pages.All[0].Tabs[1].Fields.OfType<ListField>().Single();
        list.Menu!().Single(m => Field.Plain(m.Title) == "Reload when saved").Run!();
        Assert.Equal("Open a buffer first", Assert.Single(dialogs.Said));
        Assert.Empty(app.App.Extensions.Watched(false));
        pages.OnClosed();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reload_when_saved_says_what_happened_and_marks_the_row(bool missing) => OneThread.Run(async () =>
    {
        await using var app = WithScript("// own");
        app.App.Preferences.ExtensionCheck = UpdateCheck.Never;
        app.App.Current = app.Network.OpenChat("ann");
        var dialogs = new Answers();
        ExtensionPages.Open(dialogs, app.App);
        var pages = Assert.Single(dialogs.Opened);
        var list = pages.All[0].Tabs[1].Fields.OfType<ListField>().Single();
        MenuEntry Watch() => list.Menu!().Single(m => Field.Plain(m.Title) == "Reload when saved");
        var choice = Watch();
        Assert.False(choice.IsOn);
        if (missing)
        {
            File.Delete(app.App.Extensions.ScriptPath("own"));
        }

        choice.Run!();
        if (missing)
        {
            Assert.Equal("There is no script own", Assert.Single(dialogs.Said));
            Assert.Empty(app.App.Extensions.Watched(false));
        }
        else
        {
            Assert.StartsWith("own is loaded again", Assert.Single(dialogs.Said), StringComparison.Ordinal);
            Assert.True(Watch().IsOn);
            Assert.Contains("reload when saved", Assert.Single(list.Rows), StringComparison.OrdinalIgnoreCase);
            Watch().Run!();
            Assert.False(Watch().IsOn);
            Assert.DoesNotContain("reload when saved", Assert.Single(list.Rows), StringComparison.OrdinalIgnoreCase);
            Assert.Equal("own isn't watched any more", dialogs.Said[^1]);
        }

        pages.OnClosed();
    });

    [Fact]
    public void A_broken_script_can_be_turned_off_without_trying_to_load_it() => OneThread.Run(async () =>
    {
        await using var app = WithScript("let = ;");
        app.App.Preferences.ExtensionCheck = UpdateCheck.Never;
        app.App.Settings.Extensions["own"] = new() { IsOn = true };
        var dialogs = new Answers();
        ExtensionPages.Open(dialogs, app.App);
        var pages = Assert.Single(dialogs.Opened);
        var tab = pages.All[0].Tabs[1];
        var list = tab.Fields.OfType<ListField>().Single();
        var menu = list.Menu!();
        Assert.Contains(menu, m => Field.Plain(m.Title) == "Load");
        Assert.Contains(menu, m => Field.Plain(m.Title) == "Turn off");
        var button = tab.Fields.OfType<ButtonsField>().SelectMany(f => f.Buttons).Single(b => Field.Plain(b.LabelNow?.Invoke() ?? b.Label) == "Turn off");
        Assert.True(button.CanRun!());
        await button.Run();
        Assert.False(app.App.Settings.Extensions["own"].IsOn);
        Assert.DoesNotContain(list.Menu!(), m => Field.Plain(m.Title) == "Turn off");
        Assert.Equal("own turned off", Assert.Single(dialogs.Said));
        pages.OnClosed();
        app.App.Extensions.Start();
        Assert.Empty(app.Failures);
    });

    [Fact]
    public void Closing_the_log_import_still_says_how_far_it_got() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(folder: _folder);
        app.Network.Open("#cats", ConversationKind.Channel);
        var path = Path.Combine(_folder, "#cats.log");
        File.WriteAllText(path, "[2024-05-01 10:00:00] <ann> purr\n");
        var dialogs = new Answers();
        ImportLogPages.Open(dialogs, app.App);
        var pages = Assert.Single(dialogs.Opened);
        var form = pages.All[0].Tabs[0];
        ButtonAction Button(string name) => form.Fields.OfType<ButtonsField>().SelectMany(f => f.Buttons).Single(b => Field.Plain(b.Label) == name);
        pages.Dropped!([path]);
        await app.Until(() => dialogs.Said.Count == 1, "the file was read");
        form.Fields.OfType<ListField>().Single().Selected = 0;
        dialogs.Next.Enqueue(asked =>
        {
            asked.All[0].Tabs[0].Fields.OfType<ChoiceField>().Single().Value = 1;
            return true;
        });
        await Button("Change…").Run();
        Assert.True(Button("Import").CanRun!());
        var answers = new List<string>();
        app.App.Announcer.Answered += answers.Add;
        var importing = Button("Import").Run();
        Assert.False(importing.IsCompleted);
        pages.OnClosed();
        await importing.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Contains("added to the history", Assert.Single(answers), StringComparison.Ordinal);
        Assert.DoesNotContain(dialogs.Said, text => text.Contains("added to the history", StringComparison.Ordinal));
    });

    private sealed class MainDialogs : Answers, IDialogs
    {
        public Held Child { get; } = new();

        void IDialogs.Open(Func<IDialogs, Pages> make) => Opened.Add(make(Child));

        Task<bool> IDialogs.ShowAsync(Func<IDialogs, Pages> make) => ((IDialogs)Child).ShowAsync(make);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void An_update_that_finishes_after_closing_reports_back_once(bool catalog, bool fails, bool mixed) => OneThread.Run(async () =>
    {
        using var site = new Site();
        var file = Path.Combine(_folder, "purr.js");
        File.WriteAllText(file, "// Purrs.\n// @version 2.0.0\n");
        var package = ExtensionPackage.OfScript(file);
        package.Save(file + ".zip");
        var bytes = File.ReadAllBytes(file + ".zip");
        CatalogItem item = new(package.Info, [.. package.Uses], bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
        List<CatalogItem> updates = [item];
        if (mixed)
        {
            var other = Path.Combine(_folder, "meow.js");
            File.WriteAllText(other, "// Meows.\n// @version 2.0.0\n");
            updates.Add(item with { Info = ExtensionPackage.OfScript(other).Info });
        }

        site.Files["scripts/index.json"] = Encoding.UTF8.GetBytes(new CatalogIndex([.. updates]).Write());
        if (!fails || mixed)
        {
            site.Files[$"scripts/packages/purr{ExtensionPackage.Ending}"] = bytes;
        }

        await using var app = new TestApp(folder: Path.Combine(_folder, "data"), web: site);
        Directory.CreateDirectory(app.App.Extensions.ScriptFolder);
        File.WriteAllText(app.App.Extensions.ScriptPath("purr"), "// Purrs.\n// @version 1.0.0\n");
        if (mixed)
        {
            File.WriteAllText(app.App.Extensions.ScriptPath("meow"), "// Meows.\n// @version 1.0.0\n");
        }

        Assert.Null(await app.App.Catalog.RefreshAsync());
        app.App.Preferences.ExtensionCheck = UpdateCheck.Never;
        var dialogs = new MainDialogs();
        var child = dialogs.Child;
        var answers = new List<string>();
        app.App.Announcer.Answered += answers.Add;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        site.BeforePackage = () => done.Task;
        Task work;
        if (catalog)
        {
            _ = CatalogPages.ShowAsync(dialogs, app.App, isAtScripts: true);
            await app.Until(() => child.Said.Count > 0, "the update is listed");
            work = child.Press("Update all");
            child.End(false);
        }
        else
        {
            ExtensionPages.Open(dialogs, app.App);
            var pages = Assert.Single(dialogs.Opened);
            work = pages.Extras.Single(b => Field.Plain(b.Label) == "Update all").Run();
            pages.OnClosed();
        }

        Assert.False(work.IsCompleted);
        var before = child.Said.Count;
        done.SetResult();
        await work.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(before, child.Said.Count);
        if (fails)
        {
            Assert.NotEmpty(Assert.Single(dialogs.Said));
            if (mixed)
            {
                Assert.Equal("1 update installed", Assert.Single(answers));
            }
            else
            {
                Assert.Empty(answers);
            }
        }
        else
        {
            Assert.Empty(dialogs.Said);
            Assert.Equal(catalog ? "1 update installed" : "purr updated to 2.0.0", Assert.Single(answers));
        }
    });

    [Fact]
    public void The_tabs_say_how_many_updates_and_finds_there_are() => OneThread.Run(async () =>
    {
        using var site = new Site();
        List<CatalogItem> items = [];
        foreach (var name in new[] { "purr", "meow" })
        {
            var file = Path.Combine(_folder, name + ".js");
            await File.WriteAllTextAsync(file, $"// Says {name}.\n// @version 2.0.0\n", TestContext.Current.CancellationToken);
            var package = ExtensionPackage.OfScript(file);
            package.Save(file + ".zip");
            var bytes = await File.ReadAllBytesAsync(file + ".zip", TestContext.Current.CancellationToken);
            items.Add(new(package.Info, [.. package.Uses], bytes.Length, Convert.ToHexString(SHA256.HashData(bytes))));
        }

        site.Files["scripts/index.json"] = Encoding.UTF8.GetBytes(new CatalogIndex([.. items]).Write());
        await using var app = new TestApp(folder: Path.Combine(_folder, "data"), web: site);
        Directory.CreateDirectory(app.App.Extensions.ScriptFolder);
        await File.WriteAllTextAsync(app.App.Extensions.ScriptPath("purr"), "// Says purr.\n// @version 1.0.0\n", TestContext.Current.CancellationToken);

        var held = new Held();
        _ = CatalogPages.ShowAsync(held, app.App);
        var (plugins, scripts) = (held.Pages.All[0].Tabs[0], held.Pages.All[0].Tabs[1]);
        await app.Until(() => held.Said.Count > 0, "they are there");
        Assert.Equal("2 scripts and plugins, 1 update", held.Said[^1]);
        Assert.Equal(("Plugins", "Scripts (1 update)"), (plugins.Title, scripts.Title));
        var search = held.Find<TextField>("Find");
        search.Value = "meow";
        Assert.Equal(("Plugins (0 found)", "Scripts (1 found)"), (plugins.Title, scripts.Title));

        // What was looked for is on the other tab, and Down goes there.
        Assert.Same(scripts, held.Pages.OpenForm);
        Assert.Same(held.Find<ListField>("Scripts"), search.Finds);
        Assert.Contains("Says meow", held.Find<TextField>("Details").Value, StringComparison.Ordinal);
        await app.Until(() => held.Said.Count > 1, "the count is said");
        Assert.Equal("1 script", held.Said[^1]);
        held.End(false);

        // The own ones say it too, and a new script goes to the editor.
        var dialogs = new Answers();
        ExtensionPages.Open(dialogs, app.App);
        var own = dialogs.Opened[0].All[0].Tabs[1];
        Assert.Equal("Scripts (1 update)", own.Title);
        dialogs.Next.Enqueue(asked =>
        {
            var name = asked.All.Single().Tabs.Single().Fields.OfType<TextField>().Single();
            name.Value = "not good";
            Assert.Equal("Use letters, digits, - and _", asked.Check()?.Text);
            name.Value = "fresh";
            return asked.Check() is null;
        });
        await own.Fields.OfType<ButtonsField>().SelectMany(f => f.Buttons).Single(b => b.Label == "Ne_w script…").Run();
        Assert.Equal("Edit fresh", dialogs.Opened[1].Title);
        var list = own.Fields.OfType<ListField>().Single();
        Assert.StartsWith("fresh", list.Rows[list.Selected], StringComparison.Ordinal);
        Assert.Contains(list.Menu!(), m => m.Title == "_Edit…");
        Assert.DoesNotContain(dialogs.Opened[0].All[0].Tabs[0].Fields.OfType<ButtonsField>().SelectMany(f => f.Buttons), b => b.Label.Contains("Edit", StringComparison.Ordinal));
        dialogs.Opened.ForEach(p => p.OnClosed());
    });

    [Fact]
    public void Scripts_are_shown_by_category_and_bring_their_libraries() => OneThread.Run(async () =>
    {
        using var site = new Site();
        List<CatalogItem> items = [];
        async Task<string> MakeAsync(string name, string source)
        {
            var file = Path.Combine(_folder, name + ".js");
            await File.WriteAllTextAsync(file, source, TestContext.Current.CancellationToken);
            var package = ExtensionPackage.OfScript(file);
            package.Save(file + ".zip");
            var bytes = await File.ReadAllBytesAsync(file + ".zip", TestContext.Current.CancellationToken);
            items.Add(new(package.Info, [.. package.Uses], bytes.Length, Convert.ToHexString(SHA256.HashData(bytes))));
            site.Files[$"scripts/packages/{name}{ExtensionPackage.Ending}"] = bytes;
            return file + ".zip";
        }

        await MakeAsync("tally", "// Counts things.\n// @kind library\n// @version 1.0.0\n// @group For script writers\napplecat.provide({ add: (a, b) => a + b });\n");
        await MakeAsync("later", "// Says it later.\n// @version 1.0.0\n// @group Notes and reminders\n");
        var quiz = await MakeAsync("quiz", "// Asks things.\n// @version 1.0.0\n// @group Channel games\n// @uses tally 1.0.0\nconst { add } = applecat.use(\"tally\");\n");
        site.Files["scripts/index.json"] = Encoding.UTF8.GetBytes(new CatalogIndex([.. items]).Write());
        await using var app = new TestApp(folder: Path.Combine(_folder, "data"), web: site);

        // A library is only there for whoever asks for it.
        var held = new Held();
        _ = CatalogPages.ShowAsync(held, app.App, isAtScripts: true);
        await app.Until(() => held.Said.Count > 0, "they are there");
        var scripts = held.Find<ListField>("Scripts");
        Assert.Equal(2, scripts.Rows.Count);
        var category = held.Find<ChoiceField>("Category");
        Assert.Equal(["All", .. Categories.All], category.Choices);
        category.Value = 1 + Categories.All.IndexOf("Channel games");
        Assert.StartsWith("quiz", Assert.Single(scripts.Rows), StringComparison.Ordinal);
        Assert.Equal(("1 script", "Scripts (1 found)"), (held.Said[^1], held.Pages.All[0].Tabs[1].Title));
        var details = held.Find<TextField>("Details");
        Assert.Contains("Category: Channel games\n", details.Value, StringComparison.Ordinal);
        Assert.Contains("Comes with the library tally\n", details.Value + "\n", StringComparison.Ordinal);
        category.Value = 1 + Categories.All.IndexOf(Categories.Libraries);
        Assert.StartsWith("tally", Assert.Single(scripts.Rows), StringComparison.Ordinal);
        Assert.Contains("A library: it does nothing by itself", details.Value, StringComparison.Ordinal);
        held.End(false);

        // From a file too, with a word about it before.
        var dialogs = new Answers();
        dialogs.Next.Enqueue(asked =>
        {
            Assert.Contains("Gets the library tally from AppleCat's site, which it needs\n", asked.All.Single().Tabs.Single().Fields.OfType<TextField>().Single().Value, StringComparison.Ordinal);
            return true;
        });
        await ExtensionPages.InstallAsync(dialogs, app.App, quiz);
        Assert.Equal("quiz installed and loaded", dialogs.Said[^1]);
        ExtensionPages.Open(dialogs, app.App);
        var pages = dialogs.Opened[^1];
        var own = pages.All[0].Tabs[1];
        var list = own.Fields.OfType<ListField>().Single();
        Assert.Equal(["quiz 1.0.0, loaded", "tally 1.0.0, library"], list.Rows);
        void Choose(string title) => list.Menu!().Single(m => m.Title.StartsWith(title, StringComparison.Ordinal)).Run!();

        // The library has nothing to try out, and the script has.
        const string Test = "_Test in a pretend channel";
        list.Selected = 1;
        Choose(Test);
        Assert.StartsWith("tally is a library", dialogs.Said[^1], StringComparison.Ordinal);
        list.Selected = 0;
        var opened = dialogs.Opened.Count;
        Choose(Test);
        Assert.StartsWith("Trying out quiz", dialogs.Said[^1], StringComparison.Ordinal);
        await app.Until(() => dialogs.Opened.Count > opened, "it was tried out");
        Assert.Equal("Test of quiz", dialogs.Opened[^1].Title);
        Assert.StartsWith("quiz: ", dialogs.Opened[^1].All.Single().Tabs.Single().Fields.OfType<TextField>().Single().Value, StringComparison.Ordinal);

        dialogs.Agrees.Enqueue(true);
        Choose("Re_move");
        await app.Until(() => dialogs.Said[^1].StartsWith("quiz removed", StringComparison.Ordinal), "it is gone");
        Assert.Contains("No other script needs tally", dialogs.Said[^1], StringComparison.Ordinal);
        dialogs.Opened.ForEach(p => p.OnClosed());
    });

    [Fact]
    public void A_package_that_does_not_fit_shows_its_details_and_why() => OneThread.Run(async () =>
    {
        var file = Path.Combine(_folder, "later.js");
        await File.WriteAllTextAsync(file, "// Says later.\n// @version 1.0.0\n// @author Ann\n// @needs 99.0\n", TestContext.Current.CancellationToken);
        ExtensionPackage.OfScript(file).Save(file + ".zip");
        await using var app = new TestApp(folder: Path.Combine(_folder, "data"));
        var dialogs = new Answers();
        await ExtensionPages.InstallAsync(dialogs, app.App, file + ".zip");
        var text = Assert.Single(dialogs.Opened).All.Single().Tabs.Single().Fields.OfType<TextField>().Single().Value;
        Assert.StartsWith("It can't be installed: ", text, StringComparison.Ordinal);
        Assert.Contains("Author: Ann", text, StringComparison.Ordinal);
    });

    [Fact]
    public void Every_license_that_is_named_is_there() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var dialogs = new Answers();
        About.Open(dialogs, app.App, _folder, Path.Combine(AppContext.BaseDirectory, "Licenses"));
        var pages = Assert.Single(dialogs.Opened);
        var fields = pages.All.Single().Tabs.Single().Fields;
        var list = fields.OfType<ListField>().Single();
        for (var i = 0; i < list.Rows.Count; i++)
        {
            list.Selected = i;
            await list.Chosen!();
            Assert.Empty(dialogs.Asked);
            Assert.Equal(i + 2, dialogs.Opened.Count);
        }

        await fields.OfType<ButtonsField>().Single().Buttons.Single(b => b.Label == "C_opy version").Run();
        Assert.StartsWith("AppleCat ", dialogs.Copied[^1], StringComparison.Ordinal);
    });
}
