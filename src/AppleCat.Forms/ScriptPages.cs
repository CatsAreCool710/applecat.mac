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

/// <summary>What the number keys can do with a message, in words.</summary>
public static class MessageActions
{
    public static IReadOnlyList<string> Names { get; } =
    [
        "Nothing", "Read it", "Copy it", "Copy it in the other format", "Copy its link", "Open its link", "Go to it in the message list", "View it in a window", "Reply to it", "Show its picture",
    ];

    private static readonly string[] Presses = ["Once", "Twice", "Three times"];

    /// <summary>Such as "Once: read it. Twice: copy it. Three times: copy its link".</summary>
    public static string About(Preferences preferences, bool isOther)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        return string.Join(". ", Presses.Select((name, i) => (name, Action: (int)preferences.ActionFor(isOther, i + 1)))
            .Where(a => a.Action > 0 && a.Action < Names.Count)
            .Select(a => $"{a.name}: {Parts.Lower(Names[a.Action])}"));
    }
}

/// <summary>
/// Texts and buttons that change while they are on the screen. The view shows the fields of
/// <see cref="Form"/>, and makes them again when that is another one.
/// </summary>
public sealed class LiveField(string name) : Field(Escape(name))
{
    public Form Form
    {
        get;
        set => Set(ref field, value);
    } = new();
}

/// <summary>The windows that scripts and plugins describe: lists, screens, pages and questions.</summary>
public static class ScriptPages
{
    /// <summary>So many buttons go in a row.</summary>
    private const int InRow = 6;

    /// <param name="dialogs">To say how many rows there are once typing in the filter pauses.</param>
    public static Pages Of(ListContent content, IDialogs? dialogs = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        var pages = new Pages(content.Title) { IsReading = true };
        var form = new Form();
        if (content.About.Length > 0)
        {
            form.Note(Field.Escape(content.About));
        }

        var filter = content.HasFilter ? form.Text("_Find", "") : null;
        var list = form.Add(new ListField(Field.Escape(content.Title)) { TakesSeveral = content.TakesSeveral });
        var state = form.Note("");
        IReadOnlyList<ListEntry> rows = [];
        IReadOnlyList<ListEntry> Chosen() => [.. list.AllSelected.Where(at => at < rows.Count).Select(at => rows[at])];
        bool CanUse(ListCommand button) => !button.NeedsRow || Chosen().Any(r => ListContent.CanUse(button, r));
        var buttons = Rows(form, content.Buttons.Select(b => new ButtonAction(b.Title, () => content.Use(b, Chosen())) { CanRun = () => CanUse(b) }));
        void Refresh() => buttons.ForEach(b => b.Refresh());
        void Fill()
        {
            var at = list.Selected;
            var before = at >= 0 && at < rows.Count ? rows[at].Key : null;
            var all = Chosen().Select(r => r.Key).ToHashSet();
            rows = content.Matching(filter?.Value ?? "");
            var now = rows.ToList().FindIndex(r => r.Key == before);
            int[] still = [.. rows.Index().Where(r => all.Contains(r.Item.Key)).Select(r => r.Index)];
            list.Fill(rows.Select(r => r.Text), now >= 0 ? now : still is [var first, ..] ? first : Math.Max(0, at), all: still);
            list.Empty = content.Rows.Count == 0 ? content.Empty : rows.Count == 0 ? "Nothing found" : "";
            state.Text = list.Empty.Length > 0 ? list.Empty
                : rows.Count == content.Rows.Count ? Wording.Count(rows.Count, "row", "rows") : $"{rows.Count} of {content.Rows.Count}";
            Refresh();
        }

        list.Chosen = () =>
        {
            if (content.Buttons.FirstOrDefault(b => b.NeedsRow) is { } first)
            {
                content.Use(first, Chosen());
            }

            return Task.CompletedTask;
        };
        list.Menu = () => [.. content.Buttons.Where(b => b.NeedsRow && CanUse(b)).Select(b => new MenuEntry(b.Title, () => content.Use(b, Chosen())))];
        list.Changed += Refresh;
        filter?.Changed += Fill;
        filter?.Finds = list;
        var pause = filter is null || dialogs is null ? null : Pause.Saying(filter, dialogs, () => state.Text);
        content.Changed += Fill;
        content.Closing += pages.Close;
        pages.Closed += () =>
        {
            pause?.Stop();
            content.Changed -= Fill;
            content.Closing -= pages.Close;
            content.WasClosed();
        };
        Fill();
        pages.Add("", form);
        pages.StartField = list;
        content.Opened();
        return pages;
    }

