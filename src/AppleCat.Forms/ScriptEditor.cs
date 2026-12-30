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
using AppleCat.Core.Extensions;

namespace AppleCat.Forms;

/// <summary>Changes a script, checks it and loads it again.</summary>
public sealed class ScriptEditor
{
    private static readonly List<ScriptEditor> _open = [];

    private static (KeyChord Save, KeyChord Load, KeyChord Line, KeyChord Find, KeyChord Next, KeyChord Before) Keys =>
        (new("S", KeyModifiers.Ctrl), new("F5", KeyModifiers.None), new(KeyStyle.OnMac ? "L" : "G", KeyModifiers.Ctrl), new("F", KeyModifiers.Ctrl), new("F3", KeyModifiers.None), new("F3", KeyModifiers.Shift));

    private readonly IDialogs _dialogs;
    private readonly ChatApp _app;
    private readonly string _name;
    private readonly string _path;
    private readonly CodeField _text;
    private readonly NoteField _place = new("");
    private readonly TextField _state;
    private readonly Pause _pause = new(TimeSpan.FromSeconds(2));

    /// <summary>The text as it is in the file, and when that was written.</summary>
    private string _saved = "";
    private DateTime _writtenAt;
    private string _ending = "\n";
    private string _sought = "";

    /// <summary>What isn't saved isn't wanted any more.</summary>
    private bool _isDone;

    /// <summary>There is a draft that couldn't be read, so nobody has seen what is in it.</summary>
    private bool _isDraftUnread;

    /// <summary>What Problems says about a draft that couldn't be written, until one can be.</summary>
    private string? _told;

    /// <summary>One question at a time, also when F5 is pressed twice.</summary>
    private bool _isBusy;

    private ScriptEditor(IDialogs dialogs, ChatApp app, string name)
    {
        (_dialogs, _app, _name, _path) = (dialogs, app, name, app.Extensions.ScriptPath(name));
        _text = new("Sc_ript", Read());
        var form = new Form();
        form.Add(_text);
        form.Add(_place);
        _state = form.Reading("_Problems", File.Exists(Draft) ? "This has the changes from last time, which weren't saved"
            : app.Catalog.Find(name, isPlugin: false) is not null ? "This script is from AppleCat's site, and an update to it replaces your changes. To keep them, copy it into a new script" : "None");
        form.Buttons(
            new ButtonAction("_Save", () => WithAsync(() => SaveAsync())) { Keys = Keys.Save },
            new ButtonAction("Save and _load", () => WithAsync(SaveAndLoadAsync)) { Keys = Keys.Load },
            new ButtonAction("_Go to line…", () => WithAsync(GoToLineAsync)) { Keys = Keys.Line },
            new ButtonAction("_Find…", () => WithAsync(FindAsync)) { Keys = Keys.Find });
        Pages = new($"Edit {name}") { IsReading = true, StartField = _text, Pressed = OnKey, MayClose = MayCloseAsync };
        Pages.Add("", form);
        _text.Moved += ShowPlace;
        _text.Changed += () =>
        {
            ShowPlace();

            // So that hardly anything is lost, whatever happens to AppleCat.
            _pause.Start(KeepWhileTyping);
        };
        ShowPlace();
        _open.Add(this);
        Pages.Closed += () =>
        {
            _open.Remove(this);
            _pause.Stop();
            Keep();
        };
    }

    private Pages Pages { get; }

    /// <summary>Changes that weren't saved are kept beside the script.</summary>
    private string Draft => _path + ".unsaved";

    private bool IsChanged => _text.Value != _saved;

    /// <summary>Opens a script, or brings its window up when it is open already.</summary>
    public static void Open(IDialogs dialogs, ChatApp app, string name)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        var path = app.Extensions.ScriptPath(name);
        if (_open.Find(e => e._path.Equals(path, StringComparison.OrdinalIgnoreCase)) is { } open)
        {
            open.Pages.BringUp();
            return;
        }

