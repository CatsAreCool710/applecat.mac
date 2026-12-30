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

/// <summary>
/// Gives AppKit's own controls the user's colors, and those of the system back. AppKit has no way to
/// say it once for all of them, so each kind is told.
/// </summary>
internal static class Painting
{
    /// <summary>As long as nobody had colors of their own, everything still has those of the system.</summary>
    private static bool _isUsed;

    public static void Paint(NSWindow window)
    {
        if (IsNeeded)
        {
            // The title bar shows what is behind it, or has the look of the system. Its text is light or
            // dark with the look that the program has, which goes by the same colors.
            window.BackgroundColor = Pick(Theme.TitleBar?.Back ?? Theme.Colors.Back, NSColor.WindowBackground);
            window.TitlebarAppearsTransparent = Theme.TitleBar is not null;

            // A sheet has a background of the system's in front of its own.
            Fill(window.ContentView!);
            Paint(window.ContentView!);
        }
    }

    /// <summary>Paints a control, or all that is in a part of a window. Rows, tabs of conversations and samples do it themselves.</summary>
    public static void Paint(NSView view)
    {
        if (!IsNeeded)
        {
            return;
        }

        var c = Theme.Colors;
        switch (view)
        {
            case SampleView or ThemeExampleView or MarkView or TabStrip.TabButton or SplitSizer or NSScroller:
                return;
            case KeyTable table:
                table.BackgroundColor = Pick(c.Back, NSColor.ControlBackground);
                table.GridColor = Pick(c.Line, NSColor.Grid);
                return;
            case NSTextView text:
                text.BackgroundColor = Pick(c.Back, NSColor.TextBackground);
                text.TextColor = Pick(c.Text, NSColor.Text);
                text.InsertionPointColor = Pick(c.Text, NSColor.TextInsertionPoint);
                text.SelectedTextAttributes = new NSStringAttributes { BackgroundColor = Pick(c.Selected, NSColor.SelectedTextBackground), ForegroundColor = Pick(c.Text, NSColor.SelectedText) }.Dictionary;
                return;
            case NSTextField { Bezeled: true } box:
                box.BackgroundColor = Pick(c.Back, NSColor.TextBackground);
                box.TextColor = Pick(box.Enabled ? c.Text : c.Dim, NSColor.ControlText);
                Edge(box);
                return;
            case EmptyNote why:
                why.TextColor = Pick(c.Dim, NSColor.SecondaryLabel);
                return;
            case NSTextField label:
                label.TextColor = Pick(c.Text, NSColor.Label);
                return;
            case NSPopUpButton choice:
                choice.BezelColor = Theme.IsPainted ? c.Selected.ToColor() : null;
                return;
            case NSButton button:
                Paint(button);
                return;
            case NSTabView tabs:
                foreach (var tab in tabs.Items)
                {
                    if (tab.View is { } its)
                    {
                        Fill(its);
                        Paint(its);
                    }
                }

                return;
            case NSScrollView { DrawsBackground: true } scroll:
                scroll.BackgroundColor = Pick(c.Back, NSColor.ControlBackground);
                scroll.NeedsDisplay = true;
                break;
        }

        foreach (var inner in view.Subviews)
        {
            Paint(inner);
        }
    }

    /// <summary>Gives a button its title, in a color of the user's or else in that of the system.</summary>
    /// <param name="isOwn">The color says something, so it is there with the look of the system too.</param>
    public static void Title(NSButton button, string title, Rgb color, bool isCentered = true, bool isOwn = false)
    {
        if (!Theme.IsPainted && !isOwn)
        {
            // The same title once more would leave the color.
            button.Title = "";
            button.Title = title;
            return;
        }

        using var paragraph = new NSMutableParagraphStyle { Alignment = isCentered ? NSTextAlignment.Center : NSTextAlignment.Natural, LineBreakMode = NSLineBreakMode.TruncatingTail };
        button.AttributedTitle = new NSAttributedString(title, new NSStringAttributes { Font = button.Font, ForegroundColor = color.ToColor(), ParagraphStyle = paragraph });
    }

    private static bool IsNeeded => _isUsed |= Theme.IsPainted;

    private static NSColor Pick(Rgb own, NSColor usual) => Theme.IsPainted ? own.ToColor() : usual;

    /// <summary>Puts the user's background behind all that is in a view.</summary>
    private static void Fill(NSView view)
    {
        view.WantsLayer = true;
        if (view.Layer is { } layer)
        {
            layer.BackgroundColor = Theme.IsPainted ? Theme.Colors.Back.ToColor().CGColor : null;
        }
    }

    /// <summary>The system's own edge is made for its own colors, and would hardly be seen on others.</summary>
    private static void Edge(NSTextField box)
    {
        box.WantsLayer = true;
        if (box.Layer is { } layer)
        {
            (layer.BorderColor, layer.BorderWidth, layer.CornerRadius) = (Theme.Colors.Line.ToColor().CGColor, Theme.IsPainted ? 1 : 0, 6);
        }
    }

    private static void Paint(NSButton button)
    {
        var c = Theme.Colors;
        if (button.Cell.AccessibilityRole == NSAccessibilityRoles.CheckBoxRole)
        {
            Title(button, button.Title, button.Enabled ? c.Text : c.Dim, isCentered: false);
            return;
        }

        // Text can be read on what is behind a selected row, so that is what buttons are. One that can't
        // be pressed has nothing behind it, as with the strongest contrast there is no dimmer color.
        var isUsual = button.KeyEquivalent == "\r";
        button.BezelColor = !Theme.IsPainted || !button.Enabled ? null : (isUsual ? c.Accent : c.Selected).ToColor();
        Title(button, button.Title, !button.Enabled ? c.Dim : isUsual ? c.AccentText : c.Text);
    }
}
