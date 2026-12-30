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

namespace AppleCat.Forms;

/// <summary>The scripts and plugins in their folders, on a tab each: which are loaded, what they do and use, and which have updates.</summary>
public sealed class ExtensionPages
{
    private readonly ChatApp _app;
    private readonly IDialogs _dialogs;
    private readonly IDialogs _main;
    private readonly Func<string, Task>? _openSettings;
    private readonly Pages _pages;
    private readonly Kind[] _kinds;
    private bool _isBusy;

    private ExtensionPages(IDialogs dialogs, IDialogs main, ChatApp app, Func<string, Task>? openSettings)
    {
        (_dialogs, _main, _app, _openSettings) = (dialogs, main, app, openSettings);
        _kinds = [new(this, isPlugin: true), new(this, isPlugin: false)];

        // Scripts are first to see only when there are no plugins.
        _pages = new("Scripts and plugins") { IsReading = true };
        _pages.Add("Scripts and plugins", [.. _kinds.Select(k => k.Form)]);
        _pages.Extras.AddRange(
        [
            new("Update _all", async () =>
            {
                if (app.Catalog.Updates.Count > 0)
                {
                    await UpdateAsync(app.Catalog.Updates);
                }
                else
                {
                    dialogs.Say("No updates");
                }
            }),
            new("_Get more…", async () =>
            {
                await CatalogPages.ShowAsync(dialogs, app, isAtScripts: _pages.OpenForm == _kinds[1].Form, main);
                Refresh();
            }),
            new("_Install from file…", async () =>
            {
                if (await dialogs.OpenFileAsync("Install a script or plugin", ExtensionPackage.Ending.TrimStart('.')) is { } file)
                {
                    await InstallAsync(dialogs, app, file, () => _pages.IsClosed);
                }
            }),
            new("Open _folder", () =>
            {
                var folder = _pages.OpenForm == _kinds[1].Form ? app.Extensions.ScriptFolder : app.Extensions.PluginFolder;
                Directory.CreateDirectory(folder);
                dialogs.OpenPath(folder);
            }),
        ]);
        app.Extensions.Changed += Refresh;
        app.Catalog.Changed += Refresh;
        _pages.Closed += () =>
        {
            app.Extensions.Changed -= Refresh;
            app.Catalog.Changed -= Refresh;
        };

        // Files can have come or gone while another program was in front.
        _pages.Activated = Refresh;
        Refresh();
        _pages.StartField = _kinds[_kinds[0].Rows.Count == 0 && _kinds[1].Rows.Count > 0 ? 1 : 0].List;
        _ = LookForUpdatesAsync();
    }

    /// <summary>Opens the window beside the one that asks.</summary>
    /// <param name="openSettings">Opens the settings at a page.</param>
    public static void Open(IDialogs dialogs, ChatApp app, Func<string, Task>? openSettings = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        dialogs.Open(own => new ExtensionPages(own, dialogs, app, openSettings)._pages);
    }

    /// <summary>Opening this window is asking for what is new, unless the user wants no such checks.</summary>
    private async Task LookForUpdatesAsync()
    {
        if (_app.Preferences.ExtensionCheck == UpdateCheck.Never)
        {
            return;
        }

        var problem = await _app.Catalog.RefreshAsync();
        if (_pages.IsClosed)
        {
            return;
        }

        Refresh();
        if (problem is not null)
        {
            _app.Announcer.Hint("Couldn't look for updates. " + problem);
        }
        else if (_app.Catalog.Updates is { Count: > 0 } updates)
        {
            _app.Announcer.Hint($"{Wording.Count(updates.Count, "update", "updates")}: {string.Join(", ", updates.Select(u => $"{u.Info.Name} {u.Info.Version}"))}");
        }
    }

    private void Refresh() => Array.ForEach(_kinds, k => k.Refresh());

