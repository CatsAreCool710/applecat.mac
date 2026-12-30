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

using System.ComponentModel;
using AppleCat.Core;
using AppleCat.Forms;
using CoreGraphics;

namespace AppleCat.Mac;

/// <summary>What a row looks like, apart from its text.</summary>
internal sealed record RowStyle
{
    public static RowStyle Plain { get; } = new();

    public NFloat Indent { get; init; } = 2;

    public bool IsBold { get; init; }

    /// <summary>Less important than the others. The text says why.</summary>
    public bool IsDim { get; init; }

    /// <summary>What the text is in, or null for the usual color. It says nothing that the text doesn't.</summary>
    public Rgb? Color { get; init; }

    /// <summary>Only this part of the text is in that color, or all of it when this is empty.</summary>
    public Range Colored { get; init; }

    /// <summary>The color of a bar before everything else in the row, or null for none.</summary>
    public Rgb? Mark { get; init; }

    /// <summary>How large it is, beside the rest of the window.</summary>
    public NFloat Scale { get; init; } = 1;

    /// <summary>What goes before the text, as high as that. It is for the eye only.</summary>
    public NSImage? Picture { get; init; }

    /// <summary>What is above the row, where a group of them begins. It is for the eye only, so the text has to say it too.</summary>
    public string Heading { get; init; } = "";

    /// <summary>The whole text comes up when the mouse points at it, since it can be cut off.</summary>
    public bool HasTip { get; init; } = true;
}

/// <summary>
/// What is seen of a row. For VoiceOver it is one piece of text, whatever is in it, so that a row
/// is read once and as a whole.
/// </summary>
internal sealed class RowCell : NSTableCellView
{
    private readonly NSTextField _text = Views.Label("");
    private readonly NSLayoutConstraint? _top;
    private readonly NSLayoutConstraint? _bottom;
    private readonly NSLayoutConstraint? _left;
    private (PictureView View, NSLayoutConstraint Left, NSLayoutConstraint Width, NSLayoutConstraint Height)? _picture;
    private NSRange _nick;
    private RowStyle _style = RowStyle.Plain;
    private (MarkView View, NSLayoutConstraint Left)? _mark;
    private (NSTextField Label, NSLayoutConstraint Height)? _heading;
    private string _plain = "";

    /// <summary>Pictures in the message that can move now, and where they are in the text.</summary>
    private readonly List<(MovingPictures<CGImage>.Viewer Viewer, nint At)> _moving = [];

    /// <summary>The colors are in the text itself.</summary>
    private bool _isMessage;

    public RowCell()
    {
        _text.Selectable = false;
        _text.HideFromVoiceOver();
        this.Fill(_text, 3);
        _top = Constraints.FirstOrDefault(c => c.FirstAttribute == NSLayoutAttribute.Top);
        _bottom = Constraints.FirstOrDefault(c => c.FirstAttribute == NSLayoutAttribute.Bottom);
        _left = Constraints.FirstOrDefault(c => c.FirstAttribute == NSLayoutAttribute.Leading);
        TextField = _text;
        AccessibilityElement = true;
        AccessibilityRole = NSAccessibilityRoles.StaticTextRole;
    }

    /// <summary>The system says that the row is selected in its own color, or no longer.</summary>
    public override NSBackgroundStyle BackgroundStyle
    {
        get => base.BackgroundStyle;
        set
        {
            base.BackgroundStyle = value;
            ShowColor();
        }
    }

    public void Show(string text, string spoken, RowStyle? style = null)
    {
        style ??= RowStyle.Plain;
        var font = style.IsBold ? Theme.Bold(Theme.Control) : Theme.Control;
        _text.Font = style.Scale == 1 ? font : NSFontManager.SharedFontManager.ConvertFont(font, font.PointSize * style.Scale) ?? font;
        (_text.StringValue, _plain, _style) = (text, text, style);
        ToolTip = style.HasTip ? text : null;

        // The system gives the tip to VoiceOver as help, and that would say it all again.
        AccessibilityHelp = "";
        _text.LineBreakMode = NSLineBreakMode.TruncatingTail;
        _text.MaximumNumberOfLines = 1;
        ShowHeading(style);
        var room = ShowMark(style);
        room += ShowPicture(style, room);
        if (_left is not null)
        {
            _left.Constant = NFloat.Max(Theme.SelectionSpace, 1 + style.Indent) + room;
        }

        _isMessage = false;
        ShowColor();
        Say(spoken);
    }

    /// <param name="nick">Where in the text the nick is that there is more to know about.</param>
    /// <param name="pictures">Those in the text.</param>
    public void Show(NSAttributedString text, string spoken, NSRange nick, IReadOnlyList<PictureIn> pictures)
    {
        Stop();
        (_isMessage, _nick) = (true, nick);
        _text.AttributedStringValue = text;
        if (_left is not null)
        {
            _left.Constant = Theme.SelectionSpace;
        }

        if (_top is not null && _bottom is not null)
        {
            (_top.Constant, _bottom.Constant) = (Theme.MessageSpace, -Theme.MessageSpace);
        }

        if (Moving.All.IsOn && pictures.Count > 0)
        {
            Move(text, pictures);
        }

        foreach (var reading in pictures.Select(p => p.Reading).OfType<Task>())
        {
            _ = DrawAfterAsync(reading);
        }

        Say(spoken);
    }

    /// <summary>A large picture is only empty space until it was read. By then this can show another message, which does no harm.</summary>
    private async Task DrawAfterAsync(Task reading)
    {
        await reading.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        _text.NeedsDisplay = true;
    }

