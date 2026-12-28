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

namespace AppleCat.Forms;

/// <summary>Finds a row by its first letters, typed one after the other. The same letter again goes on to the next.</summary>
public sealed class FirstLetters
{
    /// <summary>How long (in milliseconds) the next letter still belongs to the last.</summary>
    private const int Pause = 1000;

    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth;
    private string _typed = "";
    private long _at;

    /// <summary>Gives the row to go to, or -1 when none begins like that.</summary>
    /// <param name="names">What the rows are found by.</param>
    /// <param name="from">The row that the user is at, or -1.</param>
    /// <param name="now">The time in milliseconds.</param>
    public int Find(string letter, IReadOnlyList<string> names, int from, long now)
    {
        ArgumentNullException.ThrowIfNull(letter);
        ArgumentNullException.ThrowIfNull(names);
        _typed = now - _at > Pause ? letter : _typed + letter;
        _at = now;

        // aaa is the third with an a, unless something begins like that.
        var isSame = _typed.Length > letter.Length && _typed.Replace(letter, "", StringComparison.CurrentCultureIgnoreCase).Length == 0;
        return _typed.Length == letter.Length ? Look(letter, 1) : Look(_typed, 0) is >= 0 and var found ? found : isSame ? Look(letter, 1) : -1;

        // From the next one on for a new letter, and from here while a name is being typed.
        int Look(string text, int step) => names.Count == 0 ? -1 : Enumerable.Range(0, names.Count)
            .Select(i => (Math.Max(from + step, 0) + i) % names.Count).Where(i => Begins(names[i], text)).DefaultIfEmpty(-1).First();
    }

    /// <summary>The sign before the name of a channel needn't be typed.</summary>
    private static bool Begins(string name, string text) =>
        CultureInfo.CurrentCulture.CompareInfo.IsPrefix(name, text, Loose) || CultureInfo.CurrentCulture.CompareInfo.IsPrefix(name.TrimStart('#', '&', '+', '!'), text, Loose);
}
