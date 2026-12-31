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
using AppleCat.Core.Extensions;
using AppleCat.Irc.Protocol;

namespace AppleCat.Mac;

internal static partial class Start
{
    /// <summary>Asks the one that is running to end. No link looks like that.</summary>
    public const string QuitText = "--quit";

    /// <summary>What <c>--help</c> says.</summary>
    public const string Usage = $"""
        Usage: AppleCat [OPTION]... [irc: LINK or PACKAGE]

        {StartOptions.Usage}
          --data FOLDER  keeps settings, history and passwords in that folder
          --quiet        starts without a window. --background is the same
          --quit         closes the AppleCat that is running
          -v, --version  says which version this is
          -h, --help     says this
        """;

    public static string Folder(IReadOnlyList<string> args) => Read(args).Folder;

    /// <summary>For the options that are the same on every system, and <c>--link</c>.</summary>
    /// <exception cref="FormatException">One is wrong, and the message says what.</exception>
    public static (string Folder, bool IsChosen, List<string> Links, StartOptions Options) Read(IReadOnlyList<string> args)
    {
        List<string> links = [], own = [];
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            var hasNext = i + 1 < args.Count && !args[i + 1].StartsWith('-');
            if (arg == "--link")
            {
                // AppleCat hands links to another copy, one --link for each. No more options after them.
                for (; i + 1 < args.Count && args[i] == "--link"; i += 2)
                {
                    if (args[i + 1].Length > 0)
                    {
                        links.Add(args[i + 1]);
                    }
                }

                break;
            }

            if (!arg.StartsWith('-'))
            {
                // A link or package. Nothing after it is an option.
                own.AddRange(args.Skip(i));
                break;
            }

            // macOS supplies its own arguments with one hyphen, and a value after some of them.
            if (arg.StartsWith("--", StringComparison.Ordinal) || arg is "-c" or "-n" or "-h" or "-?" or "-v")
            {
                own.Add(arg);
                if (hasNext && !arg.Contains('=', StringComparison.Ordinal))
                {
                    own.Add(args[++i]);
                }
            }
            else if (hasNext && !IsItem(args[i + 1]))
            {
                i++;
            }
        }

        var options = StartOptions.Read(own, text => IsItem(text) ? IrcLink.Parse(text) is null ? Path.GetFullPath(text) : text : null);
        return (options.Folder ?? Path.Combine(Home, "Library", "Application Support", "AppleCat"), options.Folder is not null || options.IsTemporary,
            [.. options.Items.Take(1), .. links], options);
    }

    private static bool IsItem(string text) =>
        IrcLink.Parse(text) is not null || (text.EndsWith(ExtensionPackage.Ending, StringComparison.OrdinalIgnoreCase) && File.Exists(text));

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
}
