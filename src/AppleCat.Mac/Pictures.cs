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

    private static readonly Dictionary<(string Name, Rgb Color), NSImage?> Drawn = [];

    /// <summary>The same for the pictures of links, and for which width.</summary>
    private static readonly ConditionalWeakTable<LinkPreview, StrongBox<Small>> Below = [];

    /// <summary>One with more points than this takes longer to read than anybody should wait for.</summary>
    private const long Quick = 800_000;

    /// <summary>Large ones are read one after the other, as each takes a lot of memory for a moment.</summary>
    private static readonly SemaphoreSlim OneByOne = new(1);

    /// <summary>Emoji in the color of a text, and how high they were drawn.</summary>
    private static readonly Dictionary<(string Emoji, Rgb Color, NFloat Size), NSImage?> Plain = [];

    /// <summary>The pictures behind the messages of all windows.</summary>
    public static Backdrops<CGImage> Backdrops { get; } = new(static file => ReadPoints(file, Backdrops<CGImage>.Widest, Backdrops<CGImage>.MostPixels), Of);

    /// <summary>Each point of a picture: blue, green, red and alpha. Null when the system can't read it. It can be asked from any thread.</summary>
    /// <param name="largest">How wide it is at most, and how high.</param>
    public static (byte[] Points, int Width, int Height)? ReadPoints(ReadOnlyMemory<byte> file, int largest, long most)
    {
        using var pool = new NSAutoreleasePool();
        using var image = Load(file, largest, most);
        return image is null ? null : (PointsOf(image), (int)image.Width, (int)image.Height);
    }

    private static byte[] PointsOf(CGImage image)
    {
        var (width, height) = ((int)image.Width, (int)image.Height);
        var points = new byte[width * height * 4];
        using var space = CGColorSpace.CreateSrgb();
        using (var context = new CGBitmapContext(points, width, height, 8, width * 4, space, CGBitmapFlags.PremultipliedFirst | CGBitmapFlags.ByteOrder32Little))
        {
            context.DrawImage(new CGRect(0, 0, width, height), image);
            context.Flush();
        }

        // The system only draws with colors that their alpha is in already, and nothing else here has them so.
        for (var i = 0; i < points.Length; i += 4)
        {
            if (points[i + 3] is > 0 and < 255 and var alpha)
            {
                byte Whole(byte part) => (byte)Math.Min(255, ((part * 255) + (alpha / 2)) / alpha);
                (points[i], points[i + 1], points[i + 2]) = (Whole(points[i]), Whole(points[i + 1]), Whole(points[i + 2]));
            }
        }

        return points;
    }

    /// <summary>A picture of such points.</summary>
    public static CGImage Of(byte[] points, int width, int height)
    {
        using var space = CGColorSpace.CreateSrgb();
        using var data = NSData.FromArray(points);
        using var held = new CGDataProvider(data);
        return new CGImage(width, height, 8, 32, width * 4, space, CGBitmapFlags.First | CGBitmapFlags.ByteOrder32Little, held, null, true, CGColorRenderingIntent.Default);
    }

    /// <summary>An emoji in the color of a text, or null when the system can't draw it. It is as large as the emoji itself.</summary>
    public static NSImage? OfEmoji(string emoji, Rgb color, NSFont font)
    {
        // Everybody has a color of their own for each size, but hardly anybody uses many of either.
        if (Plain.Count > 1000)
        {
            Plain.Clear();
        }

        if (!Plain.TryGetValue((emoji, color, font.PointSize), out var drawn))
        {
            Plain[(emoji, color, font.PointSize)] = drawn = Draw(emoji, color, font);
        }

        return drawn;
    }

    private static NSImage? Draw(string emoji, Rgb color, NSFont font)
    {
        // Twice as many points as are shown, for screens with a high resolution.
        const int Sharp = 2;
        using var text = new NSAttributedString(emoji, new NSStringAttributes { Font = font });
        var size = new CGSize(NFloat.Ceiling(text.Size.Width), NFloat.Ceiling(font.Ascender - font.Descender));
        var (width, height) = ((int)size.Width * Sharp, (int)size.Height * Sharp);
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        var points = new byte[width * height * 4];
        using var space = CGColorSpace.CreateSrgb();
        using var context = new CGBitmapContext(points, width, height, 8, width * 4, space, CGBitmapFlags.PremultipliedFirst | CGBitmapFlags.ByteOrder32Little);
        context.ScaleCTM(Sharp, Sharp);
        NSGraphicsContext.GlobalSaveGraphicsState();
        NSGraphicsContext.CurrentContext = NSGraphicsContext.FromCGContext(context, false);
        text.DrawAtPoint(CGPoint.Empty);
        NSGraphicsContext.GlobalRestoreGraphicsState();
        using var image = context.ToImage();
        if (image is null)
        {
            return null;
        }

        var its = PointsOf(image);
        EmojiInk.Tint(its, color);
        return new NSImage(Of(its, width, height), size);
    }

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

    /// <summary>What was read of the picture of a link.</summary>
    /// <param name="Most">The width that it was read for.</param>
    /// <param name="Reading">Until a large one is there, its image is empty, but already as large as it will be.</param>
    private sealed record Small(int Most, NSImage? Picture, Task? Reading = null)
    {
        public bool IsGone => Picture is null || Reading is { IsCompleted: true, IsCompletedSuccessfully: false };
    }

    /// <summary>The picture of a link as large as it is in the list, or null when there is none that the system can read.</summary>
    /// <param name="most">How wide it is at most.</param>
    /// <param name="room">How wide the list is, or 0 when that isn't known.</param>
    public static (NSImage Image, CGSize Size, Task? Reading)? ReadBelow(LinkPreview link, int most, int room)
    {
        var known = Below.GetValue(link, _ => new(Start(link.Image, most)));
        if (known.Value!.Most != most)
        {
            known.Value = Start(link.Image, most);
        }

        if (known.Value is not { IsGone: false, Picture: { Size: var size } picture, Reading: var reading })
        {
            return null;
        }

        var (width, height) = PicturePages.SizeBelow((int)size.Width, (int)size.Height, most, room);
        return (picture, new CGSize(width, height), reading is { IsCompleted: false } ? reading : null);
    }

    private static Small Start(ReadOnlyMemory<byte> file, int most)
    {
        // Twice as many points as are shown, for screens with a high resolution.
        var largest = most * 2;
        if (SizeOf(file) is { } whole && whole.Width * (long)whole.Height is > Quick and <= PicturePages.MostPixels)
        {
            var scale = Math.Min(1, largest / (double)Math.Max(whole.Width, whole.Height));
            var later = new NSImage(new CGSize(Math.Max(1, Math.Round(whole.Width * scale)), Math.Max(1, Math.Round(whole.Height * scale))));
            return new(most, later, FillAsync(later, file, largest));
        }

        using var image = Load(file, largest);
        return new(most, image is null ? null : new NSImage(image, new CGSize(image.Width, image.Height)));
    }

    private static async Task FillAsync(NSImage picture, ReadOnlyMemory<byte> file, int largest)
    {
        await OneByOne.WaitAsync();
        try
        {
            using var image = await Task.Run(() =>
            {
                using var pool = new NSAutoreleasePool();
                return Load(file, largest);
            }) ?? throw new InvalidDataException("The system can't read this picture");
            using var points = new NSBitmapImageRep(image) { Size = picture.Size };
            picture.AddRepresentation(points);
        }
        finally
        {
            OneByOne.Release();
        }
    }

    /// <summary>How large a picture says it is, as it is seen: a camera can say that it was turned.</summary>
    private static (int Width, int Height)? SizeOf(ReadOnlyMemory<byte> file)
    {
        file = MovingPicture.FirstOnly(file);
        if (!LinkPreviews.IsUsualPicture(file.Span))
        {
            return null;
        }

        using var data = NSData.FromArray(file.ToArray());
        using var source = CGImageSource.FromData(data);
        return source is null || source.ImageCount == 0 || source.GetProperties(0) is not { PixelWidth: { } width, PixelHeight: { } height } its || width <= 0 || height <= 0 ? null
            : (int?)its.Orientation >= 5 ? (height, width) : (width, height);
    }

    /// <summary>One of <see cref="Icons"/>, drawn sharply at any size.</summary>
    public static NSImage? OfIcon(string name, Rgb color)
    {
        if (!Drawn.TryGetValue((name, color), out var icon))
        {
            using var data = NSData.FromString(Icons.SvgOf(name, color));
            Drawn[(name, color)] = icon = new NSImage(data);
        }

        return icon;
    }

    /// <summary>Some icons beside each other, or null when there are none.</summary>
    public static NSImage? OfIcons(IReadOnlyList<(string Name, Rgb Color)> icons)
    {
        const int Side = Icons.Side;
        const int Space = 3;
        return icons.Count == 0 ? null : NSImage.ImageWithSize(new CGSize((icons.Count * (Side + Space)) - Space, Side), false, _ =>
        {
            foreach (var (i, (name, color)) in icons.Index())
            {
                OfIcon(name, color)?.Draw(new CGRect(i * (Side + Space), 0, Side, Side));
            }

            return true;
        });
    }

    /// <summary>One picture before another, each as high as the other. Either can be missing.</summary>
    public static NSImage? Beside(NSImage? first, NSImage? second)
    {
        if (first is null || second is null)
        {
            return first ?? second;
        }

        const int Side = 32;
        const int Space = 6;
        static NFloat WidthOf(NSImage image) => NFloat.Ceiling(image.Size.Width * Side / image.Size.Height);
        var (left, right) = (WidthOf(first), WidthOf(second));
        return NSImage.ImageWithSize(new CGSize(left + Space + right, Side), false, _ =>
        {
            first.Draw(new CGRect(0, 0, left, Side));
            second.Draw(new CGRect(left + Space, 0, right, Side));
            return true;
        });
    }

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
        return whole is null ? null : Round(whole);
    }

    /// <inheritdoc cref="Round(ReadOnlyMemory{byte})"/>
    public static NSImage? Round(CGImage whole)
    {
        var side = Math.Min(whole.Width, whole.Height);
        using var space = CGColorSpace.CreateSrgb();
        using var context = new CGBitmapContext(IntPtr.Zero, side, side, 8, side * 4, space, CGImageAlphaInfo.PremultipliedLast);
        context.AddEllipseInRect(new CGRect(0, 0, side, side));
        context.Clip();
        context.DrawImage(new CGRect((side - whole.Width) / 2, (side - whole.Height) / 2, whole.Width, whole.Height), whole);
        using var round = context.ToImage();
        return round is null ? null : new NSImage(round, new CGSize(side, side));
    }

    private static CGImage? Load(ReadOnlyMemory<byte> file, int largest, long most = PicturePages.MostPixels)
    {
        // Reading each of a hundred thousand frames would take minutes.
        file = MovingPicture.FirstOnly(file);
        if (!LinkPreviews.IsUsualPicture(file.Span))
        {
            return null;
        }

        using var data = NSData.FromArray(file.ToArray());
        using var source = CGImageSource.FromData(data);
        if (source is null || source.ImageCount == 0 || source.GetProperties(0) is not { PixelWidth: { } width, PixelHeight: { } height }
            || (long)width * height is var all && (all <= 0 || all > most))
        {
            return null;
        }

        return source.CreateThumbnail(0, new CGImageThumbnailOptions { CreateThumbnailFromImageAlways = true, CreateThumbnailWithTransform = true, MaxPixelSize = Math.Min(largest, Math.Max(width, height)) });
    }
}
