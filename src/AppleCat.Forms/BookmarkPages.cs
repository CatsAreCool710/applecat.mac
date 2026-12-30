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

/// <summary>The messages that the user kept. Enter goes to one, as long as the history has it.</summary>
public static class BookmarkPages
{
    /// <summary>Shows them, or says that there are none.</summary>
    /// <param name="open">Goes to a message.</param>
    public static async Task ShowAsync(IDialogs dialogs, ChatApp app, Action<FoundLine> open)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);

        // Filled before it is shown, so that the keyboard has a row to go to.
        var all = await app.Bookmarks.ListAsync();
        if (all.IsEmpty)
        {
            dialogs.Say("No bookmarks. The menu of a message can add one");
            return;
        }

        dialogs.Open(own => Make(own, app, open, all));
    }

    private static Pages Make(IDialogs dialogs, ChatApp app, Action<FoundLine> open, ImmutableArray<Bookmark> all)
    {
        var f = new Form();
        var filter = f.Text("_Filter", "");
        var list = f.Add(new ListField("_Bookmarks") { Empty = "No bookmarks here. The menu of a message can add one" });
        var pages = new Pages("Bookmarks") { IsReading = true, StartField = list };
        pages.Add("", f);
        List<Bookmark> shown = [];

        void Fill()
        {
            var at = shown.ElementAtOrDefault(list.Selected)?.Id;
            var words = filter.Trimmed;
            var row = Math.Max(0, list.Selected);
            shown = [.. all.Where(b => words.Length == 0 || b.ToString().Contains(words, StringComparison.CurrentCultureIgnoreCase))];
            list.Fill(shown.Select(b => b.ToString()), shown.FindIndex(b => b.Id == at) is >= 0 and var same ? same : row);
        }

        void With(Action<Bookmark> what)
        {
            if (shown.ElementAtOrDefault(list.Selected) is { } bookmark)
            {
                what(bookmark);
            }
        }

        void Go() => With(b =>
        {
            pages.Close();
            open(b.Found);
        });

        async Task NoteAsync()
        {
            if (shown.ElementAtOrDefault(list.Selected) is { } bookmark && await dialogs.AskAsync("Note", "_Note (blank for none)", bookmark.Note) is { } note)
            {
                app.Bookmarks.Note(bookmark, note);
            }
        }

        async Task RemoveAsync()
        {
            if (shown.ElementAtOrDefault(list.Selected) is not { } bookmark)
            {
                return;
            }

            if (bookmark.Note.Length > 0 && !await dialogs.AgreesAsync($"Remove this bookmark and its note?\n\n{bookmark}", isRisky: true, yes: "Remove"))
            {
                return;
            }

            if ((await app.Bookmarks.ListAsync()).Contains(bookmark))
            {
                app.Bookmarks.Remove(bookmark);
                dialogs.Say($"Removed {bookmark}");
            }
        }

        async void Load()
        {
            all = await app.Bookmarks.ListAsync();
            Fill();
        }

        ButtonAction[] actions =
        [
            new("_Go to message", Go), new("_Note…", NoteAsync), new("Co_py message", () => With(b => dialogs.Copy(b.ToString(), "Copied"))), new("_Remove", RemoveAsync),
        ];
        filter.Changed += Fill;
        filter.Finds = list;
        var pause = Pause.Saying(filter, dialogs, () => Wording.Count(shown.Count, "bookmark", "bookmarks"));
        list.Chosen = () =>
        {
            Go();
            return Task.CompletedTask;
        };
        list.Removed = () => _ = RemoveAsync();
        list.Menu = () => [.. actions.Select(b => new MenuEntry(b.Label, () => _ = b.Run()))];
        f.Buttons(actions);
        app.Bookmarks.Changed += Load;
        pages.Closed += () =>
        {
            app.Bookmarks.Changed -= Load;
            pause.Stop();
        };
        Fill();
        return pages;
    }
}

/// <summary>The saved layouts: the numbers and pins of the conversations, and which have a window of their own.</summary>
public static class LayoutPages
{
    public static void Open(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        dialogs.Open(own => Make(own, app));
    }

    private static Pages Make(IDialogs dialogs, ChatApp app)
    {
        var layouts = app.Layouts;
        var list = new ListField("Saved _layouts") { Empty = "No layouts saved" };
        var pages = Pages.Reading("Layouts", _ => { });
        pages.StartField = list;
        var f = pages.All[0].Tabs[0];
        ButtonsField? buttons = null;
        string? Selected() => list.Rows.ElementAtOrDefault(list.Selected);
        void Fill(string? at = null)
        {
            var names = layouts.Names.ToList();
            list.Fill(names, at is null ? Math.Max(0, list.Selected) : names.FindIndex(n => n.Equals(at, StringComparison.OrdinalIgnoreCase)));
            buttons?.Refresh();
        }

        void Use()
        {
            if (Selected() is { } name)
            {
                // Windows open for it, which would come before this one.
                pages.Close();
                layouts.Use(name);
                dialogs.Say("Layout " + name);
            }
        }

        async Task SaveAsync()
        {
            if ((await dialogs.AskAsync("Save layout", "_Name", Selected() ?? "", Parts.Needed))?.Trim() is { Length: > 0 } name
                && (layouts.Names.FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } same || await dialogs.AgreesAsync($"There is a layout {same} already. Replace it?", isRisky: true, yes: "Replace")))
            {
                layouts.Save(name);
                Fill(name);
                dialogs.Say($"Layout {name} saved");
            }
        }

        async Task RemoveAsync()
        {
            if (Selected() is { } name && app.Settings.Layouts.TryGetValue(name, out var selected)
                && await dialogs.AgreesAsync($"Remove layout {name}?", isRisky: true, yes: "Remove")
                && app.Settings.Layouts.GetValueOrDefault(name) == selected && layouts.Remove(name))
            {
                Fill();
                dialogs.Say($"Layout {name} removed");
            }
        }

        list.Chosen = () =>
        {
            Use();
            return Task.CompletedTask;
        };
        list.Removed = () => _ = RemoveAsync();
        f.Add(list);
        buttons = f.Buttons(
            new ButtonAction("_Use", Use) { CanRun = () => Selected() is not null },
            new ButtonAction("_Save as…", SaveAsync),
            new ButtonAction("_Remove", RemoveAsync) { CanRun = () => Selected() is not null },
            new ButtonAction("_Keep all numbers", () =>
            {
                layouts.KeepNumbers();
                dialogs.Say("Every buffer keeps its number");
            }),
            new ButtonAction("_Number as in the list", () =>
            {
                layouts.FreeNumbers();
                dialogs.Say("Buffers are numbered as in the list");
            }));
        f.Note("A layout has the numbers of the buffers, their pins and their order, which have a window of their own, and which are beside each other. Pins that your bouncer keeps for all your programs aren't changed by it.");
        Fill();
        return pages;
    }
}
