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

/// <summary>What AppleCat's things are called where macOS keeps them. With another name they wouldn't be found again.</summary>
internal static class SavedPlaces
{
    /// <summary>The key for the passwords, in the keychain.</summary>
    public const string KeychainKey = "AppleCat passwords";

    /// <summary>The same key, where it was at first.</summary>
    public const string Keychain = "AppleCat";

    /// <summary>The folder with the data that links open with, among the defaults of the app.</summary>
    public const string LinksFolder = "LinksFolder";
}
