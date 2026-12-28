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
/// Text as it will look, in a frame, for the eye. It can't have the keyboard, and VoiceOver doesn't
/// come across it, since what it shows is somewhere else too.
/// </summary>
internal sealed class SampleView : NSView
{
    /// <summary>What is longer is in the message box anyway, and the messages need the room.</summary>
    private const int MostLines = 4;

    private readonly NSTextField _text = Views.Label("");
    private (Rgb Back, Rgb Line) _colors = (WindowColors.Light.Back, WindowColors.Light.Line);

    public SampleView()
    {
        TranslatesAutoresizingMaskIntoConstraints = false;
        AccessibilityElement = false;
        _text.Selectable = false;
        _text.MaximumNumberOfLines = MostLines;
        _text.HideFromVoiceOver();
        this.Fill(_text, 5);
    }

    public void Show(IReadOnlyList<Piece> pieces, MessageLook look)
    {
        _colors = (look.Colors.Back, look.Colors.Line);
        _text.AttributedStringValue = MessageText.Of(pieces, look);
        NeedsDisplay = true;
    }

    public override void DrawRect(CGRect dirtyRect)
    {
        _colors.Back.ToColor().SetFill();
        NSGraphics.RectFill(Bounds);
        _colors.Line.ToColor().SetFill();
        NSGraphics.FrameRect(Bounds);
    }
}
