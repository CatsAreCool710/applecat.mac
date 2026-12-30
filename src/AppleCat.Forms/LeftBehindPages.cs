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

/// <summary>What scripts and plugins left behind that were removed: settings, files, passwords. All of it can be deleted here.</summary>
public sealed class LeftBehindPages
{
    /// <summary>How many of them a question tells about one by one.</summary>
    private const int MostTold = 10;

    private readonly ChatApp _app;
    private readonly IDialogs _dialogs;
    private readonly Pages _pages;
    private readonly ListField _list;
    private readonly NoteField _note;
    private readonly ButtonsField _buttons;
    private IReadOnlyList<ExtensionData> _left = [];

    private LeftBehindPages(IDialogs dialogs, ChatApp app)
    {
        (_dialogs, _app) = (dialogs, app);
        _pages = Pages.Reading("Data of removed scripts and plugins", _ => { });
        var form = _pages.All[0].Tabs[0];
        _list = form.Add(new ListField("_Left behind") { TakesSeveral = true });
        _buttons = form.Buttons(
            new ButtonAction("_Delete…", () => DeleteAsync(Selected)) { CanRun = () => Selected.Count > 0 },
            new ButtonAction("Delete _all…", () => DeleteAsync(_left)) { CanRun = () => _left.Count > 0 });
        _note = form.Note("");
        _list.Changed += _buttons.Refresh;
        _list.Removed = () => _ = DeleteAsync(Selected);
        _list.Menu = () => Selected.Count == 0 ? [] : [new("_Delete…", () => _ = DeleteAsync(Selected))];
        app.Extensions.Changed += Refresh;
        _pages.Closed += () => app.Extensions.Changed -= Refresh;
        Refresh();
    }

    public static Task ShowAsync(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        return dialogs.ShowAsync(own => new LeftBehindPages(own, app)._pages);
    }

    private IReadOnlyList<ExtensionData> Selected => [.. _list.AllSelected.Where(i => i < _left.Count).Select(i => _left[i])];

    private void Refresh()
    {
        var before = Selected.Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var at = _list.Selected;
        (_left, var problem) = _app.Extensions.LeftBehind();
        List<int> all = [.. _left.Index().Where(d => before.Contains(d.Item.Name)).Select(d => d.Index)];
        _list.Empty = problem ?? "Removed scripts and plugins left nothing behind";
        _list.Fill(_left.Select(TextOf), all.Count > 0 ? all[0] : Math.Max(0, at), all: all);
        _note.Text = Uncounted(_app);
        _note.IsShown = _note.Text.Length > 0;
        _buttons.Refresh();
    }

    /// <summary>What it is, what there is of it, and since when nobody needs it.</summary>
    public static string TextOf(ExtensionData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return $"{data.Name}, {data.Kind}: {data.Words}"
            + (data.RemovedAt is { } removed ? $", removed on {Wording.Day(removed)}" : data.ChangedAt is { } changed ? $", last changed on {Wording.Day(changed)}" : "");
    }

    /// <summary>For a question about them: what goes, and what that is one by one.</summary>
    public static (string What, string All) WordsOf(IReadOnlyList<ExtensionData> which)
    {
        ArgumentNullException.ThrowIfNull(which);
        return which.Count == 1 ? ($"what {which[0].Name} left behind", which[0].Words)
            : ($"what {which.Count} scripts and plugins left behind",
                string.Join('\n', which.Take(MostTold).Select(d => $"{d.Name}: {d.Words}")) + (which.Count > MostTold ? $"\nAnd {which.Count - MostTold} more" : ""));
    }

    /// <summary>Why their passwords can't be told, or nothing.</summary>
    public static string Uncounted(ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.Secrets.Problem is { } locked ? $"Their passwords and keys aren't counted here, because saved passwords can't be read now: {locked.TrimEnd('.')}" : "";
    }

    private async Task DeleteAsync(IReadOnlyList<ExtensionData> which)
    {
        if (which.Count == 0)
        {
            return;
        }

        var (what, all) = WordsOf(which);
        if (!await _dialogs.AgreesAsync($"Delete {what}?\n\n{all}.\n\nThis can't be undone. A backup from before still has it.", isRisky: true, "_Delete"))
        {
            return;
        }

        var problem = _app.Extensions.DeleteLeft(which);
        if (_pages.IsClosed)
        {
            _app.Announcer.Answer(problem ?? $"Deleted {what}");
            return;
        }

        Refresh();
        if (problem is not null)
        {
            await _dialogs.TellAsync(problem);
        }
        else
        {
            _dialogs.Say($"Deleted {what}{(_left.Count == 0 && _list.Rows.Count == 0 ? ". Nothing is left behind now" : "")}");
        }
    }
}