    public static Pages Of(ScreenContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var pages = new Pages(content.Title) { IsReading = true };
        var live = new LiveField(content.Title);
        List<NoteField> texts = [];
        List<ButtonsField> buttons = [];
        string? shape = null;

        // What is only another text changes where it is, so that nobody loses their place.
        void Show()
        {
            var now = string.Join('\n', content.Parts.Select(p => $"{p.Key}\t{p.Heading}\t{p.Text.Length > 0}\t{p.Buttons.Count}"));
            if (now == shape)
            {
                foreach (var (text, part) in texts.Zip(content.Parts.Where(p => p.Text.Length > 0)))
                {
                    text.Text = part.Text;
                }

                buttons.ForEach(b => b.Refresh());
                return;
            }

            (shape, texts, buttons) = (now, [], []);
            var form = new Form();
            for (var i = 0; i < content.Parts.Count; i++)
            {
                var (at, part) = (i, content.Parts[i]);
                if (part.Heading.Length > 0)
                {
                    form.Heading(Field.Escape(part.Heading));
                }

                if (part.Text.Length > 0)
                {
                    texts.Add(form.Note(Field.Escape(part.Text)));
                }

                buttons.AddRange(Rows(form, part.Buttons.Select((button, place) =>
                {
                    ScreenButton Now() => content.Parts[at].Buttons[place];
                    return new ButtonAction(button.Title, () => content.Use(Now())) { CanRun = () => Now().IsEnabled, LabelNow = () => Now().Title };
                })));
            }

            live.Form = form;
        }

        Show();
        content.Changed += Show;
        content.Closing += pages.Close;
        pages.Closed += () =>
        {
            content.Changed -= Show;
            content.Closing -= pages.Close;
            content.WasClosed();
        };
        var whole = new Form();
        whole.Add(live);
        pages.Add("", whole);
        content.Opened();
        return pages;
    }

    /// <summary>Asks what a script or plugin wants to know. Null when it was canceled.</summary>
    public static async Task<IReadOnlyList<string>?> AskAsync(IDialogs dialogs, ChatApp app, Question question)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(question);
        if (question.Fields.Count == 0)
        {
            // It may come while the user is typing, so Enter alone doesn't agree.
            return await dialogs.AgreesAsync(WordsOf(question), isRisky: true, question.Yes == "OK" ? "" : question.Yes) ? [] : null;
        }

        string[] answers = [.. question.Fields.Select(f => f.Usual)];
        return await dialogs.ShowAsync(_ => Pages.Of(question.Title, f =>
        {
            if (question.Text.Length > 0)
            {
                f.Note(Field.Escape(question.Text));
            }

            // The button that says yes can have a letter too.
            HashSet<char> letters = question.Yes.Replace("__", "", StringComparison.Ordinal).Split('_') is [_, [var letter, ..], ..] ? [char.ToUpperInvariant(letter)] : [];
            foreach (var (at, field) in question.Fields.Index())
            {
                SettingsPages.AddSetting(f, app, field, letters, field.Usual, t => Question.WhyNot(field, t), v => answers[at] = v);
            }
        }, question.Yes)) ? answers : null;
    }

    /// <summary>What to read of a question that is answered with yes or no. The title can be what is asked.</summary>
    public static string WordsOf(Question question)
    {
        ArgumentNullException.ThrowIfNull(question);
        return question.Text.Length == 0 ? question.Title : question.Title.EndsWith('?') ? $"{question.Title}\n\n{question.Text}" : question.Text;
    }

    private static List<ButtonsField> Rows(Form form, IEnumerable<ButtonAction> buttons) => [.. buttons.Chunk(InRow).Select(row => form.Buttons(row))];
}
