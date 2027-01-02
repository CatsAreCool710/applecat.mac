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
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Irc.Text;

namespace AppleCat.Tests;

public sealed class WritingTests
{
    [Theory]
    [InlineData("Xarg", "Xarg", false)]
    [InlineData("Xarg's book", "Xarg's", false)]
    [InlineData("Xarg’s book", "Xarg’s", false)]
    [InlineData("my nick Zelt", "Zelt", false)]
    [InlineData("in #lunn", "#lunn", false)]
    [InlineData("in #lunn", "lunn", false)]
    [InlineData("plain lunn", "lunn", true)]
    [InlineData("/whois Xarg", "whois", false)]
    [InlineData("/whois misspelt", "misspelt", false)]
    [InlineData("/me waves", "me", false)]
    [InlineData("/me waves to Xarg", "Xarg", false)]
    [InlineData("/me helllo", "helllo", true)]
    [InlineData("helllo", "helllo", true)]
    public void Spelling_checks_the_message_but_leaves_names_and_commands_alone(string text, string word, bool check) => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "server.test", Nick = "Zelt", ConnectAtStart = false });
        var cats = app.Network.Open("#lunn", ConversationKind.Channel);
        cats.People.Add(new(new(new("xarg"), ""), cats));
        var writing = new Writing(app.App, new Answers(), new TestBox());
        writing.Show(cats);
        var at = text.IndexOf(word, StringComparison.Ordinal);
        Assert.True(at >= 0);
        Assert.Equal(check, writing.SpellingFor(text).Includes(at, word.Length));
        writing.Show(app.Network.Server);
        Assert.True(writing.SpellingFor("Xarg").Includes(0, 4));
    });

    [Fact]
    public void A_long_message_being_sent_returns_in_the_box_after_a_restart() => Reopen(terminal: false);

    internal static void Reopen(bool terminal) => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-test-");
        using var server = new ScriptedServer();
        using var web = new MorePagesTests.SlowPlace();
        var store = new SettingsStore(folder.FullName);
        var config = server.Config();
        ChatApp Open(Settings settings) =>
            new(settings, store, new MemorySecretStore(), new Irc.Net.MemorySecurePromiseStore(), new HistoryStore(null), new Listener())
            {
                DataFolder = folder.FullName,
                UsualLogFolder = folder.FullName,
                MayCheckForUpdates = false,
                WebHandler = web,
                Pace = Irc.Net.SendPace.None,
            };

        const string Text = "one\ntwo\nthree\nfour";
        try
        {
            Task? sending = null;
            try
            {
                await using var app = Open(new Settings { Networks = [config] });
                app.Preferences.UserModes = "+i";
                app.Preferences.UploadSite = "https://files.example.org/";
                app.Preferences.LongPaste = LongPaste.Upload;
                app.Preferences.PasteAsksFrom = 3;
                app.Uploads.Finished += (_, _) => { };
                var network = app.Networks.Single();
                try
                {
                    await network.ConnectAsync();
                    await server.Accept();
                    await server.Expect("MODE me +i");
                    var ann = network.OpenChat("ann");
                    if (terminal)
                    {
                        sending = Writing.SendLongAsync(ann, Text, PasteChoice.Upload, () => { });
                    }
                    else
                    {
                        var box = new TestBox();
                        var writing = new Writing(app, new Answers(), box);
                        writing.Show(ann);
                        writing.Put(Text);
                        sending = writing.SendAsync();
                        Assert.Empty(box.Text);
                    }

                    Assert.Equal(Text, Assert.Single(app.Uploads.Running).Text);
                    Assert.True(await Writing.MayLeaveAsync(app, _ => Task.FromResult(false)));
                    Assert.Null(await app.SaveNowAsync());
                }
                finally
                {
                    server.Hang();
                }
            }
            finally
            {
                web.Answer.SetResult(new HttpResponseMessage { Content = new StringContent("https://files.example.org/a") });
                if (sending is not null)
                {
                    await sending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                }
            }

            await using var next = Open(store.Load());
            var chat = next.Networks.Single(n => n.Config.Id == config.Id).OpenChat("ann");
            Assert.Equal(Text, chat.Draft);
            var again = new TestBox();
            new Writing(next, new Answers(), again).Show(chat);
            Assert.Equal(Text, again.Text);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    [Theory]
    [InlineData(true, "")]
    [InlineData(true, "hello")]
    [InlineData(false, "")]
    [InlineData(false, "hello")]
    public void A_reply_that_could_not_be_sent_comes_to_its_box_once(bool shown, string before) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Show(cats);
        writing.Put(before);
        box.Put(before, 0);
        if (!shown)
        {
            writing.Show(app.Network.Server);
        }

        cats.Give("my reply");
        if (!shown)
        {
            Assert.Equal("", box.Text);
            writing.Show(cats);
        }

        var all = before.Length == 0 ? "my reply" : "hello my reply";
        Assert.Equal(all, box.Text);
        Assert.Empty(cats.Waiting);
        if (before.Length == 0 || shown)
        {
            Assert.Equal(before.Length == 0 ? all.Length : 0, box.Caret);
        }

        writing.Show(app.Network.Server);
        writing.Show(cats);
        Assert.Equal(all, box.Text);
    });

    [Fact]
    public void A_reply_waits_for_the_right_channel_of_a_buffer() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        var dogs = app.Network.Open("#dogs", ConversationKind.Channel);
        var own = app.App.AddWindow("pets", Levels.None)!;
        app.App.Hold(own, cats);
        app.App.Hold(own, dogs);
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Show(cats);
        writing.Put("hello");
        dogs.Give("to dogs");
        Assert.Equal("hello", box.Text);
        writing.Show(dogs);
        Assert.Equal(("hello to dogs", 5), (box.Text, box.Caret));
        writing.Show(cats);
        writing.Show(dogs);
        Assert.Equal("hello to dogs", box.Text);
    });

    /// <summary>A message box that isn't there.</summary>
    internal sealed class TestBox : ITextBox
    {
        public string Text { get; private set; } = "";

        public int Caret { get; private set; }

        public (int Start, int Length) Selection { get; set; }

        /// <summary>What was read of it, with a + when it waits for something else.</summary>
        public List<string> Heard { get; } = [];

        public void Put(string text, int caret) => (Text, Caret, Selection) = (text, caret, (caret, 0));

        public void Read(string text, bool waits = false) => Heard.Add((waits ? "+" : "") + text);
    }

    [Fact]
    public void Each_conversation_keeps_its_own_text() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        var (ann, bob) = (app.Network.OpenChat("ann"), app.Network.OpenChat("bob"));
        writing.Show(ann);
        writing.Put("for ann");
        writing.Show(bob);
        Assert.Equal("", box.Text);
        writing.Put("for bob");
        writing.Show(ann);
        Assert.Equal("for ann", box.Text);
        Assert.Equal("for bob", bob.Draft);
    });

    [Fact]
    public void Without_any_network_a_command_leaves_the_box_too() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(settings: new Settings { Networks = [] });
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Put("/join #cats");
        await writing.SendAsync();
        Assert.Equal("", box.Text);
        Assert.True(writing.GoBack(1));
        Assert.Equal("/join #cats", box.Text);

        // A message is still to be sent, and a password isn't to be seen again.
        writing.Put("hello");
        await writing.SendAsync();
        Assert.Equal("hello", box.Text);
        writing.Put("/msg NickServ identify hunter2");
        await writing.SendAsync();
        Assert.Equal("", box.Text);
        Assert.False(writing.GoBack(1));
    });

    [Theory]
    [InlineData("so good", 3, 4, '\u0002', "", "so \u0002good\u0002", "Bold")]
    [InlineData("so \u0002good\u0002", 3, 6, '\u0002', "", "so good", "Bold off")]
    [InlineData("\u0002\u001dgood\u001d\u0002", 0, 8, '\u001d', "", "\u0002good\u0002", "Bold off")]
    [InlineData("so good", 3, 4, '\u0003', "04", "so \u000304good\u0003", "Bold")]
    [InlineData("4 cats", 0, 1, '\u0003', "04", "\u000304\u0002\u00024\u0003 cats", "Bold")]
    [InlineData("so ", 3, 0, '\u0002', "", "so \u0002", "Bold")]
    [InlineData("so \u0002good", 8, 0, '\u0002', "", "so \u0002good\u0002", "Bold off")]
    [InlineData("so \u0002good\u000f", 9, 0, '\u0002', "", "so \u0002good\u000f\u0002", "Bold")]
    public void What_is_selected_gets_formatting_and_loses_it_again(string text, int start, int length, char code, string value, string expected, string said) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        box.Put(text, 0);
        box.Selection = (start, length);
        writing.Format(code, "Bold", value);
        Assert.Equal(expected, box.Text);
        Assert.Equal(said, app.Listener.Said[^1].TrimStart('!', ' '));
    });

    [Fact]
    public void The_formatting_at_the_caret_can_be_heard() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        string At(int caret, string text)
        {
            box.Put(text, caret);
            writing.SayFormatting();
            return app.Listener.Said[^1].TrimStart('!', ' ');
        }

        const string Text = "one \u0002two\u0002";
        Assert.Equal("Plain text", At(0, ""));
        Assert.Equal("Plain text", At(4, Text));
        Assert.Equal("bold", At(5, Text));
        Assert.Equal("bold", At(7, Text));
        Assert.Equal("Plain text", At(Text.Length, Text));
        Assert.Contains("red", At(3, "\u000304words"), StringComparison.OrdinalIgnoreCase);

        // It is among the actions, for a shortcut.
        app.App.Current = app.Network.Server;
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        actions.All.Single(a => a.Id == "say_formatting").Run();
        Assert.Equal(["say formatting"], window.Did);
    });

    [Fact]
    public void The_style_is_that_of_the_caret_or_of_all_that_is_selected() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        Assert.False(writing.StyleNow.Bold);
        box.Put("a \u0002bold \u001dboth\u0002 b", 0);
        void At(int start, int length, bool isBold, bool isItalic)
        {
            box.Selection = (start, length);
            Assert.Equal((isBold, isItalic), (writing.StyleNow.Bold, writing.StyleNow.Italic));
        }

        At(1, 0, false, false);
        At(4, 0, true, false);
        At(10, 0, true, true);
        At(3, 4, true, false);
        At(3, 9, true, false);
        At(0, 9, false, false);
        At(9, 4, true, true);
    });

    [Fact]
    public void Going_elsewhere_with_a_command_is_not_writing_there() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var writing = new Writing(app.App, new Answers(), new TestBox());
        var (ann, bob, sent) = (app.Network.OpenChat("ann"), app.Network.OpenChat("bob"), 0);
        app.App.Current = ann;
        writing.Show(ann);
        app.App.PropertyChanged += (_, _) => writing.Show(app.App.Current);
        writing.Sent += () => sent++;
        writing.Put("/query bob");
        await writing.SendAsync();
        Assert.Same(bob, app.App.Current);
        Assert.Equal(0, sent);
    });

    [Fact]
    public void What_was_sent_can_be_gone_back_to() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        var ann = app.Network.OpenChat("ann");
        writing.Show(ann);
        var sent = 0;
        writing.Sent += () => sent++;
        foreach (var command in new[] { "/echo one", "/echo two" })
        {
            writing.Put(command);
            await writing.SendAsync();
            Assert.Equal("", box.Text);
        }

        Assert.Equal(2, sent);
        writing.Put("half");
        Assert.True(writing.GoBack(1));
        Assert.Equal("/echo two", box.Text);
        Assert.True(writing.GoBack(1));
        Assert.Equal("/echo one", box.Text);
        Assert.False(writing.GoBack(1));
        Assert.True(writing.GoBack(-1));
        Assert.True(writing.GoBack(-1));
        Assert.Equal("half", box.Text);
        Assert.False(writing.GoBack(-1));
    });

    [Fact]
    public void A_pasted_command_is_asked_about() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (box, dialogs) = (new TestBox(), new Answers());
        var writing = new Writing(app.App, dialogs, box);
        var ann = app.Network.OpenChat("ann");
        writing.Show(ann);
        Paste(writing, box, "/echo one");
        await writing.SendAsync();
        Assert.StartsWith("You pasted this command:", Assert.Single(dialogs.Asked), StringComparison.Ordinal);
        Assert.Equal("/echo one", box.Text);
        dialogs.Chooses.Enqueue(true);
        await writing.SendAsync();
        Assert.Equal(("", 2), (box.Text, dialogs.Asked.Count));

        // It can be meant as a message, which nobody can send here. Then it stays, and nothing was run.
        var before = ann.Lines.Count;
        Paste(writing, box, "/echo five");
        dialogs.Chooses.Enqueue(false);
        await writing.SendAsync();
        Assert.Equal("//echo five", box.Text);
        Assert.DoesNotContain(ann.Lines.Skip(before), l => l.PlainText == "five");
        dialogs.Asked.RemoveAt(2);
        writing.Put("");

        // What was typed runs at once, and so does everything without the setting.
        writing.Put("/echo two");
        await writing.SendAsync();
        app.App.Preferences.AsksAboutPastedCommands = false;
        Paste(writing, box, "/echo three");
        await writing.SendAsync();
        Assert.Equal(2, dialogs.Asked.Count);
        Assert.Contains("three", ann.Lines[^1].PlainText, StringComparison.Ordinal);
    });

    [Theory]
    [InlineData("/nosuchcommandatall")]
    [InlineData("/lastlog -nosuchoption")]
    [InlineData("/whois bob")]
    public void A_command_leaves_the_box_also_when_it_fails(string command) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Show(app.Network.OpenChat("ann"));
        writing.Put(command);
        await writing.SendAsync();
        Assert.Equal("", box.Text);
        Assert.True(writing.GoBack(1));
        Assert.Equal(command, box.Text);
        Assert.False(await Commands.TypedAsync(app.App, app.App.Current ?? app.Network.Server, command));
    });

    [Fact]
    public void Many_lines_are_only_sent_after_a_yes() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.PasteAsksFrom = 3;
        var (box, answers) = (new TestBox(), new Answers());
        var writing = new Writing(app.App, answers, box);
        writing.Show(app.Network.OpenChat("ann"));
        writing.Put("one\ntwo\nthree");
        await writing.SendAsync();
        Assert.Contains("3 messages", Assert.Single(answers.Asked), StringComparison.Ordinal);
        Assert.Equal("one\ntwo\nthree", box.Text);
    });

    [Fact]
    public void A_choice_in_the_settings_takes_the_place_of_the_question() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        (app.App.Preferences.PasteAsksFrom, app.App.Preferences.LongPaste) = (3, LongPaste.OneLine);
        var (box, answers) = (new TestBox(), new Answers());
        var writing = new Writing(app.App, answers, box);
        writing.Show(app.Network.OpenChat("ann"));
        writing.Put("one\ntwo\nthree");
        await writing.SendAsync();
        Assert.Empty(answers.Asked);

        // It can't be sent without a connection, so it comes back as it was to be sent.
        Assert.Equal("one two three", box.Text);
    });

    [Fact]
    public void One_long_line_is_asked_about_as_the_messages_it_makes() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.PasteAsksFrom = 3;
        var (box, answers) = (new TestBox(), new Answers());
        var writing = new Writing(app.App, answers, box);
        writing.Show(app.Network.OpenChat("ann"));
        writing.Put(string.Join(' ', Enumerable.Repeat("words", 300)));
        await writing.SendAsync();
        Assert.Contains("messages to ann", Assert.Single(answers.Asked), StringComparison.Ordinal);
        Assert.NotEqual("", box.Text);
    });

    /// <summary>Types as someone would, letter by letter.</summary>
    [Theory]
    [InlineData("one", 0, "/echo ", true)]
    [InlineData("/ec one", 3, "ho", true)]
    [InlineData("/", 1, "echo one", true)]
    [InlineData("echo one", 0, "/", true)]
    [InlineData("/echo ", 6, "one", false)]
    [InlineData("/echo two", 6, "one /and ", false)]
    [InlineData("/echo", 5, " one", false)]
    public void It_counts_whether_the_name_of_the_command_was_pasted(string typed, int at, string pasted, bool asks) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (box, dialogs) = (new TestBox(), new Answers());
        var writing = new Writing(app.App, dialogs, box);
        writing.Show(app.Network.OpenChat("ann"));
        Type(writing, box, typed);
        box.Put(box.Text, at);
        Paste(writing, box, pasted);

        // What is typed after it changes nothing.
        box.Put(box.Text, box.Text.Length);
        Type(writing, box, " more");
        dialogs.Chooses.Enqueue(true);
        await writing.SendAsync();
        Assert.Equal(asks ? 1 : 0, dialogs.Asked.Count);
        Assert.Equal("", box.Text);
    });

    [Fact]
    public void A_command_stays_pasted_through_what_is_done_to_it() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (box, dialogs) = (new TestBox(), new Answers());
        var writing = new Writing(app.App, dialogs, box);
        var (ann, bob) = (app.Network.OpenChat("ann"), app.Network.OpenChat("bob"));
        writing.Show(ann);
        Type(writing, box, "/echo before");
        await writing.SendAsync();
        Paste(writing, box, "/echo one");

        // Another paste, and writing in the middle of its name.
        Paste(writing, box, " two");
        box.Put(box.Text, 3);
        Type(writing, box, "x");
        Set(writing, box, "/echo one two", 3);
        await AsksAsync();

        // Going to another conversation, sending there and back. What is typed there isn't asked about.
        writing.Show(bob);
        Type(writing, box, "/echo two");
        var asked = dialogs.Asked.Count;
        await writing.SendAsync();
        Assert.Equal(asked, dialogs.Asked.Count);
        writing.Show(ann);
        await AsksAsync();

        // Another window, going through what was sent before, and something added while another is open.
        Assert.True(writing.GoBack(1));
        Assert.True(writing.GoBack(-1));
        await AsksAsync();
        writing.Show(bob);
        ann.Draft += " https://example.org/1";
        var other = new Writing(app.App, dialogs, new TestBox());
        other.Show(ann);
        asked = dialogs.Asked.Count;
        await other.SendAsync();
        Assert.Equal(asked + 1, dialogs.Asked.Count);
        writing.Show(ann);
        await AsksAsync();

        // Taking it out and typing the same is typing.
        Set(writing, box, "", 0);
        Type(writing, box, "/echo one");
        asked = dialogs.Asked.Count;
        await writing.SendAsync();
        Assert.Equal((asked, ""), (dialogs.Asked.Count, box.Text));

        async Task AsksAsync()
        {
            var (before, text) = (dialogs.Asked.Count, box.Text);
            await writing.SendAsync();
            Assert.Equal((before + 1, text), (dialogs.Asked.Count, box.Text));
        }
    });

    [Fact]
    public void Undo_brings_a_pasted_command_back_as_one() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (box, dialogs) = (new TestBox(), new Answers());
        var writing = new Writing(app.App, dialogs, box);
        writing.Show(app.Network.OpenChat("ann"));
        Paste(writing, box, "/echo one");
        Set(writing, box, "", 0);
        Undo("/echo one");
        await writing.SendAsync();
        Assert.Single(dialogs.Asked);

        // A step that was never seen by itself.
        Undo("/echo o");
        await writing.SendAsync();
        Assert.Equal(2, dialogs.Asked.Count);

        // What was typed comes back as that.
        writing.Put("");
        Type(writing, box, "/echo two");
        Set(writing, box, "", 0);
        Undo("/echo two");
        await writing.SendAsync();
        Assert.Equal((2, ""), (dialogs.Asked.Count, box.Text));

        void Undo(string text)
        {
            box.Put(text, text.Length);
            writing.WasBroughtBack();
            writing.Changed(isTyped: false);
        }
    });

    [Fact]
    public void Tab_and_suggestions_finish_a_pasted_name_as_pasted() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (box, dialogs) = (new TestBox(), new Answers());
        var writing = new Writing(app.App, dialogs, box);
        writing.Show(app.Network.OpenChat("ann"));
        Paste(writing, box, "/ech");
        Assert.True(writing.Complete(1));
        Assert.StartsWith("/echo", box.Text, StringComparison.Ordinal);
        Type(writing, box, "one");
        await writing.SendAsync();
        Assert.Single(dialogs.Asked);

        // The same after typing it.
        writing.Put("");
        Type(writing, box, "/ech");
        Assert.True(writing.Complete(1));
        Type(writing, box, "one");
        await writing.SendAsync();
        Assert.Single(dialogs.Asked);
    });

    [Fact]
    public void A_command_from_the_last_time_is_asked_about_since_nobody_knows_who_wrote_it() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (box, dialogs) = (new TestBox(), new Answers());
        var ann = app.Network.OpenChat("ann");
        ann.Draft = "/echo one";
        var writing = new Writing(app.App, dialogs, box);
        writing.Show(ann);
        await writing.SendAsync();
        Assert.StartsWith("This command was left here before", Assert.Single(dialogs.Asked), StringComparison.Ordinal);
        Assert.Equal("/echo one", box.Text);
    });

    /// <summary>Changes the text as the user does.</summary>
    private static void Set(Writing writing, TestBox box, string text, int caret)
    {
        box.Put(text, caret);
        writing.Changed(isTyped: false);
    }

    private static void Paste(Writing writing, TestBox box, string text)
    {
        var start = box.Caret;
        box.Put(box.Text[..start] + text + box.Text[start..], start + text.Length);
        writing.WasPasted(start, start + text.Length);
        writing.Changed(isTyped: false);
    }

    private static void Type(Writing writing, TestBox box, string text)
    {
        foreach (var letter in text)
        {
            box.Put(box.Text[..box.Caret] + letter + box.Text[box.Caret..], box.Caret + 1);
            writing.Changed(isTyped: true);
        }
    }

    [Fact]
    public void Suggestions_come_while_typing_and_the_keyboard_chooses_from_them() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        ShownSuggestions? shown = null;
        writing.Suggestions.Changed += s => shown = s;
        writing.Show(app.Network.OpenChat("ann"));
        Type(writing, box, "hello");
        Assert.Null(shown);
        box.Put("", 0);
        Type(writing, box, "/jo");
        Assert.StartsWith("/join", shown!.Rows[0], StringComparison.Ordinal);
        Assert.Equal(-1, shown.Chosen);
        Assert.StartsWith("Tab to use it", shown.Keys, StringComparison.Ordinal);

        // Enter means sending as long as nothing was chosen.
        Assert.False(writing.EnterTakesSuggestion());
        Assert.True(writing.Suggestions.Move(1));
        Assert.Equal(0, shown!.Chosen);
        Assert.Contains((OperatingSystem.IsMacOS() ? "Return" : "Enter") + " to use it", app.Listener.Said[^1], StringComparison.Ordinal);
        Assert.True(writing.EnterTakesSuggestion());
        Assert.StartsWith("/join", box.Text, StringComparison.Ordinal);
        Assert.Null(shown);
        Assert.False(writing.EnterTakesSuggestion());
    });

    [Fact]
    public void Suggestions_go_when_the_caret_does_or_they_are_put_away() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Show(app.Network.OpenChat("ann"));
        Type(writing, box, "/jo");
        writing.Moved();
        Assert.True(writing.Suggestions.IsOpen);
        box.Put(box.Text, 1);
        writing.Moved();
        Assert.False(writing.Suggestions.IsOpen);
        Assert.False(writing.Suggestions.Move(1));
        box.Put("", 0);
        Type(writing, box, "/jo");
        Assert.True(writing.Suggestions.Hide());
        Assert.False(writing.Suggestions.Hide());
        Assert.Equal("/jo", box.Text);
        app.App.Preferences.ShowsSuggestions = false;
        Type(writing, box, "i");
        Assert.False(writing.Suggestions.IsOpen);
    });

    [Fact]
    public void The_first_suggestion_is_spoken_once_when_nobody_types_and_only_if_wanted() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Suggestions.Pause = TimeSpan.FromMilliseconds(30);
        writing.Show(app.Network.OpenChat("ann"));
        app.Listener.Said.Clear();
        Type(writing, box, "/joi");
        Assert.Empty(app.Listener.Said);

        // Other programs can be busy on the same computer, so there is time for it.
        for (var i = 0; i < 100 && app.Listener.Said.Count == 0; i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        // Without the sign that it cuts off what is being said.
        Assert.StartsWith("join", Assert.Single(app.Listener.Said), StringComparison.Ordinal);
        app.Listener.Said.Clear();
        (app.App.Preferences.SpeaksSuggestions, app.App.Preferences.TellsSuggestionKeys) = (false, false);
        Type(writing, box, "n");
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Empty(app.Listener.Said);
    });

    [Fact]
    public void Enter_uses_the_first_suggestion_only_where_that_is_wanted_and_does_something() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.EnterTakesSuggestion = true;
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Show(app.Network.OpenChat("ann"));
        Type(writing, box, "/joi");
        Assert.True(writing.EnterTakesSuggestion());
        Assert.StartsWith("/join", box.Text, StringComparison.Ordinal);
        var text = box.Text;
        Assert.False(writing.EnterTakesSuggestion());
        Assert.Equal(text, box.Text);

        // The start of a nick too, and a whole one is sent.
        writing.Put("");
        Type(writing, box, "@an");
        Assert.True(writing.EnterTakesSuggestion());
        Assert.Contains("ann", box.Text, StringComparison.Ordinal);
        Assert.False(writing.EnterTakesSuggestion());
    });

    [Fact]
    public void Only_what_comes_into_the_box_is_read_and_never_what_leaves_it() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        var (ann, bob) = (app.Network.OpenChat("ann"), app.Network.OpenChat("bob"));
        List<string> Take()
        {
            List<string> all = [.. box.Heard];
            box.Heard.Clear();
            return all;
        }

        writing.Show(ann);
        writing.Put("/echo one");
        await writing.SendAsync();
        Assert.Equal("", box.Text);
        Assert.Empty(Take());

        // Up and Down read what comes, also when that is nothing.
        writing.GoBack(1);
        Assert.Equal(["/echo one"], Take());
        writing.GoBack(-1);
        Assert.Equal([""], Take());

        // A draft comes after the name of its conversation.
        writing.Put("for ann");
        writing.Show(bob);
        Assert.Empty(Take());
        writing.Show(ann);
        Assert.Equal(["+for ann"], Take());
        writing.InsertName("joe");
        Assert.Equal(["joe"], Take());

        // Tab says what it chose, which can be more than what came into the box.
        writing.Put("/whoi");
        app.Listener.Take();
        writing.Complete(1);
        Assert.Empty(Take());
        Assert.NotEmpty(app.Listener.Take());
    });

    [Fact]
    public void Tab_finishes_commands_and_says_what_it_chose() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Show(app.Network.OpenChat("ann"));
        app.Listener.Take();
        writing.Put("/whoi");
        Assert.True(writing.Complete(1));
        Assert.StartsWith("/whois", box.Text, StringComparison.Ordinal);
        Assert.NotEmpty(app.Listener.Take());

        // The first Tab after a word that nothing fits says so, and the next leaves the box.
        writing.Put("zzzz");
        Assert.True(writing.Complete(1));
        Assert.Contains("! No match", app.Listener.Take());
        Assert.False(writing.Complete(1));
        writing.Put("");
        Assert.False(writing.Complete(1));
    });

    [Fact]
    public void Tab_says_that_there_is_nothing_more_before_it_leaves_the_box() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Show(app.Network.OpenChat("ann"));

        // What is said, or null when Tab goes on to the next control.
        string? Tab(string? typed = null, int by = 1)
        {
            if (typed is not null)
            {
                writing.Put(typed);
            }

            app.Listener.Take();
            return writing.Complete(by) ? Assert.Single(app.Listener.Take()).TrimStart('!', ' ') : null;
        }

        // The same again, as if it was typed anew.
        for (var time = 0; time < 2; time++)
        {
            Assert.Equal("highlight_word", Tab("/beep hi"));
            Assert.Equal("/beep highlight_word ", box.Text);
            Assert.Equal("No more matches", Tab());
            Assert.Equal("/beep highlight_word ", box.Text);
            Assert.Null(Tab());
        }

        // What can follow comes first.
        Assert.Equal("tab_completion", Tab("/set tab_comp"));
        Assert.Contains(Tab(), new[] { "on", "off" });

        // A space that the user typed, and Shift+Tab, go on right away.
        Assert.Equal("highlight_word", Tab("/beep hi"));
        Assert.Null(Tab(by: -1));
        Assert.Equal("No match", Tab("hi zz"));
        Assert.Null(Tab());
        Assert.Null(Tab("hello "));
        Assert.Null(Tab(""));
    });

    [Fact]
    public void Names_and_formatting_go_where_the_caret_is() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var box = new TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Show(app.Network.OpenChat("ann"));
        writing.InsertName("bob");
        Assert.StartsWith("bob", box.Text, StringComparison.Ordinal);
        Assert.EndsWith(" ", box.Text, StringComparison.Ordinal);
        writing.Put("hello");
        writing.InsertName("bob");
        Assert.Equal("hello bob ", box.Text);
        writing.Put("hello");
        box.Selection = (1, 3);
        writing.Format('\u0002', "Bold", "");
        Assert.Equal("h\u0002ell\u0002o", box.Text);
        writing.Put("see");
        writing.InsertText("https://example.org/a");
        Assert.Equal("see https://example.org/a ", box.Text);
    });
}

