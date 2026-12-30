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
using System.Runtime.CompilerServices;
using AppleCat.Core;
using AppleCat.Irc.Text;

namespace AppleCat.Forms;

/// <summary>One thing in a form. A label has its access key after a _, as in <c>_Nick</c>.</summary>
public abstract class Field(string label)
{
    public string Label { get; } = label;

    /// <summary>The label without its access key.</summary>
    public string Name => Plain(Label);

    /// <summary>One that has no meaning with what else was chosen is left out.</summary>
    public bool IsShown
    {
        get;
        set => Set(ref field, value);
    } = true;

    public bool IsEnabled
    {
        get;
        set => Set(ref field, value);
    } = true;

    /// <summary>Something about it is new, whether the user changed it or the program did.</summary>
    public event Action? Changed;

    public static string Plain(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return label.Replace("__", "\0", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal).Replace('\0', '_');
    }

    /// <summary>A label with nothing for an access key in it.</summary>
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Replace("_", "__", StringComparison.Ordinal);
    }

    protected void OnChanged() => Changed?.Invoke();

    protected void Set<T>(ref T field, T value)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            OnChanged();
        }
    }
}

/// <summary>On or off.</summary>
public sealed class CheckField(string label, bool value) : Field(label)
{
    public bool Value
    {
        get;
        set => Set(ref field, value);
    } = value;
}

/// <summary>One of several.</summary>
public sealed class ChoiceField(string label, IReadOnlyList<string> choices, int value) : Field(label)
{
    public IReadOnlyList<string> Choices { get; private set; } = choices;

    public int Value
    {
        get;
        set => Set(ref field, value);
    } = Initial(choices, value);

    private static int Initial(IReadOnlyList<string> choices, int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        return Math.Min(value, Math.Max(0, choices.Count - 1));
    }

    /// <summary>There are others to choose from.</summary>
    public event Action? Filled;

    /// <summary>Gives others to choose from, and the one of them that is chosen.</summary>
    public void Fill(IReadOnlyList<string> choices, int value)
    {
        var selected = Initial(choices, value);
        Choices = choices;
        Filled?.Invoke();
        Value = selected;
    }
}

/// <summary>What the system can offer to help type in this field.</summary>
public enum TextPurpose
{
    Text,
    UserName,
    Name,
    Email,
    Url,
    Number,
}

public sealed class TextField(string label, string value) : Field(label)
{
    public TextPurpose Purpose { get; internal set; }

    public string Value
    {
        get;
        set => Set(ref field, value);
    } = value;

    /// <summary>For reading a message with its formatting. Together the parts have the same text as Value.</summary>
    public IReadOnlyList<TextSpan> Parts { get; internal set; } = [];

    /// <summary>It can have several lines.</summary>
    public bool HasLines { get; init; }

    /// <summary>A password, which isn't shown.</summary>
    public bool IsSecret { get; init; }

    public bool IsReadOnly { get; init; }

    /// <summary>It is what the window is for, and gets all the room there is.</summary>
    public bool Fills { get; init; }

    /// <summary>It has room for a sentence or two, where it has several lines.</summary>
    public bool IsShort { get; init; }

    /// <summary>What Enter does in it, instead of agreeing to the whole form.</summary>
    public Func<Task>? Entered { get; set; }

    /// <summary>The list with what is found by it. Down goes there, when there is something in it.</summary>
    public ListField? Finds { get; set; }

    /// <summary>What is wrong with a text, or null.</summary>
    public Func<string, string?>? WhyNot { get; init; }

    /// <summary>Puts the caret at a place in a text with lines, and shows it. It is counted in characters of <see cref="Value"/>.</summary>
    public void GoTo(int place) => Going?.Invoke(Math.Clamp(place, 0, Value.Length));

    /// <inheritdoc cref="GoTo"/>
    public event Action<int>? Going;

