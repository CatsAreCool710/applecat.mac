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
/// Emoji in the color of the text. The Mac has them only as pictures in color, and no font with
/// plain ones. So their pictures get that color: what is dark in one is strong, and what is light
/// is faint, which leaves their eyes and edges.
/// </summary>
internal static class EmojiInk
{
    /// <summary>How strong the lightest parts are, so that a white emoji can be seen too.</summary>
    private const double Faintest = 0.15;

    /// <param name="points">Four bytes for each point: blue, green, red and alpha.</param>
    public static void Tint(Span<byte> points, Rgb color)
    {
        for (var i = 0; i + 3 < points.Length; i += 4)
        {
            var light = ((0.0722 * points[i]) + (0.7152 * points[i + 1]) + (0.2126 * points[i + 2])) / 255;
            var strength = Faintest + ((1 - Faintest) * Math.Clamp((1 - light) * 1.6, 0, 1));
            (points[i], points[i + 1], points[i + 2], points[i + 3]) = (color.B, color.G, color.R, (byte)Math.Round(points[i + 3] * strength));
        }
    }
}