    /// <summary>The row is selected.</summary>
    public bool IsSelected
    {
        get;
        set
        {
            field = value;
            _moving.ForEach(m => m.Viewer.IsSelected = value);
        }
    }

    private void Move(NSAttributedString text, IReadOnlyList<PictureIn> pictures)
    {
        // The control has a copy of its text, so each frame is put into this one, and that is shown.
        var shown = new NSMutableAttributedString(text);
        foreach (var picture in pictures)
        {
            var range = new NSRange(picture.At, 1);
            var still = text.GetAttribute(NSStringAttributeKey.Attachment, picture.At, out _);
            if (still is not null && Moving.All.Let(picture.File, frame =>
                {
                    var its = frame is null ? still
                        : new NSTextAttachment { Image = picture.IsRound ? Pictures.Round(frame) : Moving.Shown(frame), Bounds = picture.Place };
                    shown.AddAttribute(NSStringAttributeKey.Attachment, its, range);
                    _text.AttributedStringValue = shown;
                }) is { } viewer)
            {
                viewer.IsSelected = IsSelected;
                _moving.Add((viewer, picture.At));
            }
        }

        See();
    }

    /// <summary>Has nothing that moves any more.</summary>
    private void Stop()
    {
        // What it shows from now on is something else, so the pictures needn't be put back one by one.
        var moved = _moving.ToArray();
        _moving.Clear();
        foreach (var (viewer, _) in moved)
        {
            viewer.IsSeen = false;
        }
    }

    private void See() => _moving.ForEach(m => m.Viewer.IsSeen = Window is not null);

    public override void ViewDidMoveToWindow()
    {
        base.ViewDidMoveToWindow();
        See();
    }

    /// <summary>The mouse is at a place in this view, or elsewhere.</summary>
    public void Point(CGPoint? point)
    {
        foreach (var (viewer, at) in _moving)
        {
            viewer.IsPointedAt = point is { } its
                && Laid((layout, container) => layout.GetBoundingRect(layout.GetGlyphRange(new NSRange(at, 1)), container)).Contains(_text.ConvertPointFromView(its, this));
        }
    }

    /// <summary>Where the message has words or pictures, in this view.</summary>
    public IReadOnlyList<CGRect> Words() => Laid<IReadOnlyList<CGRect>>((layout, container) =>
    {
        List<CGRect> all = [];
        var glyphs = layout.GetGlyphRange(container);
        for (var at = glyphs.Location; at < glyphs.Location + glyphs.Length;)
        {
            var used = layout.GetLineFragmentUsedRect((nuint)at, out NSRange line);
            all.Add(ConvertRectFromView(used, _text));
            at = Math.Max(at + 1, line.Location + line.Length);
        }

        return all;
    });

    /// <summary>Where the nick of a message is on the screen, in this view.</summary>
    public CGRect? NickPlace
    {
        get
        {
            if (_nick.Length == 0 || _nick.Location + _nick.Length > _text.AttributedStringValue.Length)
            {
                return null;
            }

            return Laid((layout, container) => ConvertRectFromView(layout.GetBoundingRect(layout.GetGlyphRange(_nick), container), _text));
        }
    }

    /// <summary>What a message has at a place in this view: something that a click opens, and what to say about it.</summary>
    public (NSObject? Link, string? Tip) SpotAt(CGPoint point)
    {
        if (!_isMessage || _text.AttributedStringValue.Length == 0)
        {
            return default;
        }

        var place = _text.ConvertPointFromView(point, this);
        return Laid<(NSObject?, string?)>((layout, container) =>
        {
            var glyph = layout.GetGlyphIndex(place, container);

            // Beside the end of a line the nearest letter would be given.
            if (!layout.GetBoundingRect(new NSRange((nint)glyph, 1), container).Contains(place))
            {
                return default;
            }

            var at = (nint)layout.GetCharacterIndex(glyph);
            var text = _text.AttributedStringValue;
            return at >= text.Length ? default : (text.GetAttribute(MessageText.Link, at, out _), text.GetAttribute(MessageText.Tip, at, out _)?.ToString());
        });
    }

    /// <summary>The control doesn't say where its letters are, so they are laid out once more in the same way.</summary>
    private TResult Laid<TResult>(Func<NSLayoutManager, NSTextContainer, TResult> find)
    {
        using var storage = new NSTextStorage(_text.AttributedStringValue);
        using var layout = new NSLayoutManager();
        using var container = new NSTextContainer(new CGSize(_text.Bounds.Width, NFloat.MaxValue)) { LineFragmentPadding = 2 };
        layout.AddTextContainer(container);
        storage.AddLayoutManager(layout);
        return find(layout, container);
    }

    /// <summary>How wide this has to be for all of its text.</summary>
    public NFloat Wanted => NFloat.Max((_left?.Constant ?? 0) + _text.AttributedStringValue.Size.Width, _heading is var (label, _) && !label.Hidden ? 3 + label.AttributedStringValue.Size.Width : 0) + 8;

    /// <summary>How high a heading is with such a style, or 0 without one.</summary>
    public static NFloat HeadingHeight(double scale) => NFloat.Ceiling(NFloat.Max((NFloat)(Theme.Control.PointSize * scale) + 9, (NFloat)(Theme.LineHeight * scale * 0.9) + 6));

    /// <summary>How much of the row the heading above has.</summary>
    public NFloat Above => _heading is var (label, _) && !label.Hidden ? HeadingHeight(_style.Scale) : 0;

