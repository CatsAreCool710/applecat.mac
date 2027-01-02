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

namespace AppleCat.Mac;

internal static class NotificationStatus
{
    /// <param name="wasAsked">The system was asked, and answered without asking the user.</param>
    public static string Describe(bool? allowed, bool banners, bool inList, bool wasAsked = false) => allowed switch
    {
        null when wasAsked => "macOS doesn't let AppleCat show notifications, and didn't ask you about it",
        true when !banners && !inList => "macOS lets AppleCat show notifications, but banners and the list are off in System Settings, Notifications, AppleCat",
        true => "macOS lets AppleCat show notifications",
        false => "macOS doesn't let AppleCat show notifications. System Settings, Notifications, AppleCat changes that",
        _ => "macOS hasn't been asked yet whether AppleCat may show notifications. It asks when AppleCat starts while its notifications are on, or when you turn them on",
    };

    /// <summary>What keeps the number from the icon in the Dock, or null. The system shows it only for a program that may have notifications with badges.</summary>
    public static string? OfNumber(bool? allowed, bool badges) => allowed switch
    {
        true when badges => null,
        true => "The number on the icon in the Dock isn't shown, because badges are off in System Settings, Notifications, AppleCat",
        _ => "Until macOS allows notifications, it doesn't show the number on the icon in the Dock either",
    };
}