    private async Task UpdateAsync(IReadOnlyList<CatalogItem> items)
    {
        if (_isBusy)
        {
            _dialogs.Say("Still busy with the last one");
            return;
        }

        _isBusy = true;
        List<string> problems = [];
        try
        {
            _dialogs.Say("Updating");
            foreach (var item in items)
            {
                if (await _app.Catalog.InstallAsync(item, loads: false) is { } problem)
                {
                    problems.Add(problem);
                }
            }
        }
        finally
        {
            _isBusy = false;
        }

        if (!_pages.IsClosed)
        {
            Refresh();
        }

        if (items.Count > problems.Count)
        {
            var result = items.Count == 1 ? $"{items[0].Info.Name} updated to {items[0].Info.Version}"
                : Wording.Count(items.Count - problems.Count, "update installed", "updates installed");
            if (_pages.IsClosed)
            {
                _app.Announcer.Answer(result);
            }
            else
            {
                _dialogs.Say(result);
            }
        }

        if (problems.Count > 0)
        {
            await (_pages.IsClosed ? _main : _dialogs).TellAsync(string.Join('\n', problems));
        }
    }

    /// <summary>What an update brings, or without one, what changed until now. True when the user wants the update.</summary>
    public static async Task<bool> ShowNewsAsync(IDialogs dialogs, string name, string about, IReadOnlyList<ExtensionChange> changes, bool canUpdate)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(changes);
        return await dialogs.ShowAsync(_ =>
        {
            var (title, form) = ($"What's new in {name}", new Form());
            if (dialogs.HasWebPages)
            {
                form.Add(new WebField(title, WebPages.NewsOf(name, about, changes), static _ => { }));
            }
            else
            {
                form.Reading("_Changes", $"{about}\n\n{(changes.Count > 0 ? ExtensionChange.TextOf(changes) : "Its author hasn't written what is new.")}", fills: true);
            }

            var pages = new Pages(title) { IsReading = !canUpdate, Ok = "_Update" };
            pages.Add("", form);
            return pages;
        });
    }

    /// <summary>One tab: the plugins or the scripts.</summary>
    private sealed class Kind
    {
        private readonly ExtensionPages _all;
        private readonly bool _isPlugin;
        private readonly TextField _about;
        private readonly ButtonsField[] _buttons;

        public Kind(ExtensionPages all, bool isPlugin)
        {
            (_all, _isPlugin) = (all, isPlugin);
            Form = new(isPlugin ? "Plugins" : "Scripts");
            List = Form.Add(new ListField(isPlugin ? "_Plugins" : "_Scripts"));
            _about = Form.Reading("_Details");
            ButtonAction[] every =
            [
                new ButtonAction("_Load", ToggleAsync) { CanRun = () => Selected is not null, LabelNow = () => Selected?.IsLoaded == true ? "Un_load" : "_Load" },
                new ButtonAction("_Reload", ReloadOrTurnOffAsync)
                {
                    CanRun = () => Selected?.IsLoaded == true || CanTurnOff(Selected),
                    LabelNow = () => CanTurnOff(Selected) ? "Turn _off" : "_Reload",
                },
                new ButtonAction("_How to use it…", ShowHelp) { CanRun = () => Selected?.IsLoaded == true },
                new ButtonAction("_Update", UpdateAsync) { CanRun = () => Selected?.Update is not null },
                new ButtonAction("What's _new…", ShowNewsAsync) { CanRun = HasNews },
                .. isPlugin ? (ButtonAction[])[] : [new("_Edit…", Edit) { CanRun = () => Selected is not null }, new("Ne_w script…", MakeAsync)],
                new ButtonAction("Re_move…", RemoveAsync) { CanRun = () => Selected is not null },
            ];

            // All of them in one row would be wider than the window.
            const int InRow = 4;
            _buttons = [.. every.Chunk(InRow).Select(row => Form.Buttons(row))];
            List.Changed += Show;
            List.Chosen = ToggleAsync;
            List.Removed = () => _ = RemoveAsync();
            List.Menu = Menu;
        }

        public Form Form { get; }

        public ListField List { get; }

        public List<Row> Rows { get; private set; } = [];

        private ChatApp App => _all._app;

