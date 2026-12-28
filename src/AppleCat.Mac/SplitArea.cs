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

/// <summary>
/// The panes of a window, beside each other or below each other, with something between them to move
/// with the mouse or the arrow keys. Where the window is too narrow for them, as with large text, they
/// are below each other after all, and where it is too low too, only the one that the user is at is seen.
/// </summary>
internal sealed class SplitArea : NSView
{
    /// <summary>Less than this, nobody can make one with the mouse.</summary>
    private const int Least = 60;

    private readonly ChatApp _app;
    private readonly Action<string> _say;
    private readonly List<SplitSizer> _sizers = [];
    private IReadOnlyList<ChatPane> _panes = [];
    private ChatPane? _here;
    private bool _isBelow;
    private bool _isAlone;
    private bool _isLayWaiting;

    /// <summary>What each has while the mouse moves what is between them, and what each had before.</summary>
    private double[]? _dragged;
    private double[] _before = [];

    public SplitArea(ChatApp app, Action<string> say)
    {
        (_app, _say) = (app, say);
        TranslatesAutoresizingMaskIntoConstraints = false;
    }

    /// <summary>The first is at the top.</summary>
    public override bool IsFlipped => true;

    /// <summary>The panes that there is room for, in their order.</summary>
    public IEnumerable<ChatPane> Seen => _panes.Where(p => !p.View.Hidden);

    /// <summary>Shows these panes, in this order. Those that stay keep the keyboard.</summary>
    public void Show(IReadOnlyList<ChatPane> panes, ChatPane here)
    {
        foreach (var gone in _panes.Except(panes))
        {
            gone.View.RemoveFromSuperview();
        }

        foreach (var added in panes.Except(_panes))
        {
            AddSubview(added.View);
        }

        while (_sizers.Count > panes.Count - 1)
        {
            _sizers[^1].RemoveFromSuperview();
            _sizers.RemoveAt(_sizers.Count - 1);
        }

        while (_sizers.Count < panes.Count - 1)
        {
            var at = _sizers.Count;
            var sizer = new SplitSizer();
            sizer.Stepped += by =>
            {
                _say(SplitLook.Step(_app.Splits, at, by));
                NeedsLayout = true;
                NameSizers();
            };
            sizer.DragBegan += () => (_dragged, _before) = ([.. SizesNow()], [.. SizesNow()]);
            sizer.Dragged += by => Drag(at, by);
            sizer.DragEnded += Keep;
            _sizers.Add(sizer);
            AddSubview(sizer);
        }

        (_panes, _here) = (panes, here);

        // VoiceOver goes through them as they are on the screen, also once they were swapped.
        List<NSView> order = [.. panes.SelectMany((pane, index) => index == 0 ? [pane.View] : new[] { _sizers[index - 1], pane.View })];
        SortSubviews((a, b) => (NSComparisonResult)Math.Sign(order.IndexOf(a!).CompareTo(order.IndexOf(b!))));
        Lay();
        NameSizers();
    }

    /// <summary>Looks again whether they fit, as after the zoom changed.</summary>
    public void Lay()
    {
        (_isBelow, _isAlone) = Fit();
        foreach (var pane in _panes)
        {
            pane.View.Hidden = _isAlone && pane != _here;
        }

        foreach (var sizer in _sizers)
        {
            sizer.Hidden = _isAlone;
            sizer.Turn(_isBelow);
        }

        NeedsLayout = true;
    }

    public override void SetFrameSize(CGSize newSize)
    {
        base.SetFrameSize(newSize);
        NeedsLayout = true;
    }

    public override void Layout()
    {
        base.Layout();
        if (_panes.Count > 1 && Fit() != (_isBelow, _isAlone) && !_isLayWaiting)
        {
            // What is shown can't change while AppKit gives everything its place.
            _isLayWaiting = true;
            Views.Later(() =>
            {
                _isLayWaiting = false;
                Lay();
            });
        }

        var (width, height) = (Bounds.Width, Bounds.Height);
        if (_isAlone || _panes.Count < 2)
        {
            if (Seen.FirstOrDefault() is { } only)
            {
                only.View.Frame = Bounds;
            }

            return;
        }

        var room = Math.Max(0, (int)(_isBelow ? height : width) - (SplitLook.Between * _sizers.Count));
        var shares = _dragged is { } now && now.Length == _panes.Count ? now : [.. _panes.Select(p => p.Split?.Share ?? 1)];
        var at = 0;
        foreach (var (index, size) in SplitLook.Divide(shares, room, [.. _panes.Select(_ => Least)]).Index())
        {
            if (index > 0)
            {
                Put(_sizers[index - 1], SplitLook.Between);
            }

            Put(_panes[index].View, size);
        }

        // Tab goes through them as they are on the screen now.
        Window?.RecalculateKeyViewLoop();

        void Put(NSView part, int size)
        {
            part.Frame = _isBelow ? new(0, at, width, size) : new(at, 0, size, height);
            at += size;
        }
    }

    private (bool IsBelow, bool IsAlone) Fit() => SplitLook.Fit(_panes.Count, _app.Splits.IsBelow, Bounds.Width, Bounds.Height, _app.Preferences.TextScale);

    /// <summary>What each is about, and how large the one before it is.</summary>
    private void NameSizers()
    {
        foreach (var (index, sizer) in _sizers.Index())
        {
            sizer.Say(_panes[index].Split?.Shown?.Title ?? "", _app.Splits.PercentOf(_app.Splits.All[index]));
        }
    }