public sealed class MorePagesTests
{
    private sealed class Files(string? open) : Answers, IDialogs
    {
        Task<string?> IDialogs.OpenFileAsync(string title, params string[] types) => Task.FromResult(open);
    }

    [Fact]
    public void Help_has_every_command_and_says_how_it_is_used() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var pages = MorePages.CommandHelp(app.App);
        Assert.True(pages.IsReading);
        var lists = pages.All.SelectMany(p => p.Tabs).Select(t => t.Fields.OfType<ListField>().Single()).ToList();
        Assert.All(Commands.Offered(app.App), c => Assert.Contains(lists.SelectMany(l => l.Rows), r => r.StartsWith($"/{c.Name}: ", StringComparison.Ordinal)));
        var form = pages.All[0].Tabs[0];
        var about = form.Fields.OfType<TextField>().Single();
        var part = form.Fields.OfType<ListField>().Single();
        part.Selected = part.Rows.ToList().FindIndex(r => r.StartsWith("/part: ", StringComparison.Ordinal));
        Assert.Contains("\nSee also join", about.Value, StringComparison.Ordinal);
        part.Selected = 0;
        var before = about.Value;
        Assert.NotEmpty(before);
        form.Fields.OfType<ListField>().Single().Selected = 1;
        Assert.NotEqual(before, about.Value);
    });

    [Fact]
    public void Help_has_the_commands_of_scripts_too() => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-help-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "scripts"));
            await File.WriteAllTextAsync(Path.Combine(folder, "scripts", "wave.js"), "applecat.command('wave', { about: 'Waves', run() {} });", TestContext.Current.CancellationToken);
            await using var app = new TestApp(folder: folder);
            app.App.Settings.Extensions["wave"] = new ExtensionConfig { IsOn = true };
            app.App.Extensions.Start();
            var page = MorePages.CommandHelp(app.App).All.Single(p => p.Title == "From scripts and plugins");
            Assert.Equal(["wave", "/wave: Waves"], page.Tabs[0].Fields.OfType<ListField>().Single().Rows);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public void Names_in_the_list_say_what_is_not_as_usual() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var chat = app.Network.OpenChat("ann");
        Assert.Equal("ann", MorePages.NameOf(chat));
        Assert.Equal("", MorePages.UnreadOf(chat));
        Assert.StartsWith(app.Network.Title + " (", MorePages.NameOf(app.Network.Server), StringComparison.Ordinal);
        Assert.Equal("Not connected", MorePages.StatusOf(app.App, null));
    });

    [Fact]
    public void A_file_that_is_no_backup_changes_nothing() => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-test");
        try
        {
            var file = Path.Combine(folder.FullName, "no.zip");
            await File.WriteAllTextAsync(file, "no backup", TestContext.Current.CancellationToken);
            var dialogs = new Files(file);
            Assert.False(await MorePages.RestoreAsync(dialogs, folder.FullName, _ => throw new InvalidOperationException()));
            Assert.Contains("nothing was changed", Assert.Single(dialogs.Said), StringComparison.Ordinal);
            Assert.Single(folder.EnumerateFileSystemInfos());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    [Fact]
    public void A_channel_from_the_list_is_only_joined_when_chosen() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var answers = new Answers();
        await MorePages.ListChannelsAsync(answers, app.Network, "cats");
        Assert.Contains("Channels on", Assert.Single(answers.Asked), StringComparison.Ordinal);
        Assert.Contains("Not connected", answers.Said);
        Assert.DoesNotContain(app.Network.Conversations, c => c.Kind == ConversationKind.Channel);
    });

    [Fact]
    public void What_waits_for_one_channel_of_a_buffer_comes_when_that_one_is_typed_to() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (cats, dogs) = (app.Network.Open("#cats", ConversationKind.Channel), app.Network.Open("#dogs", ConversationKind.Channel));
        var own = app.App.AddWindow("pets", Levels.None)!;
        app.App.Hold(own, cats);
        app.App.Hold(own, dogs);
        var box = new WritingTests.TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Show(cats);
        writing.Put("hello");
        Writing.AddTo(dogs, "https://example.org/1");
        Writing.AddTo(dogs, "https://example.org/2");
        Assert.Equal("hello", box.Text);
        writing.Show(dogs);
        Assert.Equal(("hello https://example.org/1 https://example.org/2 ", ""), (box.Text, dogs.Draft));

        // Once is enough.
        writing.Put("");
        writing.Show(cats);
        writing.Show(dogs);
        Assert.Equal("", box.Text);
        Writing.AddTo(cats, "https://example.org/3");
        writing.Show(cats);
        Assert.Equal("https://example.org/3 ", box.Text);
    });

    /// <summary>A place for files that answers when the test says so.</summary>
    internal sealed class SlowPlace : HttpMessageHandler
    {
        public TaskCompletionSource<HttpResponseMessage> Answer { get; } = new();

        public bool WasAsked { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            WasAsked = true;
            return Answer.Task;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_paste_stops_if_the_buffer_closes_before_it_can_start(bool beforeQuestion) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        using var web = new SlowPlace();
        await using var app = new TestApp(server.Config(), web: web) { Server = server };
        app.App.Preferences.UploadSite = "https://files.example.org/";
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "connected");
        var first = app.Network.OpenChat("ann");
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        app.App.Current = first;
        if (beforeQuestion)
        {
            await app.Network.CloseAsync(first);
        }
        else
        {
            window.Next.Enqueue(pages =>
            {
                _ = app.Network.CloseAsync(first);
                return true;
            });
        }

        web.Answer.SetResult(new HttpResponseMessage { Content = new StringContent("https://files.example.org/photo") });
        await actions.OfferPictureAsync(first, [1, 2, 3]);
        Assert.True(first.IsClosed);
        Assert.Equal(beforeQuestion ? 0 : 1, window.Asked.Count);
        Assert.Contains("The buffer closed, so nothing was sent", window.Said);
        Assert.False(web.WasAsked);
    });

    [Fact]
    public void A_folder_is_not_a_file_to_send() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        app.App.Current = app.Network.OpenChat("ann");
        var folder = Directory.CreateDirectory(app.App.DataFolder);
        await actions.OfferAsync([folder.FullName]);
        Assert.Contains("Folders can't be sent", window.Said);
        Assert.Empty(window.Asked);
    });

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void A_paste_names_and_reaches_the_buffer_it_started_in(bool isPicture, bool beforeQuestion) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        using var web = new SlowPlace();
        await using var app = new TestApp(server.Config(), web: web) { Server = server };
        app.App.Preferences.UploadSite = "https://files.example.org/";
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "connected");
        var first = app.Network.OpenChat("ann");
        var second = app.Network.OpenChat("bob");
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        app.App.Current = first;
        window.Agrees.Enqueue(true);
        window.WhenAsked = _ =>
        {
            app.App.Current = second;
            return Task.CompletedTask;
        };

        // A picture has a window, to describe it in.
        string? question = null;
        window.Next.Enqueue(pages =>
        {
            question = Assert.IsType<NoteField>(pages.StartField).Text;
            app.App.Current = second;
            return true;
        });
        Conversation? received = null;
        app.App.Uploads.Finished += (where, _) => received = where;
        web.Answer.SetResult(new HttpResponseMessage { Content = new StringContent("https://files.example.org/photo") });
        var where = window.Shown;
        if (beforeQuestion)
        {
            app.App.Current = second;
        }

        if (isPicture)
        {
            await actions.OfferPictureAsync(where, [1, 2, 3]);
        }
        else
        {
            var file = Path.Combine(Directory.CreateDirectory(app.App.DataFolder).FullName, "cats.txt");
            await File.WriteAllTextAsync(file, "Cats");
            await actions.OfferAsync(where, [file]);
        }

        Assert.Same(second, app.App.Current);
        if (!beforeQuestion)
        {
            await app.Until(() => received is not null, "the agreed upload started");
        }

        var description = isPicture ? "the picture, 3 bytes," : "cats.txt";
        Assert.StartsWith($"Send {description} to ann through files.example.org?", isPicture ? question : Assert.Single(window.Asked), StringComparison.Ordinal);
        await app.Until(() => received is not null, "the upload is done");
        Assert.Same(first, received);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_failure_after_uploading_returns_the_text_or_the_link(bool closed) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        using var web = new SlowPlace();
        await using var app = new TestApp(server.Config(), web: web) { Server = server };
        app.App.Preferences.UploadSite = "https://files.example.org/";
        app.App.Preferences.LongPaste = LongPaste.Upload;
        app.App.Preferences.PasteAsksFrom = 3;
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "connected");
        var ann = app.Network.OpenChat("ann");
        var box = new WritingTests.TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Show(ann);
        const string Text = "one\ntwo\nthree\nfour";
        const string Link = "https://files.example.org/new";
        writing.Put(Text);
        app.App.Uploads.Finished += (_, _) => throw new IOException("box is gone");
        var sending = writing.SendAsync();
        Assert.Empty(box.Text);
        if (closed)
        {
            await app.Network.CloseAsync(ann);
        }

        web.Answer.SetResult(new HttpResponseMessage { Content = new StringContent(Link) });
        if (closed)
        {
            await sending;
            Assert.Contains(app.Network.Server.Lines, l => l.Text.Contains(Link, StringComparison.Ordinal));
        }
        else
        {
            await Assert.ThrowsAsync<IOException>(() => sending);
            Assert.Equal(Text, box.Text);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_long_text_that_could_not_be_uploaded_is_never_lost(bool goesElsewhere) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        using var web = new SlowPlace();
        await using var app = new TestApp(server.Config(), web: web) { Server = server };
        app.App.Preferences.UploadSite = "https://files.example.org/";
        app.App.Preferences.LongPaste = LongPaste.Upload;
        app.App.Preferences.PasteAsksFrom = 3;
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "it is connected");
        var (ann, bob) = (app.Network.OpenChat("ann"), app.Network.OpenChat("bob"));
        var box = new WritingTests.TestBox();
        var writing = new Writing(app.App, new Answers(), box);
        writing.Show(ann);
        writing.Put("one\ntwo\nthree\nfour");
        var sending = writing.SendAsync();
        Assert.Equal("", box.Text);

        // The user goes on writing before it is known.
        writing.Put("second");
        if (goesElsewhere)
        {
            writing.Show(bob);
        }

        web.Answer.SetException(new HttpRequestException("no"));
        await sending;
        writing.Show(ann);
        Assert.Equal("second", box.Text);
        Assert.Contains(ann.Lines, l => l.Text == "Your long text is kept. The Up key brings it back");
        Assert.True(writing.GoBack(1));
        Assert.Equal("one\ntwo\nthree\nfour", box.Text);
    });
}
