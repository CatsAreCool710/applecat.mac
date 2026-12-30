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

/// <summary>How it went to ask whether AppleCat may show notifications.</summary>
internal enum NotificationAnswer
{
    Allowed,

    /// <summary>The user was asked just now, and doesn't want any.</summary>
    Refused,

    /// <summary>They are off in System Settings since before. The system never asks a second time.</summary>
    Blocked,

    /// <summary>The system said no without asking anybody, as it can for a program that Apple doesn't know.</summary>
    NotAsked,
}

internal static class NotificationAnswers
{
    /// <summary>Nobody finds the question and answers it in less.</summary>
    private static readonly TimeSpan _quickest = TimeSpan.FromSeconds(1);

    /// <param name="before">Whether they were allowed before this, or null when nobody had been asked.</param>
    /// <param name="isAllowed">What the system answered.</param>
    /// <param name="took">How long that took.</param>
    public static NotificationAnswer Of(bool? before, bool isAllowed, TimeSpan took) =>
        isAllowed ? NotificationAnswer.Allowed
        : before == false ? NotificationAnswer.Blocked
        : took < _quickest ? NotificationAnswer.NotAsked
        : NotificationAnswer.Refused;
}
