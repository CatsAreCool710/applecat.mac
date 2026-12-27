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
using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>Shows the fields of a form under each other.</summary>
internal sealed class FormView
{
    private readonly Dictionary<Field, NSView> _controls = [];
    private readonly NSStackView _stack = Views.Column(10);
    private readonly Action _accept;
    private readonly Func<Task, Task> _run;

    /// <param name="accept">Agrees to the whole window.</param>
    /// <param name="run">Runs what a button does, and says what went wrong.</param>
    public FormView(Form form, Action accept, Func<Task, Task> run)
    {
        (_accept, _run) = (accept, run);
        _stack.EdgeInsets = new NSEdgeInsets(16, 16, 16, 16);
        foreach (var field in form.Fields)
        {
            var (view, control) = Make(field);
            if (control is not null)
            {
                _controls[field] = control;
            }

            void Update()
            {
                view.Hidden = !field.IsShown;
                if (control is NSTextView box)
                {
                    box.Editable = field is TextField { IsReadOnly: false, IsEnabled: true };
                }

                foreach (var part in control is NSControl one ? [one] : field is ButtonsField ? view.Subviews.OfType<NSControl>() : [])
                {
                    part.Enabled = field.IsEnabled;
                }
            }

            field.Changed += Update;
            Update();
            _stack.AddWide(view);
        }

        View = Views.ScrolledStack(_stack);
    }

    public NSScrollView View { get; }

    /// <summary>How high it would have to be to show everything.</summary>
    public NFloat Height => _stack.FittingSize.Height;

    /// <summary>Gives a field the keyboard, or the first that takes it.</summary>
    public void Focus(Field? field = null)
    {
        if (View.Window is not { } window)
        {
            return;
        }

        foreach (var control in field is null ? [.. _controls.Values] : _controls.TryGetValue(field, out var one) ? [one] : Array.Empty<NSView>())
        {
            if (!control.IsHiddenOrHasHiddenAncestor && control.AcceptsFirstResponder() && window.MakeFirstResponder(control))
            {
                control.ScrollRectToVisible(control.Bounds);
                return;
            }
        }
    }

    private (NSView View, NSView? Control) Make(Field field) => field switch
    {
        CheckField check => Make(check),
        ChoiceField choice => Make(choice),
        TextField { HasLines: true } lines => Lines(lines),
        TextField text => Make(text),
        HeadingField => (Views.Heading(field.Name), null),
        NoteField => (Views.Label(field.Name), null),
        ButtonsField buttons => (Buttons(buttons), null),
        ListField list => Make(list),
        PreviewField preview => (Preview(preview), null),
        _ => throw new NotSupportedException(field.GetType().Name),
    };

    private static (NSView View, NSView? Control) Make(CheckField field)
    {
        NSButton? box = null;
        box = NSButton.CreateCheckbox(field.Name, () => field.Value = box!.State == NSCellStateValue.On);
        (box.Font, box.ControlSize) = (Theme.Control, Theme.ButtonSize);
        void Show() => box.State = field.Value ? NSCellStateValue.On : NSCellStateValue.Off;
        field.Changed += Show;
        Show();
        return (box, box);
    }

    /// <summary>A control with its label above it, which VoiceOver says as its name.</summary>
    private static (NSView View, NSView? Control) Labeled(Field field, NSView control, NSView? around = null)
    {
        var label = Views.Label(field.Name);
        control.Name(field.Name);

        // It is said with the control already.
        label.AccessibilityElement = false;
        var column = Views.Column(4, label);
        column.AddWide(around ?? control);
        return (column, control);
    }

    private static (NSView View, NSView? Control) Make(ChoiceField field)
    {
        var box = new NSPopUpButton(CGRect.Empty, false) { Font = Theme.Control, TranslatesAutoresizingMaskIntoConstraints = false };
        box.Name(field.Name);

        // Straight to the menu: the button itself leaves out what is there twice.
        foreach (var choice in field.Choices)
        {
            box.Menu!.AddItem(new NSMenuItem(choice));
        }

        void Show() => box.SelectItem(field.Value);
        box.Activated += (_, _) => field.Value = (int)box.IndexOfSelectedItem;
        field.Changed += Show;
        Show();
        var label = Views.Label(field.Name);
        label.AccessibilityElement = false;
        return (Views.Column(4, label, box), box);
    }