    private void ShowHeading(RowStyle style)
    {
        var height = style.Heading.Length > 0 ? HeadingHeight(style.Scale) : 0;
        if (_top is not null && _bottom is not null)
        {
            (_top.Constant, _bottom.Constant) = (Theme.RowSpace + height, -Theme.RowSpace);
        }

        if (_heading is null)
        {
            if (height == 0)
            {
                return;
            }

            var label = Views.Label("", wraps: false);
            label.HideFromVoiceOver();
            AddSubview(label);
            _heading = (label, label.HeightAnchor.ConstraintEqualTo(height));
            NSLayoutConstraint.ActivateConstraints(
            [
                _heading.Value.Height, label.TopAnchor.ConstraintEqualTo(TopAnchor, 4),
                label.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, 3), label.TrailingAnchor.ConstraintLessThanOrEqualTo(TrailingAnchor, -3),
            ]);
        }

        var (its, room) = _heading.Value;
        (its.StringValue, its.Hidden) = (style.Heading, height == 0);
        its.Font = NSFontManager.SharedFontManager.ConvertFont(Theme.Bold(Theme.Control), Theme.Control.PointSize * style.Scale * 0.9f);
        room.Constant = NFloat.Max(0, height - 4);
    }

    /// <summary>How much room the bar in the color of the network takes. It is made for the first row that has one.</summary>
    private NFloat ShowMark(RowStyle style)
    {
        if (style.Mark is null)
        {
            if (_mark is var (old, _))
            {
                old.Hidden = true;
            }

            return 0;
        }

        if (_mark is null)
        {
            var view = new MarkView();
            AddSubview(view);
            _mark = (view, view.LeadingAnchor.ConstraintEqualTo(LeadingAnchor));
            NSLayoutConstraint.ActivateConstraints(
            [
                _mark.Value.Left,
                view.WidthAnchor.ConstraintEqualTo(MarkView.Wide),
                view.TopAnchor.ConstraintEqualTo(TopAnchor, 2),
                view.BottomAnchor.ConstraintEqualTo(BottomAnchor, -2),
            ]);
        }

        var (its, left) = _mark.Value;
        its.Hidden = false;
        left.Constant = NFloat.Max(Theme.SelectionSpace, 3 + style.Indent);
        return MarkView.Wide + 5;
    }

    /// <summary>How much room the picture before the text takes.</summary>
    /// <param name="before">How much there is taken already.</param>
    private NFloat ShowPicture(RowStyle style, NFloat before)
    {
        if (style.Picture is not { Size: var size } picture || size.Height < 1)
        {
            if (_picture is var (old, _, _, _))
            {
                old.Hidden = true;
            }

            return 0;
        }

        if (_picture is null)
        {
            var view = new PictureView();
            AddSubview(view);
            view.CenterYAnchor.ConstraintEqualTo(_text.CenterYAnchor).Active = true;
            _picture = (view, view.LeadingAnchor.ConstraintEqualTo(LeadingAnchor), view.WidthAnchor.ConstraintEqualTo(16), view.HeightAnchor.ConstraintEqualTo(16));
            NSLayoutConstraint.ActivateConstraints([_picture.Value.Left, _picture.Value.Width, _picture.Value.Height]);
        }

        var (its, left, width, height) = _picture.Value;
        (its.Image, its.Hidden) = (picture, false);
        height.Constant = NFloat.Ceiling(_text.Font!.PointSize * 1.3f);
        width.Constant = NFloat.Ceiling(height.Constant * size.Width / size.Height);
        left.Constant = NFloat.Max(Theme.SelectionSpace, 3 + style.Indent) + before;
        return width.Constant + 8;
    }

    private void ShowColor()
    {
        if (_isMessage)
        {
            return;
        }

        // On the system's own color for what is selected, only its own color for text is sure to be read.
        var isSystems = BackgroundStyle == NSBackgroundStyle.Emphasized;
        var usual = isSystems ? NSColor.AlternateSelectedControlText
            : _style.IsDim ? Theme.Colors.Dim.ToColor() : Theme.IsPainted ? Theme.Colors.Text.ToColor() : NSColor.Label;
        if (_heading is var (heading, _))
        {
            heading.TextColor = isSystems ? usual : Theme.IsPainted ? Theme.Colors.Dim.ToColor() : NSColor.SecondaryLabel;
        }

        if (_mark is var (mark, _))
        {
            mark.Color = isSystems ? usual : _style.Mark?.ToColor();
        }

        var (from, length) = _style.Colored.GetOffsetAndLength(_plain.Length);
        if (isSystems || _style.Color is not { } own || length == 0)
        {
            // What had colors of its own would keep them.
            _text.StringValue = _plain;
            _text.TextColor = isSystems || _style.Color is not { } all ? usual : all.ToColor();
            return;
        }

        using var paragraph = new NSMutableParagraphStyle { LineBreakMode = NSLineBreakMode.TruncatingTail };
        using var text = new NSMutableAttributedString();
        foreach (var (part, color) in new[] { (_plain[..from], usual), (_plain.Substring(from, length), own.ToColor()), (_plain[(from + length)..], usual) })
        {
            using var its = new NSAttributedString(part, new NSStringAttributes { Font = _text.Font, ForegroundColor = color, ParagraphStyle = paragraph });
            text.Append(its);
        }

        _text.AttributedStringValue = text;
    }

    /// <summary>VoiceOver's way to press something: the same as Enter.</summary>
    public override bool AccessibilityPerformPress() => Do(static list => list.Choose());

    public override bool AccessibilityPerformShowMenu() => Do(static list => list.ShowMenu(), keepsSeveral: true);

    /// <summary>Ask only when needed. This cell may already be showing a different row.</summary>
    public override NSAccessibilityCustomAction[]? AccessibilityCustomActions
    {
        get => _isMessage && Table() is KeyTable { ActionsFor: { } actions } table && table.RowForView(this) is >= 0 and var row
            ? actions(this, (int)row) : base.AccessibilityCustomActions;
        set => base.AccessibilityCustomActions = value;
    }

    private NSView? Table()
    {
        var at = Superview;
        while (at is not null and not IRowTable)
        {
            at = at.Superview;
        }

        return at;
    }

    private bool Do(Action<IRowTable> act, bool keepsSeveral = false)
    {
        if (Table() is not (NSTableView table and IRowTable list) || table.RowForView(this) is not (>= 0 and var row))
        {
            return false;
        }

        if (!keepsSeveral || !table.IsRowSelected(row))
        {
            table.SelectRow(row, false);
        }

        act(list);
        return true;
    }

    private void Say(string spoken)
    {
        using var value = new NSString(spoken);
        AccessibilityValue = value;
    }
}

