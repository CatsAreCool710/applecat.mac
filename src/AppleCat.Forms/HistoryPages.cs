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

/// <summary>The history that is kept on this computer, also of networks and channels that are gone.</summary>
public sealed class HistoryPages
{
    private readonly IDialogs _dialogs;
    private readonly ChatApp _app;
    private readonly Pages _pages;
    private readonly ListField _list;
    private readonly ButtonsField _buttons;
    private List<Row> _rows = [];

    private HistoryPages(IDialogs dialogs, ChatApp app)
    {
        (_dialogs, _app) = (dialogs, app);
        var f = new Form();
        _list = f.Add(new ListField("_Conversations"));
        _buttons = f.Buttons(
            new ButtonAction("_Export…", () => Selected is { } row ? ExportAsync(dialogs, app, row.Saved.NetworkId, row.Saved.Name, row.Network, row.Name) : Task.CompletedTask) { CanRun = () => Selected is not null },
            new ButtonAction("_Delete…", DeleteAsync) { CanRun = () => Selected is not null });
        _list.Removed = () => _ = DeleteAsync();
        _pages = new("Saved history") { IsReading = true };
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

    private async Task RefreshAsync(bool focuses)
    {
        var saved = await _app.History.ListAsync();
        if (_pages.IsClosed)
        {
            return;
        }

        _rows = [.. saved.Select(s => new Row(s, _app.NetworkOf(s) ?? "a removed network", _app.NameOf(s)))
            .OrderBy(r => r.Network, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)];
        _list.Fill(_rows.Select(r => r.ToString()), Math.Max(0, _list.Selected), focuses);
        _buttons.Refresh();
        if (_rows.Count == 0)
        {
            _dialogs.Say("No history is saved");
        }
    }

    private async Task DeleteAsync()
    {
        if (Selected is { } row && await DeleteAsync(_dialogs, _app, row.Saved.NetworkId, row.Saved.Name, row.Name))
        {
            await RefreshAsync(focuses: true);
        }
    }

    /// <summary>Asks for a file, and writes a conversation to it.</summary>
    public static async Task ExportAsync(IDialogs dialogs, ChatApp app, string networkId, string key, string network, string name)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        if (await dialogs.SaveFileAsync($"Export history of {name}", Path.GetFileName(app.ExportPath(network, name))) is not { } path)
        {
            return;
        }

        var (count, problem) = await app.ExportAsync(networkId, key, path);
        if (problem is null)
        {
            dialogs.Say($"{Wording.Count(count, "line", "lines")} exported");
        }
        else
        {
            await dialogs.TellAsync(problem.TrimEnd('.') + ".");
        }
    }

    /// <summary>Deletes a conversation's history once the user is sure.</summary>
    public static async Task<bool> DeleteAsync(IDialogs dialogs, ChatApp app, string networkId, string key, string name)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        if (!await dialogs.AgreesAsync($"Delete all saved history of {name}?\n\nThis can't be undone. Text logs, and what a server or bouncer keeps, aren't deleted.", isRisky: true))
        {
            return false;
        }

        app.DeleteHistory(networkId, key);
        dialogs.Say($"History of {name} deleted");
        return true;
    }

    private sealed record Row(SavedConversation Saved, string Network, string Name)
    {
        public override string ToString() => $"{Name} on {Network}, {Wording.Count(Saved.Count, "line", "lines")}, last {Wording.Moment(Saved.Last)}";
    }
}