    private (NSView View, NSView? Control) Make(TextField field)
    {
        var box = field.IsSecret ? new NSSecureTextField() : new NSTextField();
        box.TranslatesAutoresizingMaskIntoConstraints = false;
        box.Font = Theme.Control;
        box.StringValue = field.Value;
        (box.Editable, box.Selectable) = (!field.IsReadOnly, true);
        box.Cell.Scrollable = true;
        box.Changed += (_, _) => field.Value = box.StringValue;
        if (field.Entered is { } entered)
        {
            box.DoCommandBySelector = (_, _, command) =>
            {
                if (command.Name != "insertNewline:")
                {
                    return false;
                }

                _ = _run(entered());
                return true;
            };
        }

        field.Changed += () =>
        {
            if (box.StringValue != field.Value)
            {
                box.StringValue = field.Value;
            }
        };
        return Labeled(field, box);
    }

    private static (NSView View, NSView? Control) Lines(TextField field)
    {
        var (box, scroll) = Views.TextBox(field.Name, field.Value, !field.IsReadOnly);
        box.TextDidChange += (_, _) => field.Value = box.Value;
        field.Changed += () =>
        {
            if (box.Value != field.Value)
            {
                box.Value = field.Value;
            }
        };
        box.DoCommandBySelector = (_, command) => LeavesWithTab(box, command);
        scroll.HeightAnchor.ConstraintEqualTo(100).Active = true;
        return Labeled(field, box, scroll);
    }

    /// <summary>Tab goes on to the next control, as it does everywhere else in a form.</summary>
    internal static bool LeavesWithTab(NSTextView box, Selector command)
    {
        switch (command.Name)
        {
            case "insertTab:":
                box.Window?.SelectNextKeyView(box);
                return true;
            case "insertBacktab:":
                box.Window?.SelectPreviousKeyView(box);
                return true;
            default:
                return false;
        }
    }

    private NSStackView Buttons(ButtonsField field)
    {
        var row = Views.Row(8);
        foreach (var action in field.Buttons)
        {
            var button = Views.Button(action.Label, () => _ = _run(action.Run()));
            if (action.Spoken is { } spoken)
            {
                button.Name(spoken);
            }

            row.AddArrangedSubview(button);
        }

        return row;
    }

    private (NSView View, NSView? Control) Make(ListField field)
    {
        var rows = new RowsView<Line>(field.Name, static (cell, line) => cell.Show(line.Text, line.Text));
        var isFilling = false;
        void Fill(bool focuses)
        {
            isFilling = true;
            rows.Fill([.. field.Rows.Select((text, at) => new Line(at, text))]);
            rows.Select(field.Selected);
            if (focuses)
            {
                rows.Focus();
            }

            isFilling = false;
        }

        Fill(focuses: false);
        field.Filled += Fill;
        field.Changed += () =>
        {
            if (!isFilling && rows.Index != field.Selected && field.Selected < rows.Items.Count)
            {
                rows.Select(field.Selected);
            }
        };
        rows.SelectionChanged += () =>
        {
            if (!isFilling && rows.Index >= 0)
            {
                field.Selected = rows.Index;
            }
        };
        rows.Chosen += line =>
        {
            field.Selected = line.At;
            if (field.Chosen is { } chosen)
            {
                _ = _run(chosen());
            }
            else
            {
                _accept();
            }
        };
        rows.Pressed = keys =>
        {
            // On a Mac, the key that deletes is the one above Return.
            var act = keys.ToString() switch { "Space" => field.Toggled, "Delete" or "Backspace" => field.Removed, _ => null };
            act?.Invoke();
            return act is not null;
        };
        rows.Scroll.BorderType = NSBorderType.BezelBorder;
        rows.Scroll.HeightAnchor.ConstraintEqualTo(220).Active = true;
        return Labeled(field, rows.Table, rows.Scroll);
    }

    private static NSStackView Preview(PreviewField field)
    {
        var column = Views.Column(2, Views.Heading(field.Name));
        var lines = SampleLines.For(field.Look).Select(_ => Views.Label("")).ToList();
        foreach (var label in lines)
        {
            label.DrawsBackground = true;
            column.AddWide(label);
        }

        void Show()
        {
            var look = field.Look;
            var composer = new LineComposer(look, hasColors: true, Theme.Background);
            foreach (var (label, line) in lines.Zip(SampleLines.For(look)))
            {
                label.BackgroundColor = Theme.Background.ToColor();
                label.AttributedStringValue = MessageText.Of(line, look, composer, Irc.Protocol.ServerRules.Default);
            }
        }

        field.Changed += Show;
        Show();
        return column;
    }

    private sealed record Line(int At, string Text);
}