        private IDialogs Dialogs => _all._dialogs;

        private Row? Selected => Rows.ElementAtOrDefault(List.Selected);

        public void Refresh()
        {
            var before = Selected?.Name;
            var watched = App.Extensions.Watched(_isPlugin).ToHashSet(StringComparer.OrdinalIgnoreCase);
            List<Row> rows = [.. App.Extensions.Available(_isPlugin).Select(n => new Row(n, App.Extensions.InfoOf(n, _isPlugin).Version,
                App.Extensions.Find(n) is { } found && found.IsPlugin == _isPlugin,
                App.Catalog.Find(n, _isPlugin) is { } item && App.Catalog.IsUpdate(item) ? item.Info.Version : null, App.Extensions.InfoOf(n, _isPlugin).IsLibrary, watched.Contains(n)))];
            Form.Title = (_isPlugin ? "Plugins" : "Scripts") + (rows.Count(r => r.Update is not null) is > 0 and var updates ? $" ({Wording.Count(updates, "update", "updates")})" : "");
            if (!rows.SequenceEqual(Rows))
            {
                Rows = rows;
                List.Fill(rows.Select(r => r.ToString()), rows.FindIndex(r => r.Name == before) is >= 0 and var at ? at : Math.Max(0, List.Selected));
            }

            Show();
        }

        private void Show()
        {
            Array.ForEach(_buttons, b => b.Refresh());
            List.Empty = $"No {(_isPlugin ? "plugins" : "scripts")} yet. Get more has those on AppleCat's site";
            _about.Value = Selected is not { } row ? List.Empty
                : (row.Update is { } update ? $"Update to {update} available\n{Changes(row)}\n" : "") + App.Extensions.Describe(row.Name, _isPlugin);
        }

        private CatalogItem ItemOf(Row row) => App.Catalog.Find(row.Name, _isPlugin)!;

        private string Changes(Row row) => App.Catalog.News(ItemOf(row)) is { Count: > 0 } news ? ExtensionChange.TextOf(news) + "\n" : "";

        private bool HasNews() => Selected is { } row && (row.Update is not null || ChangesOf(row).Count > 0);

        /// <summary>What is new in the one that is here, as far as it is for this program.</summary>
        private IReadOnlyList<ExtensionChange> ChangesOf(Row row) => [.. ExtensionChange.For(App.Extensions.InfoOf(row.Name, _isPlugin).Changes, App.Kind)];

        private Task UpdateAsync() => Selected is { Update: not null } row ? _all.UpdateAsync([ItemOf(row)]) : Task.CompletedTask;

        private async Task ShowNewsAsync()
        {
            if (Selected is not { } row)
            {
                return;
            }

            var has = $"You have {(row.Version.Length > 0 ? row.Version : "a version without a number")}.";
            if (row.Update is { } update ? await ExtensionPages.ShowNewsAsync(Dialogs, row.Name, $"{has} {update} is available.", App.Catalog.News(ItemOf(row)), canUpdate: !_all._isBusy)
                : await ExtensionPages.ShowNewsAsync(Dialogs, row.Name, has, ChangesOf(row), canUpdate: false))
            {
                await UpdateAsync();
            }
        }

