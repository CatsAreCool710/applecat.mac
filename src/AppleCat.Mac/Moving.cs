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
using CoreGraphics;

namespace AppleCat.Mac;

/// <summary>Pictures with several frames, where they are on the screen.</summary>
internal static class Moving
{
    public static MovingPictures<CGImage> All { get; } = new(
        static file => Pictures.ReadPoints(file, int.MaxValue, PicturePages.MostPixels),
        Pictures.Of,
        static (time, action) => NSTimer.CreateScheduledTimer(time, _ => action()),
        static () => IsStill);

    /// <summary>The system is set to reduce motion.</summary>
    public static bool IsStill => NSWorkspace.SharedWorkspace.AccessibilityDisplayShouldReduceMotion;

    public static NSImage Shown(CGImage frame) => new(frame, new CGSize(frame.Width, frame.Height));
}
