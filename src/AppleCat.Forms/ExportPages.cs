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

/// <summary>What of a history to export, and how. Asks for the place, and stays open until everything is written.</summary>
public sealed class ExportPages
{
    private readonly IDialogs _dialogs;
    private readonly ChatApp _app;
    private readonly IReadOnlyList<SavedConversation> _which;
    private readonly Pages _pages;
    private readonly ChoiceField _range;
    private readonly TextField _from;
    private readonly TextField _to;
    private readonly List<(ExportKinds Kind, CheckField Box)> _kinds;
    private readonly CheckField _hidesNicks;
    private readonly CheckField _hidesAddresses;
    private readonly ChoiceField _format;
    private readonly ChoiceField _time;
    private readonly TextField _own;
    private readonly CheckField _isUtc;
    private readonly CheckField _keepsFormatting;
    private readonly CheckField _hasHeader;
    private readonly CheckField _marksDays;
    private readonly ChoiceField _files;
    private readonly CheckField _isZip;
    private readonly TextField _password;
    private CancellationTokenSource? _running;

    private ExportPages(IDialogs dialogs, ChatApp app, IReadOnlyList<SavedConversation> which, string name)
    {
        (_dialogs, _app, _which) = (dialogs, app, which);
        var last = app.LastExport;
        var what = new Form("What to export");
        _range = what.Choice("_From when", ExportTitles.Ranges, 0);
        var today = app.Clock.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        _from = what.Text("Fi_rst day (year-month-day)", today);
        _to = what.Text("_Last day (year-month-day)", today);
        _kinds = [.. ExportTitles.Kinds.Select(k => (k.Kind, what.Check(k.Kind switch
        {
            ExportKinds.Messages => "_Messages and notices",
            ExportKinds.Actions => "_Actions",
            ExportKinds.Joins => "_Joins and parts",
            ExportKinds.Quits => "_Quits",
            _ => "_Other events, such as topics and modes",
        }, last.Kinds.HasFlag(k.Kind))))];
        _hidesNicks = what.Check("Write _nick1, nick2 and so on in place of the nicks", last.HidesNicks);
        _hidesAddresses = what.Check("Leave out w_here people connect from", last.HidesAddresses);

        var look = new Form("What it looks like");
        _format = look.Choice("_Kind of file", ExportTitles.Formats, (int)last.Format);
        var now = app.Clock.GetUtcNow();
        var isListed = ExportChoice.Times.Contains(last.Time);
        _time = look.Choice("_Time before each line", [.. ExportChoice.Times.Select(t => ExportTitles.OfTime(t, now)), "A format of your own"], isListed ? ExportChoice.Times.IndexOf(last.Time) : ExportChoice.Times.Length);
        _own = look.Text("Time _format, such as yyyy-MM-dd HH:mm", isListed ? LogStyle.UsualTime : last.Time);
        _isUtc = look.Check("Times in _UTC", last.IsUtc);
        _keepsFormatting = look.Check("Keep colors, _bold and the like", last.KeepsFormatting);
        _hasHeader = look.Check("_Start with what it is from", last.HasHeader);
        _marksDays = look.Check("A line where a new _day starts", last.MarksDays);

        var place = new Form("Files");
        _files = place.Choice("F_iles", ExportTitles.Files, (int)last.Files);
        _isZip = place.Check("Put everything in one _zip file", last.IsZip);
        _password = place.Secret("Pass_word for the zip file (blank for none)", null);
        place.Note("With a password, the zip file is encrypted. The names of the files in it can still be seen, and not every program can open it. 7-Zip can.");

        _range.Changed += ShowFields;
        _time.Changed += ShowFields;
        _isZip.Changed += ShowFields;
        _hidesNicks.Changed += ShowFields;
        ShowFields();
        _pages = new($"Export history of {name}") { Ok = "_Export…", WhyNot = () => Read().Problem, MayAccept = ExportAsync, MayClose = MayCloseAsync };
        _pages.Add("", what, look, place);
        _pages.Closed += () => _running?.Cancel();
    }

