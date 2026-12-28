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
/// A small AppleCat in the colors of a <see cref="ThemeField"/>. It is only drawn, so nothing in it can
/// have the keyboard, and VoiceOver doesn't come across it: a text beside it says the same.
/// </summary>
internal sealed class ThemeExampleView : NSView
{
    private readonly ThemeField _field;

    public ThemeExampleView(ThemeField field)
    {
        _field = field;
        TranslatesAutoresizingMaskIntoConstraints = false;
        AccessibilityElement = false;
        HeightAnchor.ConstraintEqualTo(NFloat.Max(200, Theme.Control.PointSize * 16)).Active = true;
        field.Changed += () => NeedsDisplay = true;
    }

    /// <summary>From the top down.</summary>
    public override bool IsFlipped => true;

    public override void DrawRect(CGRect dirtyRect)
    {
        // Any of the colors can be another than the window has.
        var look = MessageLook.Of(_field.Look);
        var colors = look.Colors;
        var (plain, bold) = (Theme.Control, Theme.Bold(Theme.Control));
        var row = NFloat.Ceiling(plain.PointSize * 1.7f);
        var (width, height) = (Bounds.Width, Bounds.Height);
        var side = NFloat.Min(plain.PointSize * 11, width / 3);
        Fill(new CGRect(0, 0, width, height), colors.Back);

        var rows = new RowColors(look.Preferences, colors);
        foreach (var (at, (text, activity)) in ThemeField.Conversations.Index())
        {
            var place = new CGRect(1, 4 + (at * row), side - 2, row);
            if (at == ThemeField.Open)
            {
                Fill(place, colors.Selected);
            }

            Write(text, new CGRect(at == 0 ? 8 : 20, place.Y + 2, side - 24, row), rows.Of(activity) ?? colors.Text, activity == ActivityKind.None ? plain : bold);
        }

        // The message box and its button are at the bottom, and the messages above them.
        var box = height - row - 12;
        var y = (NFloat)4;
        foreach (var line in SampleLines.ForColors(look.Preferences))
        {
            using var text = MessageText.Of(line, look).Text;
            var room = new CGSize(width - side - 16, NFloat.MaxValue);
            var high = NFloat.Ceiling(text.BoundingRectWithSize(room, NSStringDrawingOptions.UsesLineFragmentOrigin, null!).Height) + 2;
            if (y + high > box)
            {
                break;
            }

            Fill(new CGRect(side, y, width - side, high), look.BackOf(line).Color);
            text.DrawWithRect(new CGRect(side + 8, y + 1, room.Width, high), NSStringDrawingOptions.UsesLineFragmentOrigin, null!);
            y += high;
        }

        var button = NFloat.Ceiling(plain.PointSize * 5);
        var typed = new CGRect(side + 6, box, width - side - button - 18, row + 6);
        Edge(typed, colors.Line);
        Write("Message #cats", new CGRect(typed.X + 6, typed.Y + 4, typed.Width - 12, row), colors.Dim, plain);
        var send = new CGRect(width - button - 6, box, button, row + 6);
        Fill(send, colors.Accent);
        Write("Send", new CGRect(send.X + (button / 4), send.Y + 4, button * 3 / 4, row), colors.AccentText, plain);

        Fill(new CGRect(side, 0, 1, height), colors.Line);
        Edge(Bounds, colors.Line);
    }

    private static void Fill(CGRect place, Rgb color)
    {
        color.ToColor().SetFill();
        NSGraphics.RectFill(place);
    }

    private static void Edge(CGRect place, Rgb color)
    {
        color.ToColor().SetFill();
        NSGraphics.FrameRect(place);
    }

    private static void Write(string text, CGRect place, Rgb color, NSFont font)
    {
        using var whole = new NSAttributedString(text, new NSStringAttributes { Font = font, ForegroundColor = color.ToColor() });
        whole.DrawInRect(place);
    }
}
