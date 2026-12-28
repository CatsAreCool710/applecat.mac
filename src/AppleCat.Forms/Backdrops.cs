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

namespace AppleCat.Forms;

/// <summary>
/// Makes the picture behind the messages. It is read and mixed with the background once, away from
/// the thread of the windows, and then it is as cheap to draw as any other.
/// </summary>
/// <typeparam name="T">What the system calls a picture.</typeparam>
/// <param name="read">The points of a picture, four bytes each: blue, green, red and alpha. It is made small while it is read, to <see cref="Widest"/>. Null when the system can't read it. Called on any thread.</param>
/// <param name="make">Makes a picture of such points, with a width and a height.</param>
public sealed class Backdrops<T>(Func<byte[], (byte[] Pixels, int Width, int Height)?> read, Func<byte[], int, int, T> make)
    where T : class
{
    /// <summary>It is behind text and faint, so more points wouldn't be seen.</summary>
    public const int Widest = 960;

    /// <summary>A photo from a camera is larger than what others send may be.</summary>
    public const long MostPixels = 120_000_000;

    private const long MostBytes = 60_000_000;

    /// <summary>As many as are kept. They are large.</summary>
    private const int Most = 4;

    private readonly Dictionary<(string Path, DateTime Written), Task<Source?>> _sources = [];
    private readonly List<(Look Look, T? Picture)> _made = [];

    /// <summary>What is kept of a picture, to mix it again.</summary>
    internal sealed record Source(byte[] Pixels, int Width, int Height, Rgb Darkest, Rgb Lightest);

    private sealed record Look(string Path, DateTime Written, WindowColors Colors, double Enough, int Percent);

    /// <summary>What is wrong with a file for the background, or null. An empty name is none.</summary>
    public string? WhyNot(string typed) =>
        Backdrop.PathOf(typed) is not { Length: > 0 } path ? null : Backdrop.WhyNot(typed) ?? (Read(path) is null ? "That file can't be read as a picture" : null);

    /// <summary>One list of messages.</summary>
    /// <param name="put">Puts a picture behind it, or takes it away.</param>
    /// <param name="tell">Tells the user that a picture can't be shown.</param>
    public sealed class Place(Backdrops<T> all, Action<T?> put, Action<string> tell)
    {
        private Look? _wanted;

        /// <summary>Gives it the picture that it should have now.</summary>
        /// <param name="path">The file, or nothing for none.</param>
        /// <param name="p">How strong it may be, and how much contrast the user needs.</param>
        public void Show(string path, Preferences p, WindowColors colors)
        {
            ArgumentNullException.ThrowIfNull(path);
            ArgumentNullException.ThrowIfNull(p);

            // High contrast goes before everything that is only nice to look at.
            var look = p.HasHighContrast || path.Length == 0 ? null : new Look(path, WrittenAt(path), colors, ReadableColors.Enough, p.BackgroundStrength);
            if (look == _wanted)
            {
                return;
            }

            _wanted = look;
            if (look is null)
            {
                put(null);
            }
            else if (all._made.Find(m => m.Look == look) is { Look: not null } made)
            {
                put(made.Picture);
            }
            else
            {
                _ = MakeAsync(look);
            }
        }

        private async Task MakeAsync(Look look)
        {
            var name = (look.Path, look.Written);
            var isNew = !all._sources.TryGetValue(name, out var reading);
            if (isNew)
            {
                if (all._sources.Count >= Most)
                {
                    all._sources.Clear();
                }

                all._sources[name] = reading = Task.Run(() => all.Read(look.Path));
            }

            var source = await reading!;
            var pixels = source is null ? null : await Task.Run(() => Mix(source, look.Colors, look.Enough, look.Percent));
            var picture = pixels is null ? null : all._made.Find(m => m.Look == look).Picture ?? all.Make(pixels, source!);
            if (all._made.TrueForAll(m => m.Look != look))
            {
                if (all._made.Count >= Most)
                {
                    all._made.RemoveAt(0);
                }

                all._made.Add((look, picture));
            }

            // Something else may be wanted by now.
            if (_wanted == look)
            {
                put(picture);
            }

            if (isNew && source is null)
            {
                // Once, and not for every window that has it.
                tell($"The background picture can't be shown: {Path.GetFileName(look.Path)}");
            }
        }
    }

    private T Make(byte[] pixels, Source source) => make(pixels, source.Width, source.Height);

    /// <summary>The same file can have another picture later.</summary>
    private static DateTime WrittenAt(string path)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path);
        }
        catch (Exception e) when (IsTrouble(e))
        {
            return default;
        }
    }

    private Source? Read(string path)
    {
        try
        {
            if (new FileInfo(path) is not { Exists: true, Length: > 0 and <= MostBytes } || read(File.ReadAllBytes(path)) is not var (pixels, width, height))
            {
                return null;
            }

            var (darkest, lightest) = Backdrop.RangeOf(pixels);
            return new(pixels, width, height, darkest, lightest);
        }
        catch (Exception e) when (IsTrouble(e))
        {
            return null;
        }
    }

    private static bool IsTrouble(Exception e) => e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OutOfMemoryException;

    /// <summary>The picture as strong as wanted, or as text allows. Null when nothing of it may be seen.</summary>
    internal static byte[]? Mix(Source source, WindowColors colors, double enough, int wanted)
    {
        var percent = Backdrop.PercentOf(wanted, colors, enough, source.Darkest, source.Lightest);
        if (percent == 0)
        {
            return null;
        }

        var pixels = (byte[])source.Pixels.Clone();
        Backdrop.Mix(pixels, colors.Back, percent);
        return pixels;
    }
}
