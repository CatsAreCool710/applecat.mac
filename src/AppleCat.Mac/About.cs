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

using System.Reflection;
using System.Runtime.InteropServices;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>The version, who made it, and what it is made with.</summary>
internal static class About
{
    private static readonly string[] Parts =
    [
        "AppleCat, copyright 2026 Jeremiah Ticket, GPL-3.0 or later",
        ".NET, copyright .NET Foundation and Contributors, MIT",
        "Acornima, copyright Adam Simon, BSD-3-Clause",
        "BouncyCastle.Cryptography, copyright Legion of the Bouncy Castle Inc., MIT",
        "CommunityToolkit.Mvvm, copyright .NET Foundation and Contributors, MIT",
        "Emoji names, copyright Unicode, Inc., Unicode-3.0",
        "Jint, copyright Sebastien Ros, BSD-2-Clause",
        "libotr, copyright Ian Goldberg, David Goulet and others, LGPL-2.1",
        "Markdig, copyright Alexandre Mutel, BSD-2-Clause",
        "Microsoft.Data.Sqlite, copyright Microsoft Corporation, MIT",
        "Microsoft.macOS, copyright .NET Foundation and Contributors, MIT",
        "MimeMapping, copyright Matthew Little, MIT",
        "Sounds, by Jeremiah Ticket and Storm Dragon",
        "SQLitePCLRaw, copyright SourceGear, LLC, Apache-2.0. SQLite itself is in the public domain",
    ];

    public static Pages Make(string folder)
    {
        var whole = typeof(About).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        var commit = whole.IndexOf('+', StringComparison.Ordinal) is > 0 and var at ? whole[(at + 1)..] : "";
        var pages = new Pages("About AppleCat") { IsReading = true };
        var form = new Form();
        form.Add(new TextField("_Version", $"AppleCat {ChatApp.Version}{(commit.Length >= 7 ? $" ({commit[..7]})" : "")}\n{RuntimeInformation.FrameworkDescription}, {RuntimeInformation.OSDescription}")
        {
            HasLines = true,
            IsReadOnly = true,
        });
        form.Note("An IRC client for macOS. AppleCat is free software under the GNU General Public License, version 3 or later. It comes without any warranty.");
        form.Note(Field.Escape($"Settings and history: {folder}"));
        form.Add(new ListField("_Made with")).Fill(Parts, 0);
        pages.Add("", form);
        return pages;
    }
}
