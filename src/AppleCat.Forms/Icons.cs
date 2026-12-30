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
/// Pictures drawn from shapes, so that they are sharp at any size and on any screen, and have the
/// color of the text beside them. Each has a form of its own, so none is told apart by its color
/// alone. What they mean is always there in words too, so a screen reader doesn't come across them.
/// </summary>
public static class Icons
{
    /// <summary>Each shape fills a square of this size.</summary>
    public const int Side = 16;

    /// <summary>Written as paths in SVG are. Where two parts lie over each other there is a hole.</summary>
    private static readonly Dictionary<string, string> Shapes = new()
    {
        // A crown, a star, a shield, half a shield, a speech bubble, a dot, a diamond and a robot.
        ["owner"] = "M1,14 V4 L5,8 L8,2 L11,8 L15,4 V14 Z",
        ["admin"] = "M8,0.8 L10.2,5.6 L15.4,6.2 L11.5,9.7 L12.6,14.8 L8,12.2 L3.4,14.8 L4.5,9.7 L0.6,6.2 L5.8,5.6 Z",
        ["op"] = "M8,1 L14,3 V8 C14,12 11,14 8,15 C5,14 2,12 2,8 V3 Z",
        ["halfop"] = "M8,1 L14,3 V8 C14,12 11,14 8,15 C5,14 2,12 2,8 V3 Z M8,3 L12.3,4.4 V8 C12.3,11 10.3,12.4 8,13.2 Z",
        ["voice"] = "M1.5,2 H14.5 V11 H8.5 L4.5,15 V11 H1.5 Z",
        ["other"] = "M8,3 A5,5 0 1 1 7.99,3 Z",
        ["operator"] = "M8,0.5 L15.5,8 L8,15.5 L0.5,8 Z M8,5 L11,8 L8,11 L5,8 Z",
        ["bot"] = "M7.2,1 H8.8 V4 H14 V14 H2 V4 H7.2 Z M4.5,7 H6.5 V9.5 H4.5 Z M9.5,7 H11.5 V9.5 H9.5 Z",

        // Arrows in and out, a cross, no entry, sliders, lines of text, arrows both ways, an envelope, a warning.
        ["join"] = "M1,7 H9 V3.5 L15,8 L9,12.5 V9 H1 Z",
        ["part"] = "M15,7 H7 V3.5 L1,8 L7,12.5 V9 H15 Z",
        ["quit"] = "M3.5,2 L8,6.5 L12.5,2 L14,3.5 L9.5,8 L14,12.5 L12.5,14 L8,9.5 L3.5,14 L2,12.5 L6.5,8 L2,3.5 Z",
        ["kick"] = "M8,1 A7,7 0 1 1 7.99,1 Z M4,7 H12 V9 H4 Z",
        ["mode"] = "M1,3 H9 V1.5 H11 V3 H15 V5 H11 V6.5 H9 V5 H1 Z M1,11 H4 V9.5 H6 V11 H15 V13 H6 V14.5 H4 V13 H1 Z",
        ["topic"] = "M1,2 H15 V4 H1 Z M1,7 H15 V9 H1 Z M1,12 H10 V14 H1 Z",
        ["nick"] = "M1,4 H10 V1.5 L15,5 L10,8.5 V6 H1 Z M15,10 H6 V7.5 L1,11 L6,14.5 V12 H15 Z",
        ["invite"] = "M1,3 H15 V13 H1 Z M2.5,4.5 L8,9 L13.5,4.5 V5.9 L8,10.6 L2.5,5.9 Z",
        ["error"] = "M8,1 L15.5,15 H0.5 Z M7.2,6 H8.8 V10.5 H7.2 Z M7.2,11.7 H8.8 V13.3 H7.2 Z",
        ["lock"] = "M2.5,7 H4 V5 A4,4 0 0 1 12,5 V7 H13.5 V15 H2.5 Z M6,7 H10 V5 A2,2 0 0 0 6,5 Z",

        // Two servers, the sign of a channel, a person and a window.
        ["network"] = "M1,2 H15 V7 H1 Z M3,4 H5 V5 H3 Z M1,9 H15 V14 H1 Z M3,11 H5 V12 H3 Z",
        ["channel"] = "M5,1.5 H6.7 L6.2,5 H9.9 L10.4,1.5 H12.1 L11.6,5 H14.5 V6.7 H11.4 L11,9.3 H14 V11 H10.7 L10.2,14.5 H8.5 L9,11 H5.3 L4.8,14.5 H3.1 L3.6,11 H1 V9.3 H3.8 L4.2,6.7 H1.5 V5 H4.5 Z M5.9,6.7 L5.5,9.3 H9.3 L9.7,6.7 Z",
        ["chat"] = "M8,1 A3.5,3.5 0 1 1 7.99,1 Z M1.5,15 C1.5,10.5 4.5,9 8,9 C11.5,9 14.5,10.5 14.5,15 Z",
        // An arrow back, a smiling face, two sheets and three dots.
        ["reply"] = "M7,2 V5.5 C12,5.5 15,8.5 15,14 C13,11 11,10 7,10 V13.5 L1,7.8 Z",
        ["react"] = "M8,1 A7,7 0 1 1 7.99,1 Z M8,2.6 A5.4,5.4 0 1 0 8.01,2.6 Z M5,5.5 H6.7 V7.5 H5 Z M9.3,5.5 H11 V7.5 H9.3 Z M4.5,9 H11.5 C11,11.5 9.5,12.3 8,12.3 C6.5,12.3 5,11.5 4.5,9 Z",
        ["copy"] = "M5,1 H15 V11 H5 Z M6.5,2.5 V9.5 H13.5 V2.5 Z M1,5 H4 V12 H11 V15 H1 Z",
        ["more"] = "M1,6.5 H4 V9.5 H1 Z M6.5,6.5 H9.5 V9.5 H6.5 Z M12,6.5 H15 V9.5 H12 Z",
        ["window"] = "M1,2 H15 V14 H1 Z M2.5,5 H13.5 V12.5 H2.5 Z",
    };

