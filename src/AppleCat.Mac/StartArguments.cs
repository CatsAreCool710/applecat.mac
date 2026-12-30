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

internal static partial class Start
{
    public static string Folder(IReadOnlyList<string> args) => Read(args).Folder;

    public static (string Folder, bool IsChosen, List<string> Links) Read(IReadOnlyList<string> args)
    {
        string? folder = null;
        List<string> links = [];
        var options = true;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg == "--link")
            {
                // AppleCat hands links to another copy, one --link for each. No more options after them.
                options = false;
                if (++i < args.Count && args[i].Length > 0)
                {
                    links.Add(args[i]);
                }

                continue;
            }

            if (!options || !arg.StartsWith("--", StringComparison.Ordinal))
            {
                // macOS supplies its own arguments with one hyphen.
                continue;
            }

            if (arg != "--data" && !arg.StartsWith("--data=", StringComparison.Ordinal))
            {
                throw new ArgumentException($"AppleCat doesn't know the option {arg}.");
            }

            if (folder is not null)
            {
                throw new ArgumentException("Give --data only once. AppleCat opens one data folder at a time.");
            }

            var given = arg == "--data"
                ? ++i < args.Count && !args[i].StartsWith("--", StringComparison.Ordinal) ? args[i] : ""
                : arg["--data=".Length..];
            if (string.IsNullOrWhiteSpace(given))
            {
                throw new ArgumentException("Give a folder after --data.");
            }

            folder = Path.GetFullPath(given);
        }

        return (folder ?? Path.Combine(Home, "Library", "Application Support", "AppleCat"), folder is not null, links);
    }

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
}
