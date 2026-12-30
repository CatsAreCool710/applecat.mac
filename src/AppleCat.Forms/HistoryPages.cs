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

namespace AppleCat.Forms;

/// <summary>Every buffer that history is kept from, also those that were closed: to read, export or delete it.</summary>
public sealed class HistoryPages
{
    private readonly IDialogs _dialogs;
    private readonly ChatApp _app;
    private readonly Pages _pages;
    private readonly CheckField _onlyClosed;
    private readonly ListField _list;
    private readonly ButtonsField _buttons;
    private List<Row> _rows = [];
    private bool _repairing;

    private HistoryPages(IDialogs dialogs, ChatApp app)
    {
        (_dialogs, _app) = (dialogs, app);
        var f = new Form();
        _onlyClosed = f.Check("Only c_losed buffers", true);
        _list = f.Add(new ListField("_Buffers") { Empty = "Loading saved history" });
        _buttons = f.Buttons(
            new ButtonAction("_Open", OpenAsync) { CanRun = () => Selected is { IsRemoved: false } },
            new ButtonAction("_Export…", () => Selected is { } row ? ExportPages.ShowAsync(dialogs, app, [row.Saved], row.Name) : Task.CompletedTask) { CanRun = () => Selected is not null },
            new ButtonAction("_Delete…", DeleteAsync) { CanRun = () => Selected is not null },
            new ButtonAction("Export _all…", () => ExportPages.ShowAsync(dialogs, app, [.. _rows.Select(r => r.Saved)], Wording.Count(_rows.Count, "buffer", "buffers"))) { CanRun = () => _rows.Count > 0 },
            new ButtonAction("_Repair history", RepairAsync) { CanRun = () => !_repairing });
        _list.Chosen = OpenAsync;
        _list.Removed = () => _ = DeleteAsync();
        _onlyClosed.Changed += () => _ = RefreshAsync(focuses: false, tellsCount: true);
        _pages = new("Saved history") { IsReading = true, StartField = _list };
        _pages.Add("", f);
        _ = RefreshAsync(focuses: false);
    }

    public static void Open(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        dialogs.Open(own => new HistoryPages(own, app)._pages);
    }

    private Row? Selected => _rows.ElementAtOrDefault(_list.Selected);

    private async Task RefreshAsync(bool focuses, bool tellsCount = false)
    {
        var (saved, problem) = await _app.TryKeptAsync();
        if (_pages.IsClosed)
        {
            return;
        }

        // The row that was selected stays it, wherever it is by now.
        var before = Selected?.Saved;
        _rows = [.. saved.Where(s => !_onlyClosed.Value || !_app.IsOpen(s)).Select(s => new Row(s, _app.NameOf(s), _app.Describe(s), _app.NetworkOf(s) is null))];
        _list.Empty = problem ?? (saved.Count == 0 ? "No history is saved" : "No closed buffer has history");
        var at = _rows.FindIndex(r => (r.Saved.NetworkId, r.Saved.Name) == (before?.NetworkId, before?.Name));
        _list.Fill(_rows.Select(r => r.ToString()), at >= 0 ? at : Math.Max(0, _list.Selected), focuses);
        _buttons.Refresh();
        if (_rows.Count == 0)
        {
            _dialogs.Say(_list.Empty);
        }
        else if (tellsCount)
        {
            _dialogs.Say(Wording.Count(_rows.Count, "buffer", "buffers"));
        }
    }

    /// <summary>Goes to the buffer. A closed one opens to be read, without joining the channel.</summary>
    private Task OpenAsync()
    {
        if (Selected is not { } row)
        {
            return Task.CompletedTask;
        }

        if (row.IsRemoved || _app.OpenKept(row.Saved) is null)
        {
            return _dialogs.TellAsync($"{row.Name} is of a network that you removed. To read it, export it.");
        }

        _pages.Close();
        return Task.CompletedTask;
    }

    private async Task RepairAsync()
    {
        if (_repairing)
        {
            return;
        }

        _repairing = true;
        _buttons.Refresh();
        var (worked, answer) = await _app.History.RepairAsync();
        _repairing = false;
        if (worked && !_pages.IsClosed)
        {
            await RefreshAsync(focuses: true);
        }

        if (_pages.IsClosed)
        {
            _app.Announcer.Answer(answer);
        }
        else
        {
            _buttons.Refresh();
            _dialogs.Say(answer);
        }
    }

    private async Task DeleteAsync()
    {
        if (Selected is { } row && await DeleteAsync(_dialogs, _app, row.Saved, row.Name))
        {
            await RefreshAsync(focuses: true);
        }
    }

    /// <summary>Deletes a conversation's history once the user is sure.</summary>
    public static async Task<bool> DeleteAsync(IDialogs dialogs, ChatApp app, string networkId, string key, string name)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        var (rows, problem) = await app.TryKeptAsync();
        if (rows.FirstOrDefault(r => r.NetworkId == networkId && r.Name == key) is not { } saved)
        {
            dialogs.Say(problem ?? $"No history is saved for {name}");
            return false;
        }

        return await DeleteAsync(dialogs, app, saved, name);
    }

    private static async Task<bool> DeleteAsync(IDialogs dialogs, ChatApp app, SavedConversation saved, string name)
    {
        if (!await dialogs.AgreesAsync($"Delete {Wording.Count(saved.Count, "line", "lines")} of saved history for {name}?\n\nThis can't be undone. Text logs, bookmarks, and what a server or bouncer keeps, aren't deleted.", isRisky: true, yes: "Delete"))
        {
            return false;
        }

        if (await app.DeleteHistoryAsync(saved) is null)
        {
            await dialogs.TellAsync($"The history of {name} couldn't be deleted{(app.History.Problem is { } why ? ": " + why.TrimEnd('.') : "")}.");
            return false;
        }

        dialogs.Say($"History of {name} deleted" + await app.NewerLinesAsync(saved));
        return true;
    }

    private sealed record Row(SavedConversation Saved, string Name, string About, bool IsRemoved)
    {
        public override string ToString() => About;
    }
}
