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
using AppleCat.Core;

namespace AppleCat.Forms;

/// <summary>Finds an emoji by its name. Those that were used last come first.</summary>
public static class EmojiPages
{
    private const int MostRecent = 30;
    private static readonly List<string> _recent = [];

    /// <summary>What was picked, in the user's skin tone, or null when it was cancelled.</summary>
    public static async Task<string?> AskAsync(IDialogs dialogs, string title, SkinTone tone)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        List<(string Plain, string Text, string Name)> found = [];
        ListField? list = null;
        Pause? pause = null;
        var isAgreed = await dialogs.ShowAsync(own =>
        {
            var find = new TextField("_Find", "");

            // The name alone is read, since screen readers have names of their own for the picture.
            list = find.Finds = new ListField("_Emoji") { Empty = "Nothing found", Signs = i => [new(found[i].Text)] };
            void Fill()
            {
                found = [.. Matching(find.Trimmed).Select(e => (e.Text, SkinTones.Apply(e.Text, tone), e.Name))];
                if (found.Count == 0 && find.Trimmed.Length > 0 && !find.Trimmed.Any(char.IsAsciiLetterOrDigit))
                {
                    // One that was typed or pasted itself is taken as it is.
                    found.Add((find.Trimmed, find.Trimmed, "as you typed it"));
                }

                list.Fill(found.Select(e => e.Name), 0);
            }

            find.Changed += Fill;
            pause = Pause.Saying(find, own, () => Pause.First(list.Rows));
            Fill();
            var pages = Pages.Of(title, f =>
            {
                f.Add(find);
                f.Add(list);
            });
            pages.WhyNot = () => found.Count == 0 ? new(find, "No emoji has that name") : null;
            return pages;
        });
        pause?.Stop();
        if (!isAgreed || list!.Selected < 0 || list.Selected >= found.Count)
        {
            return null;
        }

        var picked = found[list.Selected];
        _recent.Remove(picked.Plain);
        _recent.Insert(0, picked.Plain);
        if (_recent.Count > MostRecent)
        {
            _recent.RemoveAt(MostRecent);
        }

        return picked.Text;
    }

    private static ImmutableArray<Emoji> Matching(string typed) => typed.Trim(':') is { Length: > 0 } name ? Emoji.Find(name)
        : [.. _recent.Select(r => Emoji.All.FirstOrDefault(e => e.Text == r)).OfType<Emoji>(), .. Emoji.All.Where(e => !_recent.Contains(e.Text))];
}
