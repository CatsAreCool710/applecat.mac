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

/// <summary>
/// The messages with what is around them for the eyes and the mouse: a picture behind them, marks
/// beside the scroll bar, and buttons on the message under the mouse. The keyboard has all of it in
/// the menus, so none of this takes focus, and VoiceOver doesn't come across it.
/// </summary>
internal sealed class MessagePane : NSView
{
    private readonly MessageList _list;
    private readonly Func<ChatActions> _actions;
    private readonly Func<MessageLook> _look;
    private readonly Action<Action> _use;
    private readonly BehindView _behind = new();
    private readonly MarkStrip _strip;
    private readonly ButtonStrip _buttons;
    private readonly MarkBar _marks;
    private readonly Backdrops<CGImage>.Place _backdrop;
    private readonly NSLayoutConstraint _stripWidth;
    private readonly NSObject[] _observers;
    private Conversation? _shown;

    /// <summary>The message that has the buttons.</summary>
    private ChatLine? _on;

    /// <param name="use">Does something in the pane that the message belongs to.</param>
    /// <param name="tell">Tells the user what went wrong.</param>
    public MessagePane(MessageList list, Func<ChatActions> actions, Func<MessageLook> look, Action<Action> use, Action<string> tell)
    {
        (_list, _actions, _look, _use) = (list, actions, look, use);
        TranslatesAutoresizingMaskIntoConstraints = false;
        ClipsToBounds = true;
        _strip = new MarkStrip(this);
        _marks = new MarkBar(static (time, action) => NSTimer.CreateScheduledTimer(time, _ => action()), () => _strip.NeedsDisplay = true);
        _backdrop = new Backdrops<CGImage>.Place(Pictures.Backdrops, Put, tell);
        _buttons = new ButtonStrip { Pressed = Press, Passed = e => list.Rows.Scroll.ScrollWheel(e) };
        this.Fill(_behind);
        var scroll = list.Rows.Scroll;
        AddSubview(scroll);
        AddSubview(_strip);
        AddSubview(_buttons);
        _stripWidth = _strip.WidthAnchor.ConstraintEqualTo(MarkBar.Width);
        NSLayoutConstraint.ActivateConstraints(
        [
            scroll.LeadingAnchor.ConstraintEqualTo(LeadingAnchor), scroll.TopAnchor.ConstraintEqualTo(TopAnchor), scroll.BottomAnchor.ConstraintEqualTo(BottomAnchor),
            scroll.TrailingAnchor.ConstraintEqualTo(_strip.LeadingAnchor),
            _strip.TrailingAnchor.ConstraintEqualTo(TrailingAnchor), _strip.TopAnchor.ConstraintEqualTo(TopAnchor), _strip.BottomAnchor.ConstraintEqualTo(BottomAnchor), _stripWidth,
        ]);
        list.Rows.Table.Moved = Point;
        list.Rows.Table.ActionsFor = ActionsFor;
        list.Rows.Redrawn += line =>
        {
            if (line == _on)
            {
                HideButtons();
            }
        };
        _observers =
        [
            Notifications.ObserveBoundsChanged(scroll.ContentView, (_, _) => HideButtons()),
            Notifications.ObserveFrameChanged(list.Rows.Table, (_, _) =>
            {
                HideButtons();
                _strip.NeedsDisplay = true;
            }),
        ];
    }

    /// <summary>Rows are counted from the top.</summary>
    public override bool IsFlipped => true;

    /// <summary>The conversation in the list is another one now, or none.</summary>
    public void Show(Conversation? shown)
    {
        HideButtons();
        _shown?.PropertyChanged -= OnChanged;
        _shown = shown;
        _shown?.PropertyChanged += OnChanged;
        _marks.Show(shown);
        ShowPicture();
    }

    public void UsePreferences(Preferences p)
    {
        HideButtons();
        _marks.IsOn = p.ShowsScrollMarks;
        _stripWidth.Constant = p.ShowsScrollMarks ? MarkBar.Width : 0;
        (_behind.Color, _strip.NeedsDisplay) = (_look().Colors.Back, true);
        ShowPicture();
        ShowBehind();
    }