    /// <summary>What it is without the space around it. A password is taken as it is.</summary>
    public string Trimmed => IsSecret ? Value : Value.Trim();

    public List<string> Lines => [.. Value.Split((char[])['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}

/// <summary>
/// Code, in letters of equal width and lines that don't wrap. Tab leaves it, as it does every other
/// field. Places in it are counted in characters of <see cref="Value"/>, whose lines end with \n.
/// </summary>
public sealed class CodeField(string label, string value) : Field(label)
{
    public string Value
    {
        get;
        set => Set(ref field, value);
    } = value;

    /// <summary>Where what is selected starts, which is the cursor when nothing is. The view keeps it.</summary>
    public int Start { get; private set; }

    /// <summary>How much is selected. The view keeps it.</summary>
    public int Length { get; private set; }

    /// <summary>The line and column of the cursor, which start at 1.</summary>
    public (int Line, int Column) Place
    {
        get
        {
            var before = Value.AsSpan(0, Math.Min(Start, Value.Length));
            return (before.Count('\n') + 1, before.Length - before.LastIndexOf('\n'));
        }
    }

    /// <summary>For the view: the cursor is somewhere else, or something else is selected.</summary>
    public void Keep(int start, int length)
    {
        if ((start, length) != (Start, Length))
        {
            (Start, Length) = (start, length);
            Moved?.Invoke();
        }
    }

    public event Action? Moved;

    /// <summary>Selects something, shows it and gives the field the keyboard, which its view does.</summary>
    public void Select(int start, int length)
    {
        start = Math.Clamp(start, 0, Value.Length);
        Keep(start, Math.Clamp(length, 0, Value.Length - start));
        Selecting?.Invoke();
    }

    /// <inheritdoc cref="Select"/>
    public event Action? Selecting;

    /// <summary>Goes to a line and a column, or as near to it as there is.</summary>
    public void GoTo(int line, int column = 1)
    {
        var at = 0;
        for (var i = 1; i < line && Value.IndexOf('\n', at) is >= 0 and var end; i++)
        {
            at = end + 1;
        }

        var length = Value.AsSpan(at).IndexOf('\n');
        Select(at + Math.Clamp(column - 1, 0, length < 0 ? Value.Length - at : length), 0);
    }

    /// <summary>What Enter puts in: a new line that begins as far in as the one that the cursor is in.</summary>
    public string NewLine
    {
        get
        {
            var before = Value.AsSpan(0, Math.Min(Start, Value.Length));
            var line = before[(before.LastIndexOf('\n') + 1)..];
            return "\n" + line[..(line.IndexOfAnyExcept(' ', '\t') is >= 0 and var end ? end : line.Length)].ToString();
        }
    }
}

/// <summary>A title within a form.</summary>
public sealed class HeadingField(string text) : Field(text);

/// <summary>A sentence that explains something.</summary>
public sealed class NoteField(string text) : Field(text)
{
    public string Text
    {
        get;
        set => Set(ref field, value);
    } = Plain(text);
}

/// <summary>Something that a button does.</summary>
/// <param name="Spoken">What it is called for a screen reader, where its label alone doesn't say what it is for.</param>
public sealed record ButtonAction(string Label, Func<Task> Run, string? Spoken = null)
{
    public ButtonAction(string label, Action run, string? spoken = null)
        : this(label, () => { run(); return Task.CompletedTask; }, spoken)
    {
    }

    /// <summary>Whether it can be used now. Asked again when its buttons are refreshed.</summary>
    public Func<bool>? CanRun { get; init; }

    /// <summary>What it is called now, for one whose meaning changes.</summary>
    public Func<string>? LabelNow { get; init; }

    /// <summary>Keys that do the same, to be shown and told with it. The window listens to them itself.</summary>
    public KeyChord? Keys { get; init; }
}

/// <summary>Buttons in a row.</summary>
public sealed class ButtonsField(params ButtonAction[] buttons) : Field("")
{
    public IReadOnlyList<ButtonAction> Buttons { get; } = buttons;

    /// <summary>Looks again at which of them can be used and what they are called.</summary>
    public void Refresh() => OnChanged();
}

/// <summary>Something small before the text of a row, for the eye: a character, or a color as a small field.</summary>
public readonly record struct RowSign(string Text, Rgb? Color = null)
{
    public RowSign(Rgb color)
        : this("", color)
    {
    }
}

/// <summary>A list with one thing in each row.</summary>
public sealed class ListField(string label) : Field(label)
{
    public IReadOnlyList<string> Rows { get; private set; } = [];

    /// <summary>What goes before the text of a row on the screen. The text alone is read, and has to say it all.</summary>
    public Func<int, IReadOnlyList<RowSign>>? Signs { get; init; }

    /// <summary>The selected row, or -1. With several, the one that the keyboard is at.</summary>
    public int Selected
    {
        get => _selected;
        set
        {
            _all = null;
            Set(ref _selected, value);
        }
    }

    private int _selected = -1;
    private IReadOnlyList<int>? _all;

    /// <summary>Several rows can be selected.</summary>
    public bool TakesSeveral { get; init; }

    /// <summary>All the selected rows, from the top.</summary>
    public IReadOnlyList<int> AllSelected => _all ?? (Selected >= 0 ? [Selected] : []);

    /// <summary>For the view: these rows are selected, and the keyboard is at one of them.</summary>
    public void Select(int at, IReadOnlyList<int> all)
    {
        ArgumentNullException.ThrowIfNull(all);
        if (at != Selected || !all.SequenceEqual(AllSelected))
        {
            (_selected, _all) = (at, all.Count > 1 ? all : null);
            OnChanged();
        }
    }

    /// <summary>Why there is nothing in it, to read with its name when it has no rows. Otherwise nobody would hear of it.</summary>
    public string Empty
    {
        get;
        set => Set(ref field, value);
    } = "";

    /// <summary>Enter or a double click.</summary>
    public Func<Task>? Chosen { get; set; }

    /// <summary>The space bar.</summary>
    public Action? Toggled { get; set; }

    /// <summary>The Delete key.</summary>
    public Action? Removed { get; set; }

    /// <summary>What Shift+F10 and a right click offer for the selected row.</summary>
    public Func<IReadOnlyList<MenuEntry>>? Menu { get; set; }

    /// <summary>It is as high as its rows need, for a short list among other fields.</summary>
    public bool IsShort { get; init; }

    /// <summary>Gives the list the keyboard, at the selected row, which its view does.</summary>
    public void Focus() => Focusing?.Invoke();

    /// <inheritdoc cref="Focus"/>
    public event Action? Focusing;

    /// <summary>The rows are new. True when the list gets the keyboard.</summary>
    public event Action<bool>? Filled;

    /// <param name="all">More rows that are selected, where there can be several.</param>
    public void Fill(IEnumerable<string> rows, int selected, bool focuses = false, IReadOnlyList<int>? all = null)
    {
        Rows = [.. rows];
        Selected = Rows.Count == 0 ? -1 : Math.Clamp(selected, 0, Rows.Count - 1);
        _all = all is { Count: > 1 } ? all : null;
        Filled?.Invoke(focuses);
    }
}

/// <summary>Shows a few messages as they would look.</summary>
public sealed class PreviewField(Func<Preferences> look) : Field("Preview")
{
    public Preferences Look => look();

    public void Refresh() => OnChanged();
}

/// <summary>
/// A line of text as it would look, for the eye. It can't have the keyboard and isn't read, so
/// whatever it shows is said elsewhere too.
/// </summary>
public sealed class SampleField(Func<LineComposer, IReadOnlyList<Piece>> make, Preferences preferences) : Field("")
{
    /// <summary>Whose colors it has.</summary>
    public Preferences Look { get; } = preferences;

    public IReadOnlyList<Piece> Pieces(LineComposer composer) => make(composer);

    public void Refresh() => OnChanged();
}

/// <summary>Fields under each other, and what becomes of them when the user agrees.</summary>
/// <param name="title">What its tab is called.</param>
/// <param name="fill">
/// Puts the fields in it when somebody first looks at them, for a window with so many forms that all of
/// them at once would take a while. What nobody looked at stays as it is when the user agrees.
/// </param>
public sealed class Form(string title = "", Action<Form>? fill = null)
{
    private readonly List<Action> _keep = [];
    private readonly List<Field> _fields = [];
    private Action<Form>? _fill = fill;

    /// <summary>Whether it has its fields.</summary>
    public bool IsMade => _fill is null;

    /// <summary>Puts the fields in it, if that wasn't done yet.</summary>
    public void Make()
    {
        if (_fill is { } make)
        {
            // Before it starts, as it looks at its own fields.
            _fill = null;
            make(this);
        }
    }

    /// <summary>What its tab is called. It can say how many there are of something.</summary>
    public string Title
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                Retitled?.Invoke();
            }
        }
    } = title;

    public event Action? Retitled;

    /// <summary>What is in it. Asking for them makes them.</summary>
    public List<Field> Fields
    {
        get
        {
            Make();
            return _fields;
        }
    }

    public T Add<T>(T field)
        where T : Field
    {
        Fields.Add(field);
        return field;
    }

    /// <summary>Does something with OK.</summary>
    public void Keep(Action keep) => _keep.Add(keep);

    /// <summary>Settings stay open while a command can change the same setting elsewhere.</summary>
    internal bool KeepsOnlyChanges { get; set; }

    internal void KeepChanged<T>(Func<T> read, Action<T> keep)
    {
        var before = read();
        Keep(() =>
        {
            var now = read();
            if (!EqualityComparer<T>.Default.Equals(before, now))
            {
                keep(now);
            }
        });
    }

    public CheckField Check(string label, bool value, Action<bool>? keep = null)
    {
        var added = Add(new CheckField(label, value));
        if (keep is not null)
        {
            Keep(() =>
            {
                if (!KeepsOnlyChanges || added.Value != value)
                {
                    keep(added.Value);
                }
            });
        }

        return added;
    }

    public ChoiceField Choice(string label, IReadOnlyList<string> choices, int value, Action<int>? keep = null)
    {
        var added = Add(new ChoiceField(label, choices, value));
        if (keep is not null)
        {
            Keep(() =>
            {
                if (!KeepsOnlyChanges || added.Value != value)
                {
                    keep(added.Value);
                }
            });
        }

        return added;
    }

    /// <summary>A saved choice might no longer be offered. Keep it unless the user chooses another.</summary>
    internal void NamedChoice(string label, IReadOnlyList<string> names, IReadOnlyList<string> values, int at, string value, Action<string> keep)
    {
        var shown = at >= 0 ? at : names.Count;
        Choice(label, at >= 0 ? names : [.. names, value], shown, v =>
        {
            if (v != shown)
            {
                keep(values[v]);
            }
        });
    }

    // Fields hidden or turned off since they were filled in weren't checked with the rest.
    private static bool CanKeep(TextField field) =>
        (field.IsShown && field.IsEnabled) || field.WhyNot?.Invoke(field.Trimmed) is null;

    public TextField Text(string label, string value, Action<string>? keep = null, Func<string, string?>? whyNot = null)
    {
        var added = Add(new TextField(label, value) { WhyNot = whyNot });
        if (keep is not null)
        {
            Keep(() =>
            {
                if ((!KeepsOnlyChanges || added.Value != value) && CanKeep(added))
                {
                    keep(added.Trimmed);
                }
            });
        }

        return added;
    }

    public TextField Secret(string label, string? value) => Add(new TextField(label, value ?? "") { IsSecret = true });

    /// <summary>A text with one thing in each line.</summary>
    public TextField Lines(string label, IEnumerable<string> value, Action<List<string>>? keep = null, Func<string, string?>? whyNot = null)
    {
        var added = Add(new TextField(label, string.Join('\n', value)) { HasLines = true, WhyNot = whyNot });
        var before = added.Value;
        if (keep is not null)
        {
            Keep(() =>
            {
                if ((!KeepsOnlyChanges || added.Value != before) && CanKeep(added))
                {
                    keep(added.Lines);
                }
            });
        }

        return added;
    }

    public TextField Number(string label, int value, int least, int most, Action<int> keep)
    {
        ArgumentNullException.ThrowIfNull(keep);
        int? Read(string text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var number) && number >= least && number <= most ? number : null;
        var field = Text(label, value.ToString(CultureInfo.CurrentCulture), t =>
        {
            if (Read(t) is { } number && (!KeepsOnlyChanges || number != value))
            {
                keep(number);
            }
        }, t => Read(t) is not null ? null : $"{Field.Plain(label)}: a number from {least} to {most}");
        field.Purpose = TextPurpose.Number;
        return field;
    }

    public void Heading(string text) => Add(new HeadingField(text));

    public NoteField Note(string text) => Add(new NoteField(text));

    public ButtonsField Buttons(params ButtonAction[] buttons) => Add(new ButtonsField(buttons));

    /// <summary>A text to read, with a caret. It is new whenever its value is set.</summary>
    public TextField Reading(string label, string value = "", bool fills = false) => Add(new TextField(label, value) { HasLines = true, IsReadOnly = true, Fills = fills });

    /// <summary>Turns off everything that was added after a check box, while that isn't checked.</summary>
    public void Rest(CheckField box)
    {
        ArgumentNullException.ThrowIfNull(box);
        var rest = Fields.Skip(Fields.IndexOf(box) + 1).ToList();
        void Update() => rest.ForEach(f => f.IsEnabled = box.Value);
        box.Changed += Update;
        Update();
    }

    internal void Accept() => _keep.ForEach(k => k());
}

/// <summary>What is wrong, and where.</summary>
public sealed record FieldProblem(Field Field, string Text);

/// <summary>Forms by category, each with one or more tabs. Nothing is changed until all of it is accepted.</summary>
public sealed class Pages(string title, [CallerFilePath] string file = "", [CallerMemberName] string member = "")
{
    private readonly List<(string Title, IReadOnlyList<Form> Tabs)> _all = [];

