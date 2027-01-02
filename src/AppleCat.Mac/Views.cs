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

using System.Runtime.CompilerServices;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>Controls with what they always need here.</summary>
internal static class Views
{
    /// <summary>How much something wants its size that gives in where there is too little room for everything.</summary>
    public const float Bends = 900;

    /// <summary>The windows that are open. Without this, those that nothing else knows would be collected.</summary>
    private static readonly HashSet<NSWindow> Open = [];

    private static readonly ConditionalWeakTable<NSView, NSTrackingArea> Tracking = [];

    /// <summary>Only these areas belong to us. Other ones can be AppKit's.</summary>
    public static void Track(NSView view, bool moves)
    {
        if (Tracking.TryGetValue(view, out _))
        {
            return;
        }

        var when = NSTrackingAreaOptions.MouseEnteredAndExited | NSTrackingAreaOptions.ActiveInKeyWindow | NSTrackingAreaOptions.InVisibleRect;
        if (moves)
        {
            when |= NSTrackingAreaOptions.MouseMoved;
        }

        var area = new NSTrackingArea(CGRect.Empty, when, view, null);
        Tracking.Add(view, area);
        view.AddTrackingArea(area);
    }

    public static NSTextField Label(string text, bool wraps = true)
    {
        var label = wraps ? NSTextField.CreateWrappingLabel(text) : NSTextField.CreateLabel(text);
        label.TranslatesAutoresizingMaskIntoConstraints = false;
        label.Font = Theme.Control;
        if (!wraps)
        {
            label.LineBreakMode = NSLineBreakMode.TruncatingTail;
            label.SetContentCompressionResistancePriority(1, NSLayoutConstraintOrientation.Horizontal);
        }

        return label;
    }

    /// <summary>What VoiceOver calls something.</summary>
    public static void Name(this NSView view, string name)
    {
        view.AccessibilityLabel = name;
        if (view is NSButton button)
        {
            // What VoiceOver finds is its cell.
            button.Cell.AccessibilityLabel = name;
        }
    }

    /// <summary>For a text that VoiceOver already says as part of something else.</summary>
    public static void HideFromVoiceOver(this NSTextField label)
    {
        // What VoiceOver finds is the cell, and the view is only what draws it.
        label.AccessibilityElement = false;
        label.Cell.AccessibilityElement = false;
    }

    /// <summary>
    /// Shows a text in a line of its own. Without one the line keeps its height, but VoiceOver doesn't
    /// come across it, as it would stop there and say nothing.
    /// </summary>
    public static void Tell(this NSTextField label, string text)
    {
        var isSaid = !string.IsNullOrWhiteSpace(text);
        text = isSaid ? text : " ";
        if (label.StringValue != text)
        {
            label.StringValue = text;
        }

        if (label.Cell.AccessibilityElement != isSaid)
        {
            label.Cell.AccessibilityElement = isSaid;
            (label.Window as OrderedWindow)?.OrderSoon();
        }
    }

    /// <summary>Shows or hides a part of a window, and has VoiceOver's order follow.</summary>
    /// <param name="window">The window. A stack takes out what is hidden, which then doesn't know its window.</param>
    public static void Show(this NSView part, bool isShown, NSWindow? window)
    {
        if (part.Hidden == isShown)
        {
            part.Hidden = !isShown;
            (window as OrderedWindow)?.OrderSoon();
        }
    }

    /// <summary>A title, which VoiceOver knows as one where the system can say so.</summary>
    public static NSTextField Heading(string text)
    {
        var label = Label(text);
        label.Font = Theme.Bold(Theme.Control);
        // The name of this role was added in macOS 26.
        label.AccessibilityRole = OperatingSystem.IsMacOSVersionAtLeast(26) ? NSAccessibilityRoles.HeadingRole : new NSString("AXHeading");

        return label;
    }

    /// <summary>Makes a box for text as high as its text, within limits.</summary>
    public static void Fit(NSTextView box, NSLayoutConstraint height, NFloat least, NFloat most)
    {
        if (box is { LayoutManager: { } layout, TextContainer: { } container })
        {
            layout.EnsureLayoutForTextContainer(container);
            height.Constant = NFloat.Clamp(layout.GetUsedRect(container).Height + (2 * box.TextContainerInset.Height) + 2, least, most);
        }
    }

    /// <summary>How high a line of a text box is.</summary>
    public static NFloat LineOf(NSTextView box) => box is { LayoutManager: { } layout, Font: { } font } ? NFloat.Max(1, layout.GetDefaultLineHeight(font)) : 16;

