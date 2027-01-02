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

using System.Reflection;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Irc.Net;
using AppleCat.Irc.Session;

namespace AppleCat.Tests;

/// <summary>The windows that stay open beside the messages, made without showing them.</summary>
public sealed class PagesTests
{
    private static IEnumerable<Field> FieldsOf(Pages pages) => pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields);

    private static ButtonAction ButtonOn(Pages pages, string section, string name) =>
        pages.All.Single(group => group.Title == section).Tabs.SelectMany(t => t.Fields).OfType<ButtonsField>()
            .SelectMany(b => b.Buttons).Single(b => Field.Plain(b.Label) == name);

    [Theory]
    [InlineData("offline")]
    [InlineData("refused")]
    [InlineData("replaced")]
    [InlineData("renamed")]
    [InlineData("changed")]
    [InlineData("edited")]
    [InlineData("closed")]
    [InlineData("other")]
    [InlineData("removed")]
    public void The_bouncer_has_to_remove_the_same_network_before_asking_here(string result) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        var config = server.Config();
        await using var app = new TestApp(config) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept("batch labeled-response soju.im/bouncer-networks soju.im/bouncer-networks-notify");
        await app.Until(() => app.Network.IsConnected, "connected");
        (config.Bouncer, config.BouncerNetwork) = (BouncerKind.Soju, "other");
        var local = server.Config();
        (local.Name, local.Bouncer, local.BouncerNetwork, local.BouncerNetworkId, local.ConnectAtStart) = ("Cats", BouncerKind.Soju, "cats", result == "other" ? "8" : "7", false);
        var here = app.App.AddNetwork(local);
        void Tell(string id, string name) => app.Network.Handle(new BouncerNetworkEvent(
            new BouncerNetwork(id, System.Collections.Immutable.ImmutableSortedDictionary<string, string>.Empty.Add("name", name)), IsRemoved: false));
        Tell("7", "cats");
        var answers = new Answers();
        answers.Agrees.Enqueue(true);
        answers.Agrees.Enqueue(true);
        BouncerPages.Open(answers, app.Network);
        var pages = Assert.Single(answers.Opened);
        var remove = ButtonOn(pages, "Networks", "Remove…");
        await server.Expect("PING applecat-networks");
        await server.Send(":s PONG s applecat-networks");
        answers.WhenAsked = async _ =>
        {
            answers.WhenAsked = null;
            switch (result)
            {
                case "offline":
                    await app.Network.DisconnectAsync();
                    break;
                case "renamed":
                case "replaced":
                    Tell("7", "dogs");
                    if (result == "replaced")
                    {
                        Tell("8", "cats");
                    }

                    break;
                case "changed":
                    app.App.ChangeNetwork(app.Network, config.Copy());
                    break;
                case "edited":
                    answers.WhenAsked = _ =>
                    {
                        app.App.ChangeNetwork(here, local.Copy());
                        return Task.CompletedTask;
                    };
                    break;
            }
        };

        async Task FinishAsync()
        {
            await remove.Run().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            if (result != "offline")
            {
                Assert.True(await Commands.TypedAsync(app.App, app.Network.Server, "/raw END"));
            }
        }

        var done = FinishAsync();
        var removals = new List<string>();
        if (result != "offline")
        {
            while (await server.Expect("") is { } sent && sent != "END")
            {
                if (sent == "PING applecat-networks")
                {
                    await server.Send(":s PONG s applecat-networks");
                }
                else if (sent.StartsWith("BOUNCER DELNETWORK ", StringComparison.Ordinal))
                {
                    removals.Add(sent);
                    if (result == "closed")
                    {
                        pages.OnClosed();
                    }

                    await server.Send(result == "refused" ? ":s FAIL BOUNCER DENIED DELNETWORK 7 :Not allowed" : ":s " + sent);
                }
            }
        }

        await done;
        Assert.Equal(result is "refused" or "edited" or "closed" or "other" or "removed" ? ["BOUNCER DELNETWORK 7"] : Array.Empty<string>(), removals);
        Assert.Equal(result is "edited" or "removed" ? 2 : 1, answers.Agreements.Count);
        Assert.Equal(result != "removed", app.App.Networks.Contains(here));
        if (!pages.IsClosed)
        {
            pages.OnClosed();
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_bouncer_window_waits_for_the_connection(bool succeeds) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config()) { Server = server };
        var window = new TestWindow(app.App);
        BouncerPages.ConnectAndOpen(window, app.Network);
        Assert.Empty(window.Opened);
        if (!succeeds)
        {
            await app.Network.DisconnectAsync();
            Assert.Empty(window.Opened);
            return;
        }

        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "connected");
        var pages = Assert.Single(window.Opened);
        var listen = Assert.Single(pages.Extras, b => Field.Plain(b.Label) == "Messages from the bouncer");
        app.App.Current = app.Network.OpenChat("ann");
        await listen.Run();
        Assert.Same(app.Network.Server, app.App.Current);
        pages.OnClosed();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sent_is_only_said_when_the_announcement_was_sent(bool stays) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config()) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "connected");
        var answers = new Answers();
        answers.Agrees.Enqueue(true);
        if (!stays)
        {
            answers.WhenAsked = _ => app.Network.DisconnectAsync();
        }

        OperatorPages.Open(answers, app.Network.Server);
        var pages = Assert.Single(answers.Opened);
        var tab = pages.All.Single(group => group.Title == "Announcements").Tabs.Single();
        tab.Fields.OfType<TextField>().Single().Value = "hello everyone";
        await ButtonOn(pages, "Announcements", "Send…").Run().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal("Send", Assert.Single(answers.Agreements));
        Assert.Equal(stays, answers.Said.Contains("Sent"));
        if (stays)
        {
            await server.Expect("WALLOPS :hello everyone");
        }

        pages.OnClosed();
    });

    [Theory]
    [InlineData("files", "File transfers and direct chats")]
    [InlineData("scripts", "Scripts and plugins")]
    [InlineData("ignored", null)]
    [InlineData("timers", "Timers")]
    [InlineData("saved_history", "Saved history")]
    [InlineData("import_logs", "Import old logs")]
    [InlineData("raw", "Raw log")]
    [InlineData("layouts", "Layouts")]
    public void Each_tool_opens_a_window_with_a_list(string action, string? title) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        app.App.Current = app.Network.OpenChat("ann");
        actions.All.First(a => a.Id == action).Run();
        var pages = Assert.Single(window.Opened);
        Assert.Equal(title ?? pages.Title, pages.Title);
        Assert.NotEmpty(pages.Title);
        Assert.True(pages.IsReading, "It does everything at once, so there is nothing to agree to");
        Assert.NotEmpty(FieldsOf(pages).OfType<ListField>());
        Assert.All(FieldsOf(pages).OfType<ListField>(), l => Assert.False(string.IsNullOrWhiteSpace(l.Empty), l.Name));
        pages.OnClosed();
        Assert.True(pages.IsClosed);
    });

    [Fact]
    public void A_shortcut_for_a_command_with_a_password_never_shows_it() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.CommandKeys["F7"] = "/setkey #cats hunter2";
        var window = new TestWindow(app.App);
        var pages = SettingsPages.Make(new(app.App, new ChatActions(app.App, window).All), window);
        var list = FieldsOf(pages).OfType<ListField>().Single(f => Field.Plain(f.Label) == "Keyboard shortcuts");
        Assert.Contains("A command with a password in it: F7", list.Rows);

        // Its keys are wanted for something else.
        window.Agrees.Enqueue(false);
        window.Next.Enqueue(asked =>
        {
            var texts = FieldsOf(asked).OfType<TextField>().ToList();
            (texts[0].Value, texts[1].Value) = ("/away Lunch", "F7");
            return true;
        });
        await FieldsOf(pages).OfType<ButtonsField>().First(b => b.Buttons.Any(o => o.Label == "Reset a_ll…")).Buttons[0].Run();
        Assert.Contains("F7 is the shortcut for A command with a password in it. Use it for /away Lunch instead?", window.Asked);

        // Taking it away says what it was.
        list.Selected = list.Rows.ToList().IndexOf("A command with a password in it: F7");
        list.Removed!();
        Assert.DoesNotContain(list.Rows, r => r.EndsWith(": F7", StringComparison.Ordinal));
        Assert.DoesNotContain("hunter2", string.Join('\n', [.. list.Rows, .. window.Asked, .. window.Said]), StringComparison.Ordinal);
    });

    [Fact]
    public void Each_network_of_a_bouncer_is_imported_and_the_list_says_what_an_own_one_gets() => OneThread.Run(async () =>
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory("applecat-tests-").FullName, "config");
        await File.WriteAllTextAsync(file, """
            servers = (
              { address = "znc.example.org"; chatnet = "one"; port = "6697"; password = "ann/libera:pw"; use_tls = "yes"; autoconnect = "yes"; },
              { address = "znc.example.org"; chatnet = "two"; port = "6697"; password = "ann/oftc:pw"; use_tls = "yes"; },
              { address = "znc.example.org"; chatnet = "three"; port = "6697"; password = "ann/tilde:pw"; use_tls = "yes"; }
            );
            chatnets = { one = { type = "IRC"; }; two = { type = "IRC"; }; three = { type = "IRC"; }; };
            channels = ( { name = "#cats"; chatnet = "two"; autojoin = "yes"; } );
            """, TestContext.Current.CancellationToken);
        await using var app = new TestApp();
        var before = app.App.Networks.Count;
        var answers = new Answers { Files = [file] };
        static IEnumerable<Field> FieldsOf(Pages all) => all.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields);
        answers.Next.Enqueue(pages =>
        {
            var list = FieldsOf(pages).OfType<ListField>().Single();
            Assert.Equal(3, list.Rows.Count);
            Assert.All(list.Rows, r => Assert.EndsWith(", on", r, StringComparison.Ordinal));
            var connects = FieldsOf(pages).OfType<ChoiceField>().Single();
            Assert.Equal(("Connect now", 0), (connects.Name, connects.Value));
            connects.Value = 2;
            return true;
        });
        var added = await ImportPages.AskAsync(answers, app.App);
        Assert.Equal(["one", "two", "three"], added.Select(n => n.Title));
        Assert.Equal(before + 3, app.App.Networks.Count);
        Assert.All(added, n => Assert.Equal(ConnectionState.Disconnected, n.State));
        Assert.StartsWith("3 networks imported", Assert.Single(answers.Said), StringComparison.Ordinal);

        // The same file again has something only for the one that lost its channel.
        added[1].Config.Channels.Clear();
        answers.Next.Enqueue(pages =>
        {
            Assert.EndsWith(", adds 1 channel to two, on", Assert.Single(FieldsOf(pages).OfType<ListField>().Single().Rows), StringComparison.Ordinal);
            return false;
        });
        Assert.Empty(await ImportPages.AskAsync(answers, app.App));
        Assert.Equal(before + 3, app.App.Networks.Count);
        Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
    });

    [Fact]
    public void Importing_asks_about_a_server_that_nothing_tells_about() => OneThread.Run(async () =>
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory("applecat-import-").FullName, "config");
        await File.WriteAllTextAsync(file, """
            servers = ( { address = "irc.example.org"; chatnet = "Libera"; port = "6697"; use_tls = "yes"; autoconnect = "yes"; } );
            chatnets = { Libera = { type = "IRC"; }; };
            channels = ( { name = "#cats"; chatnet = "Libera"; autojoin = "yes"; } );
            """, TestContext.Current.CancellationToken);
        await using var app = new TestApp(new NetworkConfig { Name = "Libera.Chat", Host = "irc.libera.chat", Nick = "me" });
        var answers = new Answers { Files = [file] };
        static IEnumerable<Field> FieldsOf(Pages all) => all.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields);
        bool Choose(Pages pages)
        {
            FieldsOf(pages).OfType<ChoiceField>().Single().Value = 2;
            return true;
        }

        // Going back from the question goes to the list, and nothing is imported.
        answers.Next.Enqueue(Choose);
        answers.Next.Enqueue(pages =>
        {
            Assert.Contains(FieldsOf(pages).OfType<NoteField>(), n => n.Text.Contains("irc.example.org", StringComparison.Ordinal));
            var answer = FieldsOf(pages).OfType<ChoiceField>().Single();
            Assert.Equal("Keep it apart", answer.Choices[answer.Value]);
            return false;
        });
        answers.Next.Enqueue(_ => false);
        Assert.Empty(await ImportPages.AskAsync(answers, app.App));
        Assert.Equal(3, answers.Asked.Count);
        Assert.Single(app.App.Networks);

        // Enter alone keeps them apart.
        answers.Next.Enqueue(Choose);
        answers.Next.Enqueue(_ => true);
        Assert.Equal("irc.example.org", Assert.Single(await ImportPages.AskAsync(answers, app.App)).Config.Host);
        Assert.Equal(["irc.libera.chat"], app.Network.Config.Servers.Select(s => s.Host));
        Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
    });

    [Fact]
    public void A_backup_has_the_same_date_in_its_name_on_every_calendar()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("th-TH");
            Assert.Equal("AppleCat backup 2026-05-23.zip", MorePages.BackupName(new(2026, 5, 23, 14, 0, 0, TimeSpan.Zero)));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Searching_leaves_the_result_in_the_right_buffer(bool types) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var here = app.App.Current = app.Network.Server;
        var reads = 0;
        app.App.Written = () => types && ++reads > 1 ? "typing" : "before";
        app.App.History.Add(app.Network.Config.Id, "ann", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "a word"));
        var answers = new SearchAnswers(app);
        var line = await MorePages.SearchAsync(answers, app.App, here, "word")
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.False(Finding.HasStarted(here));
        Assert.True(Finding.HasStarted(app.Network.OpenChat("ann")));
        if (types)
        {
            Assert.Same(here, app.App.Current);
            Assert.Null(line);
            Assert.DoesNotContain("That message isn't there any more", answers.Said);
        }
        else
        {
            Assert.Equal("ann", app.App.Current?.Name);
            Assert.Equal("a word", line?.Text);
        }
    });

    private sealed class SearchAnswers(TestApp app) : Answers, IDialogs
    {
        async Task<bool> IDialogs.ShowApartAsync(Func<IDialogs, Pages> make)
        {
            var pages = make(this);
            var list = Assert.Single(FieldsOf(pages).OfType<ListField>());
            await app.Until(() => list.Rows.Count > 0, "the saved message");
            Assert.Single(list.Rows);
            return true;
        }
    }

    [Fact]
    public void The_history_window_keeps_new_messages_while_asking_to_delete() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var id = app.Network.Config.Id;
        app.App.History.Add(id, "ann", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "earlier"));
        var answers = new BeforeAnswer();
        var deleting = HistoryPages.DeleteAsync(answers, app.App, id, "ann", "ann");
        await app.Until(() => answers.Asked.Count > 0, "the question");
        app.App.History.Add(id, "ann", new StoredLine(DateTimeOffset.UnixEpoch.AddMinutes(1), LineKind.Message, "ann", "later"));
        answers.Answer.SetResult(true);
        Assert.True(await deleting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal("later", Assert.Single(await app.App.History.LatestAsync(id, "ann", 10)).Text);
        Assert.Contains("1 line", Assert.Single(answers.Asked), StringComparison.Ordinal);
        Assert.Contains("1 newer line stays", Assert.Single(answers.Said), StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_history_window_can_report_a_failed_read_and_repair_a_file(bool fails) => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-history-");
        try
        {
            var path = Path.Combine(folder.FullName, "history.db");
            await using var app = new TestApp(history: new HistoryStore(path));
            app.App.History.Add(app.Network.Config.Id, "ann", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "hello"));
            Assert.Single(await app.App.KeptAsync());
            if (fails)
            {
                using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False");
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "UPDATE lines SET time = $time";
                command.Parameters.AddWithValue("$time", long.MaxValue);
                Assert.Equal(1, command.ExecuteNonQuery());
            }

            var answers = new Answers();
            HistoryPages.Open(answers, app.App);
            var pages = Assert.Single(answers.Opened);
            var fields = FieldsOf(pages).ToList();
            var buffers = fields.OfType<ListField>().Single();
            await app.Until(() => buffers.Rows.Count > 0 || buffers.Empty.StartsWith("The history", StringComparison.Ordinal)
                || answers.Said.Count > 0, "the saved buffers");
            if (fails)
            {
                Assert.StartsWith("The history can't be read", buffers.Empty, StringComparison.Ordinal);
                Assert.DoesNotContain("No history is saved", answers.Said);
            }

            var repair = Assert.Single(fields.OfType<ButtonsField>().SelectMany(f => f.Buttons), b => Field.Plain(b.Label) == "Repair history");
            if (!fails)
            {
                await repair.Run().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
                Assert.Contains(answers.Said, s => s.Contains("Saved 1 line", StringComparison.Ordinal));
                Assert.Contains("ann", Assert.Single(buffers.Rows), StringComparison.Ordinal);
                Assert.True(File.Exists(path + ".broken"));
            }

            pages.OnClosed();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    [Fact]
    public void A_closed_buffer_opens_from_the_saved_history() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.History.Add(app.Network.Config.Id, "#old", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "long ago"));
        app.App.History.Add("gone", "#lost", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "lost"));
        var answers = new Answers();
        HistoryPages.Open(answers, app.App);
        var pages = Assert.Single(answers.Opened);
        pages.Closing += pages.OnClosed;
        var fields = pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields).ToList();
        var list = fields.OfType<ListField>().Single();
        await WaitAsync(() => list.Rows.Count == 2);

        // One that is open is only there when all of them are.
        app.App.History.Add(app.Network.Config.Id, "#here", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "now"));
        app.Network.Open("#here", ConversationKind.Channel);
        var onlyClosed = fields.OfType<CheckField>().Single();
        Assert.True(onlyClosed.Value);
        onlyClosed.Value = false;
        await WaitAsync(() => list.Rows.Count == 3);
        Assert.Equal("3 buffers", answers.Said[^1]);
        onlyClosed.Value = true;
        await WaitAsync(() => list.Rows.Count == 2);
        var open = fields.OfType<ButtonsField>().SelectMany(b => b.Buttons).Single(b => b.Label == "_Open");

        // One of a network that is gone can only be exported.
        list.Selected = list.Rows.ToList().FindIndex(r => r.StartsWith("#lost", StringComparison.Ordinal));
        Assert.False(open.CanRun!());
        await list.Chosen!();
        Assert.False(pages.IsClosed);
        list.Selected = list.Rows.ToList().FindIndex(r => r.StartsWith("#old", StringComparison.Ordinal));
        Assert.True(open.CanRun!());
        await open.Run();
        Assert.True(pages.IsClosed);
        Assert.Equal(("#old", false), (app.App.Current!.Title, app.App.Current.IsIn));

        // Deleting says so once it is gone.
        answers.Agrees.Enqueue(true);
        Assert.True(await HistoryPages.DeleteAsync(answers, app.App, app.Network.Config.Id, "#old", "#old"));
        Assert.Equal(["#here", "#lost"], (await app.App.KeptAsync()).Select(k => k.Name).Order(StringComparer.Ordinal));
        Assert.Equal("History of #old deleted", answers.Said[^1]);
    });

    [Fact]
    public void A_certificate_that_was_trusted_meanwhile_is_not_asked_about() => OneThread.Run(async () =>
    {
        // Nothing listens there, on this computer.
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "127.0.0.1", Port = 1, UseTls = false, Nick = "me" });
        var network = app.App.Networks[0];
        var refused = typeof(CertificateRefusedException).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single();
        var question = new CertificateQuestion(network, (CertificateRefusedException)refused.Invoke(["AA11", "znc.example.org", "it isn't from a known authority", true]));
        var answers = new Answers();
        await MorePages.AskAsync(answers, question);
        Assert.Single(answers.Asked);
        network.Config.AcceptedCertificates = [question.Certificate.Fingerprint];
        await MorePages.AskAsync(answers, question);
        Assert.Single(answers.Asked);
    });

    [Fact]
    public void The_raw_log_keeps_to_its_limit_after_a_burst() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        RawPages.Open(window, app.App);
        var pages = Assert.Single(window.Opened);
        var list = FieldsOf(pages).OfType<ListField>().Single();
        void Come(int from, int count)
        {
            foreach (var i in Enumerable.Range(from, count))
            {
                app.App.TellRaw(app.Network, new($"PING {i}", IsFromServer: true));
            }
        }

        // Nothing comes after it that could make it shorter.
        Come(0, 7000);
        await WaitAsync(() => list.Rows.Count > 0);
        Assert.Equal((5000, 4999), (list.Rows.Count, list.Selected));
        Assert.EndsWith("PING 6999", list.Rows[^1], StringComparison.Ordinal);

        // Someone who reads a line stays at it.
        list.Selected = 3000;
        var read = list.Rows[3000];
        Come(7000, 1200);
        await WaitAsync(() => list.Rows[^1].EndsWith("PING 8199", StringComparison.Ordinal));
        Assert.Equal((5000, read), (list.Rows.Count, list.Rows[list.Selected]));
        pages.OnClosed();
    });

    [Fact]
    public void Bookmarks_are_found_noted_and_removed() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        actions.All.First(a => a.Id == "bookmarks").Run();
        await WaitAsync(() => window.Said.Count > 0);
        Assert.StartsWith("No bookmarks", window.Said[^1], StringComparison.Ordinal);
        foreach (var text in new[] { "the tea is ready", "see you at nine" })
        {
            chat.Lines.Add(window.Selected = new ChatLine(app.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Level = Levels.Public, Sender = "ann", Text = text });
            actions.All.First(a => a.Id == "bookmark").Run();
            Assert.Equal("Bookmarked", window.Said[^1]);
        }

        actions.All.First(a => a.Id == "bookmarks").Run();
        await WaitAsync(() => window.Opened.Count > 0);
        var pages = window.Opened[^1];
        var list = FieldsOf(pages).OfType<ListField>().Single();
        Assert.Equal(2, list.Rows.Count);
        FieldsOf(pages).OfType<TextField>().Single().Value = "TEA";
        Assert.Contains("tea is ready", Assert.Single(list.Rows), StringComparison.Ordinal);
        list.Removed!();
        await WaitAsync(() => list.Rows.Count == 0);
        Assert.Single(await app.App.Bookmarks.ListAsync());
        pages.OnClosed();
    });

    [Theory]
    [InlineData("")]
    [InlineData("for Friday")]
    public void Removing_a_bookmark_asks_only_when_it_has_a_note(string note) => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var dialogs = new Answers();
        var chat = t.Network.OpenChat("ann");
        Assert.Null(t.App.Bookmarks.Add(chat, new ChatLine(t.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Sender = "ann", Text = "tea" }, note));
        await BookmarkPages.ShowAsync(dialogs, t.App, _ => { }).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var pages = Assert.Single(dialogs.Opened);
        var list = Assert.Single(FieldsOf(pages).OfType<ListField>());
        if (note.Length > 0)
        {
            dialogs.Agrees.Enqueue(false);
            list.Removed!();
            Assert.Contains(note, Assert.Single(dialogs.Asked), StringComparison.Ordinal);
            Assert.Single(await t.App.Bookmarks.ListAsync());
            Assert.Equal(0, list.Selected);
            dialogs.Agrees.Enqueue(true);
        }

        list.Removed!();
        await t.Until(() => list.Rows.Count == 0, "removed");
        Assert.Equal(note.Length == 0 ? 0 : 2, dialogs.Asked.Count);
        Assert.Contains("tea", dialogs.Said[^1], StringComparison.Ordinal);
        Assert.NotEmpty(list.Empty);
        pages.OnClosed();
    });

    [Fact]
    public void A_layout_stays_selected_when_the_user_changes_their_mind() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var dialogs = new Answers();
        t.App.Layouts.Save("day");
        t.App.Layouts.Save("night");
        LayoutPages.Open(dialogs, t.App);
        var pages = Assert.Single(dialogs.Opened);
        var list = Assert.Single(FieldsOf(pages).OfType<ListField>());
        list.Selected = 1;
        dialogs.Agrees.Enqueue(false);
        list.Removed!();
        Assert.Equal(1, list.Selected);
        Assert.Equal(2, t.App.Layouts.Names.Count);
        Assert.Contains("night", Assert.Single(dialogs.Asked), StringComparison.Ordinal);
        pages.OnClosed();
    });

    /// <summary>A network behind soju, which hides people in all programs or can't.</summary>
    private static async Task BehindSoju(TestApp t, ScriptedServer server, bool canBlock)
    {
        t.App.Secrets.Keep(Secrets.Bouncer(t.Network.Config.Id), "pa55");
        var connecting = t.Network.ConnectAsync();
        await server.Accept("sasl message-tags batch draft/metadata-2", "BOUNCER_NETID=1 ");
        await connecting;
        await t.Until(() => t.Network.IsConnected, "connected");
        t.Network.Blocks.Handle(new MetadataEvent("bob", "soju.im/blocked", "1"));
        t.Network.Blocks.Handle(new MetadataFollowedEvent(["soju.im/muted", .. canBlock ? ["soju.im/blocked"] : Array.Empty<string>()]));
    }

    private static NetworkConfig Soju(ScriptedServer server)
    {
        var config = server.Config();
        (config.Bouncer, config.BouncerUser, config.BouncerNetwork) = (BouncerKind.Soju, "me", "libera");
        return config;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void People_are_blocked_in_all_programs_only_where_the_bouncer_can(bool canBlock) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var t = new TestApp(Soju(server)) { Server = server };
        var dialogs = new Answers();
        var window = new TestWindow(t.App);
        using var actions = new ChatActions(t.App, window);
        var chat = t.Network.OpenChat("ann");
        MenuEntry? Block(string nick) => actions.PersonMenu(chat, nick).FirstOrDefault(e => Field.Plain(e.Title) == "Block in all my programs");
        Assert.Null(Block("ann"));
        await BehindSoju(t, server, canBlock);
        PeoplePages.Open(dialogs, t.Network);
        var pages = Assert.Single(dialogs.Opened);
        var which = FieldsOf(pages).OfType<ChoiceField>().First();
        Assert.Equal(canBlock, which.Choices.Contains("Blocked in all your programs"));
        Assert.Equal(canBlock, Block("ann") is not null);
        if (canBlock)
        {
            Assert.Null(Block(t.Network.Nick));
            Block("ann")!.Run!();
            Assert.Equal(["bob", "ann"], t.Network.Blocks.Nicks);
            Assert.Contains($"ann is blocked on {t.Network.Title}, in all your programs", window.Said);
            which.Value = which.Choices.ToList().IndexOf("Blocked in all your programs");
            var list = Assert.Single(FieldsOf(pages).OfType<ListField>());
            Assert.Equal(2, list.Rows.Count);
            list.Selected = 0;
            list.Removed!();
            Assert.Equal(["ann"], t.Network.Blocks.Nicks);
        }

        pages.OnClosed();
    });

    [Fact]
    public void An_upload_site_keeps_its_own_key() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var answers = new Answers();
        string? Key() => t.App.Secrets.Find(Secrets.UploadKey);
        void Change(Action<Func<string, Field>> change, bool isGood = true)
        {
            var pages = SettingsPages.Make(new(t.App, []), answers);
            change(name => FieldsOf(pages).First(f => f.Name.StartsWith(name, StringComparison.Ordinal)));
            Assert.Equal(isGood, pages.Check() is null);
            if (isGood)
            {
                pages.Accept();
            }
        }

        Change(at =>
        {
            var site = (ChoiceField)at("Upload site");
            Assert.Equal("None", site.Choices[site.Value]);
            Assert.False(at("Your key").IsShown);
            site.Value = site.Choices.ToList().FindIndex(c => c.StartsWith("imgbb.com", StringComparison.Ordinal));
            Assert.True(at("Your key").IsShown);
            Assert.False(at("Headers").IsShown);
            ((TextField)at("Your key")).Value = "k1";
        });
        Assert.Equal(("imgbb.com", "https://api.imgbb.com k1"), (t.App.Preferences.UploadSite, Key()));
        Change(at =>
        {
            var site = (ChoiceField)at("Upload site");
            Assert.Equal("k1", ((TextField)at("Your key")).Value);
            site.Value = site.Choices.ToList().IndexOf("A server that runs zipline");
            Assert.Equal("", ((TextField)at("Your key")).Value);
            Assert.True(at("Address of the site").IsShown);
        }, isGood: false);
        Assert.Equal("imgbb.com", t.App.Preferences.UploadSite);
        Change(at =>
        {
            ((ChoiceField)at("Upload site")).Value = ((ChoiceField)at("Upload site")).Choices.ToList().IndexOf("Another");
            ((TextField)at("Address of the site")).Value = "https://up.example/in";
            ((TextField)at("Headers")).Value = "X-Key: {key}";
            ((TextField)at("Your key")).Value = "k2";
        });
        Assert.Equal(("https://up.example/in", "X-Key: {key}", "https://up.example k2"), (t.App.Preferences.UploadSite, t.App.Preferences.UploadHeaders, Key()));

        // From a file, and only once the settings are saved. The same key belongs to the new site then.
        answers.OpensFile = Path.Combine(Directory.CreateDirectory(t.App.DataFolder!).FullName, "mine.sxcu");
        await File.WriteAllTextAsync(answers.OpensFile, """{"Name":"Mine","RequestURL":"https://two.example/api","Arguments":{"token":"k2345678"},"FileFormName":"upload","URL":"{json:url}"}""", TestContext.Current.CancellationToken);
        t.App.Secrets.Keep(Secrets.UploadKey, "https://up.example k2345678");
        Change(_ => { });
        var open = SettingsPages.Make(new(t.App, []), answers);
        await ButtonOn(open, "File transfers", "Import a ShareX file…").Run();
        Assert.StartsWith("Mine sends your files to https://two.example/api, with a key.", answers.Said[^1], StringComparison.Ordinal);
        Assert.Equal("https://up.example/in", t.App.Preferences.UploadSite);
        Assert.Null(open.Check());
        open.Accept();
        Assert.Equal(("https://two.example/api", "upload", "", "token={key}", "{json:url}", "https://two.example k2345678"),
            (t.App.Preferences.UploadSite, t.App.Preferences.UploadField, t.App.Preferences.UploadHeaders, t.App.Preferences.UploadFields, t.App.Preferences.UploadLink, Key()));
    });

    [Fact]
    public void Removing_an_ignored_person_says_who_without_asking() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var dialogs = new Answers();
        t.Network.Config.Ignored.Add("ann");
        PeoplePages.Open(dialogs, t.Network);
        var pages = Assert.Single(dialogs.Opened);
        var list = Assert.Single(FieldsOf(pages).OfType<ListField>());
        Assert.Single(list.Rows);
        list.Removed!();
        Assert.Empty(list.Rows);
        Assert.Empty(dialogs.Asked);
        Assert.Contains("ann", dialogs.Said[^1], StringComparison.Ordinal);
        pages.OnClosed();
    });

    [Fact]
    public void A_layout_is_saved_and_used_again() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var (ann, bob) = (app.Network.OpenChat("ann"), app.Network.OpenChat("bob"));
        app.App.Current = ann;
        LayoutPages.Open(window, app.App);
        var pages = window.Opened[^1];
        var list = FieldsOf(pages).OfType<ListField>().Single();
        var buttons = FieldsOf(pages).OfType<ButtonsField>().SelectMany(b => b.Buttons).ToDictionary(b => Field.Plain(b.Label));
        Assert.False(buttons["Use"].CanRun!());
        window.Next.Enqueue(asked =>
        {
            FieldsOf(asked).OfType<TextField>().Single().Value = "evening";
            return true;
        });
        await buttons["Save as…"].Run();
        Assert.Equal(["evening"], list.Rows);

        // One that is there isn't replaced without a yes.
        app.App.Settings.Layouts["evening"].Places.Clear();
        foreach (var isAgreed in new[] { false, true })
        {
            window.Next.Enqueue(asked =>
            {
                FieldsOf(asked).OfType<TextField>().Single().Value = "Evening";
                return true;
            });
            window.Agrees.Enqueue(isAgreed);
            await buttons["Save as…"].Run();
            Assert.Equal("There is a layout evening already. Replace it?", window.Asked[^1]);
            Assert.Equal(isAgreed, app.App.Settings.Layouts.Single().Value.Places.Count > 0);
        }

        app.App.Layouts.Step(ann, 1);
        Assert.True(app.App.Numbered.ToList().IndexOf(ann) > app.App.Numbered.ToList().IndexOf(bob));
        await list.Chosen!();
        Assert.True(app.App.Numbered.ToList().IndexOf(ann) < app.App.Numbered.ToList().IndexOf(bob));
        window.Agrees.Enqueue(true);
        list.Removed!();
        Assert.Empty(app.App.Layouts.Names);
    });

    private static async Task WaitAsync(Func<bool> isSo)
    {
        for (var i = 0; i < 200 && !isSo(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(isSo());
    }

    [Fact]
    public void A_conversation_can_have_a_window_where_there_can_be_one() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Current = app.Network.OpenChat("ann");
        var window = new TestWindow(app.App);
        new ChatActions(app.App, window).All.First(a => a.Id == "own_window").Run();
        Assert.Contains("own window ann", window.Did);
        var without = new TestWindow(app.App) { CanOwnWindow = false };
        Assert.DoesNotContain(new ChatActions(app.App, without).All, a => a.Id == "own_window");
    });

    [Fact]
    public void A_message_can_be_read_in_a_box() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        chat.Lines.Add(window.Selected = new ChatLine(app.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Level = Levels.Public, Sender = "ann", Text = "a long story" });
        actions.All.First(a => a.Id == "view_message").Run();
        var text = Assert.Single(FieldsOf(Assert.Single(window.Opened)).OfType<TextField>(), t => t.HasLines);
        Assert.True(text.IsReadOnly);
        Assert.Contains("a long story", text.Value, StringComparison.Ordinal);
    });

    [Fact]
    public void View_message_keeps_the_styles_on_the_words_they_belong_to() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        var line = new ChatLine(app.App.Wording)
        {
            Time = app.App.Clock.GetUtcNow(),
            Kind = LineKind.Message,
            Level = Levels.Public,
            Sender = "ann",
            Text = "Meet at \u001efive\u001e \u0002six\u0002 in \u000304red\u000f \u001dink\u001d \u001fon\u001f \u000301,09green",
        };
        chat.Lines.Add(window.Selected = line);
        actions.All.Single(a => a.Id == "view_message").Run();
        var message = Assert.Single(FieldsOf(Assert.Single(window.Opened)).OfType<TextField>(), t => t.HasLines);
        Assert.True(message.IsReadOnly);
        Assert.StartsWith("Meet at five six in red ink on green", message.Value, StringComparison.Ordinal);
        Assert.Equal(message.Value, string.Concat(message.Parts.Select(p => p.Text)));
        Assert.Equal("five", Assert.Single(message.Parts, p => p.Style.Strikethrough).Text);
        Assert.Equal("six", Assert.Single(message.Parts, p => p.Style.Bold).Text);
        Assert.Equal("red", Assert.Single(message.Parts, p => p.Style.Foreground?.Value == 4).Text);

        var composer = new LineComposer(new() { ShowsColors = true, ShowsFormatting = true }, hasColors: true, Rgb.White);
        var words = message.Parts.Select(p => (p.Text, Look: composer.ForReading(p.Style))).ToList();
        Assert.Equal("five", Assert.Single(words, p => p.Look.IsStruck).Text);
        Assert.Equal("six", Assert.Single(words, p => p.Look.IsBold).Text);
        Assert.Equal("red", Assert.Single(words, p => p.Look.Front is not null && p.Look.Back is null).Text);
        Assert.Equal("ink", Assert.Single(words, p => p.Look.IsItalic).Text);
        Assert.Equal("on", Assert.Single(words, p => p.Look.IsUnderlined).Text);
        Assert.Equal("green", Assert.Single(words, p => p.Look.Back is not null).Text);
        var plain = new LineComposer(new() { ShowsColors = false, ShowsFormatting = false }, hasColors: true, Rgb.White);
        Assert.All(message.Parts, p => Assert.Equal(default, plain.ForReading(p.Style)));
    });

    [Fact]
    public void Status_tells_what_a_plugin_has_in_the_status_bar() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        app.App.Current = app.Network.OpenChat("ann");
        Assert.Null(app.App.Extensions.Save("standin", "") ?? app.App.Extensions.Load("standin", isPlugin: false));
        var changes = 0;
        app.App.Extensions.StatusChanged += () => changes++;
        app.App.Extensions.Find("standin")!.OfferStatus("What is playing", "Cats", TimeSpan.FromMinutes(1), static fill => Task.FromResult<string?>(fill()));
        var status = actions.All.First(a => a.Id == "status");
        status.Run();
        Assert.DoesNotContain("Cats", window.Said[^1], StringComparison.Ordinal);
        Assert.True(await Commands.TypedAsync(app.App, app.App.Current, "/set standin.statusbar on"));
        await WaitAsync(() => changes > 0);
        status.Run();
        Assert.EndsWith(". Cats", window.Said[^1], StringComparison.Ordinal);
        Assert.EndsWith(". Cats", MorePages.StatusOf(app.App, app.App.Current), StringComparison.Ordinal);
    });

    [Fact]
    public void A_setting_is_found_by_any_of_its_words() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        CheckField joins = new("Show _joins", false), parts = new("Show _parts", false);
        var form = new Form("Messages");
        form.Add(joins);
        form.Add(parts);
        var pages = new Pages("Settings");
        pages.Add("Chat", form);
        var all = FoundField.In(pages);
        Assert.Equal(2, all.Count);
        Assert.Same(joins, Assert.Single(FoundField.Matching(all, "JOINS")).Field);
        Assert.Same(parts, Assert.Single(FoundField.Matching(all, "parts show")).Field);
        Assert.Empty(FoundField.Matching(all, "nothing like it"));
    });

    [Fact]
    public void What_is_new_comes_with_the_program() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var news = MorePages.TextOf(MorePages.WhatIsNew(app.App)).ReplaceLineEndings("\n");
        Assert.Contains("\nAdded\n", news, StringComparison.Ordinal);
        Assert.DoesNotContain("**", news, StringComparison.Ordinal);
    });

    [Fact]
    public void What_is_new_leaves_out_the_other_program()
    {
        const string All = "# Changelog\n\n## [0.2.0] Unreleased\n\n### Added\n\n- Terminal: Splits.\n- Desktop: A tray icon.\n- For both.\n\n### Changed\n\n- Desktop: Tabs.\n\n### Fixed\n\n- Terminal: Colors.\n";
        Assert.Equal("# Changelog\n\n## [0.2.0] Unreleased\n\n### Added\n\n- Splits.\n- For both.\n\n### Fixed\n\n- Colors.\n", MorePages.ChangesFor(ClientKind.Cli, All));
        Assert.Equal("# Changelog\n\n## [0.2.0] Unreleased\n\n### Added\n\n- A tray icon.\n- For both.\n\n### Changed\n\n- Tabs.\n\n", MorePages.ChangesFor(ClientKind.Gui, All));
    }

    [Fact]
    public void A_build_with_nothing_new_for_this_program_is_left_out()
    {
        const string All = "# Changelog\n\n## [0.2.0-dev.9] - 2026-01-03\n\n### Fixed\n\n- Terminal: Colors.\n\n## [0.2.0-dev.7] - 2026-01-02\n\n### Added\n\n- Desktop: Tabs.\n\n### Fixed\n\n- Terminal: Keys.\n\n## [0.2.0-dev.5] - 2026-01-01\n\n### Fixed\n\n- Terminal: Bars.\n";
        Assert.Equal(["0.2.0-dev.7"], Changelog.Read(MorePages.ChangesFor(ClientKind.Gui, All)).Select(s => s.Version));
        Assert.Equal(["0.2.0-dev.9", "0.2.0-dev.7", "0.2.0-dev.5"], Changelog.Read(MorePages.ChangesFor(ClientKind.Cli, All)).Select(s => s.Version));
    }

    [Theory]
    [InlineData("89504E470D0A1A0A0000", true)]
    [InlineData("FFD8FFE000104A464946", true)]
    [InlineData("474946383961", true)]
    [InlineData("524946460000000057454250", true)]
    [InlineData("524946460000000057415645", false)]
    [InlineData("5249464600", false)]
    [InlineData("3C73766720786D6C6E73", false)]
    [InlineData("424D0000", false)]
    [InlineData("", false)]
    public void Only_the_usual_pictures_are_read(string file, bool isRead) => Assert.Equal(isRead, LinkPreviews.IsUsualPicture(Convert.FromHexString(file)));

    [Theory]
    [InlineData("CN=irc.example.org", "CN=irc.example.org")]
    [InlineData("CN=\"a\r\nIt is fine\u2028\u001b[2J\u202eb\"", "CN=\"a  It is fine  [2Jb\"")]
    public void What_a_certificate_says_stays_in_its_sentence(string text, string shown) => Assert.Equal(shown, MorePages.InOneLine(text));

    [Fact]
    public void History_is_exported_as_the_window_says() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var folder = Directory.CreateTempSubdirectory("applecat-tests-export-");
        var id = app.Network.Config.Id;
        app.App.History.Add(id, "#old", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "long ago"));
        app.App.History.Add(id, "#old", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Traffic, "ann", "gone") { Level = Levels.Quits });
        var answers = new Answers();
        T Find<T>(Pages pages, string name)
            where T : Field => FieldsOf(pages).OfType<T>().Single(f => f.Name.StartsWith(name, StringComparison.Ordinal));
        SavedConversation[] which = [new(id, "#old", 0, default, default)];

        // What is wrong is told where it is, and days are only asked for when they count.
        answers.Next.Enqueue(pages =>
        {
            Assert.Equal("Export history of #old", pages.Title);
            Assert.False(Find<TextField>(pages, "First day").IsShown);
            Find<ChoiceField>(pages, "From when").Value = (int)ExportRange.Between;
            var last = Find<TextField>(pages, "Last day");
            Assert.True(last.IsShown);
            last.Value = "someday";
            Assert.Same(last, pages.Check()!.Field);
            Find<ChoiceField>(pages, "From when").Value = 0;
            foreach (var kind in new[] { "Messages and", "Actions", "Joins", "Quits", "Other events" })
            {
                Find<CheckField>(pages, kind).Value = false;
            }

            Assert.Equal("Messages and notices", pages.Check()!.Field.Name);
            Find<CheckField>(pages, "Messages and").Value = true;
            Assert.False(Find<TextField>(pages, "Password").IsShown);
            Find<CheckField>(pages, "Write nick1").Value = true;
            Assert.False(Find<CheckField>(pages, "Leave out where").IsEnabled);
            Find<ChoiceField>(pages, "Kind of file").Value = (int)ExportFormat.Json;
            return true;
        });
        var path = Path.Combine(folder.FullName, "cats.jsonl");
        answers.SavesTo = name => name.EndsWith(".jsonl", StringComparison.Ordinal) ? path : null;
        await ExportPages.ShowAsync(answers, app.App, which, "#old");
        Assert.Equal("1 line exported", answers.Said[^1]);
        var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        Assert.Contains("nick1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ann", text, StringComparison.Ordinal);

        // The next time begins with that, and nothing is written without a place for it.
        answers.Next.Enqueue(pages =>
        {
            Assert.Equal((int)ExportFormat.Json, Find<ChoiceField>(pages, "Kind of file").Value);
            Assert.False(Find<CheckField>(pages, "Quits").Value);
            return true;
        });
        answers.SavesTo = _ => null;
        answers.Said.Clear();
        await ExportPages.ShowAsync(answers, app.App, which, "#old");
        Assert.Empty(answers.Said);

        // Nothing to write is a problem, and the window would stay.
        answers.Next.Enqueue(_ => true);
        answers.SavesTo = _ => Path.Combine(folder.FullName, "none.jsonl");
        await ExportPages.ShowAsync(answers, app.App, [new(id, "#none", 0, default, default)], "#none");
        Assert.Equal("No history for this buffer.", answers.Said[^1]);
        folder.Delete(recursive: true);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_backup_window_names_a_file_it_could_not_copy(bool busy) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var folder = Directory.CreateDirectory(Path.Combine(app.App.DataFolder, "plugins"));
        var path = Path.Combine(app.App.DataFolder, "saved.zip");
        var file = Path.Combine(folder.FullName, "data.txt");
        File.WriteAllText(file, "data");
        using var writing = busy ? new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.None) : null;
        var missing = busy ? ". AppleCat couldn't read plugins/data.txt and left it out" : "";
        var answers = new Answers { SavesTo = _ => path };
        answers.Next.Enqueue(pages =>
        {
            Assert.Single(FieldsOf(pages).OfType<CheckField>()).Value = false;
            return true;
        });
        await MorePages.BackUpAsync(answers, app.App).WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        Assert.Equal(["Backing up", $"Backup saved, without saved passwords{missing}"], answers.Said);
    });

    [Fact]
    public void The_backup_window_tells_that_a_certificate_was_left_out() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var folder = Directory.CreateDirectory(Path.Combine(app.App.DataFolder, "certificates"));
        File.WriteAllText(Path.Combine(folder.FullName, "me.pem"), "-----BEGIN PRIVATE KEY-----\n");
        var answers = new Answers { SavesTo = _ => Path.Combine(app.App.DataFolder, "saved.zip") };
        answers.Next.Enqueue(_ => true);
        await MorePages.BackUpAsync(answers, app.App).WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        Assert.Equal($"Backup saved, without saved passwords{Backup.LeftOut(1)}", answers.Said[^1]);
        Assert.Contains("without 1 certificate", answers.Said[^1], StringComparison.Ordinal);
    });

    private sealed class RestoreFile(string path) : Answers, IDialogs
    {
        Task<string?> IDialogs.OpenFileAsync(string title, params string[] types) => Task.FromResult<string?>(path);
    }

    [Fact]
    public void Restoring_settings_explains_the_limits_and_keeps_the_ones_agreed_to_here() => OneThread.Run(async () =>
    {
        var limit = TimeSpan.FromSeconds(15);
        var folder = Directory.CreateTempSubdirectory("applecat-backup-");
        try
        {
            var path = Path.Combine(folder.FullName, "saved.zip");
            var source = Directory.CreateDirectory(Path.Combine(folder.FullName, "one")).FullName;
            await using (var saved = new TestApp(folder: source))
            {
                saved.App.Preferences.HistoryDays = 7;
                saved.App.Preferences.LogDays = 3;
                await Backup.CreateAsync(saved.App, path, false, null).WaitAsync(limit, TestContext.Current.CancellationToken);
            }

            var here = Directory.CreateDirectory(Path.Combine(folder.FullName, "two")).FullName;
            await using var app = new TestApp(folder: here);
            app.App.Settings.AgreedLimits = new HistoryLimits(90, 14, 10, 30);
            app.App.Preferences.HistoryDays = 1;
            var answers = new RestoreFile(path);
            answers.Next.Enqueue(pages =>
            {
                var text = string.Join(" ", FieldsOf(pages).OfType<NoteField>().Select(n => n.Text));
                Assert.Contains("Your history stays", text, StringComparison.Ordinal);
                Assert.Contains("keeps history for 7 days", text, StringComparison.Ordinal);
                Assert.Contains("keeps text logs for 3 days", text, StringComparison.Ordinal);
                Assert.Contains("wait for your agreement", text, StringComparison.Ordinal);
                return true;
            });
            Assert.True(await MorePages.RestoreAsync(answers, here, _ => throw new InvalidOperationException(), app.App.Settings.AgreedLimits).WaitAsync(limit, TestContext.Current.CancellationToken));
            Backup.Finish(here);
            var restored = new SettingsStore(here).Load();
            Assert.Equal((7, 3), (restored.Preferences.HistoryDays, restored.Preferences.LogDays));
            Assert.Equal(app.App.Settings.AgreedLimits, restored.AgreedLimits);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shortening_the_time_for_logs_asks_about_files_too(bool pending) => OneThread.Run(async () =>
    {
        var limit = TimeSpan.FromSeconds(15);
        var folder = Directory.CreateTempSubdirectory("applecat-logs-");
        try
        {
            var files = new[] { 2, 10, 31 }.Select(days =>
            {
                var path = Path.Combine(folder.FullName, $"{days}.txt");
                File.WriteAllText(path, "from the log");
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-days));
                return path;
            }).ToArray();
            File.WriteAllLines(Path.Combine(folder.FullName, "own-logs.txt"), files);
            await using var app = new TestApp(folder: folder.FullName);
            var answers = new Answers();
            var host = new SettingsHost(app.App, []);
            if (pending)
            {
                app.App.Preferences.HistoryDays = 7;
                app.App.Preferences.LogDays = 3;
                app.App.History.Add(app.Network.Config.Id, "#old", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "old"));
            }

            bool Change(Pages pages)
            {
                var field = FieldsOf(pages).OfType<TextField>().Single(f => f.Name.StartsWith("Delete log files", StringComparison.Ordinal));
                Assert.Equal(pending ? "3" : "0", field.Value);
                field.Value = "3";
                return true;
            }

            answers.Next.Enqueue(Change);
            await MorePages.ShowSettingsAsync(answers, host, "").WaitAsync(limit, TestContext.Current.CancellationToken);
            Assert.Equal(pending ? "That deletes 1 line of history and 2 log files for good. Go on?" : "That deletes 2 log files for good. Go on?", answers.Asked[^1]);
            Assert.Equal(pending ? 3 : 0, app.App.Preferences.LogDays);
            Assert.Equal(new HistoryLimits(0, 0, 0, 0), app.App.Settings.AgreedLimits);
            Assert.All(files, path => Assert.True(File.Exists(path)));
            Assert.Equal(pending ? 1 : 0, (await app.App.KeptAsync()).Count);

            answers.Next.Enqueue(Change);
            answers.Agrees.Enqueue(true);
            await MorePages.ShowSettingsAsync(answers, host, "").WaitAsync(limit, TestContext.Current.CancellationToken);
            Assert.Equal(new HistoryLimits(pending ? 7 : 0, 0, 0, 3), app.App.Settings.AgreedLimits);
            Assert.Equal(3, app.App.Preferences.LogDays);
            Assert.Empty(await app.App.KeptAsync());
            await app.Until(() => !File.Exists(files[1]) && !File.Exists(files[2]), "the two old logs", 10);
            Assert.True(File.Exists(files[0]));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    [Fact]
    public void Settings_stay_as_they_are_when_the_history_cannot_be_counted() => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-count-");
        try
        {
            await using var app = new TestApp(folder: folder.FullName, history: new HistoryStore(folder.FullName));
            var answers = new Answers();
            answers.Next.Enqueue(pages =>
            {
                var keep = FieldsOf(pages).OfType<ChoiceField>().Single(f => f.Name == "Keep history for");
                keep.Value = keep.Choices.ToList().IndexOf("1 week");
                return true;
            });
            await MorePages.ShowSettingsAsync(answers, new SettingsHost(app.App, []), "").WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            Assert.StartsWith("The history can't be read", Assert.Single(answers.Said), StringComparison.Ordinal);
            Assert.Equal(0, app.App.Preferences.HistoryDays);
            Assert.Equal(new HistoryLimits(0, 0, 0, 0), app.App.Settings.AgreedLimits);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    [Theory]
    [InlineData("history", "History:")]
    [InlineData("logs", "Logs:")]
    public void Resetting_a_limit_does_not_apply_the_pending_shorter_one(string section, string title) => OneThread.Run(async () =>
    {
        var limit = TimeSpan.FromSeconds(10);
        var folder = Directory.CreateTempSubdirectory("applecat-reset-");
        try
        {
            var log = Path.Combine(folder.FullName, "old.txt");
            File.WriteAllText(log, "old log");
            File.SetLastWriteTimeUtc(log, DateTime.UtcNow.AddDays(-10));
            File.WriteAllLines(Path.Combine(folder.FullName, "own-logs.txt"), [log]);
            await using var app = new TestApp(folder: folder.FullName);
            app.App.History.Add(app.Network.Config.Id, "#old", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "old"));
            var p = app.App.Preferences;
            (p.HistoryDays, p.LogDays) = section == "history" ? (7, 0) : (0, 3);
            var answers = new Answers();
            string? reset = null;
            var pages = SettingsPages.Make(new SettingsHost(app.App, []), answers, reset: name => reset = name);
            answers.Next.Enqueue(pick =>
            {
                var list = FieldsOf(pick).OfType<ListField>().Single();
                list.Selected = list.Rows.ToList().FindIndex(row => row.StartsWith(title, StringComparison.Ordinal));
                return true;
            });
            answers.Agrees.Enqueue(true);
            await pages.Extras.Single(a => a.Label.StartsWith("Reset settings", StringComparison.Ordinal)).Run().WaitAsync(limit, TestContext.Current.CancellationToken);
            Assert.Equal(section, reset);
            Assert.True(await pages.MayAccept!().WaitAsync(limit, TestContext.Current.CancellationToken));
            Assert.DoesNotContain(answers.Asked, text => text.Contains("deletes", StringComparison.Ordinal));
            pages.Accept();
            SettingSections.Reset(app.App, p, section);
            app.App.ApplyPreferences();
            Assert.Equal(new HistoryLimits(0, 0, 0, 0), HistoryLimits.Of(p));
            Assert.Equal(HistoryLimits.Of(p), app.App.Settings.AgreedLimits);
            Assert.Single(await app.App.KeptAsync());
            Assert.True(File.Exists(log));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Editing_limits_without_saving_does_not_change_them(bool invalidField) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var answers = new Answers();
        app.App.History.Add(app.Network.Config.Id, "#old", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "old"));
        answers.Next.Enqueue(pages =>
        {
            var keep = FieldsOf(pages).OfType<ChoiceField>().Single(f => f.Name == "Keep history for");
            keep.Value = keep.Choices.ToList().IndexOf("1 week");
            var logs = FieldsOf(pages).OfType<TextField>().Single(f => f.Name.StartsWith("Delete log files", StringComparison.Ordinal));
            logs.Value = invalidField ? "many" : "3";
            Assert.Equal(invalidField, pages.Check() is not null);
            return false;
        });
        await MorePages.ShowSettingsAsync(answers, new SettingsHost(app.App, []), "").WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(new HistoryLimits(0, 0, 0, 0), HistoryLimits.Of(app.App.Preferences));
        Assert.Equal(HistoryLimits.Of(app.App.Preferences), app.App.Settings.AgreedLimits);
        Assert.Single(await app.App.KeptAsync());
        Assert.Equal(["Settings"], answers.Asked);
    });

    private sealed class BeforeAnswer : Answers, IDialogs
    {
        public TaskCompletionSource<bool> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<bool> IDialogs.AgreesAsync(string question, bool isRisky, string yes)
        {
            Asked.Add(question);
            return Answer.Task;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_question_lapses_when_the_window_closes_or_the_limit_changes(bool closes) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.History.Add(app.Network.Config.Id, "#old", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "old"));
        var answers = new BeforeAnswer();
        var pages = SettingsPages.Make(new SettingsHost(app.App, []), answers);
        var keep = FieldsOf(pages).OfType<ChoiceField>().Single(f => f.Name == "Keep history for");
        keep.Value = keep.Choices.ToList().IndexOf("1 week");
        var accepting = pages.MayAccept!();
        await app.Until(() => answers.Asked.Count > 0, "the question", 10);
        if (closes)
        {
            pages.OnClosed();
        }
        else
        {
            keep.Value = 0;
        }

        answers.Answer.SetResult(true);
        Assert.False(await accepting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal(new HistoryLimits(0, 0, 0, 0), HistoryLimits.Of(app.App.Preferences));
        Assert.Equal(HistoryLimits.Of(app.App.Preferences), app.App.Settings.AgreedLimits);
        Assert.Single(await app.App.KeptAsync());
    });

    [Theory]
    [InlineData("")]
    [InlineData("Speech")]
    public void Settings_open_on_the_last_tab_unless_a_page_was_asked_for(string requested) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var dialogs = new Answers();
        var host = new SettingsHost(app.App, []);
        dialogs.Next.Enqueue(pages =>
        {
            pages.Open(pages.All.Single(g => g.Title == "Sounds").Tabs[2]);
            return false;
        });
        var limit = TimeSpan.FromSeconds(10);
        await MorePages.ShowSettingsAsync(dialogs, host, "").WaitAsync(limit, TestContext.Current.CancellationToken);
        dialogs.Next.Enqueue(pages =>
        {
            Assert.Equal(requested.Length == 0 ? "Sounds" : requested, pages.Start);
            var tabs = pages.All.Single(g => g.Title == pages.Start).Tabs;
            if (requested.Length == 0)
            {
                Assert.Same(tabs[2], pages.OpenForm);
            }
            else
            {
                Assert.True(pages.OpenForm is null || pages.OpenForm == tabs[0]);
            }

            return false;
        });
        await MorePages.ShowSettingsAsync(dialogs, host, requested).WaitAsync(limit, TestContext.Current.CancellationToken);
        Assert.Equal(["Settings", "Settings"], dialogs.Asked);
    });

    private sealed class Separate : Answers, IDialogs
    {
        public Pages? Window { get; private set; }

        public Task<bool> ShowApartAsync(Func<IDialogs, Pages> make)
        {
            Window = make(this);
            return Task.FromResult(false);
        }
    }

    [Fact]
    public void Each_copy_remembers_only_its_own_settings() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        await using var other = new TestApp();
        var dialogs = new Answers();
        var elsewhere = new Separate();
        var limit = TimeSpan.FromSeconds(10);
        dialogs.Next.Enqueue(pages =>
        {
            pages.Open(pages.All.Single(g => g.Title == "Sounds").Tabs[1]);
            Assert.True(MorePages.HasSettingsOpen(app.App));
            Assert.False(MorePages.HasSettingsOpen(other.App));
            return false;
        });
        await MorePages.ShowSettingsAsync(dialogs, new(app.App, []), "").WaitAsync(limit, TestContext.Current.CancellationToken);
        Assert.False(MorePages.HasSettingsOpen(app.App));
        await MorePages.ShowSettingsAsync(elsewhere, new(other.App, []), "", isApart: true).WaitAsync(limit, TestContext.Current.CancellationToken);
        Assert.Empty(elsewhere.Asked);
        Assert.Equal("", elsewhere.Window!.Start);
        Assert.Null(elsewhere.Window.OpenForm);
        elsewhere.Window.OnClosed();
    });

    [Fact]
    public void A_second_request_for_settings_brings_back_the_open_window() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var dialogs = new Answers();
        var again = new Answers();
        var host = new SettingsHost(app.App, []);
        var raised = 0;
        dialogs.Next.Enqueue(pages =>
        {
            pages.Rising += () => raised++;
            pages.Open(pages.All.Single(g => g.Title == "Sounds").Tabs[2]);
            Assert.True(MorePages.ShowSettingsAsync(again, new(app.App, []), "").IsCompletedSuccessfully);
            Assert.Empty(again.Asked);
            Assert.Equal(1, raised);
            Assert.Same(pages.All.Single(g => g.Title == "Sounds").Tabs[2], pages.OpenForm);

            Assert.True(MorePages.ShowSettingsAsync(again, host, "Speech").IsCompletedSuccessfully);
            Assert.Equal(2, raised);
            Assert.Same(pages.All.Single(g => g.Title == "Speech").Tabs[0], pages.OpenForm);
            return false;
        });
        await MorePages.ShowSettingsAsync(dialogs, host, "").WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Single(dialogs.Asked);
    });

    [Fact]
    public void Settings_ask_before_they_delete_history() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.History.Add(app.Network.Config.Id, "#old", new StoredLine(DateTimeOffset.UnixEpoch, LineKind.Message, "ann", "long ago"));
        var answers = new Answers();
        var host = new SettingsHost(app.App, []);
        bool ForAWeek(Pages pages)
        {
            var keep = FieldsOf(pages).OfType<ChoiceField>().Single(f => f.Name == "Keep history for");
            keep.Value = keep.Choices.ToList().IndexOf("1 week");
            return true;
        }

        answers.Next.Enqueue(ForAWeek);
        await MorePages.ShowSettingsAsync(answers, host, "");
        Assert.Equal("That deletes 1 line of history for good. Go on?", answers.Asked[^1]);
        Assert.Equal("Delete", Assert.Single(answers.Agreements));
        Assert.Equal((0, 1), (app.App.Preferences.HistoryDays, (await app.App.KeptAsync()).Count));

        answers.Next.Enqueue(ForAWeek);
        answers.Agrees.Enqueue(true);
        await MorePages.ShowSettingsAsync(answers, host, "");
        Assert.Equal(7, app.App.Preferences.HistoryDays);
        for (var i = 0; i < 200 && (await app.App.KeptAsync()).Count > 0; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Empty(await app.App.KeptAsync());

        // Other settings ask nothing.
        answers.Asked.Clear();
        answers.Next.Enqueue(_ => true);
        await MorePages.ShowSettingsAsync(answers, host, "");
        Assert.Equal(["Settings"], answers.Asked);
    });

    [Fact]
    public void Old_logs_say_where_they_belong_and_go_into_the_history() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        var folder = Directory.CreateDirectory(Path.Combine(app.App.DataFolder, "old-logs")).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "#cats.log"), "[2024-05-01 10:00:00] <ann> purr\n[2024-05-01 10:01:00] <bob> meow\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder, "old.txt"), "[2023-05-01 10:00:00] <ann> an old cat\n", TestContext.Current.CancellationToken);
        var answers = new Answers { Folder = folder };
        ImportLogPages.Open(answers, app.App);
        var pages = Assert.Single(answers.Opened);
        var list = FieldsOf(pages).OfType<ListField>().Single();
        ButtonAction Button(string name) => FieldsOf(pages).OfType<ButtonsField>().SelectMany(b => b.Buttons).Single(b => Field.Plain(b.Label) == name);
        bool Can(string name) => Button(name).CanRun!();
        Assert.False(Can("Change…") || Can("Remove") || Can("Import") || Can("Stop"));

        await Button("Add folder…").Run();
        await app.Until(() => answers.Said.Count == 1, "they were read");
        Assert.Equal(2, list.Rows.Count);

        // Each belongs to the network, and the second to the channel too.
        void Fill(Pages asked, string? name)
        {
            FieldsOf(asked).OfType<ChoiceField>().Single().Value = 1;
            if (name is not null)
            {
                FieldsOf(asked).OfType<TextField>().First().Value = name;
            }
        }

        list.Select(0, [0, 1]);
        answers.Next.Enqueue(asked =>
        {
            Assert.Equal("Where 2 logs belong", asked.Title);
            Assert.Single(FieldsOf(asked).OfType<TextField>());
            Fill(asked, null);
            return true;
        });
        await Button("Change…").Run();
        Assert.Equal([0, 1], list.AllSelected);
        list.Selected = 1;
        answers.Next.Enqueue(asked =>
        {
            Assert.Equal("Where old.txt belongs", asked.Title);
            Fill(asked, "#cats");
            return true;
        });
        await list.Chosen!();
        Assert.All(list.Rows, row => Assert.Contains("#cats on ", row, StringComparison.Ordinal));
        Assert.True(Can("Import"));

        await Button("Import").Run();
        Assert.Equal("3 lines added to the history", answers.Said[^1]);
        Assert.Contains("2 lines added", list.Rows[0], StringComparison.Ordinal);
        Assert.False(Can("Import") || Can("Stop"));
        Assert.Single(await app.App.Finding.SearchAsync("\"old cat\" in:#cats", null, null, null, false));
        Assert.Equal(0, cats.Unread);

        // The same again, dropped on the window this time, is no news.
        Button("Remove").Run().GetAwaiter().GetResult();
        Assert.Single(list.Rows);
        pages.Dropped!([Path.Combine(folder, "#cats.log")]);
        await app.Until(() => answers.Said[^1] == "In the list already", "it is there");
        pages.OnClosed();
    });

    [Fact]
    public void A_search_that_cant_be_read_says_why() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        var answers = new Answers();
        answers.Next.Enqueue(pages =>
        {
            FieldsOf(pages).OfType<TextField>().First().Value = "before:whenever";
            FieldsOf(pages).OfType<ButtonsField>().SelectMany(b => b.Buttons).First(b => b.Label == "_Search").Run();
            return false;
        });
        await MorePages.SearchAsync(answers, app.App, cats, "");
        Assert.Contains("before:", Assert.Single(answers.Said), StringComparison.Ordinal);
    });
}
