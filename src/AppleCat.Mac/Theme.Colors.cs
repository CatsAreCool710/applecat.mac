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

/// <summary>What is worked out from the user's colors. The other part gives it to AppKit, and this one is tested without a Mac.</summary>
internal static partial class Theme
{
    /// <summary>The user has colors for more than the messages, or wants high contrast.</summary>
    public static bool Follows(Preferences p) => p.HasHighContrast || p.ColorTheme is not null || ChatColors.Window.Any(c => ChatColors.OwnOf(p, c.Name) is not null);

    /// <summary>
    /// The background that messages are hardest to read on. What can be read there can be read on the
    /// others, when a row is selected, shaded or a mention.
    /// </summary>
    public static Rgb Hardest(Preferences p, WindowColors colors, bool isMention)
    {
        IEnumerable<Rgb> all = [colors.Selected, colors.Back];
        all = isMention ? all.Append(colors.Mention) : p.ShadesRows ? all.Append(colors.Shade) : all;
        return all.MinBy(b => ReadableColors.Contrast(b, colors.IsDark ? Rgb.White : Rgb.Black));
    }

    /// <summary>One of the colors of chat, for what is in the lists beside the messages.</summary>
    public static Rgb Chat(Preferences p, WindowColors colors, string name) => ChatColors.Of(p, ChatColors.All.First(c => c.Name == name), colors.IsDark, colors.Selected);

    /// <summary>The color of plain text in messages, or of what is less important, such as the time.</summary>
    /// <param name="behind">The background it has to be readable on.</param>
    public static Rgb InMessages(Preferences p, WindowColors colors, Rgb behind, bool isTime = false)
    {
        var name = isTime && (!p.HasFullContrast || ChatColors.OwnOf(p, "time") is not null) ? "time" : "text";
        return ChatColors.Of(p, ChatColors.All.First(c => c.Name == name), colors.IsDark, behind);
    }
}