/// <summary>What a row asks of the list it is in, whichever kind that is.</summary>
internal interface IRowTable
{
    Action Choose { get; }

    void ShowMenu();
}

/// <summary>A table that gives its keys and its menu to someone else.</summary>
internal sealed class KeyTable : NSTableView, IRowTable
{
    public Func<KeyChord, bool>? Pressed { get; set; }

    public Func<NSMenu?>? MenuWanted { get; set; }

    public Action Choose { get; set; } = static () => { };

    public Func<RowCell, int, NSAccessibilityCustomAction[]?>? ActionsFor { get; set; }

    /// <summary>The middle button of the mouse was clicked on a row.</summary>
    public Action<int>? MiddleClicked { get; set; }

    /// <summary>Everything was selected.</summary>
    public Action? AllSelected { get; set; }

    public override void SelectAll(NSObject? sender)
    {
        base.SelectAll(sender!);
        AllSelected?.Invoke();
    }

    /// <summary>Copy and Paste in the Edit menu, where they mean something. They are gray in the menu without these.</summary>
    public Action? Copied { get; set; }

    /// <inheritdoc cref="Copied"/>
    public Action? Pasted { get; set; }

    [Export("copy:")]
    public void Copy(NSObject? sender) => Copied?.Invoke();

    [Export("pasteAsPlainText:")]
    public void Paste(NSObject? sender) => Pasted?.Invoke();

    public override bool RespondsToSelector(Selector? sel) => sel?.Name switch
    {
        "copy:" => Copied is not null,
        "pasteAsPlainText:" => Pasted is not null,
        _ => base.RespondsToSelector(sel),
    };

    /// <summary>It got the keyboard, or lost it.</summary>
    public Action<bool>? Focused { get; set; }

    public Action? Closed { get; set; }

    public void LetGo()
    {
        Closed?.Invoke();
        Closed = null;
        Pressed = null;
        MenuWanted = null;
        Choose = static () => { };
        ActionsFor = null;
        MiddleClicked = null;
        AllSelected = null;
        Copied = null;
        Pasted = null;
        Focused = null;
        Pointed = null;
        Spotted = null;
        Moved = null;
        _pointed = null;
        Menu = null;
        Target = null;
    }

    /// <summary>Who is at a place in the table, for what comes up when the mouse points there.</summary>
    public Func<CGPoint, NickAt?>? Pointed
    {
        get;
        set
        {
            if (field is null && value is not null)
            {
                Views.Track(this, moves: true);
            }

            field = value;
        }
    }

    /// <summary>What is at a place in the table: what a click there does, and what to say about it.</summary>
    public Func<CGPoint, (Action? Click, string? Tip)>? Spotted { get; set; }

    /// <summary>Is told where the mouse is in the table, or that it left. True when something else lies over the table there.</summary>
    public Func<CGPoint?, bool>? Moved { get; set; }

    /// <summary>There is a picture behind the rows, so they don't cover it with the usual color.</summary>
    public bool IsPictured { get; set; }

    /// <summary>The row whose pictures were told about the mouse last.</summary>
    private RowCell? _pointed;

    /// <summary>The last click was on a link or a picture, and so wasn't about the row.</summary>
    public bool WasOnSpot { get; private set; }

    public override void MouseMoved(NSEvent theEvent)
    {
        base.MouseMoved(theEvent);
        var place = ConvertPointFromView(theEvent.LocationInWindow, null);
        if (Moved?.Invoke(place) == true)
        {
            // A tip or a card about the message would come up below the button.
            ToolTip = null;
            HoverCard.Leave(this);
            return;
        }

        var cell = GetRow(place) is >= 0 and var row ? GetView(0, row, false) as RowCell : null;
        if (cell != _pointed)
        {
            _pointed?.Point(null);
            _pointed = cell;
        }

        cell?.Point(cell.ConvertPointFromView(place, this));
        if (Spotted?.Invoke(ConvertPointFromView(theEvent.LocationInWindow, null)) is var (click, tip))
        {
            (click is null ? NSCursor.ArrowCursor : NSCursor.PointingHandCursor).Set();
            if (ToolTip != tip)
            {
                ToolTip = tip;

                // The system gives it to VoiceOver as help, and that would be about something else.
                AccessibilityHelp = "";
            }
        }

        if (Pointed is { } pointed)
        {
            NickCards.Point(this, pointed(ConvertPointFromView(theEvent.LocationInWindow, null)));
        }
    }