    /// <summary>How high a text box is for so many lines.</summary>
    public static NFloat HeightOf(NSTextView box, int lines) => (lines * LineOf(box)) + (2 * box.TextContainerInset.Height) + 2;

    /// <summary>Calls something once when a view has another width. Dispose it to stop.</summary>
    public static IDisposable OnWidth(NSView view, Action changed) => OnSize(view, static v => v.Frame.Width, changed);

    /// <summary>Calls something once when a view has another height. Dispose it to stop.</summary>
    public static IDisposable OnHeight(NSView view, Action changed) => OnSize(view, static v => v.Frame.Height, changed);

    private static NSObject OnSize(NSView view, Func<NSView, NFloat> size, Action changed)
    {
        var (known, isWaiting) = (size(view), false);
        view.PostsFrameChangedNotifications = true;
        return NSView.Notifications.ObserveFrameChanged(view, (_, _) =>
        {
            if (size(view) != known && !isWaiting)
            {
                isWaiting = true;
                Later(() =>
                {
                    (known, isWaiting) = (size(view), false);
                    changed();
                });
            }
        });
    }

    /// <summary>Finds the row that begins like what was typed, from this one on, or -1. The # of a channel needn't be typed.</summary>
    public static int FindTyped(string text, IReadOnlyList<string> names, nint from) => new FirstLetters().Find(text, names, (int)from - 1, Environment.TickCount64);

    public static NSButton Button(string label, Action run)
    {
        var button = NSButton.CreateButton(Field.Plain(label), run);
        (button.Font, button.ControlSize) = (Theme.Control, Theme.ButtonSize);
        return button;
    }

    public static NSStackView Stack(NSUserInterfaceLayoutOrientation orientation, NFloat space, params NSView[] views)
    {
        var stack = NSStackView.FromViews(views);
        stack.Orientation = orientation;
        stack.Spacing = space;
        stack.Alignment = orientation == NSUserInterfaceLayoutOrientation.Vertical ? NSLayoutAttribute.Leading : NSLayoutAttribute.CenterY;
        stack.TranslatesAutoresizingMaskIntoConstraints = false;
        return stack;
    }

    public static NSStackView Column(NFloat space, params NSView[] views) => Stack(NSUserInterfaceLayoutOrientation.Vertical, space, views);

    public static NSStackView Row(NFloat space, params NSView[] views) => Stack(NSUserInterfaceLayoutOrientation.Horizontal, space, views);

    /// <summary>Puts a view into a stack, as wide as the stack.</summary>
    public static void AddWide(this NSStackView stack, NSView view)
    {
        stack.AddArrangedSubview(view);
        var insets = stack.EdgeInsets;
        view.WidthAnchor.ConstraintEqualTo(stack.WidthAnchor, 1, -(insets.Left + insets.Right)).Active = true;
    }

    /// <summary>What a bar takes from the width of a list, or nothing where it lies over it.</summary>
    public static NFloat BarOf(NSScrollView scroll) => scroll.ScrollerStyle == NSScrollerStyle.Legacy ? NSScroller.GetScrollerWidth(NSControlSize.Regular, NSScrollerStyle.Legacy) : 0;

