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

    /// <param name="place">What it is about, in the view. It isn't covered.</param>
    public static NSPanel Show(NSView view, NSWindow window, CGRect place, NSView inside)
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
            IgnoresMouseEvents = true,
            HasShadow = true,
            AccessibilityElement = false,
            AccessibilityHidden = true,
        };
        card.ReleaseWhenClosed(false);
        window.AddChildWindow(card, NSWindowOrderingMode.Above);
        return card;
    }

    public static void Hide(NSPanel? card)
    {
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
        public override void DrawRect(CGRect dirtyRect)
        {
            Theme.Colors.Back.ToColor().SetFill();
            NSGraphics.RectFill(Bounds);
            Theme.Colors.Line.ToColor().SetFill();
            NSGraphics.FrameRect(Bounds);
        }
    }
}
