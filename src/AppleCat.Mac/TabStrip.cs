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

namespace AppleCat.Mac;

/// <summary>
/// The conversations beside each other, as tabs. Tab stops once at them, and the arrows go from one
/// to the next, which only looks. Return or Space opens one. Those that don't fit are scrolled to.
/// </summary>
internal sealed partial class TabStrip
{
    private readonly Dictionary<Conversation, TabButton> _all = [];
    private readonly NSStackView _row = new() { Orientation = NSUserInterfaceLayoutOrientation.Horizontal, Spacing = 2, TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly WheelView _scroll = new() { HasHorizontalScroller = true, AutohidesScrollers = true, ScrollerStyle = NSScrollerStyle.Overlay, DrawsBackground = false, TranslatesAutoresizingMaskIntoConstraints = false };
    private List<Conversation> _order = [];
    private Conversation? _open;
    private readonly FirstLetters _letters = new();
    private Conversation? _stop;

    public TabStrip()
    {
        (_row.AccessibilityElement, _row.AccessibilityRole, _row.EdgeInsets) = (true, NSAccessibilityRoles.TabGroupRole, new NSEdgeInsets(3, 6, 3, 6));
        _row.Name("Buffer tabs");
        _scroll.DocumentView = _row;
        NSLayoutConstraint.ActivateConstraints(
        [
            _row.LeadingAnchor.ConstraintEqualTo(_scroll.ContentView.LeadingAnchor),
            _row.TopAnchor.ConstraintEqualTo(_scroll.ContentView.TopAnchor),
            _scroll.HeightAnchor.ConstraintEqualTo(_row.HeightAnchor),
        ]);
    }

    public NSView View => _scroll;

    /// <summary>Return, Space or a click.</summary>
    public event Action<Conversation>? Chosen;

    public event Action<Conversation>? MiddleClicked;

    /// <summary>The tab with the keyboard went away and no other one is left.</summary>
    public event Action? LeftTabs;

    public Func<Conversation, NSMenu?>? MenuWanted { get; set; }

    /// <summary>The tab that has the keyboard.</summary>
    public Conversation? Focused => (_scroll.Window?.FirstResponder as TabButton)?.Conversation;

    /// <summary>Has these tabs from now on. Those that stay keep the keyboard.</summary>
    public void Fill(List<Conversation> conversations, Conversation? open)
    {
        var change = TabChanges.For(_order, _open, conversations, open, Focused, View.Hidden);
        _open = open;
        if (change.Order != _order)
        {
            foreach (var gone in _order.Except(change.Order).ToList())
            {
                gone.PropertyChanged -= OnChanged;
                _row.RemoveArrangedSubview(_all[gone]);
                _all[gone].RemoveFromSuperview();
                _all.Remove(gone);
            }

            _order = change.Order;
            foreach (var (at, conversation) in _order.Index())
            {
                if (!_all.TryGetValue(conversation, out var tab))
                {
                    tab = _all[conversation] = new TabButton(conversation, this);
                    conversation.PropertyChanged += OnChanged;
                }

                if (_row.ArrangedSubviews.ElementAtOrDefault(at) != tab)
                {
                    _row.InsertArrangedSubview(tab, at);
                }
            }
        }

        foreach (var conversation in change.Draw)
        {
            _all[conversation].Show(conversation == _open);
        }

        if (change.Next is { } next)
        {
            Focus(next);
        }
        else if (change.Moves)
        {
            Stop(null);
            LeftTabs?.Invoke();
        }
        else if (Focused is null)
        {
            Stop(View.Hidden ? null : _open);
        }
    }

    public void Refresh()
    {
        foreach (var tab in _all.Values)
        {
            tab.Show(tab.Conversation == _open);
        }
    }

    /// <summary>Gives the keyboard to the tab of the open conversation.</summary>
    public void Focus() => Focus(_open is not null && _all.ContainsKey(_open) ? _open : _order.FirstOrDefault());

    private void Focus(Conversation? conversation)
    {
        if (conversation is not null && _all.TryGetValue(conversation, out var tab))
        {
            Stop(conversation);
            _scroll.Window?.MakeFirstResponder(tab);
        }
    }

    /// <summary>This is the one that Tab goes to, and it is in sight.</summary>
    private void Stop(Conversation? conversation)
    {
        _stop = conversation;
        if (conversation is not null && _all.TryGetValue(conversation, out var tab))
        {
            _row.LayoutSubtreeIfNeeded();
            tab.ScrollRectToVisible(tab.Bounds);
        }
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is Conversation conversation && _all.TryGetValue(conversation, out var tab))
        {
            tab.Show(conversation == _open);
        }
    }

