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
using ImageIO;

namespace AppleCat.Mac;

/// <summary>Reads pictures, which can come from anywhere.</summary>
internal static class Pictures
{
    /// <summary>Wider or higher ones are made smaller while they are read.</summary>
    private const int Largest = 2560;

    /// <summary>The picture, or null when the system can't read it.</summary>
    public static NSImage? Read(ReadOnlyMemory<byte> file)
    {
        using var data = NSData.FromArray(file.ToArray());
        using var source = CGImageSource.FromData(data);
        if (source is null || source.ImageCount == 0 || source.GetProperties(0) is not { PixelWidth: { } width, PixelHeight: { } height }
            || (long)width * height is <= 0 or > PicturePages.MostPixels)
        {
            return null;
        }

        using var image = source.CreateThumbnail(0, new CGImageThumbnailOptions { CreateThumbnailFromImageAlways = true, CreateThumbnailWithTransform = true, MaxPixelSize = Math.Min(Largest, Math.Max(width, height)) });
        return image is null ? null : new NSImage(image, new CGSize(image.Width, image.Height));
    }
}
