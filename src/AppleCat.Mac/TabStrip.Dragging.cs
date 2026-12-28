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

namespace AppleCat.Mac;

/// <summary>Tabs that are dragged to another place. Where they can go is up to the window.</summary>
internal sealed partial class TabStrip
{
    /// <summary>So far the mouse can move without it being more than a click.</summary>
    private const int Slack = 5;

    private Func<Conversation, Conversation, bool, (Conversation Beside, bool IsAfter)?>? _place;
    private Action<Conversation, Conversation, bool>? _drop;
    private Carrier? _carrier;
    private Conversation? _dragged;

    /// <summary>Where the dragged one would land now.</summary>
    private (Conversation Beside, bool IsAfter)? _landing;

    /// <summary>Has the tabs dragged by the mouse.</summary>
    /// <param name="place">Where a tab lands that is held over another, on its second half or not: beside which one the line goes. Null where it can't.</param>
    /// <param name="drop">The same, once the button is let go.</param>
    public void LetDrag(Func<Conversation, Conversation, bool, (Conversation Beside, bool IsAfter)?> place, Action<Conversation, Conversation, bool> drop)
    {
        (_place, _drop, _carrier) = (place, drop, new Carrier(this));
        _scroll.Strip = this;
        _scroll.RegisterForDraggedTypes([Dropping.Row]);
    }

    /// <summary>What a place in the row of tabs means: over which one, and beside which one it lands.</summary>
    internal ((Conversation Beside, bool IsAfter) Place, Conversation Over, bool IsAfter)? Landing(Conversation dragged, NFloat x)
    {
        // Beside all of them, the nearest is meant.
        var over = _order.MinBy(c => _all[c].Frame is var its && x < its.X ? its.X - x : NFloat.Max(0, x - _all[c].Frame.GetMaxX()));
        if (over is null)
        {
            return null;
        }

        var isAfter = x > _all[over].Frame.GetMidX();
        return _place?.Invoke(dragged, over, isAfter) is { } place ? (place, over, isAfter) : null;
    }

    private void Show((Conversation Beside, bool IsAfter)? landing)
    {
        if (landing != _landing)
        {
            _landing = landing;
            foreach (var tab in _all.Values)
            {
                tab.NeedsDisplay = true;
            }
        }
    }

    private sealed partial class WheelView
    {
        /// <summary>Whose tabs are in it, once they can be dragged.</summary>
        public TabStrip? Strip { get; set; }

        public override NSDragOperation DraggingEntered(INSDraggingInfo sender) => DraggingUpdated(sender);

        /// <summary>This also comes while the mouse stays where it is, so holding it near an end goes on scrolling.</summary>
        public override NSDragOperation DraggingUpdated(INSDraggingInfo sender)
        {
            var x = ConvertPointFromView(sender.DraggingLocation, null).X;
            const int Edge = 24;
            var by = x < Edge ? -8 : x > Bounds.Width - Edge ? 8 : 0;
            if (by != 0 && DocumentView is NSView tabs)
            {
                var most = NFloat.Max(0, tabs.Frame.Width - ContentView.Bounds.Width);
                ContentView.ScrollToPoint(new CGPoint(NFloat.Clamp(ContentView.Bounds.X + by, 0, most), 0));
                ReflectScrolledClipView(ContentView);
            }

            var landing = LandingOf(sender);
            Strip?.Show(landing?.Place);
            return landing is null ? NSDragOperation.None : NSDragOperation.Move;
        }

        public override void DraggingExited(INSDraggingInfo? sender) => Strip?.Show(null);

        public override bool PerformDragOperation(INSDraggingInfo sender)
        {
            if (Strip is not { _dragged: { } dragged, _drop: { } drop } || LandingOf(sender) is not var (_, over, isAfter))
            {
                return false;
            }

            // The tabs change, and AppKit isn't done with these.
            Views.Later(() => drop(dragged, over, isAfter));
            return true;
        }

        private ((Conversation Beside, bool IsAfter) Place, Conversation Over, bool IsAfter)? LandingOf(INSDraggingInfo sender) =>
            Strip is { _dragged: { } dragged } strip ? strip.Landing(dragged, strip._row.ConvertPointFromView(sender.DraggingLocation, null).X) : null;
    }

    /// <summary>What AppKit asks while a tab is dragged. It can only go to another place among the tabs.</summary>
    private sealed class Carrier(TabStrip strip) : NSDraggingSource
    {
        [Export("draggingSession:sourceOperationMaskForDraggingContext:")]
        public NSDragOperation MaskFor(NSDraggingSession session, NSDraggingContext context) => context == NSDraggingContext.WithinApplication && strip._dragged is not null ? NSDragOperation.Move : NSDragOperation.None;

        [Export("draggingSession:endedAtPoint:operation:")]
        public void Ended(NSDraggingSession session, CGPoint point, NSDragOperation operation)
        {
            strip._dragged = null;
            strip.Show(null);
        }
    }

    internal sealed partial class TabButton
    {
        /// <summary>A button would keep the mouse until it is let go. So this waits first whether it moves.</summary>
        public override void MouseDown(NSEvent theEvent)
        {
            if (_strip._carrier is not { } carrier || Window is not { } window)
            {
                base.MouseDown(theEvent);
                return;
            }

            const NSEventMask Next = NSEventMask.LeftMouseDragged | NSEventMask.LeftMouseUp;
            Highlight(true);
            while (window.NextEventMatchingMask(Next) is { } next)
            {
                if (next.Type == NSEventType.LeftMouseUp)
                {
                    Highlight(false);
                    window.PostEvent(next, atStart: true);
                    base.MouseDown(theEvent);
                    return;
                }

                var (from, to) = (theEvent.LocationInWindow, next.LocationInWindow);
                if (NFloat.Abs(to.X - from.X) > Slack || NFloat.Abs(to.Y - from.Y) > Slack)
                {
                    Highlight(false);
                    _strip._dragged = Conversation;
                    using var row = Dropping.NewRow();
                    using var item = new NSDraggingItem(row);
                    item.SetDraggingFrame(Bounds, Picture());
                    BeginDraggingSession([item], theEvent, carrier);
                    return;
                }
            }
        }

        /// <summary>The tab as it is now, to go along with the mouse.</summary>
        private NSImage Picture()
        {
            var picture = new NSImage(Bounds.Size);
            if (BitmapImageRepForCachingDisplayInRect(Bounds) is { } drawn)
            {
                CacheDisplay(Bounds, drawn);
                picture.AddRepresentation(drawn);
            }

            return picture;
        }

        /// <summary>The line where a dragged tab would land, before or after this one. It is only seen.</summary>
        private void DrawLanding()
        {
            if (_strip._landing is var (beside, isAfter) && beside == Conversation)
            {
                (Theme.IsPainted ? Theme.Colors.Text.ToColor() : NSColor.Label).SetFill();
                NSGraphics.RectFill(new CGRect(isAfter ? Bounds.Width - 3 : 0, 0, 3, Bounds.Height));
            }
        }
    }
}
