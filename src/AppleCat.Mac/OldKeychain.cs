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

using Security;

namespace AppleCat.Mac;

/// <summary>
/// The key as AppleCat kept it at first: as its own, so that macOS asked again after each update. It is
/// only read, and stays there.
/// </summary>
internal static class OldKeychain
{
    public static KeyAnswer Find(string account)
    {
        using var query = new SecRecord(SecKind.GenericPassword) { Service = SavedPlaces.Keychain, Account = account };
        using var found = SecKeyChain.QueryAsData(query, false, out var status);
        return status switch
        {
            SecStatusCode.Success when found?.ToArray() is { Length: 32 } key => new(key),
            SecStatusCode.Success or SecStatusCode.ItemNotFound => default,
            _ => new(null, status.ToString()),
        };
    }
}