        dialogs.Open(own => new ScriptEditor(own, app, name).Pages);
    }

    /// <summary>
    /// To be asked before AppleCat closes because the user wants that. Changes that aren't saved are there again
    /// the next time, so only when that can't be is there a question. False to stay open.
    /// </summary>
    /// <param name="present">Brings up the window that the question belongs to.</param>
    public static async Task<bool> MayCloseAllAsync(IDialogs dialogs, Action present)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(present);
        if (NotKept() is not { Count: > 0 } lost)
        {
            return true;
        }

        present();
        return await dialogs.AgreesAsync($"{Wording.Names(lost)} {(lost.Count == 1 ? "has changes that aren't" : "have changes that aren't")} saved, and AppleCat couldn't keep them for the next time. The disk may be full. Exit anyway and lose them?", isRisky: true);
    }

    /// <summary>The scripts with changes that aren't saved, and that can't be kept for the next time either.</summary>
    public static IReadOnlyList<string> NotKept() => [.. _open.Where(e => !e.Keep()).Select(e => e._name)];

    /// <summary>AppleCat closes: what isn't saved is there again the next time, and nothing is asked.</summary>
    public static void KeepAll()
    {
        foreach (var editor in _open)
        {
            editor.Keep();
            editor._isDone = true;
        }
    }

    private string WithEndings() => _text.Value.ReplaceLineEndings(_ending);

    private string Read()
    {
        try
        {
            var text = File.ReadAllText(_path);
            _ending = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            _saved = text.ReplaceLineEndings("\n");
            _writtenAt = File.GetLastWriteTimeUtc(_path);
            _isDraftUnread = File.Exists(Draft);
            var shown = _isDraftUnread ? File.ReadAllText(Draft).ReplaceLineEndings("\n") : _saved;
            _isDraftUnread = false;
            return shown;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            return _saved;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It is half a file, which nothing reads.
        }
    }

    private void ShowPlace()
    {
        var (line, column) = _text.Place;
        _place.Text = $"Line {line}, column {column}";
    }

    // ---- Saving.

    /// <summary>False when that couldn't be. What was kept before is still there then.</summary>
    private bool Keep()
    {
        if (_isDone)
        {
            return true;
        }

        var newer = Draft + ".new";
        try
        {
            if (IsChanged)
            {
                // Beside the older one, which would be gone if the disk is full.
                File.WriteAllText(newer, WithEndings());
                File.Move(newer, Draft, overwrite: true);
                _isDraftUnread = false;
            }
            else if (!_isDraftUnread)
            {
                File.Delete(Draft);
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            TryDelete(newer);
            return !IsChanged;
        }
    }

    /// <summary>The same after a pause in typing. That it doesn't work is told once, and not at every pause.</summary>
    private void KeepWhileTyping()
    {
        var isKept = Keep();
        if (!isKept && _told is null)
        {
            _state.Value = _told = "Your changes aren't saved, and AppleCat couldn't keep them for the next time. The disk may be full";
            _dialogs.Say(_told);
        }
        else if (isKept && _told is not null)
        {
            // Something else can be there by now.
            _state.Value = _state.Value == _told ? "None" : _state.Value;
            _told = null;
        }
    }

    /// <summary>Saves it, and says what is wrong with it. It is saved all the same, to go on with later. True when it is all right.</summary>
    private async Task<bool> SaveAsync(bool isQuiet = false)
    {
        if (File.Exists(_path) && File.GetLastWriteTimeUtc(_path) != _writtenAt
            && !await _dialogs.AgreesAsync($"Another program changed {_name} since you opened it. Replace it with what you have here?", isRisky: true))
        {
            return false;
        }

        var text = WithEndings();
        if (_app.Extensions.Save(_name, text) is { } problem)
        {
            _state.Value = problem;
            await _dialogs.TellAsync(problem);
            return false;
        }

        (_saved, _writtenAt) = (text.ReplaceLineEndings("\n"), File.GetLastWriteTimeUtc(_path));
        (_told, _isDraftUnread) = (null, false);
        Keep();
        if (ExtensionList.FindMistake(_saved) is { } mistake)
        {
            _state.Value = $"Line {mistake.Line}, column {mistake.Column}: {mistake.What}";
            _dialogs.Say($"Saved. {_state.Value}");
            _text.GoTo(mistake.Line, mistake.Column);
            return false;
        }

        _state.Value = "None";
        if (!isQuiet)
        {
            _dialogs.Say("Saved");
        }

        return true;
    }

    private async Task SaveAndLoadAsync()
    {
        if (!await SaveAsync(isQuiet: true))
        {
            return;
        }

        if (_app.Extensions.Load(_name, isPlugin: false) is { } problem)
        {
            _state.Value = problem;
            _dialogs.Say($"Saved, and not loaded. {problem}");
        }
        else
        {
            _dialogs.Say(_app.Extensions.Greeting(_name));
        }
    }

    private async Task<bool> MayCloseAsync()
    {
        if (_isDone || !IsChanged)
        {
            return true;
        }

        switch (await _dialogs.AskToSaveAsync($"Save the changes to {_name}?"))
        {
            case true:
                // With a mistake in it, it is saved and closes. Only when it couldn't be saved it stays.
                await SaveAsync(isQuiet: true);
                return !IsChanged;
            case false:
                _text.Value = _saved;
                return true;
            default:
                return false;
        }
    }

    // ---- Moving around.

    private bool OnKey(KeyChord keys)
    {
        if (KeyStyle.OnMac && keys.Key == "G")
        {
            keys = keys.Modifiers switch
            {
                KeyModifiers.Ctrl => Keys.Next,
                KeyModifiers.Ctrl | KeyModifiers.Shift => Keys.Before,
                _ => keys,
            };
        }

        Func<Task>? run = keys == Keys.Save ? () => SaveAsync() : keys == Keys.Load ? SaveAndLoadAsync : keys == Keys.Line ? GoToLineAsync : keys == Keys.Find ? FindAsync
            : keys == Keys.Next ? () => FindNextAsync(1) : keys == Keys.Before ? () => FindNextAsync(-1) : null;
        if (run is null)
        {
            return false;
        }

        Run(run);
        return true;
    }

    private async void Run(Func<Task> what)
    {
        try
        {
            await WithAsync(what);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            _dialogs.Say(e.Message);
        }
    }

    private async Task WithAsync(Func<Task> what)
    {
        if (_isBusy)
        {
            return;
        }

        _isBusy = true;
        try
        {
            await what();
        }
        finally
        {
            _isBusy = false;
        }
    }

    private async Task GoToLineAsync()
    {
        var last = _text.Value.AsSpan().Count('\n') + 1;
        static int? Number(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.CurrentCulture, out var number) && number > 0 ? number : null;
        if (await _dialogs.AskAsync("Go to line", $"_Line (1 to {last})", $"{_text.Place.Line}", t => Number(t) is null ? "Type a number" : null) is { } typed)
        {
            _text.GoTo(Math.Min(Number(typed)!.Value, last));
        }
    }

    private async Task FindAsync()
    {
        var selected = _text.Value.Substring(_text.Start, _text.Length);
        TextField what = new("Find _what", selected.Length is > 0 and < 100 && !selected.Contains('\n', StringComparison.Ordinal) ? selected : _sought) { WhyNot = Parts.Needed };
        if (await _dialogs.AskFieldsAsync("Find in the script", null, what))
        {
            _sought = what.Value;
            await FindNextAsync(1);
        }
    }

    /// <summary>Goes to the next place with the text, and from the last on to the first.</summary>
    private async Task FindNextAsync(int step)
    {
        if (_sought.Length == 0)
        {
            await FindAsync();
            return;
        }

        const StringComparison How = StringComparison.OrdinalIgnoreCase;
        var text = _text.Value;
        var at = step > 0 ? text.IndexOf(_sought, Math.Min(text.Length, _text.Start + _text.Length), How) : text.AsSpan(0, Math.Min(text.Length, _text.Start)).LastIndexOf(_sought, How);
        at = at >= 0 ? at : step > 0 ? text.IndexOf(_sought, How) : text.LastIndexOf(_sought, How);
        if (at < 0)
        {
            _dialogs.Say($"{_sought} not found");
            return;
        }

        _text.Select(at, _sought.Length);
        var line = _text.Place.Line;
        _dialogs.Say($"Line {line}: {text.Split('\n')[line - 1].Trim()}");
    }
}