    public string Title { get; } = title;

    /// <summary>What kind of window it is, whatever it is about: what in AppleCat makes it.</summary>
    public string Kind { get; } = $"{file[(file.LastIndexOfAny(['/', '\\']) + 1)..].Split('.')[0]}.{member}";

    /// <summary>What the button that accepts is called.</summary>
    public string Ok { get; init; } = "OK";

    /// <summary>It is only to read, so there is nothing to agree to.</summary>
    public bool IsReading { get; init; }

    /// <summary>What the button that closes such a window is called.</summary>
    public string Leave { get; init; } = "_Close";

    /// <summary>The categories. A window with only one form shows just that.</summary>
    public IReadOnlyList<(string Title, IReadOnlyList<Form> Tabs)> All => _all;

    /// <summary>The forms that have their fields already.</summary>
    public IEnumerable<Form> Made => _all.SelectMany(p => p.Tabs).Where(t => t.IsMade);

    /// <summary>Looks at everything together, once each field is right by itself.</summary>
    public Func<FieldProblem?>? WhyNot { get; set; }

    /// <summary>What stays above the categories and tabs, whichever is open.</summary>
    public Form? Above { get; set; }

    /// <summary>What stays under the categories, whichever is open.</summary>
    public Form? Below { get; set; }

    /// <summary>Buttons before the one that accepts, for what is about all of the window.</summary>
    public List<ButtonAction> Extras { get; } = [];