    public override void MouseExited(NSEvent theEvent)
    {
        base.MouseExited(theEvent);
        HoverCard.Leave(this);
        Moved?.Invoke(null);
        _pointed?.Point(null);
        _pointed = null;
    }

    public override void MouseDown(NSEvent theEvent)
    {
        HoverCard.Hide();
        var place = theEvent.LocationInWindow;
        var click = Spotted?.Invoke(ConvertPointFromView(place, null)).Click;
        WasOnSpot = click is not null;

        // This only comes back when the button is up again.
        base.MouseDown(theEvent);
        const NSEventModifierMask Selecting = NSEventModifierMask.ShiftKeyMask | NSEventModifierMask.CommandKeyMask | NSEventModifierMask.ControlKeyMask;
        if (click is not null && theEvent.ClickCount == 1 && (theEvent.ModifierFlags & Selecting) == 0
            && Window?.MouseLocationOutsideOfEventStream is { } now && NFloat.Abs(now.X - place.X) < 4 && NFloat.Abs(now.Y - place.Y) < 4)
        {
            click();
        }
    }

    /// <summary>Shows the menu of the selected row, below it.</summary>
    public void ShowMenu()
    {
        if (MenuWanted?.Invoke() is { } menu)
        {
            var row = SelectedRow >= 0 ? RectForRow(SelectedRow) : new CGRect(0, VisibleRect().Y, 0, 0);
            menu.PopUpMenu(null, new CGPoint(20, row.GetMaxY()), this);
        }
    }

    public override bool BecomeFirstResponder()
    {
        var isDone = base.BecomeFirstResponder();
        Focused?.Invoke(true);
        return isDone;
    }

    public override bool ResignFirstResponder()
    {
        var isDone = base.ResignFirstResponder();
        Focused?.Invoke(false);
        return isDone;
    }

    public override void KeyDown(NSEvent theEvent)
    {
        HoverCard.Hide();
        if (KeyNames.From(theEvent) is not { } keys || Pressed?.Invoke(keys) != true)
        {
            base.KeyDown(theEvent);
        }
    }

    public override void OtherMouseUp(NSEvent theEvent)
    {
        if (theEvent.ButtonNumber == 2 && MiddleClicked is { } clicked)
        {
            if (GetRow(ConvertPointFromView(theEvent.LocationInWindow, null)) is >= 0 and var row)
            {
                clicked((int)row);
            }
        }
        else
        {
            base.OtherMouseUp(theEvent);
        }
    }

    public override NSMenu? MenuForEvent(NSEvent theEvent)
    {
        HoverCard.Hide();
        var row = GetRow(ConvertPointFromView(theEvent.LocationInWindow, null));
        if (row >= 0 && !IsRowSelected(row))
        {
            SelectRow(row, false);
        }

        return MenuWanted?.Invoke();
    }
}

/// <summary>What is behind a row of messages.</summary>
/// <param name="HasLine">Something new begins here, and a line at the top shows it.</param>
internal readonly record struct RowBack(Rgb Color, bool HasLine = false);

/// <summary>
/// The part behind a row. It is AppKit's own, except for messages and with the user's colors. Those
/// must stay readable when the row is selected, and the outline shows that the keyboard is there.
/// </summary>
internal sealed class ListRow(Func<NSView, RowBack?>? back) : NSTableRowView
{
    private bool IsOurs => back is not null || Theme.IsPainted;

    /// <summary>What moves in a message does so for a while when it is selected.</summary>
    public override bool Selected
    {
        get => base.Selected;
        set
        {
            base.Selected = value;
            foreach (var cell in Subviews.OfType<RowCell>())
            {
                cell.IsSelected = value;
            }
        }
    }

    public override void DidAddSubview(NSView subview)
    {
        base.DidAddSubview(subview);
        if (subview is RowCell cell)
        {
            cell.IsSelected = Selected;
        }
    }

    public override NSBackgroundStyle InteriorBackgroundStyle => IsOurs ? NSBackgroundStyle.Normal : base.InteriorBackgroundStyle;

    public override void DrawBackground(CGRect dirtyRect)
    {
        if (!IsOurs)
        {
            base.DrawBackground(dirtyRect);
            return;
        }

        var its = back?.Invoke(this) ?? new(Theme.Colors.Back);
        if (Superview is not KeyTable { IsPictured: true } || its.Color != Theme.Colors.Back)
        {
            its.Color.ToColor().SetFill();
            NSGraphics.RectFill(Bounds);
        }

        if (its.HasLine)
        {
            Theme.Attention.ToColor().SetFill();
            NSGraphics.RectFill(new CGRect(0, 0, Bounds.Width, 2));
        }
    }

    public override void DrawSelection(CGRect dirtyRect)
    {
        // The heading above isn't what is selected.
        var heading = Subviews.OfType<RowCell>().FirstOrDefault()?.Above ?? 0;
        var row = new CGRect(0, heading, Bounds.Width, Bounds.Height - heading);
        if (IsOurs)
        {
            Theme.Colors.Selected.ToColor().SetFill();
            NSGraphics.RectFill(row);
            if (Emphasized)
            {
                Theme.Colors.Accent.ToColor().SetFill();
                NSGraphics.FrameRect(row, Theme.OutlineWidth);
            }
        }
        else if (heading == 0)
        {
            base.DrawSelection(dirtyRect);
        }
        else
        {
            (Emphasized ? NSColor.SelectedContentBackground : NSColor.UnemphasizedSelectedContentBackground).SetFill();
            NSGraphics.RectFill(row);
        }

        if (!Emphasized)
        {
            var width = Theme.SelectionWidth;
            var x = UserInterfaceLayoutDirection == NSUserInterfaceLayoutDirection.RightToLeft ? row.GetMaxX() - width : row.X;
            Theme.Colors.Accent.ToColor().SetFill();
            NSGraphics.RectFill(new CGRect(x, row.Y, width, row.Height));
        }
    }
}