        private List<MenuEntry> Menu()
        {
            if (Selected is not { } row)
            {
                return [];
            }

            var menu = new List<MenuEntry>();
            if (row.Update is { } update && !_all._isBusy)
            {
                menu.Add(new($"_Update to {Field.Escape(update)}", () => _ = UpdateAsync()));
            }

            if (HasNews())
            {
                menu.Add(new("What's _new…", () => _ = ShowNewsAsync()));
            }

            menu.Add(new(row.IsLoaded ? "Un_load" : "_Load", () => _ = ToggleAsync()));
            if (CanTurnOff(row))
            {
                menu.Add(new("Turn _off", () => TurnOff(row)));
            }

            if (row.IsLoaded)
            {
                menu.Add(new("_Reload", () => _ = LoadAsync()));
                menu.Add(new("_How to use it…", ShowHelp));
            }

            if (_all._openSettings is { } open && App.Extensions.Find(row.Name) is { OwnSettings.Count: > 0 } loaded && loaded.IsPlugin == _isPlugin)
            {
                menu.Add(new("_Settings…", () => _ = open(loaded.Title)));
            }

            if (App.Catalog.Find(row.Name, _isPlugin) is { } item)
            {
                menu.Add(new("Open _web page", () => Dialogs.Browse(Catalog.PageOf(item.Info).ToString())));
            }

            if (!_isPlugin)
            {
                menu.Add(new("_Edit…", Edit));
            }

            menu.Add(new("Chec_k for mistakes…", () => Check(row)));
            if (!_isPlugin)
            {
                menu.Add(new("_Test in a pretend channel…", () => _ = TestAsync(row)));
            }

            var isWatched = row.IsWatched;
            menu.Add(new("Reload when sa_ved", () => _ = WatchAsync(row, !isWatched), isWatched));
            menu.Add(new("Re_move…", () => _ = RemoveAsync()));
            return menu;
        }

        /// <summary>What /help plugin NAME tells, as a page.</summary>
        private void ShowHelp()
        {
            if (Selected is { } row && App.Extensions.Find(row.Name) is { } loaded && loaded.IsPlugin == _isPlugin)
            {
                Dialogs.Open(own => WebPages.OfExtension(own, loaded, App.Current));
            }
        }

        private void Edit()
        {
            if (Selected is { } row)
            {
                ScriptEditor.Open(Dialogs, App, row.Name);
            }
        }

        private async Task MakeAsync()
        {
            if (await Dialogs.AskAsync("New script", "_Name", "", n => ExtensionInfo.IsName(n) ? null : "Use letters, digits, - and _") is not { } name)
            {
                return;
            }

            if (App.Extensions.Make(name) is { } problem)
            {
                await Dialogs.TellAsync(problem);
                return;
            }

            Refresh();
            List.Fill(List.Rows, Rows.FindIndex(r => r.Name == name));
            Edit();
        }

        /// <summary>For whoever makes it: what to mend before others get it.</summary>
        private void Check(Row row)
        {
            var found = App.Extensions.Check(row.Name, _isPlugin);
            Dialogs.ShowText($"Check of {row.Name}", found.Count == 0 ? "Nothing to mend." : string.Join('\n', found.Select(f => f + ".")));
        }

        /// <summary>Tries it out where nobody else is, on another thread, and shows what went wrong.</summary>
        private async Task TestAsync(Row row)
        {
            if (App.Extensions.WhyNoTrial(row.Name) is { } why)
            {
                Dialogs.Say(why);
                return;
            }

            Dialogs.Say($"Trying out {row.Name}. This can take a minute");
            string text;
            try
            {
                text = string.Join('\n', (await App.Extensions.TryOutAsync(row.Name)).Select(l => l + "."));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                text = $"{row.Name} couldn't be tried out: {e.Message}";
            }

            // Without the window that asked for it, the answer is only spoken.
            if (_all._pages.IsClosed)
            {
                App.Announcer.Answer(text);
            }
            else
            {
                Dialogs.ShowText($"Test of {row.Name}", text);
            }
        }

        private async Task WatchAsync(Row row, bool isOn)
        {
            if (!isOn)
            {
                App.Extensions.Unwatch(row.Name, _isPlugin);
            }
            else if (App.Current is not { } where)
            {
                Dialogs.Say("Open a buffer first");
                return;
            }
            else if (App.Extensions.Watch(row.Name, _isPlugin, where) is null)
            {
                Refresh();
                await Dialogs.TellAsync($"There is no {(_isPlugin ? "plugin" : "script")} {row.Name}");
                return;
            }

            Refresh();
            Dialogs.Say(isOn ? $"{row.Name} is loaded again each time that its file changes, until AppleCat closes" : $"{row.Name} isn't watched any more");
        }

        private bool CanTurnOff(Row? row) => row is { IsLoaded: false } && App.Extensions.Find(row.Name) is null
            && App.Settings.Extensions.GetValueOrDefault(row.Name) is { IsOn: true };

