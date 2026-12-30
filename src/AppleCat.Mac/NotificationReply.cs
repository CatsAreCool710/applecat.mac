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

internal enum NotificationReply
{
    Ignore,
    Known,
    Show,
    Copy,
}

internal static class NotificationChoice
{
    public static NotificationReply OnResponse(bool known, string action, string text) =>
        action.Length == 0 ? NotificationReply.Ignore
        : known ? NotificationReply.Known
        : text.Length > 0 ? NotificationReply.Copy
        : NotificationReply.Show;
}

/// <summary>Which notifications this data folder showed before this start.</summary>
internal sealed class NotificationIds
{
    private readonly string _folder;
    private readonly string _run;

    private NotificationIds(Guid id)
    {
        _folder = $"{id}.";
        _run = $"{_folder}{Guid.NewGuid()}.";
    }

    public static async Task<NotificationIds> OpenAsync(string folder)
    {
        // This belongs to this folder alone. It doesn't go into a backup of the settings.
        var file = Path.Combine(folder, "notification-id.txt");
        try
        {
            if (File.Exists(file) && Guid.TryParse(await File.ReadAllTextAsync(file), out var id))
            {
                return new(id);
            }

            id = Guid.NewGuid();
            await File.WriteAllTextAsync(file, id.ToString());
            return new(id);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            return new(Guid.NewGuid());
        }
    }

    public string Next() => $"{_run}{Guid.NewGuid()}";

    public string[] Earlier(IEnumerable<string> ids) => [.. ids.Where(id =>
        id.StartsWith(_folder, StringComparison.Ordinal) && !id.StartsWith(_run, StringComparison.Ordinal))];
}