/// <summary>
/// A list in which each thing is one row, with one text for VoiceOver. The keyboard stays where it
/// is when rows are added.
/// </summary>
internal sealed class RowsView<T>
    where T : class
{
    private readonly List<T> _items = [];
    private readonly TableSource _source;
    private readonly Action<RowCell, T> _show;
    private readonly Func<T, bool>? _hasHeading;
    private bool _isChanging;

    /// <summary>The selected row was taken out, and where it was.</summary>
    private (T Item, int At)? _lost;

    /// <param name="name">What the list is called.</param>
    /// <param name="back">For messages: what is behind a row.</param>
    /// <param name="takesSeveral">Several rows can be selected, with Shift and the arrows, Command+A or the mouse.</param>
    /// <param name="nameOf">What typing the first letters looks for.</param>
    /// <param name="hasHeading">Whether there is a heading above a row, which makes it higher.</param>
    public RowsView(string name, Action<RowCell, T> show, Func<T, RowBack>? back = null, bool takesSeveral = false, Func<T, string>? nameOf = null, Func<T, bool>? hasHeading = null)
    {
        (_show, _hasHeading) = (show, hasHeading);
        _source = Source(() => _items.Count, (cell, at) => _show(cell, _items[at]), () =>
        {
            if (!_isChanging)
            {
                SelectionChanged?.Invoke();
            }
        }, back is null ? null : at => at < _items.Count ? back(_items[at]) : null, nameOf is null ? null : at => at < _items.Count ? nameOf(_items[at]) : "");
        Table = new KeyTable
        {
            HeaderView = null,
            AllowsEmptySelection = true,
            AllowsMultipleSelection = takesSeveral,
            AllowsTypeSelect = nameOf is not null,
            UsesAutomaticRowHeights = back is not null,
            RowHeight = back is null ? Theme.RowHeight : 22,
            Style = NSTableViewStyle.FullWidth,
            IntercellSpacing = new CGSize(0, 0),
            ColumnAutoresizingStyle = NSTableViewColumnAutoresizingStyle.Uniform,
        };
        TableSource Source(Func<int> count, Action<RowCell, int> its, Action selected, Func<int, RowBack?>? behind, Func<int, string>? called) => hasHeading is null
            ? new TableSource(count, its, selected, behind, called)
            : new HeadedSource(count, its, selected, behind, called, at => Table!.RowHeight + (at < _items.Count && hasHeading(_items[at]) ? RowCell.HeadingHeight(Scale) : 0));
        Table.Name(name);
        Table.AddColumn(new NSTableColumn("row") { ResizingMask = NSTableColumnResizing.Autoresizing });
        Table.Source = _source;
        Table.Choose = () => Choose();
        Table.DoubleClick += OnDoubleClick;
        Table.Closed = Close;
        Table.MiddleClicked = at =>
        {
            if (at < _items.Count)
            {
                MiddleClicked?.Invoke(_items[at]);
            }
        };
        Table.Pressed = keys => keys.ToString() switch
        {
            "Enter" => Choose(),
            _ => Pressed?.Invoke(keys) == true,
        };
        Scroll = Views.Scrolled(Table);
    }

    private void OnDoubleClick(object? sender, EventArgs e)
    {
        if (!Table.WasOnSpot)
        {
            Choose();
        }
    }

    private void Close()
    {
        Table.DoubleClick -= OnDoubleClick;
        Table.Source = null;
        foreach (var item in _items)
        {
            Listen(item, isOn: false);
        }

        _items.Clear();
        _lost = null;
        Pressed = null;
        Chosen = null;
        MiddleClicked = null;
        SelectionChanged = null;
        Redrawn = null;
    }

    public KeyTable Table { get; }

    public NSScrollView Scroll { get; }

    private EmptyNote? _why;

    /// <summary>Has the list show why it is empty, or nothing. VoiceOver has it from the name of the list.</summary>
    public void ShowWhyEmpty(string why)
    {
        if (_why is null && why.Length > 0)
        {
            _why = new EmptyNote();
            Scroll.AddSubview(_why);
            NSLayoutConstraint.ActivateConstraints(
            [
                _why.CenterXAnchor.ConstraintEqualTo(Scroll.CenterXAnchor),
                _why.CenterYAnchor.ConstraintEqualTo(Scroll.CenterYAnchor),
                _why.WidthAnchor.ConstraintLessThanOrEqualTo(Scroll.WidthAnchor, 1, -24),
            ]);
        }

        if (_why is not null)
        {
            _why.StringValue = why;
            _why.Hidden = why.Length == 0;
        }
    }

    public IReadOnlyList<T> Items => _items;

    public int IndexOf(T item) => _items.IndexOf(item);

    /// <summary>How large the rows are, beside the rest of the window.</summary>
    public double Scale { get; set; } = 1;

    /// <summary>How wide the list has to be for the longest name in it.</summary>
    public double Widest()
    {
        using var cell = new RowCell();
        NFloat widest = 0;
        foreach (var item in _items)
        {
            _show(cell, item);
            widest = NFloat.Max(widest, cell.Wanted);
        }

        return NFloat.Ceiling(widest + Views.BarOf(Scroll));
    }

    /// <summary>Enter, or a double click.</summary>
    public event Action<T>? Chosen;

    public event Action? SelectionChanged;

    /// <summary>The middle button of the mouse, on a row.</summary>
    public event Action<T>? MiddleClicked;

    /// <summary>The row of this was drawn again.</summary>
    public event Action<T>? Redrawn;

    public Func<KeyChord, bool>? Pressed { get; set; }

    /// <summary>The selected row, or -1.</summary>
    public int Index => (int)Table.SelectedRow;

    /// <summary>What is at a place in the table, and where its row is.</summary>
    public (T Item, RowCell? Cell, CGRect Place)? At(CGPoint point) => Table.GetRow(point) is >= 0 and var row && row < _items.Count
        ? (_items[(int)row], Table.GetView(0, row, false) as RowCell, Table.RectForRow(row)) : null;

    /// <summary>How much of the list is on the screen.</summary>
    public ScreenRows Seen
    {
        get
        {
            var screen = Table.VisibleRect();
            var rows = Table.RowsInRect(screen);
            return ScreenRows.Of(_items.Count, Enumerable.Range((int)rows.Location, (int)rows.Length).Select(i => (i, Table.RectForRow(i))).Select(r => (r.i, (double)(r.Item2.Y - screen.Y), (double)r.Item2.Height)), screen.Height);
        }
    }

    /// <summary>How many rows a distance from the bottom is.</summary>
    public double RowsIn(double distance) => ScreenRows.In(distance, Enumerable.Range(1, _items.Count).Select(i => (double?)Table.RectForRow(_items.Count - i).Height));

    /// <summary>All that is selected, from the top.</summary>
    public IReadOnlyList<T> AllSelected => [.. Table.SelectedRows.Select(i => (int)i).Where(i => i < _items.Count).Select(i => _items[i])];

    public T? Selected => Index is >= 0 and var at && at < _items.Count ? _items[at] : null;

    public bool HasFocus => Table.Window is { } window && window.FirstResponder == Table;

    /// <summary>Takes out some rows and puts others in their place. What is on the screen stays where it is.</summary>
    public void Replace(int at, int count, IReadOnlyList<T> added)
    {
        var top = Table.RowsInRect(Table.VisibleRect());
        var isAbove = top.Length > 0 && at + count <= (int)top.Location && _items.Count > 0;
        var gap = isAbove ? Table.VisibleRect().Y - Table.RectForRow(top.Location).Y : 0;

        _isChanging = true;
        var selected = Selected;
        var from = Index;

        // One that only changed its place is taken out and put in again. When all are, these are others.
        var isSome = added.Count == 0 || count < _items.Count;
        for (var i = at; i < at + count; i++)
        {
            Listen(_items[i], isOn: false);
        }

        _items.RemoveRange(at, count);
        _items.InsertRange(at, added);
        foreach (var item in added)
        {
            Listen(item, isOn: true);
        }

        if (!isSome && count > 0)
        {
            // Nothing stays. Told as single changes, AppKit measures the new rows while it still measures them.
            Table.DeselectAll(null);
            Table.ReloadData();
        }
        else
        {
            Table.BeginUpdates();
            if (count > 0)
            {
                Table.RemoveRows(NSIndexSet.FromNSRange(new NSRange(at, count)), NSTableViewAnimation.None);
            }

            if (added.Count > 0)
            {
                Table.InsertRows(NSIndexSet.FromNSRange(new NSRange(at, added.Count)), NSTableViewAnimation.None);
            }

            Table.EndUpdates();
        }

        if (selected is not null && Selected != selected && _items.IndexOf(selected) is >= 0 and var now)
        {
            // It was replaced by itself.
            Table.SelectRow(now, false);
        }
        else if (selected is not null && isSome && !_items.Contains(selected))
        {
            Table.DeselectAll(null);
            _lost = (selected, from);
            Views.Later(SelectInstead);
        }
        else if (_lost is { } lost && added.Contains(lost.Item))
        {
            _lost = null;
            Table.SelectRow(_items.IndexOf(lost.Item), false);
        }
        else if (!isSome)
        {
            _lost = null;
        }

        _isChanging = false;
        if (isAbove)
        {
            Table.ScrollPoint(new CGPoint(0, Table.RectForRow(top.Location + added.Count - count).Y + gap));
        }
    }

    /// <summary>What was selected is gone for good, so the row that is there now takes its place.</summary>
    private void SelectInstead()
    {
        if (_lost is var (_, at) && Index < 0 && _items.Count > 0)
        {
            Table.SelectRow(Math.Min(at, _items.Count - 1), false);
        }

        _lost = null;
    }

    /// <summary>Has these rows from now on. What stays the same keeps its row, and the selection its place.</summary>
    public void Fill(IReadOnlyList<T> items)
    {
        var start = 0;
        while (start < items.Count && start < _items.Count && Equals(items[start], _items[start]))
        {
            start++;
        }

        var end = 0;
        while (end < items.Count - start && end < _items.Count - start && Equals(items[^(end + 1)], _items[^(end + 1)]))
        {
            end++;
        }

        if (_items.Count - start - end > 0 || items.Count - start - end > 0)
        {
            Replace(start, _items.Count - start - end, [.. items.Skip(start).Take(items.Count - start - end)]);
        }
    }

    public void Select(int at, bool scrolls = true)
    {
        _lost = null;
        if (at < 0 || at >= _items.Count)
        {
            Table.DeselectAll(null);
            return;
        }

        Table.SelectRow(at, false);
        if (scrolls)
        {
            Table.ScrollRowToVisible(at);
        }
    }

    public void Select(T? item) => Select(item is null ? -1 : _items.IndexOf(item));

    public void ScrollTo(int at)
    {
        if (at >= 0 && at < _items.Count)
        {
            Table.ScrollRowToVisible(at);
        }
    }

    /// <summary>Where the row of this begins, counted from the top of the screen of the list.</summary>
    public NFloat TopOf(T item) => Table.RectForRow(_items.IndexOf(item)).Y - Table.VisibleRect().Y;

    /// <summary>Scrolls so far that the row of this is at a height on the screen.</summary>
    public void KeepAt(T item, NFloat top)
    {
        Table.ScrollPoint(new CGPoint(0, Table.RectForRow(_items.IndexOf(item)).Y - top));

        // The rows that came into sight get their real height now, and can move it.
        Table.LayoutSubtreeIfNeeded();
        Table.ScrollPoint(new CGPoint(0, Table.RectForRow(_items.IndexOf(item)).Y - top));
    }

    /// <summary>Gives the list the keyboard, at the selected row or else the one that is given.</summary>
    public void Focus(int otherwise = 0)
    {
        if (Index < 0)
        {
            Select(Math.Min(otherwise, _items.Count - 1));
        }

        Table.Window?.MakeFirstResponder(Table);
    }

    /// <summary>Shows every row again, when how it looks or what is said about it changed.</summary>
    public void Refresh()
    {
        if (_items.Count > 0)
        {
            Table.ReloadData(NSIndexSet.FromNSRange(new NSRange(0, _items.Count)), NSIndexSet.FromIndex(0));
            Table.NoteHeightOfRowsWithIndexesChanged(NSIndexSet.FromNSRange(new NSRange(0, _items.Count)));
            Table.EnumerateAvailableRowViews(static (row, _) => row.NeedsDisplay = true);
        }
    }

    private bool Choose()
    {
        if (Selected is { } item)
        {
            Chosen?.Invoke(item);
        }

        return true;
    }

    private void Listen(T item, bool isOn)
    {
        if (item is INotifyPropertyChanged about)
        {
            if (isOn)
            {
                about.PropertyChanged += OnChanged;
            }
            else
            {
                about.PropertyChanged -= OnChanged;
            }
        }
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Only what is on the screen has a cell. The others are made when they come into view.
        if (sender is T item && _items.IndexOf(item) is >= 0 and var at && Table.GetView(0, at, false) is RowCell cell)
        {
            _show(cell, item);
            Table.NoteHeightOfRowsWithIndexesChanged(NSIndexSet.FromIndex(at));
            Redrawn?.Invoke(item);
        }
        else if (_hasHeading is not null && sender is T other && _items.IndexOf(other) is >= 0 and var far)
        {
            // It may have a heading now, or none any more.
            Table.NoteHeightOfRowsWithIndexesChanged(NSIndexSet.FromIndex(far));
        }
    }
}

