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

namespace AppleCat.Tests;

/// <summary>Installing, updating and removing scripts and plugins, and what becomes of what the user made and kept.</summary>
public sealed class ExtensionPagesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-extensions-").FullName;
    private readonly List<CatalogItem> _items = [];
    private readonly OpenWindowTests.Site _site = new();

    public void Dispose()
    {
        _site.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Puts a script on the pretend site, in place of an older one. Gives its package.</summary>
    private async Task<string> OfferAsync(string name, string version, string more = "")
    {
        var path = await PackAsync(name, version, more);
        var package = ExtensionPackage.Open(path);
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        _items.RemoveAll(i => i.Info.Name == name);
        _items.Add(new(package.Info, [.. package.Uses], bytes.Length, Convert.ToHexString(SHA256.HashData(bytes))));
        _site.Files[$"scripts/packages/{name}{ExtensionPackage.Ending}"] = bytes;
        _site.Files["scripts/index.json"] = Encoding.UTF8.GetBytes(new CatalogIndex([.. _items]).Write());
        return path;
    }

    private async Task<string> PackAsync(string name, string version, string more = "")
    {
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, "packages")).FullName, name + ".js");
        await File.WriteAllTextAsync(file, $"// Says {name}.\n// @author cats\n// @version {version}\n{more}", TestContext.Current.CancellationToken);
        ExtensionPackage.OfScript(file).Save(file + ".zip");
        return file + ".zip";
    }

    private TestApp App(HttpMessageHandler? web = null, ISecretStore? secrets = null) => new(folder: Path.Combine(_folder, "data"), web: web ?? _site, secrets: secrets);

    /// <summary>A button of the window, or of the tab with the scripts.</summary>
    private static Task Press(Pages pages, string name) => pages.Extras.Concat(pages.All[0].Tabs[1].Fields.OfType<ButtonsField>().SelectMany(b => b.Buttons))
        .First(b => Field.Plain(b.LabelNow?.Invoke() ?? b.Label) == name).Run();

    private static ListField ListOf(Pages pages, bool isPlugin = false) => pages.All[0].Tabs[isPlugin ? 0 : 1].Fields.OfType<ListField>().Single();

    [Fact]
    public void Update_all_leaves_alone_what_the_user_made_or_changed() => OneThread.Run(async () =>
    {
        foreach (var name in new[] { "greet", "meow", "purr" })
        {
            await OfferAsync(name, "1.0.0");
        }

        await using var app = App();
        var (all, catalog) = (app.App.Extensions, app.App.Catalog);
        Assert.Null(await catalog.RefreshAsync(TestContext.Current.CancellationToken));
        foreach (var name in new[] { "greet", "meow" })
        {
            Assert.Null(await catalog.InstallAsync(catalog.Find(name, isPlugin: false)!, loads: false, stop: TestContext.Current.CancellationToken));
        }

        // One that was changed, and one of the user's own that is only called the same.
        await File.AppendAllTextAsync(all.ScriptPath("greet"), "// Mine now.\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(all.ScriptPath("purr"), "// My own.\n// @version 0.1.0\n", TestContext.Current.CancellationToken);
        foreach (var name in new[] { "greet", "meow", "purr" })
        {
            await OfferAsync(name, "2.0.0");
        }

        var dialogs = new Answers();
        ExtensionPages.Open(dialogs, app.App);
        var pages = dialogs.Opened[^1];
        var list = ListOf(pages);
        await app.Until(() => list.Rows.Any(r => r.Contains("update", StringComparison.Ordinal)), "the updates are there");
        Assert.Equal(["greet 1.0.0, not loaded, update to 2.0.0 available, made or changed here", "meow 1.0.0, not loaded, update to 2.0.0 available", "purr 0.1.0, not loaded"], list.Rows);

        await Press(pages, "Update all");
        Assert.Equal("meow updated to 2.0.0. greet was made or changed here, so Update all leaves it alone", dialogs.Said[^1]);
        Assert.Contains("Mine now", await File.ReadAllTextAsync(all.ScriptPath("greet"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Contains("My own", await File.ReadAllTextAsync(all.ScriptPath("purr"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        await Press(pages, "Update all");
        Assert.Equal("greet was made or changed here, so Update all leaves it alone", dialogs.Said[^1]);
        Assert.Empty(dialogs.Asked);

        // Its own button asks, and Enter alone doesn't agree.
        list.Selected = 0;
        await Press(pages, "Update");
        Assert.Contains("You changed greet since you got it from AppleCat's site", Assert.Single(dialogs.Risky), StringComparison.Ordinal);
        Assert.Contains("Mine now", await File.ReadAllTextAsync(all.ScriptPath("greet"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        dialogs.Agrees.Enqueue(true);
        await Press(pages, "Update");
        Assert.Equal("greet updated to 2.0.0", dialogs.Said[^1]);
        Assert.DoesNotContain("Mine now", await File.ReadAllTextAsync(all.ScriptPath("greet"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Contains("Mine now", await File.ReadAllTextAsync(Path.Combine(all.KeptFolder(isPlugin: false), "greet", "greet.js"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        pages.OnClosed();
    });

    [Fact]
    public void The_window_with_the_site_asks_before_it_replaces_one_of_the_users() => OneThread.Run(async () =>
    {
        await OfferAsync("purr", "1.0.0");
        await using var app = App();
        Directory.CreateDirectory(app.App.Extensions.ScriptFolder);
        var path = app.App.Extensions.ScriptPath("purr");
        await File.WriteAllTextAsync(path, "// My own.\n", TestContext.Current.CancellationToken);
        var held = new OpenWindowTests.Held();
        _ = CatalogPages.ShowAsync(held, app.App, isAtScripts: true);
        await app.Until(() => held.Said.Count > 0, "they are there");
        await held.Press("Install again");
        Assert.Contains("one that you made or changed", Assert.Single(held.Risky), StringComparison.Ordinal);
        Assert.Contains("My own", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        held.Agrees.Enqueue(true);
        await held.Press("Install again");
        Assert.Contains("Says purr", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        held.End(false);
    });

    [Fact]
    public void A_library_from_a_file_takes_the_place_of_one_from_the_site_only_after_a_question() => OneThread.Run(async () =>
    {
        const string Library = "// @kind library\napplecat.provide({});\n";
        await OfferAsync("tally", "1.0.0", Library);
        await OfferAsync("quiz", "1.0.0", "// @uses tally 1.0.0\n");
        await using var app = App();
        var catalog = app.App.Catalog;
        Assert.Null(await catalog.RefreshAsync(TestContext.Current.CancellationToken));
        Assert.Null(await catalog.InstallAsync(catalog.Find("quiz", isPlugin: false)!, loads: false, stop: TestContext.Current.CancellationToken));
        var file = await PackAsync("tally", "99.0.0", Library);
        var dialogs = new Answers();
        string Version() => app.App.Extensions.InfoOf("tally", isPlugin: false).Version;

        dialogs.Next.Enqueue(_ => true);
        await ExtensionPages.InstallAsync(dialogs, app.App, file);
        Assert.Contains("99.0.0 from this file takes its place for quiz", Assert.Single(dialogs.Risky), StringComparison.Ordinal);
        Assert.Equal("1.0.0", Version());

        dialogs.Next.Enqueue(_ => true);
        dialogs.Agrees.Enqueue(true);
        await ExtensionPages.InstallAsync(dialogs, app.App, file);
        Assert.Equal("99.0.0", Version());

        // That one came from a file itself.
        dialogs.Next.Enqueue(_ => true);
        await ExtensionPages.InstallAsync(dialogs, app.App, await PackAsync("tally", "99.1.0", Library));
        Assert.Equal(("99.1.0", 2), (Version(), dialogs.Risky.Count));
    });

    /// <summary>Agrees to the first window, and keeps the next one open.</summary>
    private sealed class Waiting : Answers, IDialogs
    {
        public Pages? Shown { get; private set; }

        Task<bool> IDialogs.ShowAsync(Func<IDialogs, Pages> make)
        {
            if (Next.Count > 0)
            {
                return ShowAsync(make);
            }

            var closed = new TaskCompletionSource<bool>();
            var pages = Shown = make(this);
            void Close()
            {
                pages.OnClosed();
                closed.TrySetResult(false);
            }

            pages.Closing += Close;
            return closed.Task;
        }
    }

    /// <summary>A site that takes its time with one file.</summary>
    private sealed class SlowSite(OpenWindowTests.Site site, string slow) : DelegatingHandler(site)
    {
        public TaskCompletionSource Comes { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsAsked { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.ToString().Contains(slow, StringComparison.Ordinal))
            {
                IsAsked = true;
                await Comes.Task.WaitAsync(cancellationToken);
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }

    [Fact]
    public void Cancel_stops_an_install_while_a_library_is_on_its_way() => OneThread.Run(async () =>
    {
        await OfferAsync("tally", "1.0.0", "// @kind library\napplecat.provide({});\n");
        var quiz = await PackAsync("quiz", "1.0.0", "// @uses tally 1.0.0\n");
        using var slow = new SlowSite(_site, "packages/tally");
        await using var app = App(slow);
        var dialogs = new Waiting();
        dialogs.Next.Enqueue(_ => true);
        var installing = ExtensionPages.InstallAsync(dialogs, app.App, quiz);
        await app.Until(() => slow.IsAsked, "the library is asked for");
        var pages = dialogs.Shown!;
        Assert.Equal(("Getting quiz", "Cancel"), (pages.Title, pages.Leave));
        Assert.Equal("Getting the library tally from AppleCat's site", pages.All[0].Tabs[0].Fields.OfType<NoteField>().Single().Text);
        app.Listener.Take();
        pages.Close();
        await installing;
        slow.Comes.TrySetResult();
        Assert.Equal(["! Canceled. Nothing was installed"], app.Listener.Take());
        Assert.Empty(dialogs.Said);
        Assert.Empty(app.App.Extensions.Available(isPlugin: false));
        Assert.Empty(app.App.Extensions.Loaded);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Cancel_and_closing_stop_what_the_window_with_the_site_gets(bool closes) => OneThread.Run(async () =>
    {
        await OfferAsync("purr", "1.0.0");
        using var slow = new SlowSite(_site, "packages/purr");
        await using var app = App(slow);
        var held = new OpenWindowTests.Held();
        _ = CatalogPages.ShowAsync(held, app.App, isAtScripts: true);
        await app.Until(() => held.Said.Count > 0, "they are there");
        ButtonAction Cancel() => held.All.OfType<ButtonsField>().SelectMany(b => b.Buttons).Single(b => b.Label == "Ca_ncel");
        Assert.False(Cancel().CanRun!());
        var installing = held.Press("Install");
        await app.Until(() => slow.IsAsked, "it is asked for");
        Assert.True(Cancel().CanRun!());
        app.Listener.Take();
        if (closes)
        {
            held.End(false);
        }
        else
        {
            await Cancel().Run();
        }

        await installing;
        slow.Comes.TrySetResult();
        Assert.Equal("Canceled. Nothing was installed", closes ? Assert.Single(app.Listener.Take())[2..] : held.Said[^1]);
        Assert.Empty(app.App.Extensions.Available(isPlugin: false));
        Assert.False(Cancel().CanRun!());
        held.End(false);
    });

    /// <summary>A script that is here, with a setting and a file of its own.</summary>
    private static void PutWithData(TestApp app, string name)
    {
        var all = app.App.Extensions;
        Directory.CreateDirectory(all.ScriptFolder);
        File.WriteAllText(all.ScriptPath(name), $"// Says {name}.\n");
        app.App.Settings.Extensions[name] = new() { Values = { ["loud"] = "on" } };
        var folder = Directory.CreateDirectory(Path.Combine(all.ScriptFolder, "data", name)).FullName;
        File.WriteAllText(Path.Combine(folder, "scores.txt"), "12");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public void Removing_asks_what_becomes_of_the_data(bool? keeps) => OneThread.Run(async () =>
    {
        await using var app = App();
        PutWithData(app, "greet");
        var dialogs = new Answers();
        ExtensionPages.Open(dialogs, app.App);
        var (pages, all) = (dialogs.Opened[^1], app.App.Extensions);
        var note = pages.All[0].Tabs[1].Fields.OfType<NoteField>().Single();
        Assert.False(note.IsShown);
        dialogs.Chooses.Enqueue(keeps);
        await Press(pages, "Remove…");
        Assert.Contains("1 setting and 1 file (2 bytes) stay behind", Assert.Single(dialogs.Asked), StringComparison.Ordinal);
        Assert.Equal(keeps is null, all.Available(isPlugin: false).Contains("greet"));
        Assert.Equal(keeps == true ? 1 : 0, all.LeftBehind().Left.Count);
        Assert.Equal(keeps is not null, note.IsShown);
        if (keeps is null)
        {
            Assert.Empty(dialogs.Said);
        }
        else
        {
            // Shown and spoken, in the same words.
            Assert.StartsWith("greet removed", Assert.Single(dialogs.Said), StringComparison.Ordinal);
            Assert.Equal(dialogs.Said[0], note.Text);
        }

        pages.OnClosed();
    });

    [Fact]
    public void What_removed_ones_left_behind_is_listed_and_deleted_after_a_question() => OneThread.Run(async () =>
    {
        await using var app = App();
        var all = app.App.Extensions;
        foreach (var name in new[] { "greet", "meow", "purr" })
        {
            PutWithData(app, name);
            Assert.Null(all.Remove(name, isPlugin: false));
        }

        PutWithData(app, "stays");
        var held = new OpenWindowTests.Held();
        _ = LeftBehindPages.ShowAsync(held, app.App);
        var list = held.Find<ListField>("Left behind");
        Assert.Equal(3, list.Rows.Count);
        Assert.StartsWith("greet, script: 1 setting and 1 file (2 bytes), removed on ", list.Rows[0], StringComparison.Ordinal);
        Assert.Equal(0, list.Selected);

        // No is what Enter does, and then all of it is still there.
        await held.Press("Delete…");
        Assert.Contains("can't be undone", Assert.Single(held.Risky), StringComparison.Ordinal);
        Assert.Equal(3, all.LeftBehind().Left.Count);

        // Two at once, and the third stays where it is.
        list.Select(1, [0, 1]);
        held.Agrees.Enqueue(true);
        await held.Press("Delete…");
        Assert.Contains("greet: 1 setting and 1 file (2 bytes)\nmeow: ", held.Asked[^1], StringComparison.Ordinal);
        Assert.Equal("Deleted what 2 scripts and plugins left behind", held.Said[^1]);
        Assert.StartsWith("purr, script", Assert.Single(list.Rows), StringComparison.Ordinal);
        Assert.Equal(0, list.Selected);

        held.Agrees.Enqueue(true);
        await held.Press("Delete all…");
        Assert.Equal("Deleted what purr left behind. Nothing is left behind now", held.Said[^1]);
        Assert.Empty(list.Rows);
        Assert.Equal("Removed scripts and plugins left nothing behind", list.Empty);
        Assert.All(held.All.OfType<ButtonsField>().SelectMany(b => b.Buttons), b => Assert.False(b.CanRun!()));
        Assert.Equal(1, all.DataOf("stays", isPlugin: false).Files);
        held.End(false);
    });

    [Fact]
    public void What_is_not_counted_or_deleted_is_told() => OneThread.Run(async () =>
    {
        await using var app = App(secrets: new Locked());
        var all = app.App.Extensions;
        PutWithData(app, "greet");
        Assert.Null(all.Remove("greet", isPlugin: false));
        var held = new OpenWindowTests.Held();
        _ = LeftBehindPages.ShowAsync(held, app.App);
        Assert.Equal("Their passwords and keys aren't counted here, because saved passwords can't be read now: the keyring is locked", held.Notes);

        // Installed again since, so it is in use.
        await File.WriteAllTextAsync(all.ScriptPath("greet"), "// Says greet.\n", TestContext.Current.CancellationToken);
        held.Agrees.Enqueue(true);
        await held.Press("Delete…");
        Assert.Equal("greet is installed again, so its data stays", held.Said[^1]);
        Assert.Equal(1, all.DataOf("greet", isPlugin: false).Files);
        held.End(false);
    });

    private sealed class Locked : ISecretStore
    {
        public IReadOnlyCollection<string> Names => [];

        public string? Problem => "the keyring is locked";

        public string? Find(string name) => null;

        public void Keep(string name, string? value)
        {
        }
    }
}
