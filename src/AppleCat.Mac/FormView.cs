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
    private readonly Form _form;
    private readonly NSStackView _stack = Views.Column(10);
    private readonly Action _accept;
    private readonly Func<Task, Task> _run;

    /// <param name="accept">Agrees to the whole window.</param>
    /// <param name="run">Runs what a button does, and says what went wrong.</param>
    public FormView(Form form, Action accept, Func<Task, Task> run)
    {
        (_form, _accept, _run) = (form, accept, run);
        NFloat edge = form.Fields.All(f => f is WebField) ? 0 : 16;
        _stack.EdgeInsets = new NSEdgeInsets(edge, edge, edge, edge);
        if (form.Fields.Any(Fills))
        {
            // That one gets the room that is left.
            _stack.Distribution = NSStackViewDistribution.Fill;
        }

        foreach (var field in form.Fields)
        {
            var (view, control) = Make(field);
            if (control is not null)
            {
                _controls[field] = control;
            }

            void Update()
            {
                var hadFocus = !field.IsShown && !view.Hidden && view.Window?.FirstResponder is NSView at && at.IsDescendantOf(view);
                view.Hidden = !field.IsShown;
                if (hadFocus)
                {
                    FocusBefore(field);
                }

                if (control is NSTextView box)
                {
                    box.Editable = field.IsEnabled;
                }

                if (control is NSControl part)
                {
                    part.Enabled = field.IsEnabled;
                    Painting.Paint(part);
                }
            }

            field.Changed += Update;
            Update();
            _stack.AddWide(view);
        }
    }

    /// <summary>It is what the window is for, and gets all the room there is.</summary>
    private static bool Fills(Field field) => field is CodeField or PictureField or WebField or TextField { Fills: true };

    /// <summary>With room to scroll. A form inside another has only its fields.</summary>
    public NSScrollView View
    {
        get
        {
            if (field is null)
            {
                field = Views.ScrolledStack(_stack);

                // For VoiceOver the fields are right in the window or its tabs, as in the settings of macOS.
                // Otherwise it would be one more thing to go into.
                field.AccessibilityElement = false;
                if (_form.Fields.Any(Fills))
                {
                    _stack.HeightAnchor.ConstraintGreaterThanOrEqualTo(field.ContentView.HeightAnchor).Active = true;
                }
            }

            return field;
        }
    }

    /// <summary>The field that has the keyboard, or null when none of these has it.</summary>
    public Field? Focused => _stack.Window?.FirstResponder is NSView at ? _controls.FirstOrDefault(c => at.IsDescendantOf(c.Value)).Key : null;

    /// <summary>How high it would have to be to show everything.</summary>
    public NFloat Height => _stack.FittingSize.Height;

    /// <summary>Gives a field the keyboard, or the first that takes it.</summary>
    public bool Focus(Field? field = null)
    {
        if (View.Window is not { } window)
        {
            return false;
        }

        // A note can have it, but the window opens at what there is to do.
        foreach (var control in field is null ? _controls.OrderBy(c => c.Key is NoteField).Select(c => c.Value) : _controls.TryGetValue(field, out var one) ? [one] : Array.Empty<NSView>())
        {
            if (!control.IsHiddenOrHasHiddenAncestor && control.AcceptsFirstResponder() && window.MakeFirstResponder(control))
            {
                control.ScrollRectToVisible(control.Bounds);
                return true;
            }
        }

        return false;
    }

    /// <summary>What had the keyboard can't have it any longer, and it would be nowhere. So something before it gets it.</summary>
    private void FocusBefore(Field gone, Func<Field, bool>? isWanted = null)
    {
        var last = _form.Fields.Take(_form.Fields.IndexOf(gone)).LastOrDefault(f => f is not NoteField && f.IsShown && _controls.ContainsKey(f) && (isWanted?.Invoke(f) ?? true));
        if (last is null || !Focus(last))
        {
            Focus();
        }
    }

    private (NSView View, NSView? Control) Make(Field field) => field switch
    {
        CheckField check => Make(check),
        ChoiceField choice => Make(choice),
        TextField { HasLines: true } lines => Lines(lines),
        TextField text => Make(text),
        HeadingField => (Views.Heading(field.Name), null),
        NoteField note => Note(note),
        ButtonsField buttons => (Buttons(buttons), null),
        ListField list => Make(list),
        CodeField code => Make(code),
        PreviewField preview => (Preview(preview), null),
        PictureField picture => Picture(picture),
        WebField web => Make(web),
        LiveField live => (Live(live), null),
        SampleField sample => (Sample(sample), null),
        ThemeField theme => (new ThemeExampleView(theme), null),
        _ => throw new NotSupportedException(field.GetType().Name),
    };

    /// <summary>
    /// Instructions are text with a caret, to go through by word and to copy from, as VoiceOver says a label
    /// only as a whole and the keyboard doesn't come to it at all.
    /// </summary>
    private (NSView View, NSView? Control) Note(NoteField field)
    {
        var box = new NoteBox();
        Views.Prepare(box, "Note", field.Text, isReadOnly: true);
        (box.DrawsBackground, box.ContinuousSpellCheckingEnabled, box.TextColor) = (false, false, NSColor.Label);
        (box.TextContainerInset, box.TextContainer!.LineFragmentPadding) = (CGSize.Empty, 0);
        box.TranslatesAutoresizingMaskIntoConstraints = false;
        box.DoCommandBySelector = (_, command) =>
        {
            if (command.Name != "insertNewline:")
            {
                return LeavesWithTab(box, command);
            }

            _accept();
            return true;
        };
        field.Changed += () =>
        {
            if (box.Value != field.Text)
            {
                box.Value = field.Text;
                box.InvalidateIntrinsicContentSize();
            }
        };
        return (box, box);
    }

    /// <summary>As high as its text is at its width.</summary>
    private sealed class NoteBox() : NSTextView(new CGRect(0, 0, 480, 40))
    {
        /// <summary>One that is still empty is no place to be.</summary>
        public override bool AcceptsFirstResponder() => Value.Length > 0 && base.AcceptsFirstResponder();

        public override CGSize IntrinsicContentSize
        {
            get
            {
                if (LayoutManager is not { } layout || TextContainer is not { } container)
                {
                    return base.IntrinsicContentSize;
                }

                layout.EnsureLayoutForTextContainer(container);
                return new CGSize(NoIntrinsicMetric, NFloat.Ceiling(layout.GetUsedRect(container).Height));
            }
        }

        public override void SetFrameSize(CGSize newSize)
        {
            var isOther = newSize.Width != Frame.Width;
            base.SetFrameSize(newSize);
            if (isOther)
            {
                InvalidateIntrinsicContentSize();
            }
        }
    }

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
        label.HideFromVoiceOver();
        var column = Views.Column(4, label);
        column.AddWide(around ?? control);
        return (column, control);
    }

    private static (NSView View, NSView? Control) Make(ChoiceField field)
    {
        var box = new NSPopUpButton(CGRect.Empty, false) { Font = Theme.Control, TranslatesAutoresizingMaskIntoConstraints = false };
        box.Name(field.Name);

        void Fill()
        {
            // Straight to the menu: the button itself leaves out what is there twice.
            box.Menu!.RemoveAllItems();
            foreach (var choice in field.Choices)
            {
                box.Menu.AddItem(new NSMenuItem(choice));
            }
        }

        void Show() => box.SelectItem(Math.Min(field.Value, field.Choices.Count - 1));
        Fill();
        field.Filled += () =>
        {
            Fill();
            Show();
        };
        box.Activated += (_, _) => field.Value = (int)box.IndexOfSelectedItem;
        field.Changed += Show;
        Show();
        var label = Views.Label(field.Name);
        label.HideFromVoiceOver();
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
        if (!field.IsSecret)
        {
            if (field.Purpose == TextPurpose.UserName)
            {
                box.ContentType = NSTextContentType.Username;
            }
            else if (field.Purpose == TextPurpose.Email)
            {
                box.ContentType = NSTextContentType.EmailAddress;
            }
        }

        box.Changed += (_, _) => field.Value = box.StringValue;
        box.DoCommandBySelector = (_, _, command) =>
        {
            switch (command.Name)
            {
                case "insertNewline:" when field.Entered is { } entered:
                    _ = _run(entered());
                    return true;
                case "moveDown:" when field.Finds is { Rows.Count: > 0 } list:
                    list.Focus();
                    return true;
                default:
                    return false;
            }
        };

        field.Changed += () =>
        {
            if (box.StringValue != field.Value)
            {
                box.StringValue = field.Value;
            }
        };
        return Labeled(field, box);
    }

    /// <summary>Painting sets the text color of the whole box. Restore each word's color afterwards.</summary>
    public void ShowFormatting()
    {
        foreach (var (field, control) in _controls)
        {
            if (field is TextField { IsReadOnly: true, Parts.Count: > 0 } message
                && control is NSTextView { TextStorage: { } storage } box && box.Value == message.Value)
            {
                MessageText.ForReading(storage, message.Parts);
            }
        }
    }

    private static (NSView View, NSView? Control) Lines(TextField field)
    {
        var (box, scroll) = Views.TextBox(field.Name, field.Value, isReadOnly: field.IsReadOnly);
        box.TextDidChange += (_, _) => field.Value = box.Value;
        field.Changed += () =>
        {
            if (box.Value != field.Value)
            {
                box.Value = field.Value;
            }
        };
        field.Going += place =>
        {
            // The end comes into view first, so that the place is at the top after it.
            box.SetSelectedRange(new(place, 0));
            box.ScrollRangeToVisible(new(field.Value.Length, 0));
            box.ScrollRangeToVisible(new(place, 0));
        };
        box.DoCommandBySelector = (_, command) => LeavesWithTab(box, command);
        return field.Fills ? Filling(field, box, scroll, 330) : Sized(field, box, scroll, field.IsShort ? 60 : 100);
    }

    private static (NSView View, NSView? Control) Sized(Field field, NSView control, NSView around, NFloat height)
    {
        around.HeightAnchor.ConstraintEqualTo(height).Active = true;
        return Labeled(field, control, around);
    }

    /// <summary>A page has its title at its top, and grows with the window.</summary>
    private static (NSView View, NSView? Control) Make(WebField field)
    {
        var page = new WebPage(field);
        page.HeightAnchor.ConstraintGreaterThanOrEqualTo(330).Active = true;
        page.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Vertical);
        return (page, page);
    }

    /// <summary>One that grows with the window.</summary>
    private static (NSView View, NSView? Control) Filling(Field field, NSView control, NSView around, NFloat least)
    {
        around.HeightAnchor.ConstraintGreaterThanOrEqualTo(least).Active = true;
        var (view, its) = Labeled(field, control, around);
        var column = (NSStackView)view;
        column.Distribution = NSStackViewDistribution.Fill;
        around.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Vertical);
        column.SetHuggingPriority(1, NSLayoutConstraintOrientation.Vertical);
        return (view, its);
    }

    /// <summary>Places are counted in the same way here and in .NET.</summary>
    private static (NSView View, NSView? Control) Make(CodeField field)
    {
        var (box, scroll) = Views.TextBox(field.Name, field.Value, isReadOnly: false);
        var undo = new NSUndoManager();
        box.GetUndoManager = _ => undo;
        if (NSFont.MonospacedSystemFont(Theme.Control.PointSize, NSFontWeight.Regular) is { } font)
        {
            box.Font = font;
        }

        (box.BaseWritingDirection, box.ContinuousSpellCheckingEnabled, box.GrammarCheckingEnabled) = (NSWritingDirection.LeftToRight, false, false);
        (box.AutomaticLinkDetectionEnabled, box.AutomaticDataDetectionEnabled) = (false, false);

        // Lines don't wrap, but go on to the right.
        (box.HorizontallyResizable, box.TextContainer!.WidthTracksTextView, scroll.HasHorizontalScroller) = (true, false, true);
        box.TextContainer.Size = new CGSize(NFloat.MaxValue, NFloat.MaxValue);
        void Read()
        {
            if (field.Value != box.Value)
            {
                field.Value = box.Value;
            }

            var selected = box.SelectedRange;
            field.Keep((int)selected.Location, (int)selected.Length);
        }

        box.TextDidChange += (_, _) =>
        {
            if (box.Value.Contains('\r', StringComparison.Ordinal))
            {
                // Pasted from another system.
                var at = box.SelectedRange.Location;
                var before = box.Value[..(int)at].ReplaceLineEndings("\n").Length;
                box.Value = box.Value.ReplaceLineEndings("\n");
                box.SetSelectedRange(new NSRange(before, 0));
                undo.RemoveAllActions();
            }

            Read();
        };
        box.DidChangeSelection += (_, _) => Read();
        field.Changed += () =>
        {
            if (box.Value != field.Value)
            {
                box.Value = field.Value;
                box.SetSelectedRange(new NSRange(0, 0));

                // What could be taken back was about another text.
                undo.RemoveAllActions();
            }
        };
        field.Selecting += () =>
        {
            var range = new NSRange(field.Start, field.Length);
            box.SetSelectedRange(range);
            box.ScrollRangeToVisible(range);
            box.Window?.MakeFirstResponder(box);
        };
        box.DoCommandBySelector = (_, command) =>
        {
            if (command.Name != "insertNewline:")
            {
                return LeavesWithTab(box, command);
            }

            using var line = new NSString(field.NewLine);
            box.InsertText(line, box.SelectedRange);
            return true;
        };
        return Filling(field, box, scroll, 300);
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
            if (action.Keys is { } keys)
            {
                button.ToolTip = keys.Shown;
            }

            void Update()
            {
                var hadFocus = button.Window?.FirstResponder == button;
                button.Enabled = field.IsEnabled && (action.CanRun?.Invoke() ?? true);
                if (hadFocus && !button.Enabled)
                {
                    FocusBefore(field, static f => f is ListField);
                }

                if (action.LabelNow?.Invoke() is { } now && Field.Plain(now) != button.Title)
                {
                    button.Title = Field.Plain(now);
                }

                Painting.Paint(button);
            }

            field.Changed += Update;
            Update();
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
        var rows = new RowsView<Line>(field.Name, static (cell, line) => cell.Show(line.Text, line.Text, new() { Picture = Pictures.Of(line.Signs) }), takesSeveral: field.TakesSeveral, nameOf: line => line.Text);
        var isFilling = false;
        void Fill(bool focuses)
        {
            isFilling = true;
            rows.Fill([.. field.Rows.Select((text, i) => new Line(text, field.Signs?.Invoke(i) ?? []))]);
            rows.Select(field.Selected);
            if (field.AllSelected.Count > 1)
            {
                using var all = NSIndexSet.FromArray([.. field.AllSelected.Select(i => (nuint)i)]);
                rows.Table.SelectRows(all, byExtendingSelection: false);
            }

            if (focuses)
            {
                rows.Focus();
            }

            isFilling = false;
        }

        // There is no row to read in an empty list, so the list itself says why.
        void TellEmpty()
        {
            var why = field.Rows.Count == 0 ? field.Empty : "";
            rows.Table.Name(why.Length > 0 ? $"{field.Name}, {why}" : field.Name);
            rows.ShowWhyEmpty(why);
        }

        Fill(focuses: false);
        field.Filled += Fill;
        field.Filled += _ => TellEmpty();
        field.Changed += TellEmpty;
        field.Focusing += () => rows.Focus();
        field.Changed += () =>
        {
            if (!isFilling && rows.Index != field.Selected && field.Selected < rows.Items.Count)
            {
                rows.Select(field.Selected);
            }
        };
        rows.SelectionChanged += () =>
        {
            if (!isFilling && rows.Index >= 0 && field.TakesSeveral)
            {
                field.Select(rows.Index, [.. rows.Table.SelectedRows.Select(i => (int)i)]);
            }
            else if (!isFilling && rows.Index >= 0)
            {
                field.Selected = rows.Index;
            }
        };
        if (field.Menu is { } menu)
        {
            rows.Table.MenuWanted = () => rows.Index >= 0 ? Menus.Of(menu()) : null;
        }

        rows.Chosen += line =>
        {
            if (!field.AllSelected.Contains(rows.Index))
            {
                field.Selected = rows.Index;
            }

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
            if (keys.ToString() == "Shift+F10" && field.Menu is not null)
            {
                rows.Table.ShowMenu();
                return true;
            }

            var act = keys.ToString() switch { "Space" => field.Toggled, "Delete" or "Backspace" => field.Removed, _ => null };
            act?.Invoke();
            return act is not null;
        };
        rows.Scroll.BorderType = NSBorderType.BezelBorder;
        var made = Sized(field, rows.Table, rows.Scroll, field.IsShort ? 110 : 220);
        TellEmpty();
        return made;
    }

    /// <summary>As large as there is room for, but never larger than it is. In its full size, what doesn't fit is scrolled to.</summary>
    private static (NSView View, NSView? Control) Picture(PictureField field)
    {
        if (Pictures.Read(field.Image) is not { } image)
        {
            return (Views.Label("This picture can't be shown"), null);
        }

        var view = new BigPicture { Image = image };
        view.Name(field.Name);
        var scroll = Views.Scrolled(view);
        scroll.HasHorizontalScroller = true;
        scroll.HeightAnchor.ConstraintGreaterThanOrEqualTo(NFloat.Min(330, NFloat.Max(16, image.Size.Height))).Active = true;
        scroll.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Vertical);
        void Resize() => view.IsFull = field.IsFull;
        field.Changed += Resize;
        Resize();
        if (field.CanMove && Moving.All.Let(field.Image, frame => view.Image = frame is null ? image : Moving.Shown(frame), hasSwitch: true) is { } moving)
        {
            view.Moving = moving;
            void Play() => moving.IsSwitchedOn = field.Plays;
            field.Changed += Play;
            Play();
        }

        return (scroll, view);
    }

    /// <summary>A picture that the arrow keys go around in while it has its full size.</summary>
    private sealed class BigPicture : NSImageView
    {
        /// <summary>What has it move, when it has several frames.</summary>
        public MovingPictures<CoreGraphics.CGImage>.Viewer? Moving
        {
            get;
            set
            {
                field = value;
                value?.IsSeen = Window is not null;
                Views.Track(this, moves: false);
            }
        }

        public override void ViewDidMoveToWindow()
        {
            base.ViewDidMoveToWindow();
            Moving?.IsSeen = Window is not null;
        }

        public override void MouseEntered(NSEvent theEvent) => Moving?.IsPointedAt = true;

        public override void MouseExited(NSEvent theEvent) => Moving?.IsPointedAt = false;

        public bool IsFull
        {
            get;
            set
            {
                field = value;
                ImageScaling = value ? NSImageScale.None : NSImageScale.ProportionallyDown;
                Fit();

                // It begins at the top.
                ScrollPoint(new CGPoint(0, Frame.Height));
            }
        }

        public override bool AcceptsFirstResponder() => IsFull;

        public override void ViewDidMoveToSuperview()
        {
            base.ViewDidMoveToSuperview();
            Fit();
        }

        public override void ResizeWithOldSuperviewSize(CGSize oldSize) => Fit();

        public override void KeyDown(NSEvent theEvent)
        {
            (int X, int Y)? way = KeyNames.From(theEvent)?.ToString() switch { "Up" => (0, 1), "Down" => (0, -1), "Left" => (-1, 0), "Right" => (1, 0), _ => null };
            if (way is var (x, y))
            {
                var seen = VisibleRect();
                ScrollRectToVisible(new CGRect(seen.X + (x * seen.Width / 10), seen.Y + (y * seen.Height / 10), seen.Width, seen.Height));
            }
            else
            {
                base.KeyDown(theEvent);
            }
        }

        private void Fit()
        {
            if (Superview is { } around)
            {
                var (room, its) = (around.Bounds.Size, IsFull ? Image?.Size ?? CGSize.Empty : CGSize.Empty);
                SetFrameSize(new CGSize(NFloat.Max(room.Width, its.Width), NFloat.Max(room.Height, its.Height)));
            }
        }
    }

    /// <summary>A form that is another one from time to time.</summary>
    private NSStackView Live(LiveField field)
    {
        var place = Views.Column(0);
        Form? shown = null;
        void Show()
        {
            if (field.Form == shown)
            {
                return;
            }

            shown = field.Form;
            var hadFocus = place.Window?.FirstResponder is NSView at && at.IsDescendantOf(place);
            foreach (var old in place.ArrangedSubviews)
            {
                place.RemoveArrangedSubview(old);
                old.RemoveFromSuperview();
            }

            var inner = new FormView(shown, _accept, _run);
            inner._stack.EdgeInsets = new NSEdgeInsets(0, 0, 0, 0);
            place.AddWide(inner._stack);
            Painting.Paint(inner._stack);
            if (hadFocus)
            {
                // The keyboard would be nowhere.
                place.Window!.RecalculateKeyViewLoop();
                place.Window.SelectKeyViewFollowingView(place);
            }
        }

        field.Changed += Show;
        Show();
        return place;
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
            // Any of the colors can be another than the window has.
            var look = MessageLook.Of(field.Look);
            foreach (var (label, line) in lines.Zip(SampleLines.For(look.Preferences)))
            {
                label.BackgroundColor = look.BackOf(line).Color.ToColor();
                label.AttributedStringValue = MessageText.Of(line, look).Text;
            }
        }

        field.Changed += Show;
        Show();
        return column;
    }

    /// <summary>What it shows is said by the fields beside it, so it isn't read once more.</summary>
    private static SampleView Sample(SampleField field)
    {
        var view = new SampleView();
        void Show()
        {
            var look = MessageLook.Of(field.Look);
            view.Show(field.Pieces(look.Written), look);
        }

        field.Changed += Show;
        Show();
        return view;
    }

    private sealed class Line(string text, IReadOnlyList<RowSign> signs) : IEquatable<Line>
    {
        public string Text => text;

        public IReadOnlyList<RowSign> Signs => signs;

        public bool Equals(Line? other) => other is not null && text == other.Text && signs.SequenceEqual(other.Signs);

        public override bool Equals(object? obj) => Equals(obj as Line);

        public override int GetHashCode() => text.GetHashCode(StringComparison.Ordinal);
    }
}
