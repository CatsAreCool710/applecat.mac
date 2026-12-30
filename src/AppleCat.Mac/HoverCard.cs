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

namespace AppleCat.Mac;

/// <summary>
/// Something more about what the mouse points at, in front of the window. It never has the keyboard, and
/// VoiceOver doesn't come across it.
/// </summary>
internal static class HoverCard
{
    private const int Widest = 380;

    private sealed record Target(NSView View, object About);

    private static Target? _waiting;
    private static Target? _shown;
    private static NSPanel? _card;
    private static NSTimer? _start;
    private static NSTimer? _end;
    private static CardPointer? _pointer;

    /// <summary>One card for both links and nicks. Wait before looking up a new one, even on the way to this one.</summary>
    public static bool Point<T>(NSView view, T? at, CGRect place, Func<T, Task<NSView?>> make) where T : struct
    {
        if (at is not { } what)
        {
            Leave(view, typeof(T));
            return false;
        }

        if (_shown is { } shown && shown.View == view && shown.About.Equals(what))
        {
            StopWaiting();
            _pointer?.Source(true);
            return true;
        }

        if (_waiting is not { } old || old.View != view || !old.About.Equals(what))
        {
            _pointer?.Source(false);
            StopWaiting();
            _waiting = new Target(view, what);
            var wanted = _waiting;
            _start = NSTimer.CreateScheduledTimer(0.7, timer => _ = ShowAsync(wanted, place, () => make(what)));
        }

        return false;
    }

    public static void Leave(NSView view, Type? kind = null)
    {
        if (_waiting is { } waiting && waiting.View == view && (kind is null || waiting.About.GetType() == kind))
        {
            StopWaiting();
        }

        if (_shown is { } shown && shown.View == view && (kind is null || shown.About.GetType() == kind))
        {
            _pointer?.Source(false);
        }
    }

    private static void StopWaiting()
    {
        _start?.Invalidate();
        (_start, _waiting) = (null, null);
    }

    private static async Task ShowAsync(Target wanted, CGRect place, Func<Task<NSView?>> make)
    {
        var view = wanted.View;
        if (ReferenceEquals(wanted, _waiting) && view.Window is { IsKeyWindow: true, AttachedSheet: null }
            && await make() is { } inside && ReferenceEquals(wanted, _waiting)
            && view.Window is { IsKeyWindow: true, AttachedSheet: null } window)
        {
            Hide();
            _shown = wanted;
            _pointer = new CardPointer(Close)
            {
                Later = (time, run) =>
                {
                    _end?.Invalidate();
                    _end = NSTimer.CreateScheduledTimer(time, _ => run());
                },
            };
            _pointer.Source(true);
            view.ToolTip = null;
            _card = Show(view, window, place, inside);
        }
    }

    /// <param name="place">What it is about, in the view. It isn't covered.</param>
    private static NSPanel Show(NSView view, NSWindow window, CGRect place, NSView inside)
    {
        var content = new CardView();
        content.Fill(inside, 10);
        var size = content.FittingSize;
        var about = window.ConvertRectToScreen(view.ConvertRectToView(place, null));
        var room = (window.Screen ?? NSScreen.MainScreen).VisibleFrame;
        var left = NFloat.Clamp(about.X, room.X, NFloat.Max(room.X, room.GetMaxX() - size.Width));

        // Below it, or above it where there is no room.
        var bottom = about.Y - 4 - size.Height;
        var card = new NSPanel(new CGRect(left, bottom >= room.Y ? bottom : about.GetMaxY() + 4, size.Width, size.Height),
            NSWindowStyle.Borderless | NSWindowStyle.NonactivatingPanel, NSBackingStore.Buffered, false)
        {
            ContentView = content,
            IgnoresMouseEvents = false,
            HasShadow = true,
            AccessibilityElement = false,
            AccessibilityHidden = true,
        };
        card.ReleaseWhenClosed(false);
        window.AddChildWindow(card, NSWindowOrderingMode.Above);
        return card;
    }

    public static bool Hide(NSWindow? window = null)
    {
        if (window is null || _waiting?.View.Window == window)
        {
            StopWaiting();
        }

        if (_card is null || (window is not null && _card.ParentWindow != window))
        {
            return false;
        }

        Close();
        return true;
    }

    private static void Close()
    {
        var card = _card;
        _end?.Invalidate();
        (_card, _shown, _pointer, _end) = (null, null, null, null);
        card?.ParentWindow?.RemoveChildWindow(card);
        card?.OrderOut(null);
    }

    public static NSTextField Text(string text)
    {
        var label = Views.Label(text);
        (label.Selectable, label.TextColor, label.PreferredMaxLayoutWidth) = (false, Theme.Colors.Text.ToColor(), Widest);
        label.WidthAnchor.ConstraintLessThanOrEqualTo(Widest).Active = true;
        return label;
    }

    /// <summary>What the text is on, with a line around it.</summary>
    private sealed class CardView : NSView
    {
        public CardView() => AddTrackingArea(new NSTrackingArea(CGRect.Empty,
            NSTrackingAreaOptions.MouseEnteredAndExited | NSTrackingAreaOptions.ActiveAlways | NSTrackingAreaOptions.InVisibleRect, this, null));

        public override void MouseEntered(NSEvent theEvent)
        {
            if (_card?.ContentView == this)
            {
                _pointer?.Card(true);
            }
        }

        public override void MouseExited(NSEvent theEvent)
        {
            if (_card?.ContentView == this)
            {
                _pointer?.Card(false);
            }
        }

        public override void DrawRect(CGRect dirtyRect)
        {
            Theme.Colors.Back.ToColor().SetFill();
            NSGraphics.RectFill(Bounds);
            Theme.Colors.Line.ToColor().SetFill();
            NSGraphics.FrameRect(Bounds);
        }
    }
}