        private Task ReloadOrTurnOffAsync()
        {
            if (Selected is { } row && CanTurnOff(row))
            {
                TurnOff(row);
                return Task.CompletedTask;
            }

            return LoadAsync();
        }

        private void TurnOff(Row row)
        {
            if (CanTurnOff(row))
            {
                App.Extensions.TurnOff(row.Name);
                Dialogs.Say($"{row.Name} turned off");
            }
        }

        private async Task ToggleAsync()
        {
            if (Selected is { IsLoaded: true } row)
            {
                App.Extensions.TurnOff(row.Name);
                Dialogs.Say($"{row.Name} unloaded");
            }
            else
            {
                await LoadAsync();
            }
        }

        private async Task LoadAsync()
        {
            if (Selected is not { } row)
            {
                return;
            }

            if (App.Extensions.Load(row.Name, _isPlugin) is { } problem)
            {
                await Dialogs.TellAsync(problem);
            }
            else
            {
                Dialogs.Say(App.Extensions.Greeting(row.Name));
            }
        }

        private async Task RemoveAsync()
        {
            if (Selected is not { } row || !await Dialogs.AgreesAsync($"Delete {row.Name} from this computer?\n\nIts settings are kept, and so are keys and passwords that it has.", isRisky: true))
            {
                return;
            }

            var gone = App.Extensions.InfoOf(row.Name, _isPlugin);
            if (App.Extensions.Remove(row.Name, _isPlugin) is { } problem)
            {
                await Dialogs.TellAsync(problem);
            }
            else
            {
                Dialogs.Say(App.Extensions.Farewell(gone));
            }
        }
    }

    private sealed record Row(string Name, string Version, bool IsLoaded, string? Update, bool IsLibrary, bool IsWatched)
    {
        public override string ToString() => $"{Name}{(Version.Length > 0 ? " " + Version : "")}, {(IsLibrary ? "library" : IsLoaded ? "loaded" : "not loaded")}{(Update is null ? "" : $", update to {Update} available")}{(IsWatched ? ", reload when saved" : "")}";
    }

    // ---- A package.