/// <summary>What AppKit asks about a table. It can't call a generic class, so this one stands between.</summary>
internal class TableSource(Func<int> count, Action<RowCell, int> show, Action selected, Func<int, RowBack?>? back, Func<int, string>? nameOf) : NSTableViewSource
{
    /// <summary>What typing the first letters looks for.</summary>
    public override string GetSelectString(NSTableView tableView, NSTableColumn? tableColumn, nint row) => nameOf?.Invoke((int)row) ?? "";

    /// <summary>The system's own search wants the # before the name of a channel, and the tabs don't.</summary>
    public override nint GetNextTypeSelectMatch(NSTableView tableView, nint startRow, nint endRow, string searchString) =>
        nameOf is null ? -1 : Views.FindTyped(searchString, [.. Enumerable.Range(0, count()).Select(nameOf)], startRow);

    public override nint GetRowCount(NSTableView tableView) => count();

    public override NSView GetViewForItem(NSTableView tableView, NSTableColumn tableColumn, nint row)
    {
        var cell = tableView.MakeView("row", this) as RowCell ?? new RowCell { Identifier = "row" };
        if (row >= 0 && row < count())
        {
            show(cell, (int)row);
        }

        return cell;
    }

    public override NSTableRowView GetRowView(NSTableView tableView, nint row) =>
        new ListRow(back is null ? null : view => tableView.RowForView(view) is >= 0 and var at ? back((int)at) : null);

