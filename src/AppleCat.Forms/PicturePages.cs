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
}

/// <summary>The window of a picture: one of a link, or one that a script shows.</summary>
public static class PicturePages
{
    /// <summary>What a harmless file could otherwise unfold to.</summary>
    public const long MostPixels = 40_000_000;

    /// <summary>Whether a line has a picture, or a link that may go to one.</summary>
    public static bool Has(ChatLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return !line.IsDeleted && (line.Preview is { Image.IsEmpty: false } || LinkPreviews.LinkIn(line) is not null);
    }

    /// <param name="browse">Opens the page that it belongs to.</param>
    public static Pages Of(IDialogs dialogs, ShownPicture picture, Action<string> browse)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return Pages.Reading(picture.Title, f =>
        {
            f.Note(picture.Text.Length > 0 ? Field.Escape(picture.Text) : "Nothing says what is in this picture.");
            f.Add(new PictureField(picture.Text.Length > 0 ? picture.Text : "Picture", picture.Image));
            List<ButtonAction> buttons = [new("_Save picture…", () => SaveAsync(dialogs, picture))];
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
            await File.WriteAllBytesAsync(path, picture.Image);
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
