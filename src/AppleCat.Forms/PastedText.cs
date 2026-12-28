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

using System.Collections.Immutable;

namespace AppleCat.Forms;

/// <summary>
/// Which letters in the message box were pasted, so that a command that nobody typed is asked about
/// before it runs. It goes by the letters and not by the whole text: what is typed, pasted or deleted
/// around them changes nothing about where the name of the command came from.
/// </summary>
internal sealed class PastedText
{
    /// <summary>A text with what was pasted of it, to be kept while another one is in the box.</summary>
    /// <param name="Parts">From where to where, in letters.</param>
    /// <param name="IsOld">It was there before, and nobody knows any more how it was written.</param>
    public sealed record Kept(string Text, ImmutableArray<(int Start, int End)> Parts, bool IsOld = false)
    {
        public static Kept Nothing { get; } = new("", []);

        /// <summary>For one that comes from the settings. Those have the text alone, so it counts as pasted.</summary>
        public static Kept Unknown(string text) => text.Length == 0 ? Nothing : new(text, [(0, text.Length)], IsOld: true);
    }

    /// <summary>What was in the box since undoing starts, since undoing puts back one of these. The texts themselves aren't kept.</summary>
    private readonly Dictionary<(int Length, int Hash), ImmutableArray<(int Start, int End)>> _seen = [];
    private string _text = "";
    private ImmutableArray<(int Start, int End)> _parts = [];

    /// <inheritdoc cref="Kept.IsOld"/>
    public bool IsOld { get; private set; }

    public Kept Now => new(_text, _parts, IsOld);

    /// <summary>Goes on with a text that was kept.</summary>
    public void Start(Kept kept)
    {
        (_text, _parts, IsOld) = (kept.Text, kept.Parts, kept.IsOld);
        Forget();
    }

    /// <summary>Nothing from before now can be brought back.</summary>
    public void Forget()
    {
        _seen.Clear();
        See();
    }

    /// <summary>The text is another one by now, and what is new in it wasn't pasted.</summary>
    /// <param name="isFinished">What is new is the rest of what it takes the place of, as with Tab.</param>
    /// <returns>Where the new part is.</returns>
    public (int Start, int End) Follow(string now, int caret, bool isFinished = false)
    {
        if (now == _text)
        {
            return default;
        }

        // What is after the caret was there before. Only that tells which of several equal letters is new.
        caret = Math.Clamp(caret, 0, now.Length);
        var after = now.Length - caret;
        if (!_text.EndsWith(now[caret..], StringComparison.Ordinal))
        {
            after = 0;
            while (after < Math.Min(_text.Length, now.Length) && _text[^(after + 1)] == now[^(after + 1)])
            {
                after++;
            }
        }

        var start = _text.AsSpan(0, _text.Length - after).CommonPrefixLength(now.AsSpan(0, now.Length - after));
        var (oldEnd, newEnd) = (_text.Length - after, now.Length - after);
        var (gone, come) = (_text[start..oldEnd], now[start..newEnd]);
        if (isFinished && _parts.Any(p => p.Start < oldEnd && p.End > start))
        {
            Replace(start, oldEnd, newEnd);
            _parts = [.. _parts, (start, newEnd)];
        }
        else if (gone.Length > 0 && come.IndexOf(gone, StringComparison.Ordinal) is >= 0 and var around)
        {
            // Something came around it, such as formatting around what is selected.
            Replace(start, start, start + around);
            Replace(oldEnd + around, oldEnd + around, newEnd);
        }
        else if (come.Length > 0 && gone.IndexOf(come, StringComparison.Ordinal) is >= 0 and var within)
        {
            Replace(start, start + within, start);
            Replace(newEnd, oldEnd - within, newEnd);
        }
        else
        {
            Replace(start, oldEnd, newEnd);
        }

        if (now.Length <= 1)
        {
            // What is written from its first letter on is new, whatever that letter took the place of.
            _parts = [];
        }

        _text = now;
        See();
        return (start, newEnd);
    }

    /// <summary>This part of the text was pasted.</summary>
    public void Add(int start, int end)
    {
        (start, end) = (Math.Clamp(start, 0, _text.Length), Math.Clamp(end, 0, _text.Length));
        if (start < end)
        {
            (_parts, IsOld) = ([.. _parts, (start, end)], false);
            See();
        }
    }

    /// <summary>The user undid something, or did it again. What was pasted before is that once more.</summary>
    public void BringBack(string now, int caret)
    {
        if (_seen.TryGetValue(KeyOf(now), out var parts))
        {
            (_text, _parts) = (now, parts);
            return;
        }

        // One that went by unseen. What it brings back may be what was pasted.
        var wasPasted = _seen.Values.Any(p => !p.IsEmpty);
        var (start, end) = Follow(now, caret);
        if (wasPasted)
        {
            Add(start, end);
        }
    }

    /// <summary>Whether any of the first word was pasted, which is the name of a command.</summary>
    public bool HasFirstWord
    {
        get
        {
            var start = _text.AsSpan().IndexOfAnyExcept(' ', '\t', '\n');
            var end = start < 0 ? 0 : start;
            while (end < _text.Length && !char.IsWhiteSpace(_text[end]))
            {
                end++;
            }

            return _parts.Any(p => p.Start < end && p.End > start);
        }
    }

    /// <summary>Moves what is after a part that is longer or shorter now, and takes out what was in it.</summary>
    private void Replace(int start, int oldEnd, int newEnd)
    {
        var by = newEnd - oldEnd;
        _parts = [.. _parts.SelectMany(p => new[] { (p.Start, End: Math.Min(p.End, start)), (Start: Math.Max(p.Start, oldEnd) + by, End: p.End + by) }).Where(p => p.Item1 < p.Item2)];
    }

    private static (int Length, int Hash) KeyOf(string text) => (text.Length, text.GetHashCode(StringComparison.Ordinal));

    /// <summary>One that was pasted once stays that, also when the same is typed later. Undoing can go back to either.</summary>
    private void See()
    {
        if (!_parts.IsEmpty || !_seen.ContainsKey(KeyOf(_text)))
        {
            _seen[KeyOf(_text)] = _parts;
        }
    }
}