    // ---- The mouse.

    private IEnumerable<double> SizesNow() => _panes.Select(p => (double)(_isBelow ? p.View.Frame.Height : p.View.Frame.Width));

    /// <summary>The mouse is so far now from where it took hold.</summary>
    private void Drag(int at, CGPoint by)
    {
        if (_dragged is not { } sizes || sizes.Length != _panes.Count)
        {
            return;
        }

        var both = sizes[at] + sizes[at + 1];
        sizes[at] = SplitLook.Dragged((sizes[at], sizes[at + 1]), _before[at] + (_isBelow ? by.Y : by.X), (Least, Least), _isBelow, _app.Preferences.TextScale);
        sizes[at + 1] = both - sizes[at];
        NeedsLayout = true;
        LayoutSubtreeIfNeeded();
    }

    private void Keep()
    {
        if (_dragged is { } shares && shares.Length == _app.Splits.All.Count)
        {
            _app.Splits.Resize(shares);
        }

        _dragged = null;
        NeedsLayout = true;
        NameSizers();
    }
}

/// <summary>What is between two panes. Up and Left make the first one smaller, and Down and Right make it larger.</summary>
internal sealed class SplitSizer : NSView
{
    private bool _isBelow;

    public SplitSizer()
    {
        AccessibilityElement = true;
        AccessibilityRole = NSAccessibilityRoles.SplitterRole;
    }

    /// <summary>The arrow keys want it so many steps on.</summary>
    public event Action<int>? Stepped;

    public event Action? DragBegan;

    /// <summary>The mouse is so far from where it took hold.</summary>
    public event Action<CGPoint>? Dragged;

    public event Action? DragEnded;

    public override bool IsFlipped => true;

    /// <summary>Tab comes to it when the user has the system take it to everything, as it is with buttons.</summary>
    public override bool CanBecomeKeyView => base.CanBecomeKeyView && NSApplication.SharedApplication.FullKeyboardAccessEnabled;

    private bool HasFocus => Window is { IsKeyWindow: true } window && window.FirstResponder == this;

    /// <summary>Tells VoiceOver about it.</summary>
    public void Say(string title, int percent)
    {
        this.Name("Size of " + title);
        using var value = new NSString($"{percent}%");
        AccessibilityValue = value;
    }

    public void Turn(bool isBelow)
    {
        _isBelow = isBelow;
        AccessibilityOrientation = isBelow ? NSAccessibilityOrientation.Horizontal : NSAccessibilityOrientation.Vertical;
        NeedsDisplay = true;
        Window?.InvalidateCursorRectsForView(this);
    }

    public override bool AcceptsFirstResponder() => true;

    public override bool BecomeFirstResponder()
    {
        NeedsDisplay = true;
        return base.BecomeFirstResponder();
    }

    public override bool ResignFirstResponder()
    {
        NeedsDisplay = true;
        return base.ResignFirstResponder();
    }

    public override void ResetCursorRects() => AddCursorRect(Bounds, _isBelow ? NSCursor.ResizeUpDownCursor : NSCursor.ResizeLeftRightCursor);

    /// <summary>One line in the middle, or all of it while it has the keyboard.</summary>
    public override void DrawRect(CGRect dirtyRect)
    {
        if (HasFocus)
        {
            (Theme.IsPainted ? Theme.Colors.Text.ToColor() : NSColor.Label).SetFill();
            NSGraphics.RectFill(Bounds);
            return;
        }

        (Theme.IsPainted ? Theme.Colors.Line.ToColor() : NSColor.Separator).SetFill();
        var middle = SplitLook.Between / 2;
        NSGraphics.RectFill(_isBelow ? new CGRect(0, middle, Bounds.Width, 1) : new CGRect(middle, 0, 1, Bounds.Height));
    }

    public override void KeyDown(NSEvent theEvent)
    {
        switch (KeyNames.From(theEvent)?.ToString())
        {
            case "Left" or "Up":
                Stepped?.Invoke(-1);
                break;
            case "Right" or "Down":
                Stepped?.Invoke(1);
                break;
            case "Tab":
                Window?.SelectNextKeyView(this);
                break;
            case "Shift+Tab":
                Window?.SelectPreviousKeyView(this);
                break;
            default:
                base.KeyDown(theEvent);
                break;
        }
    }

    public override bool AccessibilityPerformIncrement()
    {
        Stepped?.Invoke(1);
        return true;
    }

    public override bool AccessibilityPerformDecrement()
    {
        Stepped?.Invoke(-1);
        return true;
    }

    /// <summary>A click only drags it. The keyboard stays where it is.</summary>
    public override void MouseDown(NSEvent theEvent)
    {
        if (Superview is not { } area || Window is not { } window)
        {
            return;
        }

        var from = area.ConvertPointFromView(theEvent.LocationInWindow, null);
        DragBegan?.Invoke();
        while (window.NextEventMatchingMask(NSEventMask.LeftMouseDragged | NSEventMask.LeftMouseUp) is { Type: NSEventType.LeftMouseDragged } moved)
        {
            var now = area.ConvertPointFromView(moved.LocationInWindow, null);
            Dragged?.Invoke(new(now.X - from.X, now.Y - from.Y));
        }

        DragEnded?.Invoke();
    }
}