    public static IEnumerable<string> Names => Shapes.Keys;

    public static string PathOf(string name) => Shapes[name];

    /// <summary>The icon as a file.</summary>
    public static string SvgOf(string name, Rgb color) =>
        $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{Side}\" height=\"{Side}\" viewBox=\"0 0 {Side} {Side}\"><path fill=\"#{color.R:X2}{color.G:X2}{color.B:X2}\" fill-rule=\"evenodd\" d=\"{Shapes[name]}\"/></svg>";

    public static string Of(Role role) => role switch
    {
        Role.Owner => "owner",
        Role.Admin => "admin",
        Role.Op => "op",
        Role.Halfop => "halfop",
        Role.Voice => "voice",
        Role.ServerOperator => "operator",
        Role.Bot => "bot",
        _ => "other",
    };

    /// <summary>The icon of an event, or null for lines that have none.</summary>
    public static string? Of(ChatLine line) => line.Kind switch
    {
        LineKind.Error => "error",
        LineKind.Day => null,
        _ when (line.Level & Levels.Joins) != 0 => "join",
        _ when (line.Level & Levels.Parts) != 0 => "part",
        _ when (line.Level & Levels.Quits) != 0 => "quit",
        _ when (line.Level & Levels.Kicks) != 0 => "kick",
        _ when (line.Level & Levels.Modes) != 0 => "mode",
        _ when (line.Level & Levels.Topics) != 0 => "topic",
        _ when (line.Level & Levels.Nicks) != 0 => "nick",
        _ when (line.Level & Levels.Invites) != 0 => "invite",
        _ => null,
    };

    /// <summary>The icon of a row in the list. The one Status window for all networks is a buffer of AppleCat's, and has the icon of a network.</summary>
    public static string Of(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return conversation.IsStatus ? "network" : Of(conversation.Kind);
    }

    public static string Of(ConversationKind kind) => kind switch
    {
        ConversationKind.Server => "network",
        ConversationKind.Channel => "channel",
        ConversationKind.Chat or ConversationKind.Direct => "chat",
        _ => "window",
    };
}