    /// <summary>Opens a package and asks about it. Says so when it can't be read or installed.</summary>
    /// <param name="isClosed">The window that asks is closed by now. What is left to say is only spoken then.</param>
    public static async Task InstallAsync(IDialogs dialogs, ChatApp app, string path, Func<bool>? isClosed = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        ExtensionPackage package;
        try
        {
            package = ExtensionPackage.Open(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            await dialogs.TellAsync(e.Message);
            return;
        }

        var info = package.Info;
        if (app.Extensions.WhyNot(package) is { } problem)
        {
            dialogs.ShowText($"Install {info.Name}", $"It can't be installed: {problem}.\n\n{TextOf(app, package)}");
            return;
        }

        var loads = true;
        if (!await dialogs.ShowAsync(_ => Pages.Of($"Install {info.Name}", f =>
        {
            f.Reading("_Details", TextOf(app, package), fills: true);
            if (app.Extensions.Find(info.Name) is null && !info.IsLibrary)
            {
                f.Check("_Load it now and each time AppleCat starts", true, v => loads = v);
            }
        }, app.Extensions.Has(package) ? "_Replace" : "_Install")))
        {
            return;
        }

        // Libraries that it needs can have to come from the site first.
        var failure = await app.Catalog.InstallAsync(package, loads);
        if (isClosed?.Invoke() == true)
        {
            app.Announcer.Answer(failure ?? $"{info.Name} installed");
        }
        else if (failure is not null)
        {
            await dialogs.TellAsync(failure);
        }
        else
        {
            dialogs.Say($"{info.Name} installed{(app.Extensions.Find(info.Name) is null ? "" : " and loaded")}");
        }
    }

    private static string TextOf(ChatApp app, ExtensionPackage package)
    {
        static string Given(string text) => text.Length > 0 ? text : "not given";
        var (all, info) = (app.Extensions, package.Info);
        List<string> lines = [$"{info.Name}{(info.Version.Length > 0 ? " " + info.Version : "")}, {info.Kind}"];
        if (info.About.Length > 0)
        {
            lines.Add(info.About);
        }

        lines.AddRange(["", "Author: " + Given(info.Author), "License: " + Given(info.License)]);
        if (info.Website.Length > 0)
        {
            lines.Add("Website: " + info.Website);
        }

        lines.Add("Uses: " + (info.IsPlugin ? "anything, as every plugin can" : package.Uses.Count == 0 ? "nothing outside AppleCat" : string.Join(", ", package.Uses)));
        if (info.Places.Length > 0)
        {
            lines.Add(info.Places);
        }

        lines.AddRange(info.Libraries.Where(l => all.WhyNoLibrary(l) is not null).Select(l => $"Gets the library {l.Name} from AppleCat's site, which it needs"));
        lines.AddRange(info.Files.Select(f => $"Comes with {f}"));
        if (all.Has(package))
        {
            var old = all.InfoOf(info.Name, info.IsPlugin).Version;
            lines.Add($"Replaces: {(old.Length > 0 ? "version " + old : "the one you have")}. Its settings are kept");
            if (ExtensionChange.For(info.Changes, app.Kind).Where(c => old.Length == 0 || ProgramVersion.IsNewer(c.Version, old)).ToList() is { Count: > 0 } changes)
            {
                lines.AddRange(["", ExtensionChange.TextOf(changes)]);
            }
        }

        lines.AddRange(["", "These details come from the package, and nobody has checked them. Only install what you trust."]);
        return string.Join('\n', lines);
    }
}

/// <summary>The plugins and scripts on AppleCat's site, on a tab each, to install or update.</summary>
public sealed class CatalogPages
{
    private readonly ChatApp _app;
    private readonly IDialogs _dialogs;
    private readonly Pages _pages;
    private readonly IDialogs _main;
    private readonly Group[] _groups;
    private readonly TextField _search;
    private readonly ChoiceField _category;
    private readonly TextField _about;
    private readonly ButtonsField _buttons;
    private string _state = "Getting the list…";
    private bool _isBusy;

    private CatalogPages(IDialogs dialogs, IDialogs main, ChatApp app, bool isAtScripts)
    {
        (_dialogs, _main, _app) = (dialogs, main, app);
        _groups = [new("Plugins", new("_Plugins")), new("Scripts", new("_Scripts"))];
        var (top, f) = (new Form(), new Form());
        _search = top.Text("_Find", "");
        _category = top.Choice("Cate_gory", ["All", .. Categories.All], 0);
        _about = f.Reading("_Details", _state);
        _buttons = f.Buttons(
            new ButtonAction("_Install", InstallAsync) { CanRun = () => Selected is not null, LabelNow = InstallLabel },
            new ButtonAction("Update _all", UpdateAllAsync) { CanRun = () => app.Catalog.Updates.Count > 0 },
            new ButtonAction("Open _web page", OpenPage) { CanRun = () => Selected is not null });
        _pages = new("Get scripts and plugins") { IsReading = true, Above = top, Below = f, StartField = _search, OpenForm = _groups[isAtScripts ? 1 : 0].Form, OpenFormChanged = Show };
        _pages.Add("", [.. _groups.Select(g => g.Form)]);
        foreach (var group in _groups)
        {
            group.List.Changed += Show;
            group.List.Chosen = InstallAsync;
            group.List.Menu = () => Selected is null ? [] : [new(InstallLabel(), () => _ = InstallAsync()), new("Open _web page", OpenPage)];
        }

        _search.Changed += Refresh;
        _category.Changed += () =>
        {
            Refresh();
            dialogs.Say(Found());
        };
        _pages.Closed += Pause.Saying(_search, dialogs, Found).Stop;
        Refresh();
        _ = LoadAsync();
    }

