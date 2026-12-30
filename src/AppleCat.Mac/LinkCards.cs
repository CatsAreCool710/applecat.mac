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

/// <summary>A link, and the message that has it.</summary>
internal readonly record struct LinkAt(Conversation Where, ChatLine Line, string Target);

/// <summary>
/// The title and the picture behind a link, while the mouse points at it. The system's own tip says where
/// a link goes until there is more. For the keyboard, the menu of a message looks up its link.
/// </summary>
internal static class LinkCards
{
    private const int PictureWidth = 320;

    /// <summary>Whether the card already says where the link goes.</summary>
    public static bool Point(NSView view, LinkAt? at, CGPoint point) =>
        HoverCard.Point(view, at is { } its && its.Where.Network.App.Preferences.ShowsLinkCards ? at : null,
            new CGRect(point.X - 4, point.Y - 14, 8, 28), static async target =>
            {
                var found = await target.Where.Network.App.LinkPreviews.CardAsync(target.Where, target.Line, target.Target);
                return found is null ? null : Make(found, target.Target);
            });

    private static NSStackView Make(LinkPreview found, string target)
    {
        var card = Views.Column(4);
        if (!found.Image.IsEmpty && Pictures.Read(found.Image) is { Size: var size } picture && size.Width >= 1 && size.Height >= 1)
        {
            var share = NFloat.Min(1, NFloat.Min(PictureWidth / size.Width, PictureWidth * 9 / (NFloat)16 / size.Height));
            var view = new PictureView { Image = picture };
            view.WidthAnchor.ConstraintEqualTo(size.Width * share).Active = true;
            view.HeightAnchor.ConstraintEqualTo(size.Height * share).Active = true;
            card.AddArrangedSubview(view);
        }

        foreach (var text in new[] { found.Title, found.Site, target }.Where(t => t.Length > 0))
        {
            var label = HoverCard.Text(text);
            if (text == found.Title)
            {
                label.Font = Theme.Bold(Theme.Control);
            }

            card.AddArrangedSubview(label);
        }

        return card;
    }
}