    /// <summary>Looks again at which of the <see cref="Extras"/> can be used.</summary>
    public void RefreshExtras() => ExtrasRefreshed?.Invoke();

    /// <inheritdoc cref="RefreshExtras"/>
    public event Action? ExtrasRefreshed;

    /// <summary>The category to start at.</summary>
    public string Start { get; set; } = "";

    /// <summary>The field to start at, instead of the first one.</summary>
    public Field? StartField { get; set; }

    /// <summary>Keys that do something in this window alone. True when it did.</summary>
    public Func<KeyChord, bool>? Pressed { get; set; }

    /// <summary>The form that is on the screen. The view keeps it. One that is set before the window is shown is the first to see.</summary>
    public Form? OpenForm
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                OpenFormChanged?.Invoke();
            }
        }
    }

    public Action? OpenFormChanged { get; init; }

    /// <summary>The field that has the keyboard, or null when none of them has it. Set by the view.</summary>
    public Func<Field?>? FindFocus { get; set; }

    /// <summary>
    /// Whether the user is still where they were, or in the list that is about to be filled. If not, they
    /// went on to something else, and what was found meanwhile doesn't take the keyboard. A view that
    /// can't tell where the keyboard is counts as still there.
    /// </summary>
    public bool IsStillAt(Field? before, ListField list) => FindFocus is null || (FindFocus() is { } now && (now == before || now == list));

    /// <summary>Whether the window may close, for one that has something to lose. The view asks when the user closes it.</summary>
    public Func<Task<bool>>? MayClose { get; set; }

    /// <summary>
    /// Asked when everything is right and before any of it is kept, for a question or for what takes a while.
    /// False to stay open. The user can still cancel meanwhile.
    /// </summary>
    public Func<Task<bool>>? MayAccept { get; set; }

    /// <summary>Files and folders were dropped on the window. Without it, the window doesn't take any.</summary>
    public Action<IReadOnlyList<string>>? Dropped { get; init; }

    /// <summary>The window is in front again.</summary>
    public Action? Activated { get; set; }

    /// <summary>The window is gone, whichever way.</summary>
    public event Action? Closed;

    /// <summary>The program closes the window or goes to a field, which its view does.</summary>
    public event Action? Closing;

    /// <inheritdoc cref="Agree"/>
    public event Action? Agreeing;

    /// <inheritdoc cref="Closing"/>
    public event Action<Field>? Going;

    public bool IsClosed { get; private set; }

    public void Close() => Closing?.Invoke();

    /// <summary>Does what the button that accepts does. Nothing is kept when something is wrong, which its view tells.</summary>
    public void Agree() => Agreeing?.Invoke();

    public void GoTo(Field field) => Going?.Invoke(field);

    /// <summary>Shows another of the forms. The keyboard stays where it is, unless it was in the one that was open.</summary>
    public void Open(Form form)
    {
        OpenForm = form;
        Opening?.Invoke(form);
    }

    /// <inheritdoc cref="Open"/>
    public event Action<Form>? Opening;

    /// <summary>Puts the window in front, which its view does.</summary>
    public void BringUp() => Rising?.Invoke();

    /// <inheritdoc cref="BringUp"/>
    public event Action? Rising;

    /// <summary>For the view, once.</summary>
    public void OnClosed()
    {
        if (!IsClosed)
        {
            IsClosed = true;
            Closed?.Invoke();
        }
    }

    /// <summary>A window with a single form that is only to read or that does everything at once.</summary>
    public static Pages Reading(string title, Action<Form> fill, [CallerFilePath] string file = "", [CallerMemberName] string member = "")
    {
        ArgumentNullException.ThrowIfNull(fill);
        var pages = new Pages(title, file, member) { IsReading = true };
        var form = new Form();
        fill(form);
        pages.Add("", form);
        return pages;
    }

    /// <summary>A window with a single form.</summary>
    /// <param name="problems">Where <see cref="Problems"/> go.</param>
    public static Pages Of(string title, Action<Form> fill, string ok = "OK", List<string>? problems = null, [CallerFilePath] string file = "", [CallerMemberName] string member = "")
    {
        ArgumentNullException.ThrowIfNull(fill);
        var pages = new Pages(title, file, member) { Ok = ok, Problems = problems ?? [] };
        var form = new Form();
        fill(form);
        pages.Add("", form);
        return pages;
    }

    public void Add(string title, params Form[] tabs) => _all.Add((title, tabs));

    /// <summary>What is wrong with what was typed, or null. A field that isn't shown doesn't matter.</summary>
    public FieldProblem? Check()
    {
        foreach (var field in Made.SelectMany(t => t.Fields).OfType<TextField>())
        {
            if (field.IsShown && field.IsEnabled && field.WhyNot?.Invoke(field.Trimmed) is { } problem)
            {
                return new(field, problem);
            }
        }

        return WhyNot?.Invoke();
    }

    /// <summary>Has it stay open, and say this, while nothing is selected in a list.</summary>
    public Pages Needs(ListField list, string text)
    {
        ArgumentNullException.ThrowIfNull(list);
        WhyNot = () => list.Selected < 0 ? new(list, text) : null;
        return this;
    }

    /// <summary>What went wrong while everything was kept. Whoever showed this tells the user, as it is closed by then.</summary>
    public List<string> Problems { get; init; } = [];

    /// <summary>Keeps everything.</summary>
    public void Accept()
    {
        foreach (var form in Made.ToList())
        {
            form.Accept();
        }
    }
}

