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

/// <summary>Updates without the web.</summary>
internal sealed class TestUpdates : IProgramUpdates
{
    public string Version => "0.1.0";

    public ProgramRelease? Newer { get; set; } = new("0.2.0", false, "### Added\n\n- **Cats**", new("https://example.org/page"), new("https://example.org/file"), 5, "00");

    public ProgramRelease? Found { get; private set; }

    public string NoneNewer => "Nothing newer";

    public string? WhyNot { get; init; }

    public string? WhyNotInstall { get; set; }

    public string? Trouble { get; set; }

    public Func<IProgress<int>, CancellationToken, Task> Gets { get; set; } = static (_, _) => Task.CompletedTask;

    public int Installed { get; private set; }

    public Task<string?> CheckAsync()
    {
        Found = Trouble is null ? Newer : null;
        return Task.FromResult(Trouble);
    }

    public string Skip(ProgramRelease release) => "Skipped " + release.Version;

    public Task GetAsync(ProgramRelease release, IProgress<int> progress, CancellationToken cancellation) => Gets(progress, cancellation);

    public void Install() => Installed++;
}

// The script editor has one list of open scripts for the whole program.
[CollectionDefinition(nameof(UpdatePagesTests), DisableParallelization = true)]
[Collection(nameof(UpdatePagesTests))]
public sealed class UpdatePagesTests
{
    private static (ButtonAction Update, ButtonAction Skip, ButtonAction Web, NoteField Progress) Parts(Pages pages)
    {
        var fields = pages.All[0].Tabs[0].Fields;
        Assert.Empty(fields.OfType<ButtonsField>());
        var buttons = pages.Extras;
        return (buttons[0], buttons[1], buttons[2], fields.OfType<NoteField>().Single());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_upload_that_cannot_be_saved_can_stop_a_restart(bool update) => OneThread.Run(async () =>
    {
        using var web = new MorePagesTests.SlowPlace();
        await using var app = new TestApp(web: web);
        app.App.Preferences.PasteSite = "paste.rs";
        var ann = app.Network.OpenChat("ann");
        ann.IsKept = false;
        var updates = new TestUpdates();
        var window = new TestWindow(app.App) { Updates = updates };
        using var actions = new ChatActions(app.App, window);
        IClientActions client = actions;
        var sending = app.App.Uploads.PasteAsync(ann, "one\ntwo");
        try
        {
            Assert.Same(ann, Assert.Single(app.App.Uploads.UnsavedTexts).Where);
            window.Agrees.Enqueue(false);
            var answer = update ? await client.UpdateAsync()! : await client.RestoreBackupAsync("saved.zip", "")!;
            Assert.False(answer.IsDone);
            Assert.Equal(0, updates.Installed);
            Assert.Contains("this is cut off: a long text for ann", Assert.Single(window.Asked), StringComparison.Ordinal);
            if (update)
            {
                window.Agrees.Enqueue(false);
                await UpdatePages.CheckAsync(window, updates, static _ => { }, app.App);
                await Parts(window.Opened[^1]).Update.Run();
                Assert.Equal(2, window.Asked.Count);
                Assert.Equal(0, updates.Installed);
            }
        }
        finally
        {
            web.Answer.SetException(new HttpRequestException("failed"));
            await sending;
        }
    });

    [Fact]
    public async Task What_is_newer_is_shown_and_installed_only_when_the_user_says_so()
    {
        var (answers, updates) = (new Answers(), new TestUpdates());
        await UpdatePages.CheckAsync(answers, updates, answers.Browse);
        var pages = Assert.Single(answers.Opened);
        Assert.Equal("AppleCat 0.2.0 is available", pages.Title);
        var (update, _, _, progress) = Parts(pages);
        Assert.StartsWith("You have 0.1.0.", pages.All[0].Tabs[0].Fields.OfType<TextField>().Single().Value, StringComparison.Ordinal);
        Assert.False(progress.IsShown);
        Assert.Equal(0, updates.Installed);

        // While it is downloaded, it can't be started twice.
        var done = new TaskCompletionSource();
        updates.Gets = (_, _) => done.Task;
        var running = update.Run();
        Assert.False(update.CanRun!());
        Assert.True(progress.IsShown);
        done.SetResult();
        await running;
        Assert.Equal(1, updates.Installed);
    }

    [Fact]
    public async Task Trouble_is_told_and_it_can_be_tried_again()
    {
        var (answers, updates) = (new Answers(), new TestUpdates { Trouble = "No web" });
        await UpdatePages.CheckAsync(answers, updates, answers.Browse);
        Assert.Equal("No web", answers.Said[^1]);
        updates.Trouble = null;
        updates.Newer = null;
        await UpdatePages.CheckAsync(answers, updates, answers.Browse);
        Assert.Equal("Nothing newer", answers.Said[^1]);
        Assert.Empty(answers.Opened);

        updates.Newer = new TestUpdates().Newer;
        await UpdatePages.CheckAsync(answers, updates, answers.Browse);
        var (update, skip, _, _) = Parts(answers.Opened[0]);
        updates.Gets = static (_, _) => throw new InvalidDataException("The download isn't complete.");
        await update.Run();
        Assert.Equal(0, updates.Installed);
        Assert.True(update.CanRun!());
        await skip.Run();
        Assert.Equal("Skipped 0.2.0", answers.Said[^1]);
    }

    [Fact]
    public async Task Closing_the_window_stops_the_download()
    {
        var (answers, updates) = (new Answers(), new TestUpdates { Gets = static (_, stop) => Task.Delay(Timeout.Infinite, stop) });
        await UpdatePages.CheckAsync(answers, updates, answers.Browse);
        var running = Parts(answers.Opened[0]).Update.Run();
        answers.Opened[0].OnClosed();
        await running.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal("Update canceled", answers.Said[^1]);
        Assert.Equal(0, updates.Installed);
    }

    [Fact]
    public async Task A_copy_that_cannot_be_replaced_says_why()
    {
        var (answers, updates) = (new Answers(), new TestUpdates { WhyNot = "It was built here" });
        await UpdatePages.CheckAsync(answers, updates, answers.Browse);
        Assert.False(Parts(answers.Opened[0]).Update.CanRun!());
        Assert.Contains("It was built here.", answers.Opened[0].All[0].Tabs[0].Fields.OfType<TextField>().Single().Value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Canceling_for_unsaved_changes_keeps_the_update_ready(bool command) => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-update-");
        try
        {
            await using var app = new TestApp(folder: folder.FullName);
            var updates = new TestUpdates();
            var window = new TestWindow(app.App) { Updates = updates };
            IClientActions actions = new ChatActions(app.App, window);
            var path = app.App.Extensions.ScriptPath("own");
            Directory.CreateDirectory(app.App.Extensions.ScriptFolder);
            File.WriteAllText(path, "// one\n");
            ScriptEditor.Open(window, app.App, "own");
            Directory.Move(app.App.Extensions.ScriptFolder, app.App.Extensions.ScriptFolder + "-aside");
            var editor = Assert.Single(window.Opened);
            try
            {
                editor.All.Single().Tabs.Single().Fields.OfType<CodeField>().Single().Value = "// two\n";
                const string Ready = "AppleCat isn't updated yet. The new version is ready";
                window.Agrees.Enqueue(false);
                if (command)
                {
                    var answer = await actions.UpdateAsync()!;
                    Assert.Equal((false, Ready), (answer.IsDone, answer.Text));
                }
                else
                {
                    await UpdatePages.CheckAsync(window, updates, static _ => { });
                    var update = Parts(window.Opened[^1]).Update;
                    await update.Run();
                    Assert.Equal(Ready, window.Said[^1]);
                    Assert.True(update.CanRun!());
                }

                Assert.Equal(0, updates.Installed);
                Assert.StartsWith("own has changes", Assert.Single(window.Asked), StringComparison.Ordinal);
                window.Agrees.Enqueue(true);
                if (command)
                {
                    Assert.Equal("AppleCat restarts to update to 0.2.0", (await actions.UpdateAsync()!).Text);
                }
                else
                {
                    await Parts(window.Opened[^1]).Update.Run();
                }

                Assert.Equal(2, window.Asked.Count);
                Assert.Equal(1, updates.Installed);
            }
            finally
            {
                editor.OnClosed();
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_update_can_have_to_wait_after_the_download(bool command) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        const string Wait = "Another copy is still open";
        var updates = new TestUpdates();
        updates.Gets = (progress, _) =>
        {
            progress.Report(100);
            updates.WhyNotInstall = Wait;
            return Task.CompletedTask;
        };
        var window = new TestWindow(app.App) { Updates = updates };
        if (command)
        {
            var answer = await ((IClientActions)new ChatActions(app.App, window)).UpdateAsync()!;
            Assert.Equal((false, Wait), (answer.IsDone, answer.Text));
        }
        else
        {
            await UpdatePages.CheckAsync(window, updates, static _ => { });
            var (update, _, _, progress) = Parts(Assert.Single(window.Opened));
            await update.Run();
            Assert.Equal(Wait, window.Said[^1]);
            Assert.True(update.CanRun!());
            await Task.Yield();
            Assert.Equal(Wait, progress.Text);
        }

        Assert.Equal(0, updates.Installed);
        Assert.Empty(window.Asked);
    });

    [Fact]
    public void The_commands_do_the_same_where_there_are_updates() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var updates = new TestUpdates();
        IClientActions actions = new ChatActions(app.App, new TestWindow(app.App) { Updates = updates });
        Assert.True(actions.Can(ClientAbility.Updates));
        Assert.Contains(actions.Actions, a => a.Name == "update");
        Assert.Equal("Skipped 0.2.0", (await actions.SkipUpdateAsync()!).Text);
        Assert.Equal("AppleCat restarts to update to 0.2.0", (await actions.UpdateAsync()!).Text);
        Assert.Equal(1, updates.Installed);

        // Where the system updates it, nothing of this is offered.
        actions = new ChatActions(app.App, new TestWindow(app.App));
        Assert.False(actions.Can(ClientAbility.Updates));
        Assert.DoesNotContain(actions.Actions, a => a.Name == "update");
        Assert.Null(actions.UpdateAsync());
    });
}