    /// <param name="isAtScripts">The scripts are the first to see, and not the plugins.</param>
    public static Task ShowAsync(IDialogs dialogs, ChatApp app, bool isAtScripts = false, IDialogs? main = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        return dialogs.ShowAsync(own => new CatalogPages(own, main ?? dialogs, app, isAtScripts)._pages);
    }

    private Group Here => _groups[_pages.OpenForm == _groups[1].Form ? 1 : 0];

    private Row? Selected => Here.Rows.ElementAtOrDefault(Here.List.Selected);

    private string InstallLabel() => Selected is not { } row ? "_Install" : row.IsUpdate ? "_Update" : row.Here is not null ? "_Install again" : "_Install";

    private void OpenPage()
    {
        if (Selected is { } row)
        {
            _dialogs.Browse(Catalog.PageOf(row.Item.Info).ToString());
        }
    }

    private async Task LoadAsync()
    {
        var problem = await _app.Catalog.RefreshAsync();
        if (_pages.IsClosed)
        {
            return;
        }

        _state = problem ?? "";
        Refresh();
        var count = Wording.Count(_app.Catalog.Items.Length, "script or plugin", "scripts and plugins");
        _dialogs.Say(problem ?? (_app.Catalog.Updates.Count is > 0 and var updates ? $"{count}, {Wording.Count(updates, "update", "updates")}" : count));
    }

    /// <summary>On each tab those to update first, then the rest by name. The tabs say how many there are of what was looked for.</summary>
    private void Refresh()
    {
        var text = _search.Trimmed;
        var category = _category.Value > 0 ? Categories.All[_category.Value - 1] : null;
        var isNarrowed = text.Length > 0 || category is not null;
        List<Row> all = [.. _app.Catalog.Items.Where(i => Categories.IsListed(i.Info, category, text, _app.Catalog.IsUpdate(i)))
            .Select(i => new Row(i, _app.Catalog.VersionHere(i), _app.Catalog.IsUpdate(i))).OrderByDescending(r => r.IsUpdate)];
        foreach (var group in _groups)
        {
            var before = group.Rows.ElementAtOrDefault(group.List.Selected)?.Item.Info.Name;
            group.Rows = all.FindAll(r => r.Item.Info.IsPlugin == (group == _groups[0]));
            group.List.Fill(group.Rows.Select(r => r.ToString()), Math.Max(0, group.Rows.FindIndex(r => r.Item.Info.Name == before)));
            group.List.Empty = _state.Length > 0 ? _state : "Nothing found";
            var updates = group.Rows.Count(r => r.IsUpdate);
            group.Form.Title = group.Name + (updates > 0 ? $" ({Wording.Count(updates, "update", "updates")})" : isNarrowed ? $" ({group.Rows.Count} found)" : "");
        }

        if (isNarrowed && Here.Rows.Count == 0 && _groups.FirstOrDefault(g => g.Rows.Count > 0) is { } other)
        {
            // What was looked for is on the other tab only.
            _pages.Open(other.Form);
        }

        Show();
    }

    /// <summary>How many there are on each tab of what was looked for.</summary>
    private string Found()
    {
        var (plugins, scripts) = (Wording.Count(_groups[0].Rows.Count, "plugin", "plugins"), Wording.Count(_groups[1].Rows.Count, "script", "scripts"));
        return _state.Length > 0 && _app.Catalog.Items.IsEmpty ? _state
            : (_groups[0].Rows.Count, _groups[1].Rows.Count) switch { (0, 0) => "Nothing found", (_, 0) => plugins, (0, _) => scripts, _ => $"{plugins}, {scripts}" };
    }

    private void Show()
    {
        _search.Finds = Here.List;
        _buttons.Refresh();
        _about.Value = Selected is { } row ? TextOf(row) : _state.Length > 0 ? _state : "Nothing found";
    }

