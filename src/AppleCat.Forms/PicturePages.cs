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

/// <summary>A picture, with what is in it for those who don't see it.</summary>
public sealed class PictureField(string about, ReadOnlyMemory<byte> image) : Field(Escape(about))
{
    public ReadOnlyMemory<byte> Image { get; } = image;

    /// <summary>As large as it is, with bars to scroll by, and not made to fit.</summary>
    public bool IsFull
    {
        get;
        set => Set(ref field, value);
    }

    /// <summary>It has several frames, and a switch beside it to have them move.</summary>
    public bool CanMove { get; init; }

    /// <summary>That switch is on.</summary>
    public bool Plays
    {
        get;
        set => Set(ref field, value);
    }
}

/// <summary>The window of a picture: one of a link, or one that a script shows.</summary>
public static class PicturePages
{
    /// <summary>What a harmless file could otherwise unfold to.</summary>
    public const long MostPixels = 40_000_000;

    /// <summary>
    /// Whether a file is one of the usual pictures on the web: PNG, JPEG, GIF, or WebP. The system may read many
    /// more, down to ones that nobody uses any longer, and a file from a stranger shouldn't get that far.
    /// </summary>
    public static bool IsUsual(ReadOnlySpan<byte> file) =>
        file.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]) || file.StartsWith("GIF87a"u8) || file.StartsWith("GIF89a"u8)
        || file.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])
        || (file.Length >= 12 && file.StartsWith("RIFF"u8) && file[8..12].SequenceEqual("WEBP"u8));

    /// <summary>Whether a line has a picture, or a link that may go to one.</summary>
    public static bool Has(ChatLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return !line.IsDeleted && (Below(line).Any() || LinkPreviews.LinkIn(line) is not null);
    }

    /// <summary>What a screen reader reads for a message, with what its link goes to.</summary>
    public static string SpokenOf(ChatLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var said = line.ToString();

        // What people write has it already, and what a script prints doesn't.
        return line is { IsDeleted: false, Preview.Spoken: { Length: > 0 } behind } && !said.Contains(behind, StringComparison.CurrentCultureIgnoreCase) ? $"{said}, {behind}" : said;
    }

    /// <summary>The pictures to show below a message.</summary>
    public static IEnumerable<LinkPreview> Below(ChatLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.IsDeleted ? [] : (line.Preview is { } first ? line.MorePictures.Insert(0, first) : line.MorePictures).Where(p => !p.Image.IsEmpty);
    }

    /// <summary>One of those, for its own window.</summary>
    public static ShownPicture Shown(LinkPreview picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return new(picture.Title.Length > 0 ? picture.Title : "Picture", picture.PictureText, picture.Image, picture.Target);
    }

    /// <summary>How large a picture is in the list: never larger than it is, and at most as wide as the setting and nine sixteenths of that high.</summary>
    /// <param name="room">How wide the list is, or 0 when that isn't known.</param>
    public static (int Width, int Height) SizeBelow(int width, int height, int most, int room)
    {
        var widest = room > 0 ? Math.Min(most, room) : most;
        var scale = Math.Min(1, Math.Min(widest / (double)width, most * 9 / 16d / height));
        return (Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)));
    }

    /// <param name="browse">Opens the page that it belongs to.</param>
    /// <param name="motion">When the user wants pictures to move.</param>
    public static Pages Of(IDialogs dialogs, ShownPicture picture, Action<string> browse, Motion motion = Motion.Never)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(picture);
        return Pages.Reading(picture.Title, f =>
        {
            f.Note(picture.Text.Length > 0 ? Field.Escape(picture.Text) : "Nothing says what is in this picture.");
            var moves = motion != Motion.Never && !dialogs.ReducesMotion && MovingPicture.Read(picture.Image.Span) is not null;
            var shown = f.Add(new PictureField(picture.Text.Length > 0 ? picture.Text : "Picture", picture.Image) { CanMove = moves, Plays = moves && motion == Motion.Always });
            if (moves)
            {
                var play = f.Check("_Play", shown.Plays);
                play.Changed += () => shown.Plays = play.Value;
            }

            var full = f.Check("_Full size", false);
            full.Changed += () => shown.IsFull = full.Value;
            List<ButtonAction> buttons =
            [
                new("Cop_y picture", () =>
                {
                    if (!dialogs.CopyPicture(picture.Image, "Copied"))
                    {
                        dialogs.Say("This picture can't be copied");
                    }
                }),
                new("_Save picture…", () => SaveAsync(dialogs, picture)),
            ];
            if (picture.Link is { } link)
            {
                buttons.Add(new("Open _link", () => browse(link)));
            }

            f.Buttons([.. buttons]);
        });
    }

    private static async Task SaveAsync(IDialogs dialogs, ShownPicture picture)
    {
        var name = string.Concat(Wording.Shorten(picture.Title, 80).Split(Path.GetInvalidFileNameChars())).Trim(' ', '.', '…');
        if (await dialogs.SaveFileAsync("Save picture", (name.Length > 0 ? name : "Picture") + EndingOf(picture.Image.Span)) is not { } path)
        {
            return;
        }

        try
        {
            await Task.Run(() => CompleteFile.Write(path, file => file.Write(picture.Image.Span)));
            dialogs.Say("Saved");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await dialogs.TellAsync("The picture couldn't be saved: " + e.Message);
        }
    }

    /// <summary>What the name of a file with this picture ends in, by how it starts.</summary>
    internal static string EndingOf(ReadOnlySpan<byte> file) => file switch
    {
        [0xFF, 0xD8, ..] => ".jpg",
        [(byte)'G', (byte)'I', (byte)'F', ..] => ".gif",
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', ..] => ".webp",
        _ => ".png",
    };
}
