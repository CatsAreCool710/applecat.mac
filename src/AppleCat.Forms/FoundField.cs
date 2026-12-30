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

/// <summary>Does something once nothing new has come for a while.</summary>
public sealed class Pause(TimeSpan time)
{
    private int _number;

    public async void Start(Action then)
    {
        ArgumentNullException.ThrowIfNull(then);
        var number = ++_number;
        await Task.Delay(time);
        if (number == _number)
        {
            then();
        }
    }

    public void Stop() => _number++;

    /// <summary>
    /// Says what was found once typing in a field pauses, because the list isn't where the keyboard
    /// is. It goes after whatever fills the list. What it gives has to be stopped when the window closes.
    /// </summary>
    internal static Pause Saying(TextField typed, IDialogs dialogs, Func<string> text)
    {
        var pause = new Pause(TimeSpan.FromMilliseconds(600));
        typed.Changed += () => pause.Start(() => dialogs.Say(text()));
        return pause;
    }

    /// <summary>The first that was found, and how many more there are.</summary>
    internal static string First(IReadOnlyList<string> found) => found.Count == 0 ? "Nothing found" : $"{found[0]}{(found.Count > 1 ? $", and {found.Count - 1} more" : "")}";
}

/// <summary>A field on one of the pages, and what its page is called.</summary>
public sealed record FoundField(string Name, string Place, Field Field)
{
    public override string ToString() => $"{Name}, in {Place}";

    /// <summary>Everything in a window that can be looked for.</summary>
    public static IReadOnlyList<FoundField> In(Pages pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        return [.. pages.All.SelectMany(p => p.Tabs.SelectMany(t => t.Fields.Where(f => f is { IsShown: true, Name.Length: > 0 } and (CheckField or ChoiceField or TextField or ListField))
            .Select(f => new FoundField(f.Name, t.Title.Length > 0 && p.Tabs.Count > 1 ? $"{p.Title}, {t.Title}" : p.Title, f))))];
    }

    /// <summary>Those that have every word that was typed. The ones whose own name has them all come first.</summary>
    public static IEnumerable<FoundField> Matching(IEnumerable<FoundField> all, string text) => Matching(all, text, f => f.Name, f => f.Place);

    /// <inheritdoc cref="Matching(IEnumerable{FoundField}, string)"/>
    internal static IEnumerable<T> Matching<T>(IEnumerable<T> all, string text, Func<T, string> name, Func<T, string> place)
    {
        ArgumentNullException.ThrowIfNull(text);
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool HasAll(string where) => words.All(w => where.Contains(w, StringComparison.CurrentCultureIgnoreCase));
        return all.Where(f => HasAll($"{name(f)} {place(f)}")).OrderByDescending(f => HasAll(name(f)));
    }

    /// <summary>Lets the user find one of the fields of a window by words. Null when it was cancelled.</summary>
    public static async Task<FoundField?> AskAsync(IDialogs dialogs, Pages pages)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        var all = In(pages);
        List<FoundField> found = [];
        ListField? list = null;
        Pause? pause = null;
        var isAgreed = await dialogs.ShowAsync(own => Pages.Of("Find a setting", f =>
        {
            var text = f.Text("_Find", "");
            list = text.Finds = f.Add(new ListField("_Settings") { Empty = "Nothing found" });
            void Fill()
            {
                found = [.. Matching(all, text.Trimmed)];
                list.Fill(found.Select(o => o.ToString()), 0);
            }

            text.Changed += Fill;
            pause = Pause.Saying(text, own, () => Pause.First(list.Rows));
            Fill();
        }, "_Go to setting"));
        pause?.Stop();
        return isAgreed ? found.ElementAtOrDefault(list!.Selected) : null;
    }
}