/// <summary>What a form can ask besides. Windows that come up belong to the one that asks.</summary>
public interface IDialogs
{
    /// <summary>Shows forms until the user agrees or cancels. What they ask themselves goes through what they are made with.</summary>
    Task<bool> ShowAsync(Func<IDialogs, Pages> make);

    /// <summary>Shows forms that stay open beside the window that asks, which goes on.</summary>
    void Open(Func<IDialogs, Pages> make);

    /// <summary>Shows forms until the user agrees or closes them. Everything else goes on meanwhile.</summary>
    Task<bool> ShowApartAsync(Func<IDialogs, Pages> make) => ShowAsync(make);

    /// <param name="isRisky">Enter alone doesn't agree.</param>
    /// <param name="yes">What the button that agrees is called, with Cancel beside it. Without it, they are Yes and No.</param>
    Task<bool> AgreesAsync(string question, bool isRisky = false, string yes = "");

    /// <summary>Asks whether to save something. Null when the user goes back to it instead.</summary>
    Task<bool?> AskToSaveAsync(string question) => ChooseAsync("Save changes", question, "_Save", "_Don't save");

    /// <summary>Lets the user choose between two things. Null for neither. Where Enter alone could do harm, windows make it choose neither.</summary>
    async Task<bool?> ChooseAsync(string title, string question, string first, string second)
    {
        bool? answer = null;
        return await ShowAsync(_ =>
        {
            Pages? pages = null;
            return pages = Pages.Of(title, f =>
            {
                f.Note(Field.Escape(question));
                f.Buttons(new ButtonAction(second, () =>
                {
                    answer = false;
                    pages!.Close();
                }));
            }, first);
        }) ? true : answer;
    }

