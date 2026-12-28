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
using CoreGraphics;
using ImageIO;

namespace AppleCat.Mac;

/// <summary>Reads pictures, which can come from anywhere, and draws small ones.</summary>
internal static class Pictures
{
    /// <summary>Wider or higher ones are made smaller while they are read.</summary>
    private const int Largest = 2560;

    /// <summary>Enough for the largest zoom, also when it is much higher or wider than the other way.</summary>
    private const int LargestSmall = 256;

    /// <summary>What was read of each picture, or null when it couldn't be. They come again and again as lists scroll.</summary>
    private static readonly ConditionalWeakTable<byte[], StrongBox<NSImage?>> Known = [];

    /// <summary>The picture, or null when the system can't read it.</summary>
    public static NSImage? Read(ReadOnlyMemory<byte> file)
    {
        using var image = Load(file, Largest);
        return image is null ? null : new NSImage(image, new CGSize(image.Width, image.Height));
    }

    /// <summary>The round picture of someone or of a network, or null when there is none.</summary>
    public static NSImage? ReadRound(ReadOnlyMemory<byte> file) => file.IsEmpty ? null
        : MemoryMarshal.TryGetArray(file, out var held) && held.Array is { } array ? Known.GetValue(array, _ => new(Round(file))).Value
        : Round(file);

    /// <summary>What goes before the text of a row: characters, or colors as small fields with a line around each.</summary>
    public static NSImage? Of(IReadOnlyList<RowSign> signs)
    {
        const int Side = 16;
        const int Space = 4;
        if (signs.Count == 0)
        {
            return null;
        }

        var colors = signs.Select(s => s.Color).OfType<Rgb>().ToList();
        if (colors.Count > 0)
        {
            return NSImage.ImageWithSize(new CGSize((colors.Count * (Side + Space)) - Space, Side), false, _ =>
            {
                foreach (var (i, color) in colors.Index())
                {
                    var place = new CGRect(i * (Side + Space), 0, Side, Side);
                    color.ToColor().SetFill();
                    NSGraphics.RectFill(place);
                    Theme.Colors.Line.ToColor().SetFill();
                    NSGraphics.FrameRect(place);
                }

                return true;
            });
        }

        var text = new NSAttributedString(string.Concat(signs.Select(s => s.Text)), new NSStringAttributes { Font = NSFont.SystemFontOfSize(28), ForegroundColor = Theme.Colors.Text.ToColor() });
        var size = text.Size;
        return size.Width < 1 ? null : NSImage.ImageWithSize(size, false, _ =>
        {
            text.DrawAtPoint(CGPoint.Empty);
            return true;
        });
    }

    /// <summary>The middle of a picture, in a circle.</summary>
    private static NSImage? Round(ReadOnlyMemory<byte> file)
    {
        using var whole = Load(file, LargestSmall);
        if (whole is null)
        {
            return null;
        }

        var side = Math.Min(whole.Width, whole.Height);
        using var space = CGColorSpace.CreateSrgb();
        using var context = new CGBitmapContext(IntPtr.Zero, side, side, 8, side * 4, space, CGImageAlphaInfo.PremultipliedLast);
        context.AddEllipseInRect(new CGRect(0, 0, side, side));
        context.Clip();
        context.DrawImage(new CGRect((side - whole.Width) / 2, (side - whole.Height) / 2, whole.Width, whole.Height), whole);
        using var round = context.ToImage();
        return round is null ? null : new NSImage(round, new CGSize(side, side));
    }

    private static CGImage? Load(ReadOnlyMemory<byte> file, int largest)
    {
        using var data = NSData.FromArray(file.ToArray());
        using var source = CGImageSource.FromData(data);
        if (source is null || source.ImageCount == 0 || source.GetProperties(0) is not { PixelWidth: { } width, PixelHeight: { } height }
            || (long)width * height is <= 0 or > PicturePages.MostPixels)
        {
            return null;
        }

        return source.CreateThumbnail(0, new CGImageThumbnailOptions { CreateThumbnailFromImageAlways = true, CreateThumbnailWithTransform = true, MaxPixelSize = Math.Min(largest, Math.Max(width, height)) });
    }
}
