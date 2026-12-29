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

/// <summary>Someone's nick, and where it is in a view.</summary>
internal readonly record struct NickAt(Conversation Where, string Nick, CGRect Place);

/// <summary>
/// What is known about someone, while the mouse points at their nick. It never has the keyboard, and
/// VoiceOver doesn't come across it: Details in the menu of the nick has the same.
/// </summary>
internal static class NickCards
{
    /// <summary>How long (in seconds) the mouse has to stay there, about as long as with the system's own tips.</summary>
    private const double Wait = 0.7;

    private static NickAt? _at;
    private static NSTimer? _timer;
    private static NSPanel? _card;

    /// <summary>The mouse is at a nick now, or at nothing.</summary>
    public static void Point(NSView view, NickAt? at)
    {
        if (at is not { } its || !its.Where.Network.App.Preferences.ShowsNickCards)
        {
            Drop();
        }
        else if (at != _at)
        {
            Hide();
            _at = at;
            _timer = NSTimer.CreateScheduledTimer(Wait, _ => Show(view, its));
        }
    }

    /// <summary>Whatever the mouse pointed at, there is no card about it any more.</summary>
    public static void Hide()
    {
        Drop();
        LinkCards.Drop();
    }

    private static void Drop()
    {
        _timer?.Invalidate();
        HoverCard.Hide(_card);
        (_at, _timer, _card) = (null, null, null);
    }

    private static void Show(NSView view, NickAt at)
    {
        if (view.Window is not { IsKeyWindow: true, AttachedSheet: null } window)
        {
            Hide();
            return;
        }

        _card = HoverCard.Show(view, window, at.Place, Make(at));
    }

    private static NSStackView Make(NickAt at)
    {
        var network = at.Where.Network;
        var lines = NickCard.Of(at.Where, at.Nick);
        var name = HoverCard.Text(lines[0]);
        name.TextColor = (Theme.Rows.OfNick(network, at.Nick) ?? Theme.Colors.Text).ToColor();
        name.Font = NSFontManager.SharedFontManager.ConvertFont(Theme.Bold(Theme.Control), Theme.Control.PointSize * 1.15f);
        var top = Views.Row(8, name);
        if (Pictures.ReadRound(network.App.Avatars.Of(network, at.Nick)) is { } picture)
        {
            var view = new PictureView { Image = picture };
            var side = Theme.Control.PointSize * 3;
            view.WidthAnchor.ConstraintEqualTo(side).Active = true;
            view.HeightAnchor.ConstraintEqualTo(side).Active = true;
            top.InsertArrangedSubview(view, 0);
        }

        return Views.Column(3, [top, .. lines.Skip(1).Select(HoverCard.Text)]);
    }
}