    Task TellAsync(string problem);

    /// <param name="types">Endings such as zip. None for any file.</param>
    Task<string?> OpenFileAsync(string title, params string[] types);

    /// <summary>Any number of files. None when it was cancelled.</summary>
    Task<IReadOnlyList<string>> OpenFilesAsync(string title);

    Task<string?> SaveFileAsync(string title, string name);

    Task<string?> OpenFolderAsync(string title);

    /// <summary>Waits for keys to be pressed.</summary>
    Task<KeyChord?> AskKeysAsync(string title);

    /// <summary>Web pages can be shown in windows here, with a <see cref="WebField"/>.</summary>
    bool HasWebPages => false;

    /// <summary>The system has a window of its own to pick a color with the mouse.</summary>
    bool HasColorPicker => false;

    /// <summary>Asks for any color, from the one it is now. Null when it was cancelled.</summary>
    Task<Rgb?> AskColorAsync(string title, Rgb now) => Task.FromResult<Rgb?>(null);

    /// <summary>Says something at once.</summary>
    void Say(string text);

    /// <summary>Copies a text, and says that.</summary>
    void Copy(string text, string said);

    /// <summary>Copies a picture, the file of it as it came, and says that. False when that can't be done here.</summary>
    bool CopyPicture(ReadOnlyMemory<byte> picture, string said) => false;