    /// <summary>With bars to scroll it by.</summary>
    public static NSScrollView Scrolled(NSView view, bool hasBorder = false)
    {
        var scroll = new EdgedView
        {
            HasVerticalScroller = true,
            AutohidesScrollers = true,
            BorderType = hasBorder ? NSBorderType.BezelBorder : NSBorderType.NoBorder,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        scroll.DocumentView = view;
        if (scroll.VerticalScroller is { } bar)
        {
            // With Keyboard navigation on, Tab would stop at the bar too, where there is nothing to do.
            bar.RefusesFirstResponder = true;
        }

        return scroll;
    }

    /// <summary>A scrolling view for a stack, which starts at the top and is as wide as there is room.</summary>
    public static NSScrollView ScrolledStack(NSStackView stack)
    {
        var scroll = Scrolled(stack);
        scroll.DrawsBackground = false;
        scroll.ContentView = new TopClipView { DrawsBackground = false };
        scroll.DocumentView = stack;
        NSLayoutConstraint.ActivateConstraints(
        [
            stack.LeadingAnchor.ConstraintEqualTo(scroll.ContentView.LeadingAnchor),
            stack.TopAnchor.ConstraintEqualTo(scroll.ContentView.TopAnchor),
            stack.WidthAnchor.ConstraintEqualTo(scroll.ContentView.WidthAnchor),
        ]);
        return scroll;
    }

    /// <summary>A box for text of several lines, in a view that scrolls.</summary>
    public static (NSTextView Text, NSScrollView Scroll) TextBox(string name, string text, bool isReadOnly, bool hasBorder = true, NSTextView? box = null)
    {
        var view = box ?? new NSTextView(new CGRect(0, 0, 300, 80));
        Prepare(view, name, text, isReadOnly);
        return (view, Scrolled(view, hasBorder));
    }

    /// <summary>Makes a view of the system a box for plain text, with a caret even when it is only to read.</summary>
    public static void Prepare(NSTextView view, string name, string text, bool isReadOnly)
    {
        (view.Value, view.Font, view.Selectable, view.RichText, view.AllowsUndo) = (text, Theme.Control, true, false, !isReadOnly);
        (view.HorizontallyResizable, view.VerticallyResizable, view.AutoresizingMask) = (false, true, NSViewResizingMask.WidthSizable);
        view.MaxSize = new CGSize(NFloat.MaxValue, NFloat.MaxValue);
        view.TextContainerInset = new CGSize(2, 4);

        // What is typed is sent as it is, commands and passwords among it.
        (view.AutomaticQuoteSubstitutionEnabled, view.AutomaticDashSubstitutionEnabled, view.AutomaticTextReplacementEnabled) = (false, false, false);
        (view.AutomaticSpellingCorrectionEnabled, view.SmartInsertDeleteEnabled) = (false, false);

        // A text view that can't be edited has no caret, and the arrows only scroll it. So this one
        // takes the keys, and refuses every change.
        view.Editable = true;
        if (isReadOnly)
        {
            // AppKit asks in this way when it can, and then never for a single range.
            view.ShouldChangeTextInRanges = static (_, _, _) => false;
        }

        view.Name(name);
        view.TextContainer!.WidthTracksTextView = true;
    }

    public static void Fill(this NSView outer, NSView inner, NFloat margin = default)
    {
        inner.TranslatesAutoresizingMaskIntoConstraints = false;
        outer.AddSubview(inner);
        NSLayoutConstraint.ActivateConstraints(
        [
            inner.LeadingAnchor.ConstraintEqualTo(outer.LeadingAnchor, margin),
            inner.TrailingAnchor.ConstraintEqualTo(outer.TrailingAnchor, -margin),
            inner.TopAnchor.ConstraintEqualTo(outer.TopAnchor, margin),
            inner.BottomAnchor.ConstraintEqualTo(outer.BottomAnchor, -margin),
        ]);
    }

    public static NSWindow Window(string title, NFloat width, NFloat height, bool isResizable = true)
    {
        var style = NSWindowStyle.Titled | NSWindowStyle.Closable | (isResizable ? NSWindowStyle.Resizable | NSWindowStyle.Miniaturizable : 0);
        var window = new OrderedWindow(new CGRect(0, 0, width, height), style)
        {
            Title = title,
            AutorecalculatesKeyViewLoop = true,
            TabbingMode = NSWindowTabbingMode.Disallowed,
        };
        window.ReleaseWhenClosed(false);
        return window;
    }

    /// <summary>Keeps a window for as long as it is open.</summary>
    public static void Keep(NSWindow window)
    {
        if (Open.Add(window))
        {
            window.WillClose += (_, _) =>
            {
                Open.Remove(window);
                // AppKit still has work to do with the window in WillClose.
                Later(() => LetGo(window));
            };
        }
    }

    private static void LetGo(NSWindow window)
    {
        window.MakeFirstResponder(null);
        window.WeakDelegate = null;
        if (window is OrderedWindow ordered)
        {
            ordered.Parts = null;
            ordered.Panes = null;
            ordered.OrderForVoiceOver();
        }

        if (window.ContentView is { } content)
        {
            window.ContentView = new NSView();
            LetGo(content);
        }
    }

    /// <summary>A closed window, a page off the screen, or a split that was taken out.</summary>
    public static void LetGo(NSView root)
    {
        var seen = new HashSet<NSView>();
        Visit(root);

        void Visit(NSView view)
        {
            if (!seen.Add(view))
            {
                return;
            }

            if (Tracking.Remove(view, out var area))
            {
                view.RemoveTrackingArea(area);
                area.Dispose();
            }

            // Only take apart what we put together. Leave the insides of AppKit's controls alone.
            switch (view)
            {
                case NSScrollView scroll:
                    if (scroll.DocumentView is { } document)
                    {
                        Visit(document);
                    }

                    break;
                case NSTabView tabs:
                    tabs.WeakDelegate = null;
                    foreach (var item in tabs.Items)
                    {
                        if (item.View is { } page)
                        {
                            Visit(page);
                        }
                    }

                    break;
                case NSStackView stack:
                    foreach (var part in stack.ArrangedSubviews.Concat(stack.DetachedViews).ToList())
                    {
                        Visit(part);
                    }

                    break;
                case KeyTable rows:
                    rows.LetGo();
                    break;
                case NSTextView text:
                    text.WeakDelegate = null;
                    text.Menu = null;
                    break;
                case NSControl control:
                    if (control is NSTextField box)
                    {
                        box.WeakDelegate = null;
                    }

                    control.Target = null;
                    if (control is not NSPopUpButton)
                    {
                        control.Menu = null;
                    }

                    break;
                default:
                    if (view.GetType() == typeof(NSView) || view.GetType().Assembly == typeof(Views).Assembly)
                    {
                        foreach (var child in view.Subviews)
                        {
                            Visit(child);
                        }
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Calls something for every key in a window, before anything else gets it. True when it is done
    /// with. Dispose it to stop.
    /// </summary>
    public static IDisposable OnKey(NSWindow window, Func<NSEvent, bool> pressed)
    {
        var monitor = NSEvent.AddLocalMonitorForEventsMatchingMask(NSEventMask.KeyDown, e => e.Window == window && pressed(e) ? null! : e);
        return new Listener(monitor);
    }

    /// <summary>Calls something for every press of a mouse button in a window, before what is there gets it. Dispose it to stop.</summary>
    public static IDisposable OnPress(NSWindow window, Action<NSEvent> pressed) =>
        new Listener(NSEvent.AddLocalMonitorForEventsMatchingMask(NSEventMask.LeftMouseDown | NSEventMask.RightMouseDown | NSEventMask.OtherMouseDown, e =>
        {
            if (e.Window == window)
            {
                pressed(e);
            }

            return e;
        }));

    /// <summary>Calls something when the button of the mouse that goes back is pressed in a window. Dispose it to stop.</summary>
    public static IDisposable OnBackButton(NSWindow window, Action pressed) => new Listener(NSEvent.AddLocalMonitorForEventsMatchingMask(NSEventMask.OtherMouseDown, e =>
    {
        if (e.Window != window || e.ButtonNumber != 3)
        {
            return e;
        }

        pressed();
        return null!;
    }));

    /// <summary>
    /// Calls something for each step of the wheel in a window while Command is held. What it gives false
    /// for scrolls as usual. Dispose it to stop.
    /// </summary>
    /// <param name="turned">True for away from the user, as in making something larger.</param>
    public static IDisposable OnCommandWheel(NSWindow window, Func<bool, bool> turned)
    {
        // A trackpad sends many small steps, and goes on by itself for a while when it is let go.
        const double Step = 40;
        var sum = 0.0;
        var monitor = NSEvent.AddLocalMonitorForEventsMatchingMask(NSEventMask.ScrollWheel, e =>
        {
            if (e.Window != window || (e.ModifierFlags & NSEventModifierMask.CommandKeyMask) == 0)
            {
                sum = 0;
                return e;
            }

            var isDone = true;
            if (!e.HasPreciseScrollingDeltas)
            {
                isDone = e.ScrollingDeltaY == 0 || turned(e.ScrollingDeltaY > 0);
            }
            else if (e.MomentumPhase == NSEventPhase.None)
            {
                sum += e.ScrollingDeltaY;
                if (Math.Abs(sum) >= Step)
                {
                    isDone = turned(sum > 0);
                    sum = 0;
                }
            }

            return isDone ? null! : e;
        });
        return new Listener(monitor);
    }

    /// <summary>The window that a question belongs to: the last of those that hang on each other.</summary>
    public static NSWindow FrontOf(NSWindow window)
    {
        while (window.AttachedSheet is { } sheet)
        {
            window = sheet;
        }

        return window;
    }

    /// <summary>Does something once what is going on now is done.</summary>
    public static void Later(Action action) => NSApplication.SharedApplication.BeginInvokeOnMainThread(action);

    private sealed class Listener(NSObject monitor) : IDisposable
    {
        private bool _isDisposed;

        public void Dispose()
        {
            if (!_isDisposed)
            {
                _isDisposed = true;
                NSEvent.RemoveMonitor(monitor);
            }
        }
    }

    /// <summary>AppKit counts from the bottom otherwise, and what is short would hang there.</summary>
    private sealed class TopClipView : NSClipView
    {
        public override bool IsFlipped => true;
    }
}

/// <summary>A picture for the eye only, which fills its view. VoiceOver doesn't come across a view without a role.</summary>
internal sealed class PictureView : NSView
{
    public PictureView() => TranslatesAutoresizingMaskIntoConstraints = false;

    public NSImage? Image
    {
        get;
        set
        {
            field = value;
            NeedsDisplay = true;
        }
    }

    public override void DrawRect(CGRect dirtyRect) => Image?.Draw(Bounds);
}

/// <summary>The color of a network, at the side of each of its conversations. It is for the eye only.</summary>
internal sealed class MarkView : NSView
{
    public const int Wide = 4;

    public MarkView() => TranslatesAutoresizingMaskIntoConstraints = false;

    public NSColor? Color
    {
        get;
        set
        {
            field = value;
            NeedsDisplay = true;
        }
    }

    public override void DrawRect(CGRect dirtyRect)
    {
        if (Color is { } color)
        {
            color.SetFill();
            NSGraphics.RectFill(Bounds);
        }
    }
}

/// <summary>A view that scrolls. The system's own edge around it would hardly be seen with the user's colors.</summary>
internal sealed class EdgedView : NSScrollView
{
    public override bool WantsUpdateLayer => false;

    public override void DrawRect(CGRect dirtyRect)
    {
        base.DrawRect(dirtyRect);
        if (Theme.IsPainted && BorderType != NSBorderType.NoBorder)
        {
            Theme.Colors.Line.ToColor().SetFill();
            NSGraphics.FrameRect(Bounds);
        }
    }
}

/// <summary>
/// A window that goes through its own list of stops with Tab and Shift+Tab. In the system's there are
/// the inner parts of everything that scrolls as well, which give the keyboard back at once, so the way
/// back ended where it began.
/// </summary>
internal sealed class OrderedWindow(CGRect place, NSWindowStyle style) : NSWindow(place, style, NSBackingStore.Buffered, false)
{
    private NSSelectionDirection? _direction;

    /// <summary>What is always in this order, wherever it is. The system goes by the place on the screen.</summary>
    public Func<IReadOnlyList<NSView>>? Parts { get; set; }

    public Func<IEnumerable<ChatPane>>? Panes { get; set; }

    private readonly Dictionary<NSObject, NSObject[]> _ordered = [];

    // The binding types this as NSAccessibilityElement[], but the children include ordinary NSViews.
    // Use the property by name so the array keeps the objects that AppKit actually gave us.
    internal static readonly NSString OrderKey = new("accessibilityChildrenInNavigationOrder");

    private bool _isOrderOld;

    /// <summary>
    /// Renews the order for VoiceOver once what is going on now is done, however much changes until then. It is a
    /// list of what there was when it was made, so it has to be made again when a part comes or goes. VoiceOver
    /// isn't told of it, and its cursor stays where it is.
    /// </summary>
    public void OrderSoon()
    {
        if (_isOrderOld || Panes is null)
        {
            return;
        }

        _isOrderOld = true;
        Views.Later(() =>
        {
            // A stack puts what is shown again into the window only now. This can ask for the order once more, which is on its way.
            ContentView?.LayoutSubtreeIfNeeded();
            _isOrderOld = false;
            OrderForVoiceOver();
        });
    }

    public void OrderForVoiceOver()
    {
        Dictionary<NSObject, List<NSObject>> orders = [];
        foreach (var pane in Panes?.Invoke() ?? [])
        {
            MoveAfter(pane.Nick, pane.Box.Scroll);
            MoveAfter(pane.Closer, pane.View);
        }

        void MoveAfter(NSButton button, NSView part)
        {
            if (button.IsHiddenOrHasHiddenAncestor || button.Superview is not { } row
                || NSAccessibility.GetUnignoredAncestor(row) is not { } parent)
            {
                return;
            }

            // The row itself is usually ignored. Several splits can share the same parent.
            if (!orders.TryGetValue(parent, out var order))
            {
                if (parent is not INSAccessibility { AccessibilityChildren: { } children })
                {
                    return;
                }

                order = [.. children];
            }

            var at = order.FindIndex(o => o == button || o == button.Cell);
            var last = order.FindLastIndex(o => (o is NSCell cell ? cell.ControlView : o as NSView) is { } view
                && view != button && (view == part || view.IsDescendantOf(part)));
            if (at >= 0 && last >= 0)
            {
                var item = order[at];
                order.RemoveAt(at);
                order.Insert(at < last ? last : last + 1, item);
                orders[parent] = order;
            }
        }

        foreach (var old in _ordered.Keys.Except(orders.Keys).ToList())
        {
            ((INSAccessibility)old).AccessibilityChildrenInNavigationOrder = null;
            _ordered.Remove(old);
        }

        foreach (var (parent, order) in orders)
        {
            if (_ordered.TryGetValue(parent, out var now) && now.SequenceEqual(order))
            {
                continue;
            }

            var all = order.ToArray();
            using var array = NSArray.FromNSObjects(all);
            parent.SetValueForKey(array, OrderKey);
            _ordered[parent] = all;
        }
    }

    /// <summary>What belongs to a part comes after it for VoiceOver, too.</summary>
    public override void RecalculateKeyViewLoop()
    {
        base.RecalculateKeyViewLoop();
        OrderSoon();
    }

    /// <summary>A web page asks for it, to begin at its first or its last link.</summary>
    public override NSSelectionDirection KeyViewSelectionDirection() => _direction ?? base.KeyViewSelectionDirection();

    /// <summary>All that Tab can come to now, in its order.</summary>
    public IReadOnlyList<NSView> Stops
    {
        get
        {
            base.RecalculateKeyViewLoop();
            var all = Follow().Where(IsStop).ToList();
            if (Parts?.Invoke() is not { Count: > 1 } parts)
            {
                return all;
            }

            int PartOf(NSView view) => parts.ToList().FindIndex(view.IsDescendantOf);
            // The rest, such as the buffer tabs, comes before them.
            return [.. all.Where(v => PartOf(v) < 0), .. all.Where(v => PartOf(v) >= 0).OrderBy(PartOf)];
        }
    }

    public override void SelectNextKeyView(NSObject? sender) => Move(Here, 1);

    public override void SelectPreviousKeyView(NSObject? sender) => Move(Here, -1);

    public override void SelectKeyViewFollowingView(NSView view) => Move(view, 1);

    public override void SelectKeyViewPrecedingView(NSView view) => Move(view, -1);

    /// <summary>What gets the keyboard comes into view, whether by a key or by VoiceOver. A click is there already.</summary>
    public override bool MakeFirstResponder(NSResponder? responder)
    {
        var isDone = base.MakeFirstResponder(responder);
        if (isDone && responder is NSView view and not (NSTableView or NSTextView) && NSApplication.SharedApplication.CurrentEvent?.Type is not (NSEventType.LeftMouseDown or NSEventType.RightMouseDown))
        {
            view.ScrollRectToVisible(view.Bounds);
        }

        return isDone;
    }

    /// <summary>What has the keyboard. A field that is being written in lends it to an editor that all of them share.</summary>
    private NSView? Here => FirstResponder is NSTextView { FieldEditor: true, WeakDelegate: NSView owner } ? owner : FirstResponder as NSView;

    private void Move(NSView? from, int by)
    {
        var stops = Stops.ToList();
        var at = from is null ? -1 : stops.IndexOf(from);
        if (at < 0 && from is not null)
        {
            // Into what is only a frame around others, or on from something within a stop.
            var inside = by > 0 ? stops.FindIndex(v => v.IsDescendantOf(from)) : stops.FindLastIndex(v => v.IsDescendantOf(from));
            at = inside >= 0 ? inside - by : stops.FindIndex(from.IsDescendantOf);
        }

        if (at < 0 && by < 0)
        {
            at = 0;
        }

        _direction = by > 0 ? NSSelectionDirection.Next : NSSelectionDirection.Previous;
        try
        {
            for (var step = 1; step <= stops.Count; step++)
            {
                var next = stops[(((at + (step * by)) % stops.Count) + stops.Count) % stops.Count];
                if (next == from || MakeFirstResponder(next))
                {
                    return;
                }
            }
        }
        finally
        {
            _direction = null;
        }
    }

    private static bool IsStop(NSView view) => view is not (NSClipView or NSScrollView or NSScroller) && !view.IsHiddenOrHasHiddenAncestor && view.CanBecomeKeyView;

    /// <summary>Every view in the order of the system.</summary>
    private List<NSView> Follow()
    {
        List<NSView> all = [];
        HashSet<NSView> seen = [];
        for (var at = ContentView; at is not null && seen.Add(at); at = at.NextKeyView)
        {
            all.Add(at);
        }

        return all;
    }
}