    private string TextOf(Row row)
    {
        var info = row.Item.Info;
        List<string> lines =
        [
            info.About, "", $"Version: {info.Version}{(row.Here is { Length: > 0 } here && here != info.Version ? $" (you have {here})" : "")}",
            "Category: " + (info.Group.Length > 0 ? info.Group : "none"), "Author: " + info.Author, "License: " + info.License,
            "Uses: " + (info.IsPlugin ? "anything, as every plugin can" : row.Item.Uses.IsEmpty ? "nothing outside AppleCat" : string.Join(", ", row.Item.Uses)),
        ];
        if (info.Needs.Length > 0)
        {
            lines.Add($"Needs: AppleCat {info.NeedsInWords}");
        }

        if (info.Places.Length > 0)
        {
            lines.Add(info.Places);
        }

        if (info.IsLibrary)
        {
            lines.Add("A library: it does nothing by itself, and comes along with the scripts that need it");
        }

        lines.AddRange(info.Libraries.Select(l => $"Comes with the library {l.Name}"));
        lines.AddRange(info.Files.Select(f => $"Comes with {f}"));

        // Before an update only what it brings.
        IReadOnlyList<ExtensionChange> changes = row.IsUpdate ? _app.Catalog.News(row.Item) : [.. ExtensionChange.For(info.Changes, _app.Kind)];
        if (changes.Count > 0)
        {
            lines.InsertRange(row.IsUpdate ? 0 : lines.Count, row.IsUpdate ? [ExtensionChange.TextOf(changes), ""] : ["", ExtensionChange.TextOf(changes)]);
        }

        return string.Join('\n', lines);
    }

    private Task InstallAsync() => Selected is not { } row ? Task.CompletedTask : WorkAsync(async () =>
    {
        var name = row.Item.Info.Name;
        _dialogs.Say($"Getting {name}");
        if (await _app.Catalog.InstallAsync(row.Item, loads: row.Here is null) is { } problem)
        {
            return problem;
        }

        SayResult(row.IsUpdate ? $"{name} updated to {row.Item.Info.Version}" : _app.Extensions.Find(name) is null ? $"{name} installed" : $"{name} installed and loaded");
        return null;
    });

    private Task UpdateAllAsync() => WorkAsync(async () =>
    {
        List<string> problems = [];
        var updates = _app.Catalog.Updates;
        _dialogs.Say("Updating");
        foreach (var item in updates)
        {
            if (await _app.Catalog.InstallAsync(item, loads: false) is { } problem)
            {
                problems.Add(problem);
            }
        }

        if (updates.Count > problems.Count || !_pages.IsClosed)
        {
            SayResult(Wording.Count(updates.Count - problems.Count, "update installed", "updates installed"));
        }

        return problems.Count > 0 ? string.Join('\n', problems) : null;
    });

    private void SayResult(string result)
    {
        if (_pages.IsClosed)
        {
            _app.Announcer.Answer(result);
        }
        else
        {
            _dialogs.Say(result);
        }
    }

    /// <summary>One at a time. The buttons stay on meanwhile, so that none loses the keyboard.</summary>
    private async Task WorkAsync(Func<Task<string?>> work)
    {
        if (_isBusy)
        {
            _dialogs.Say("Still busy with the last one");
            return;
        }

        _isBusy = true;
        string? problem;
        try
        {
            problem = await work();
        }
        finally
        {
            _isBusy = false;
        }

        if (!_pages.IsClosed)
        {
            Refresh();
        }

        if (problem is not null)
        {
            await (_pages.IsClosed ? _main : _dialogs).TellAsync(problem);
        }
    }

    /// <summary>One tab: the plugins or the scripts.</summary>
    private sealed class Group
    {
        public Group(string name, ListField list)
        {
            (Name, List, Form) = (name, list, new(name));
            Form.Add(list);
        }

        public string Name { get; }

        public ListField List { get; }

        public Form Form { get; }

        public List<Row> Rows { get; set; } = [];
    }

    private sealed record Row(CatalogItem Item, string? Here, bool IsUpdate)
    {
        public override string ToString() => $"{Item.Info.Name} {Item.Info.Version}, {Item.Info.Kind}{(IsUpdate ? $", update{(Here is { Length: > 0 } ? $", you have {Here}" : "")}" : Here is not null ? ", installed" : "")}";
    }
}