    /// <summary>Lets go of everything that it listens to.</summary>
    public void Close()
    {
        Show(null);
        _list.Rows.Table.ActionsFor = null;
        _marks.Dispose();
        NSNotificationCenter.DefaultCenter.RemoveObservers(_observers);
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Conversation.BackgroundPicture))
        {
            ShowPicture();
        }
        else if (e.PropertyName == nameof(Conversation.Found))
        {
            _list.Rows.Refresh();
        }
    }

    // ---- The picture behind the messages.

    private void ShowPicture()
    {
        var look = _look();
        _backdrop.Show(_shown?.BackgroundPicture ?? "", look.Preferences, look.Colors);
    }

    private void Put(CGImage? picture)
    {
        _behind.Image = picture is null ? null : Moving.Shown(picture);
        ShowBehind();
    }

    /// <summary>The list covers what is behind it, unless there is a picture.</summary>
    private void ShowBehind()
    {
        var (table, scroll, isPictured) = (_list.Rows.Table, _list.Rows.Scroll, _behind.Image is not null);
        table.BackgroundColor = isPictured ? NSColor.Clear : _look().Colors.Back.ToColor();
        scroll.DrawsBackground = !isPictured;
        if (table.IsPictured != isPictured)
        {
            table.IsPictured = isPictured;
            table.NeedsDisplay = true;
            table.EnumerateAvailableRowViews(static (row, _) => row.NeedsDisplay = true);
        }
    }

    // ---- The marks beside the scroll bar.

    /// <summary>There is more than fits, and so something to scroll.</summary>
    private bool HasBar => _list.Rows.Table.Frame.Height > _list.Rows.Scroll.ContentView.Bounds.Height + 1;

    private void DrawMarks(NFloat height)
    {
        if (!HasBar)
        {
            return;
        }

        var look = _look();
        foreach (var (kind, y) in _marks.Drawn(0, height))
        {
            MarkBar.ColorOf(kind, look.Preferences, look.Colors).ToColor().SetFill();
            var up = (NFloat)y;
            switch (kind)
            {
                case ScrollMarkKind.Unread:
                    NSGraphics.RectFill(new CGRect(0, up - 1, MarkBar.Width, 2));
                    break;
                case ScrollMarkKind.Mention:
                    using (var dot = NSBezierPath.FromOvalInRect(new CGRect(5.5, up - 2.5, 5, 5)))
                    {
                        dot.Fill();
                    }

                    break;
                case ScrollMarkKind.Bookmark:
                    using (var ribbon = new NSBezierPath())
                    {
                        foreach (var (i, (x, down)) in MarkBar.Ribbon.Index())
                        {
                            var point = new CGPoint(x, y + down);
                            if (i == 0)
                            {
                                ribbon.MoveTo(point);
                            }
                            else
                            {
                                ribbon.LineTo(point);
                            }
                        }

                        ribbon.ClosePath();
                        ribbon.Fill();
                    }

                    break;
                default:
                    NSGraphics.RectFill(new CGRect(0, up - 1.5f, 4, 3));
                    break;
            }
        }
    }

    private string? TipAt(NFloat y, NFloat height) => HasBar ? MarkBar.TipOf(_marks.At(y, 0, height)) : null;

    // ---- The buttons on the message under the mouse.

    /// <summary>The mouse is at a place in the list, or not in it any more. True when that is on a button.</summary>
    private bool Point(CGPoint? point)
    {
        var table = _list.Rows.Table;
        if (point is not { } at)
        {
            HideButtons();
            return false;
        }

        if (!_buttons.Hidden && _buttons.Bounds.Contains(_buttons.ConvertPointFromView(at, table)))
        {
            _buttons.Point(_buttons.ConvertPointFromView(at, table));
            return true;
        }

        _buttons.Point(null);
        var look = _look();
        if (!look.Preferences.HasMessageButtons || _shown is not { } shown || _list.Rows.At(at) is not var (line, cell, place) || cell is null)
        {
            HideButtons();
            return false;
        }

        if (line == _on)
        {
            return false;
        }

        RowPart Here(CGRect area, NSView from) => ConvertRectFromView(area, from) is var its ? new(its.X, its.Y, its.Width, its.Height) : default;
        if (ButtonPlaces.Find(MessageButtons.For(shown, line), Here(place, table), [.. cell.Words().Select(w => Here(w, cell))]) is not var (all, size, x, y))
        {
            HideButtons();
            return false;
        }

        _on = line;
        _buttons.Show(all, size, look.Colors);
        _buttons.Frame = new CGRect(x, y, all.Count * size, size);
        _buttons.Hidden = false;
        return false;
    }

    private void HideButtons()
    {
        _on = null;
        _buttons.Hidden = true;
        _buttons.Point(null);
    }

    private NSAccessibilityCustomAction[]? ActionsFor(RowCell cell, int row)
    {
        if (_shown is not { } shown || row >= _list.Rows.Items.Count)
        {
            return null;
        }

        var line = _list.Rows.Items[row];
        return [.. MessageButtons.For(shown, line).Select(button => new NSAccessibilityCustomAction(MessageButtons.NameOf(button), () =>
        {
            if (_shown != shown || _list.Rows.Table.RowForView(cell) != row || row >= _list.Rows.Items.Count || _list.Rows.Items[row] != line)
            {
                return false;
            }

            _list.Rows.Select(line);
            Press(button, line, ConvertPointFromView(CGPoint.Empty, cell));
            return true;
        }))];
    }

    private void Press(MessageButton button, CGPoint point)
    {
        if (_on is not { } line)
        {
            return;
        }

        Press(button, line, ConvertPointFromView(point, _buttons));
    }

    private void Press(MessageButton button, ChatLine line, CGPoint there)
    {
        HideButtons();
        if (button == MessageButton.More && !_list.Rows.AllSelected.Contains(line))
        {
            // The same as a right click on the message, which its menu is about.
            _list.Rows.Select(line);
        }

        // Something that asks a question waits until the click is over.
        var shown = _shown;
        Views.Later(() =>
        {
            if (shown is { IsClosed: false } && shown == _shown && _list.Rows.Items.Contains(line) && MessageButtons.For(shown, line).Contains(button))
            {
                _use(() => Menus.Of(_actions().Press(button, line))?.PopUpMenu(null, there, this));
            }
        });
    }

    /// <summary>What is behind the messages: a color, or a picture that fills it all.</summary>
    private sealed class BehindView : NSView
    {
        public BehindView() => AccessibilityElement = false;

        public Rgb Color { get; set; } = WindowColors.Light.Back;

        public NSImage? Image
        {
            get;
            set
            {
                field = value;
                NeedsDisplay = true;
            }
        }

        public override NSView? HitTest(CGPoint aPoint) => null;

        public override void DrawRect(CGRect dirtyRect)
        {
            Color.ToColor().SetFill();
            NSGraphics.RectFill(Bounds);
            var size = Image?.Size ?? CGSize.Empty;
            if (Image is not { } image || size.Width <= 0 || size.Height <= 0 || Bounds.Width <= 0 || Bounds.Height <= 0)
            {
                return;
            }

            // As much from the middle of it as has the shape of the list.
            var scale = NFloat.Max(Bounds.Width / size.Width, Bounds.Height / size.Height);
            var (width, height) = (Bounds.Width / scale, Bounds.Height / scale);
            image.Draw(Bounds, new CGRect((size.Width - width) / 2, (size.Height - height) / 2, width, height), NSCompositingOperation.SourceOver, 1);
        }
    }

    /// <summary>
    /// The marks beside the scroll bar. The commands for bookmarks, mentions and the first unread
    /// message reach those lines too, so the marks themselves stay out of the accessibility tree.
    /// </summary>
    private sealed class MarkStrip : NSView
    {
        private readonly MessagePane _pane;
        private ChatLine? _down;

        public MarkStrip(MessagePane pane)
        {
            _pane = pane;
            TranslatesAutoresizingMaskIntoConstraints = false;
            AccessibilityElement = false;
            ClipsToBounds = true;
            AddTrackingArea(new NSTrackingArea(CGRect.Empty, NSTrackingAreaOptions.MouseMoved | NSTrackingAreaOptions.MouseEnteredAndExited | NSTrackingAreaOptions.ActiveInKeyWindow | NSTrackingAreaOptions.InVisibleRect, this, null));
        }

        public override bool IsFlipped => true;

        public override void DrawRect(CGRect dirtyRect) => _pane.DrawMarks(Bounds.Height);

        public override void MouseMoved(NSEvent theEvent)
        {
            var tip = _pane.TipAt(ConvertPointFromView(theEvent.LocationInWindow, null).Y, Bounds.Height);
            (tip is null ? NSCursor.ArrowCursor : NSCursor.PointingHandCursor).Set();
            if (ToolTip != tip)
            {
                ToolTip = tip;
                AccessibilityHelp = "";
            }
        }

        public override void MouseExited(NSEvent theEvent) => NSCursor.ArrowCursor.Set();

        private ChatLine? At(NSEvent theEvent)
        {
            var point = ConvertPointFromView(theEvent.LocationInWindow, null);
            return _pane.HasBar && Bounds.Contains(point) ? _pane._marks.ToGoTo(point.Y, 0, Bounds.Height) : null;
        }

        public override void MouseDown(NSEvent theEvent) => _down = At(theEvent);

        public override void MouseUp(NSEvent theEvent)
        {
            var line = _down;
            _down = null;
            if (line is not null && line == At(theEvent))
            {
                _pane._list.GoTo(line, focuses: true);
            }
        }
    }

    /// <summary>The buttons, which are drawn and no controls, so that nothing but the mouse comes to them.</summary>
    private sealed class ButtonStrip : NSView
    {
        private IReadOnlyList<MessageButton> _all = [];
        private WindowColors _colors = WindowColors.Light;
        private NFloat _size = 1;
        private int _at = -1;
        private int _down = -1;

        public ButtonStrip()
        {
            AccessibilityElement = false;
            Hidden = true;
        }

        public required Action<MessageButton, CGPoint> Pressed { get; init; }

        /// <summary>Gets the wheel, which is for the messages also with the mouse here.</summary>
        public required Action<NSEvent> Passed { get; init; }

        public override bool IsFlipped => true;

        public void Show(IReadOnlyList<MessageButton> all, double size, WindowColors colors)
        {
            (_all, _size, _colors, _at, _down) = (all, (NFloat)size, colors, -1, -1);
            NeedsDisplay = true;
        }

        /// <summary>The mouse is at a place here, or elsewhere.</summary>
        public void Point(CGPoint? point)
        {
            var at = point is { } its ? IndexOf(its) : -1;
            if (at == _at)
            {
                return;
            }

            _at = at;
            ToolTip = at < 0 ? null : MessageButtons.NameOf(_all[at]);
            AccessibilityHelp = "";
            if (at >= 0)
            {
                NSCursor.PointingHandCursor.Set();
            }

            NeedsDisplay = true;
        }

        private int IndexOf(CGPoint point) => Bounds.Contains(point) && (int)(point.X / _size) is var at && at < _all.Count ? at : -1;

        private CGPoint PlaceOf(NSEvent theEvent) => ConvertPointFromView(theEvent.LocationInWindow, null);

        public override void DrawRect(CGRect dirtyRect)
        {
            _colors.Back.ToColor().SetFill();
            NSGraphics.RectFill(Bounds);
            foreach (var (i, button) in _all.Index())
            {
                var place = new CGRect(i * _size, 0, _size, _size);
                if (i == _at)
                {
                    _colors.Selected.ToColor().SetFill();
                    NSGraphics.RectFill(place);
                }

                var room = NFloat.Round(_size * 0.19f);
                Pictures.OfIcon(ButtonPlaces.IconOf(button), _colors.Text)?.Draw(place.Inset(room, room), CGRect.Empty, NSCompositingOperation.SourceOver, 1, true, null);
            }

            _colors.Line.ToColor().SetFill();
            NSGraphics.FrameRect(Bounds);
        }

        public override void MouseDown(NSEvent theEvent) => _down = IndexOf(PlaceOf(theEvent));

        public override void MouseUp(NSEvent theEvent)
        {
            var (point, down) = (PlaceOf(theEvent), _down);
            _down = -1;
            if (down >= 0 && IndexOf(point) == down)
            {
                Pressed(_all[down], point);
            }
        }

        public override void RightMouseDown(NSEvent theEvent) => Pressed(MessageButton.More, PlaceOf(theEvent));

        public override void ScrollWheel(NSEvent theEvent) => Passed(theEvent);
    }
}