    /// <summary>Why a file can't be a picture behind the messages, or null when it can.</summary>
    string? WhyNotPicture(string file) => Backdrop.WhyNot(file);

    /// <summary>The system is set to show no animations, or this can't show any.</summary>
    bool ReducesMotion => true;

    /// <summary>Opens an address in the browser.</summary>
    void Browse(string address);

    /// <summary>Shows a folder in the program that the system has for files.</summary>
    void OpenPath(string folder);

    /// <summary>Shows a file where it is, selected where the system can do that. What someone sent isn't opened.</summary>
    void ShowFile(string path)
    {
        if (Path.GetDirectoryName(path) is { } folder)
        {
            OpenPath(folder);
        }
    }
}

/// <summary>Short questions.</summary>
public static class Dialogs
{
    /// <summary>A window with a text to read.</summary>
    public static void ShowText(this IDialogs dialogs, string title, string text)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        dialogs.Open(_ => Pages.Reading(title, f => f.Reading("_Text", text, fills: true)));
    }

    /// <summary>Asks for a text. Null when it was cancelled.</summary>
    public static async Task<string?> AskAsync(this IDialogs dialogs, string title, string label, string value = "", Func<string, string?>? whyNot = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        TextField? text = null;
        return await dialogs.ShowAsync(_ => Pages.Of(title, f => text = f.Text(label, value, null, whyNot))) ? text!.Trimmed : null;
    }

    /// <summary>Asks for two texts, of which the second can be left out.</summary>
    public static async Task<(string First, string Second)?> AskAsync(
        this IDialogs dialogs, string title, string label, string value, string secondLabel, Func<string, string?>? whyNot = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        TextField? first = null;
        TextField? second = null;
        return await dialogs.ShowAsync(_ => Pages.Of(title, f => (first, second) = (f.Text(label, value, null, whyNot), f.Text(secondLabel, "")))) ? (first!.Trimmed, second!.Trimmed) : null;
    }

    /// <summary>Asks for several things at once. They have the answers when it gives true.</summary>
    public static Task<bool> AskFieldsAsync(this IDialogs dialogs, string title, string? note, params Field[] fields)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        return dialogs.ShowAsync(_ => Pages.Of(title, f =>
        {
            if (note is not null)
            {
                f.Note(note);
            }

            Array.ForEach(fields, field => f.Add(field));
        }));
    }

    /// <summary>Says what is wrong with a field of a window that does things at once, and goes there.</summary>
    public static async Task RefuseAsync(this IDialogs dialogs, Pages pages, Field field, string problem)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(pages);
        await dialogs.TellAsync(problem);
        pages.GoTo(field);
    }

    /// <summary>Lets the user pick one of several, from the one that is selected at first. Null when it was cancelled.</summary>
    public static async Task<int?> PickAsync(this IDialogs dialogs, string title, string label, IReadOnlyList<string> rows, int selected = 0)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        var list = new ListField(label);
        list.Fill(rows, selected);
        return await dialogs.ShowAsync(_ => Pages.Of(title, f => f.Add(list))) && list.Selected >= 0 ? list.Selected : null;
    }
}