    /// <param name="which">The buffers to export.</param>
    /// <param name="name">What they are called together: a buffer, or how many there are.</param>
    public static Task ShowAsync(IDialogs dialogs, ChatApp app, IReadOnlyList<SavedConversation> which, string name)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(which);
        return dialogs.ShowAsync(own => new ExportPages(own, app, which, name)._pages);
    }

    private void ShowFields()
    {
        _from.IsShown = _to.IsShown = _range.Value == (int)ExportRange.Between;
        _own.IsShown = _time.Value == ExportChoice.Times.Length;
        _password.IsShown = _isZip.Value;

        // Without nicks there are no addresses either.
        _hidesAddresses.IsEnabled = !_hidesNicks.Value;
    }

    /// <summary>What was chosen, or what is wrong and where.</summary>
    private (ExportChoice Choice, FieldProblem? Problem) Read()
    {
        var kinds = _kinds.Where(k => k.Box.Value).Aggregate(ExportKinds.None, (all, k) => all | k.Kind);
        var time = _time.Value < ExportChoice.Times.Length ? ExportChoice.Times[_time.Value] : _own.Trimmed;
        var choice = new ExportChoice
        {
            Kinds = kinds,
            HidesNicks = _hidesNicks.Value,
            HidesAddresses = _hidesAddresses.Value || _hidesNicks.Value,
            Format = (ExportFormat)_format.Value,
            Time = time,
            IsUtc = _isUtc.Value,
            KeepsFormatting = _keepsFormatting.Value,
            HasHeader = _hasHeader.Value,
            MarksDays = _marksDays.Value,
            Files = (ExportFiles)_files.Value,
            IsZip = _isZip.Value,
            Password = _isZip.Value ? _password.Value : "",
        };
        if (kinds == ExportKinds.None)
        {
            return (choice, new(_kinds[0].Box, "Choose at least one kind of line."));
        }

        if (ExportChoice.WhyNotTime(time) is { } wrong)
        {
            return (choice, new(_own, wrong.TrimEnd('.') + "."));
        }

        var (ranged, problem, isEnd) = choice.In((ExportRange)_range.Value, _from.Value, _to.Value, _app.Clock.GetUtcNow());
        return (ranged, problem is null ? null : new(isEnd ? _to : _from, problem));
    }

    /// <summary>Asks for the place and writes everything. False when it isn't all there, so that something can be changed.</summary>
    private async Task<bool> ExportAsync()
    {
        var choice = Read().Choice;
        if (await AskForPlaceAsync(choice) is not { } path)
        {
            return false;
        }

        _app.LastExport = choice;
        using var running = new CancellationTokenSource();
        _running = running;
        _dialogs.Say("Exporting. Cancel stops it");
        ExportResult result;
        try
        {
            result = await _app.ExportAsync(_which, path, choice, stop: running.Token);
        }
        finally
        {
            _running = null;
        }

        if (result.Problem is null)
        {
            _dialogs.Say($"{Wording.Count(result.Lines, "line", "lines")} exported");
            return true;
        }

        var written = result.Files > 0 ? $" {Wording.Count(result.Lines, "line", "lines")} in {Wording.Count(result.Files, "file", "files")} were written." : "";
        await _dialogs.TellAsync(result.Problem.TrimEnd('.') + "." + written);
        return false;
    }

    /// <summary>While it is running, Cancel only stops that.</summary>
    private Task<bool> MayCloseAsync()
    {
        _running?.Cancel();
        return Task.FromResult(_running is null);
    }

    /// <summary>A file when it is one, or else a folder. Null when the user changed their mind.</summary>
    private async Task<string?> AskForPlaceAsync(ExportChoice choice)
    {
        var usual = _app.ExportPath(_which, choice);
        if (choice.MakesZip || (_which.Count == 1 && choice.Files == ExportFiles.One))
        {
            return await _dialogs.SaveFileAsync(_pages.Title, Path.GetFileName(usual));
        }

        // Many files go in a folder of their own, so that they aren't among others.
        return await _dialogs.OpenFolderAsync("Where to put the folder with the files") is { } folder ? Path.Combine(folder, Path.GetFileName(usual)) : null;
    }
}