    private bool OnKey(Conversation from, string keys)
    {
        var at = _order.IndexOf(from);
        switch (keys)
        {
            case "Left" or "Up":
                Focus(_order[Math.Max(0, at - 1)]);
                return true;
            case "Right" or "Down":
                Focus(_order[Math.Min(_order.Count - 1, at + 1)]);
                return true;
            case "Home":
                Focus(_order[0]);
                return true;
            case "End":
                Focus(_order[^1]);
                return true;
            case "Enter" or "Space":
                Chosen?.Invoke(from);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Goes to the tab that begins with what is typed.</summary>
    private bool OnLetter(Conversation from, NSEvent typed)
    {
        if ((typed.ModifierFlags & (NSEventModifierMask.CommandKeyMask | NSEventModifierMask.ControlKeyMask | NSEventModifierMask.AlternateKeyMask | NSEventModifierMask.FunctionKeyMask)) != 0
            || typed.Characters is not { Length: > 0 } letter || letter.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            return false;
        }

        if (_letters.Find(letter, [.. _order.Select(MorePages.NameOf)], _order.IndexOf(from), Environment.TickCount64) is >= 0 and var found)
        {
            Focus(_order[found]);
        }

        return true;
    }

    /// <summary>The wheel goes up and down, and the tabs go across.</summary>
    private sealed partial class WheelView : NSScrollView
    {
        public override void ScrollWheel(NSEvent theEvent)
        {
            if (theEvent.ScrollingDeltaX != 0 || DocumentView is not NSView tabs)
            {
                base.ScrollWheel(theEvent);
                return;
            }

            var most = NFloat.Max(0, tabs.Frame.Width - ContentView.Bounds.Width);
            var by = theEvent.ScrollingDeltaY * (theEvent.HasPreciseScrollingDeltas ? 1 : 20);
            ContentView.ScrollToPoint(new CGPoint(NFloat.Clamp(ContentView.Bounds.X - by, 0, most), 0));
            ReflectScrolledClipView(ContentView);
        }
    }

    /// <summary>One tab: a button that stays pressed while its conversation is open.</summary>
    internal sealed partial class TabButton : NSButton
    {
        private const int Widest = 220;
        private readonly TabStrip _strip;

        public TabButton(Conversation conversation, TabStrip strip)
        {
            (Conversation, _strip) = (conversation, strip);
            TranslatesAutoresizingMaskIntoConstraints = false;
            SetButtonType(NSButtonType.PushOnPushOff);
            (BezelStyle, LineBreakMode, ImagePosition, ImageHugsTitle) = (NSBezelStyle.AccessoryBar, NSLineBreakMode.TruncatingTail, NSCellImagePosition.ImageLeading, true);

            // Otherwise VoiceOver finds the cell in it, which is a check box.
            (AccessibilityElement, Cell.AccessibilityElement) = (true, false);
            (AccessibilityRole, AccessibilitySubrole) = (NSAccessibilityRoles.RadioButtonRole, NSAccessibilitySubroles.TabButtonSubrole);
            WidthAnchor.ConstraintLessThanOrEqualTo(Widest).Active = true;
            Activated += (_, _) =>
            {
                // A click turns it on or off by itself.
                Show(Conversation == _strip._open);
                _strip.Chosen?.Invoke(Conversation);
            };
        }

        public Conversation Conversation { get; }

        public override bool CanBecomeKeyView => _strip._stop == Conversation && base.CanBecomeKeyView;

        public void Show(bool isOpen)
        {
            var c = Conversation;
            var text = (c.Unread > 0 ? MorePages.UnreadOf(c) + " " : "") + MorePages.NameOf(c);
            State = isOpen ? NSCellStateValue.On : NSCellStateValue.Off;
            Font = c.Unread > 0 ? Theme.Bold(Theme.Control) : Theme.Control;
            ControlSize = Theme.ButtonSize;
            Bordered = !Theme.IsPainted;

            // With the look of the system, the open one is on a color of the system's.
            var news = isOpen && !Theme.IsPainted ? null : Theme.Rows.Of(c.Activity);
            Painting.Title(this, text, news ?? Theme.Colors.Text, isOwn: news is not null);
            var icon = (c.Kind == ConversationKind.Server ? Pictures.ReadRound(c.Network.App.Avatars.OfNetwork(c.Network)) : null)
                ?? (c.Network.App.Preferences.ShowsIcons ? Pictures.OfIcon(Icons.Of(c.Kind), Theme.Colors.Dim) : null);
            Image = icon is null ? null! : Small(icon);
            FocusRingType = Theme.IsPainted ? NSFocusRingType.None : NSFocusRingType.Default;
            ToolTip = text;
            this.Name(c.Spoken);

            // The system gives the tip to VoiceOver as help, and that would say it all again.
            AccessibilityHelp = "";
            using var value = NSNumber.FromBoolean(isOpen);
            AccessibilityValue = value;
            InvalidateIntrinsicContentSize();
            NeedsDisplay = true;
        }

        /// <summary>Without the system's shape around it, the text would be right at the edges.</summary>
        public override CGSize IntrinsicContentSize => base.IntrinsicContentSize is var size && Theme.IsPainted ? new CGSize(size.Width + 16, size.Height + 10) : size;

        public override bool AcceptsFirstResponder() => true;

        public override bool BecomeFirstResponder()
        {
            NeedsDisplay = true;
            return base.BecomeFirstResponder();
        }

        public override bool ResignFirstResponder()
        {
            NeedsDisplay = true;

            // Moving through them only looks. Whoever leaves finds the open one there the next time.
            Views.Later(() =>
            {
                if (_strip.Focused is null)
                {
                    _strip.Stop(_strip._open);
                }
            });
            return base.ResignFirstResponder();
        }

        /// <summary>With the user's colors, the whole of it is drawn here. The line below the open one is always.</summary>
        public override void DrawRect(CGRect dirtyRect)
        {
            var isOpen = State == NSCellStateValue.On;
            if (Theme.IsPainted)
            {
                (isOpen ? Theme.Colors.Selected : Theme.Colors.Back).ToColor().SetFill();
                NSGraphics.RectFill(Bounds);
            }

            base.DrawRect(dirtyRect);
            if (isOpen)
            {
                Theme.Colors.Accent.ToColor().SetFill();
                NSGraphics.RectFill(new CGRect(0, IsFlipped ? Bounds.Height - 3 : 0, Bounds.Width, 3));
            }

            if (Theme.Rows.MarkOf(Conversation) is { } mark)
            {
                mark.ToColor().SetFill();
                NSGraphics.RectFill(new CGRect(0, 4, MarkView.Wide, Bounds.Height - 8));
            }

            if (Theme.IsPainted && Window is { IsKeyWindow: true } window && window.FirstResponder == this)
            {
                Theme.Colors.Accent.ToColor().SetFill();
                NSGraphics.FrameRect(Bounds, Theme.OutlineWidth);
            }

            DrawLanding();
        }

        public override void KeyDown(NSEvent theEvent)
        {
            if (!(KeyNames.From(theEvent) is { } keys && _strip.OnKey(Conversation, keys.ToString())) && !_strip.OnLetter(Conversation, theEvent))
            {
                base.KeyDown(theEvent);
            }
        }

        public override void OtherMouseUp(NSEvent theEvent)
        {
            if (theEvent.ButtonNumber == 2)
            {
                _strip.MiddleClicked?.Invoke(Conversation);
            }
            else
            {
                base.OtherMouseUp(theEvent);
            }
        }

        public override NSMenu? MenuForEvent(NSEvent theEvent) => _strip.MenuWanted?.Invoke(Conversation);

        /// <summary>Shows the menu of the conversation, below its tab.</summary>
        public void ShowMenu() => _strip.MenuWanted?.Invoke(Conversation)?.PopUpMenu(null, new CGPoint(0, IsFlipped ? Bounds.Height : 0), this);

        /// <summary>VoiceOver's way to press it.</summary>
        public override bool AccessibilityPerformPress()
        {
            _strip.Chosen?.Invoke(Conversation);
            return true;
        }

        public override bool AccessibilityPerformShowMenu()
        {
            ShowMenu();
            return true;
        }

        private static NSImage Small(NSImage icon)
        {
            var side = NFloat.Ceiling(Theme.Control.PointSize * 1.3f);
            var small = (NSImage)icon.Copy();
            small.Size = new CGSize(side, side);
            return small;
        }
    }
}
