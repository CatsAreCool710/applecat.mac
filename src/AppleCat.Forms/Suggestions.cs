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

/// <summary>The suggestions as they are to be shown.</summary>
/// <param name="Chosen">The row that the arrows went to, or -1 while they weren't used.</param>
/// <param name="Keys">What to press now, or nothing.</param>
public sealed record ShownSuggestions(IReadOnlyList<string> Rows, int Chosen, string Keys);

/// <summary>
/// What can come next, while someone types. The keyboard stays in the message box: arrows choose, Tab
/// or Enter uses the choice, and Escape puts them away. The choice is spoken, since a screen reader
/// follows the keyboard. What draws them has nothing to say to it, or everything would be said twice.
/// </summary>
public sealed class Suggestions(ChatApp app)
{
    private const int Most = 50;
    private readonly List<string> _rows = [];
    private int _waits;

    /// <summary>What to show is new. Null when there is nothing.</summary>
    public event Action<ShownSuggestions?>? Changed;

    /// <summary>How long nobody has to type before the first one is spoken.</summary>
    public TimeSpan Pause { get; set; } = TimeSpan.FromMilliseconds(700);

    public Completion? Shown { get; private set; }

    /// <summary>The one that the arrows went to, or -1 while they weren't used.</summary>
    public int Chosen { get; private set; } = -1;

    public bool IsOpen => Shown is not null;

    /// <summary>What to press now, or nothing if that isn't wanted.</summary>
    private string Keys => app.Preferences.TellsSuggestionKeys ? Wording.SuggestionKeys(_rows.Count, Chosen >= 0, app.Preferences.EnterTakesSuggestion) : "";

    public void Show(Completion? found)
    {
        _waits++;
        if (found is null && Shown is null)
        {
            return;
        }

        (Shown, Chosen) = (found, -1);
        _rows.Clear();
        for (var i = 0; i < Math.Min(Most, found?.Count ?? 0); i++)
        {
            _rows.Add(found!.About(i) is { Length: > 0 } about ? $"{found.Choices[i]}   {Wording.Shorten(about, 80)}" : found.Choices[i]);
        }

        Tell();
        if (IsOpen && app.Preferences.SpeaksSuggestions)
        {
            _ = SpeakLaterAsync(_waits);
        }
    }

    /// <summary>Puts them away. False when there were none.</summary>
    public bool Hide()
    {
        var wasOpen = IsOpen;
        Show(null);
        return wasOpen;
    }

    /// <summary>Goes to the next one or the one before, round at the ends.</summary>
    public bool Move(int by)
    {
        if (!IsOpen)
        {
            return false;
        }

        _waits++;
        var isFirst = Chosen < 0;
        Chosen = isFirst ? by > 0 ? 0 : _rows.Count - 1 : (Chosen + by + _rows.Count) % _rows.Count;
        Tell();
        app.Announcer.Answer(Said(Chosen, isFirst ? Keys : ""));
        return true;
    }

    private void Tell() => Changed?.Invoke(IsOpen ? new([.. _rows], Chosen, Keys) : null);

    /// <summary>Once for each pause, and after everything else that is being said.</summary>
    private async Task SpeakLaterAsync(int wait)
    {
        await Task.Delay(Pause);
        if (wait == _waits)
        {
            app.Announcer.Hint(Said(0, Keys));
        }
    }

    private string Said(int index, string keys) => Wording.Suggestion(Shown!.Spoken(index).TrimStart('/'), index, _rows.Count, keys);
}
