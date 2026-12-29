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
    /// <summary>How long (in seconds) the mouse has to stay there before anything is looked up.</summary>
    private const double Wait = 0.7;
    private const int PictureWidth = 320;

    private static LinkAt? _at;
    private static NSTimer? _timer;
    private static NSPanel? _card;

    /// <summary>The mouse is at a link now, or at nothing.</summary>
    /// <param name="point">Where it is in the view.</param>
    /// <returns>Whether there is a card, which says where the link goes too.</returns>
    public static bool Point(NSView view, LinkAt? at, CGPoint point)
    {
        if (at is not { } its || !its.Where.Network.App.Preferences.ShowsLinkCards)
        {
            Drop();
        }
        else if (at != _at)
        {
            Drop();
            _at = at;
            _timer = NSTimer.CreateScheduledTimer(Wait, timer => _ = AskAsync(view, its, point));
        }

        return _card is not null;
    }

    public static void Drop()
    {
        _timer?.Invalidate();
        HoverCard.Hide(_card);
        (_at, _timer, _card) = (null, null, null);
    }

    private static async Task AskAsync(NSView view, LinkAt at, CGPoint point)
    {
        // The mouse may be somewhere else by the time that it is there.
        if (await at.Where.Network.App.LinkPreviews.CardAsync(at.Where, at.Line, at.Target) is { } found && _at == at && _card is null
            && view.Window is { IsKeyWindow: true, AttachedSheet: null } window)
        {
            view.ToolTip = null;
            _card = HoverCard.Show(view, window, new CGRect(point.X - 4, point.Y - 14, 8, 28), Make(found, at.Target));
        }
    }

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