    public override void SelectionDidChange(NSNotification notification) => selected();
}

/// <summary>For a list with headings above some of its rows. AppKit asks for the height of each only where someone has an answer.</summary>
internal sealed class HeadedSource(Func<int> count, Action<RowCell, int> show, Action selected, Func<int, RowBack?>? back, Func<int, string>? nameOf, Func<int, NFloat> height)
    : TableSource(count, show, selected, back, nameOf)
{
    public override NFloat GetRowHeight(NSTableView tableView, nint row) => height((int)row);
}

/// <summary>Why a list is empty, in the middle of it. It lies over the list, which still gets the clicks.</summary>
internal sealed class EmptyNote : NSTextField
{
    public EmptyNote()
    {
        (Editable, Selectable, Bordered, Bezeled, DrawsBackground) = (false, false, false, false, false);
        Font = Theme.Control;
        Alignment = NSTextAlignment.Center;
        TranslatesAutoresizingMaskIntoConstraints = false;
        MaximumNumberOfLines = 0;
        LineBreakMode = NSLineBreakMode.ByWordWrapping;
        TextColor = Theme.IsPainted ? Theme.Colors.Dim.ToColor() : NSColor.SecondaryLabel;
        this.HideFromVoiceOver();
    }

    public override NSView? HitTest(CGPoint aPoint) => null;
}
