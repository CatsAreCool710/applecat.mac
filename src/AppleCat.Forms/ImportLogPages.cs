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

using System.Globalization;
using AppleCat.Core;

namespace AppleCat.Forms;

/// <summary>Old text logs to put into the history: which, where each belongs, and what became of it.</summary>
public sealed class ImportLogPages
{
    private readonly IDialogs _dialogs;
    private readonly ChatApp _app;
    private readonly LogList _logs;
    private readonly Pages _pages;
    private readonly ListField _list;
    private readonly NoteField _progress;
    private readonly ButtonsField[] _buttons;
    private List<LogToImport> _all = [];
    private bool _isWaiting;

    private ImportLogPages(IDialogs dialogs, ChatApp app)
    {
        (_dialogs, _app, _logs) = (dialogs, app, new LogList(app));
        var f = new Form();
        _list = f.Add(new ListField("_Logs") { TakesSeveral = true, Empty = "No logs yet" });
        _progress = f.Add(new NoteField(""));
        f.Note(Field.Escape("Text logs from other chat programs, and AppleCat's own logs and text exports, can be put into the history. What is there already isn't added again."
            + (_logs.Limits.Length > 0 ? " " + _logs.Limits : "")));
        _buttons =
        [
            f.Buttons(
                new ButtonAction("_Add files…", async () => Add(await dialogs.OpenFilesAsync("Logs to import"))),
                new ButtonAction("Add _folder…", async () => Add(await dialogs.OpenFolderAsync("Folder with logs") is { } folder ? [folder] : [])),
                new ButtonAction("C_hange…", ChangeAsync) { CanRun = () => CanChange },
                new ButtonAction("_Remove", Remove) { CanRun = () => CanChange }),
            f.Buttons(
                new ButtonAction("_Import", () => TellAsync(_logs.ImportAsync())) { CanRun = () => !_logs.IsImporting && _logs.Logs.Any(l => l.IsReady) },
                new ButtonAction("_Stop", _logs.Stop) { CanRun = () => _logs.IsImporting }),
        ];
        _list.Changed += RefreshButtons;
        _list.Chosen = ChangeAsync;
        _list.Removed = Remove;
        _pages = new("Import old logs") { IsReading = true, StartField = _list, Dropped = Add };
        _pages.Add("", f);
        _logs.Changed += RefreshSoon;
        _pages.Closed += () =>
        {
            _logs.Changed -= RefreshSoon;
            _logs.Clear();
        };
    }

    public static void Open(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        dialogs.Open(own => new ImportLogPages(own, app)._pages);
    }

    private List<LogToImport> Selected => [.. _list.AllSelected.Where(i => i < _all.Count).Select(i => _all[i])];

    private bool CanChange => !_logs.IsImporting && Selected.Count > 0;

    private void RefreshButtons() => Array.ForEach(_buttons, b => b.Refresh());

    /// <summary>A folder can have thousands of logs, and each is news several times while it is read.</summary>
    private async void RefreshSoon()
    {
        if (_isWaiting)
        {
            return;
        }

        _isWaiting = true;
        await Task.Delay(200);
        _isWaiting = false;
        if (!_pages.IsClosed)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        var before = Selected;
        var first = _all.ElementAtOrDefault(_list.Selected);
        _all = [.. _logs.Logs];
        List<string> rows = [.. _all.Select(_logs.Describe)];
        if (!rows.SequenceEqual(_list.Rows))
        {
            var at = first is null ? -1 : _all.IndexOf(first);
            _list.Fill(rows, at >= 0 ? at : Math.Max(0, _list.Selected), all: at >= 0 ? [.. before.Select(l => _all.IndexOf(l)).Where(i => i >= 0).Order()] : null);
        }

        _progress.Text = _logs.Progress;
        RefreshButtons();
    }

    /// <summary>Says how it went, once the list shows it.</summary>
    private async Task TellAsync(Task<string> work)
    {
        Refresh();
        var result = await work;
        if (_pages.IsClosed)
        {
            _app.Announcer.Answer(result);
        }
        else
        {
            Refresh();
            _dialogs.Say(result);
        }
    }

    private void Add(IReadOnlyList<string> paths)
    {
        if (paths.Count > 0 && !_pages.IsClosed)
        {
            _list.Focus();
            _ = TellAsync(_logs.AddAsync(paths));
        }
    }

    private void Remove()
    {
        if (CanChange)
        {
            _logs.Remove(Selected);
            Refresh();
            _list.Focus();
        }
    }

    /// <summary>Asks where the selected logs belong. For several, what is left as it is stays different for each.</summary>
    private async Task ChangeAsync()
    {
        if (!CanChange)
        {
            return;
        }

        var chosen = Selected;
        var its = chosen is [var one] ? one : null;
        var networks = _app.Networks.Where(n => n.IsShown).ToList();
        var known = its?.Found?.Network ?? its?.Choice.Network;
        var (network, name, year) = ((ChatNetwork?)null, "", "");
        var title = its is null ? $"Where {Wording.Count(chosen.Count, "log", "logs")} belong" : $"Where {Path.GetFileName(its.Path)} belongs";
        if (await _dialogs.ShowAsync(_ => Pages.Of(title, f =>
        {
            f.Choice("_Network", [its is null ? "As it is" : "Not chosen", .. networks.Select(n => n.Title)], known is null ? 0 : networks.IndexOf(known) + 1, v => network = v > 0 ? networks[v - 1] : null);
            if (its is not null)
            {
                f.Text("_Channel or nick", its.Found?.Buffer is { Length: > 0 } buffer ? buffer : its.Choice.Buffer ?? "", v => name = v,
                    t => t.Trim().Any(char.IsWhiteSpace) || t.Contains(',', StringComparison.Ordinal) ? "Type one channel or nick" : null);
            }

            f.Text("_Year of the first line, if the log doesn't say it", its?.Choice.Year?.ToString(CultureInfo.InvariantCulture) ?? "", v => year = v, WhyNotYear);
        })))
        {
            await TellAsync(_logs.ChangeAsync(chosen, new LogChoice(network, name.Trim() is { Length: > 0 } typed ? typed : null,
                year.Trim() is { Length: > 0 } number ? int.Parse(number, CultureInfo.InvariantCulture) : null)));
        }
    }

    private string? WhyNotYear(string text) => text.Trim() is { Length: > 0 } typed
        && (!int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out var year) || year < 1980 || year > _app.Clock.GetLocalNow().Year)
        ? "Type a year with four digits, or nothing" : null;
}
