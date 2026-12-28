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
/// The colors of conversations and people in lists and tabs: what is new, the color of a network, and those
/// that the user gave to nicks. They only repeat what the text of the row says.
/// </summary>
/// <param name="more">What rows can be on besides, where the system draws it in colors of its own.</param>
public sealed class RowColors(Preferences preferences, WindowColors colors, params Rgb[] more)
{
    private readonly Rgb[] _behind = [colors.Back, colors.Selected, .. more];

    private double Enough => preferences.HasHighContrast ? ReadableColors.Strong : ReadableColors.Enough;

    /// <summary>The color for what is new in a conversation, or null for that of all text.</summary>
    public Rgb? Of(ActivityKind kind) => ChatColors.OfActivity(preferences, kind, colors) is { } its ? Fit(its, Enough) : null;

    /// <summary>The color that the user gave a nick, or null for that of all text.</summary>
    public Rgb? OfNick(ChatNetwork? network, string nick) => network?.ColorOf(nick) is { } its ? Fit(its, Enough) : null;

    /// <summary>The mark at the side of a conversation, in the color of its network. Null without one.</summary>
    public Rgb? MarkOf(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return conversation.Kind == ConversationKind.Window ? null : conversation.Network.MarkOn(colors) is { } its ? Fit(its, ReadableColors.Mark) : null;
    }

    /// <summary>Any color as text on the usual background, for an example of it.</summary>
    public Rgb Fit(Rgb color) => Fit(color, Enough);

    /// <summary>
    /// Brings a color nearer to that of the text, until it stands out on all there can be behind it. The
    /// text does, so there is always an end to it.
    /// </summary>
    private Rgb Fit(Rgb color, double enough)
    {
        const int Steps = 20;
        for (var i = 0; i < Steps; i++)
        {
            var its = ReadableColors.Mix(color, colors.Text, i / (double)Steps);
            if (_behind.All(b => ReadableColors.Contrast(b, its) >= enough))
            {
                return its;
            }
        }

        return colors.Text;
    }
}
