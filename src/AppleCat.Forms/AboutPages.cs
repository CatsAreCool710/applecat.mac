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

namespace AppleCat.Forms;

/// <summary>One thing that is in AppleCat, or that it needs.</summary>
/// <param name="License">Its text is in a file of that name in the folder Licenses.</param>
/// <param name="IsOfSystem">It comes with the system, and so does its license.</param>
public sealed record MadeWith(string Name, string By, string License, bool IsOfSystem = false)
{
    /// <summary>The name of the file with its license, where the license alone isn't enough: that of a font names whoever made it.</summary>
    public string File { get; init; } = License;

    public override string ToString() => $"{Name}, {License}{(IsOfSystem ? ", comes with the system" : "")}";
}

/// <summary>The version, who made it, and what it is made with, with every license.</summary>
public static class AboutPages
{
    /// <summary>What every AppleCat that has these windows is made with. Its system adds more.</summary>
    private static readonly MadeWith[] Everywhere =
    [
        new(".NET", "Copyright © .NET Foundation and Contributors", "MIT"),
        new("Acornima", "Copyright © Adam Simon", "BSD-3-Clause"),
        new("AngleSharp", "Copyright © 2013-2027 AngleSharp", "MIT"),
        new(OwnFonts.LowVision, "Copyright © 2020 Braille Institute of America, Inc.", "OFL-1.1") { File = "OFL-1.1-Atkinson-Hyperlegible" },
        new("BouncyCastle.Cryptography", "Copyright © 2000-2026 Legion of the Bouncy Castle Inc.", "MIT"),
        new("CommunityToolkit.Mvvm", "Copyright © .NET Foundation and Contributors", "MIT"),
        new("Emoji names", "Copyright © Unicode, Inc.", "Unicode-3.0"),
        new("ExifLibNet", "Copyright © Özgür Özçıtak", "MIT"),
        new("Jint", "Copyright © Sebastien Ros", "BSD-2-Clause"),
        new("Markdig", "Copyright © Alexandre Mutel", "BSD-2-Clause"),
        new("MetadataExtractor", "Copyright © Drew Noakes", "Apache-2.0"),
        new("Meziantou.Framework.Unicode", "Copyright © Gérald Barré", "MIT"),
        new("Microsoft.Data.Sqlite", "Copyright © Microsoft Corporation", "MIT"),
        new("MimeMapping", "Copyright © Matthew Little", "MIT"),
        new("NuGet.Versioning", "Copyright © Microsoft Corporation", "Apache-2.0"),
        new("Sounds", "By Jeremiah Ticket and Storm Dragon. Those that aren't under this license are under AppleCat's own.", "WTFPL"),
        new(OwnFonts.Dyslexia, "Copyright © 2019 Abbie Gonzalez, with Reserved Font Name OpenDyslexic", "OFL-1.1") { File = "OFL-1.1-OpenDyslexic" },
        new("SQLitePCLRaw", "Copyright © 2014-2025 SourceGear, LLC. The SQLite library itself is in the public domain.", "Apache-2.0"),
        new("XmpCore", "Copyright © Adobe Systems Incorporated, and Drew Noakes for .NET", "BSD-3-Clause"),
    ];

    /// <param name="system">What AppleCat is for, such as Linux.</param>
    /// <param name="folder">Where the settings and history are.</param>
    /// <param name="more">What only this system's AppleCat is made with.</param>
    /// <param name="licenses">The folder with the texts of the licenses.</param>
    public static Pages Make(IDialogs dialogs, ChatApp app, string system, string folder, IEnumerable<MadeWith> more, string licenses)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        MadeWith[] parts = [new("AppleCat", "Copyright © 2026 Jeremiah Ticket", "GPL-3.0"), .. Everywhere.Concat(more).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
        var form = new Form();
        form.Reading("_Version", Version);
        form.Note($"An IRC client for {Field.Escape(system)}. AppleCat is free software under the GNU General Public License, version 3 or later. It comes without any warranty.");
        form.Note(Field.Escape($"Settings and history: {folder}"));
        var list = form.Add(new ListField("_Made with"));
        list.Fill(parts.Select(p => p.ToString()), 0);
        async Task ShowAsync()
        {
            if (parts.ElementAtOrDefault(list.Selected) is not { } part)
            {
                return;
            }

            if (TextOf(part, licenses) is { } text)
            {
                dialogs.ShowText($"License of {part.Name}", text);
            }
            else
            {
                await dialogs.TellAsync($"The file {part.File}.txt is missing in {licenses}.");
            }
        }

        list.Chosen = ShowAsync;
        form.Buttons(
            new ButtonAction("Show _license", ShowAsync),
            new ButtonAction("C_opy version", () => dialogs.Copy(Version, "Copied")),
            new ButtonAction("_Debug report…", () => MorePages.ShowDebugReport(dialogs, app)),
            new ButtonAction("Open data _folder", () => dialogs.OpenPath(folder)));
        var pages = new Pages("About AppleCat") { IsReading = true };
        pages.Add("", form);
        return pages;
    }

    /// <summary>What to tell when something is wrong: the versions of AppleCat, .NET and the system.</summary>
    public static string Version
    {
        get
        {
            // After a plus, it has the commit it was made from.
            var whole = (Assembly.GetEntryAssembly() ?? typeof(AboutPages).Assembly).GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
            var commit = whole.IndexOf('+', StringComparison.Ordinal) is > 0 and var at ? whole[(at + 1)..] : "";
            return $"AppleCat {ChatApp.Version}{(commit.Length >= 7 ? $" ({commit[..7]})" : "")}\n{RuntimeInformation.FrameworkDescription}, {RuntimeInformation.OSDescription}";
        }
    }

    /// <summary>Who made something, and its license, or null when that file is gone.</summary>
    private static string? TextOf(MadeWith part, string licenses)
    {
        var file = Path.Combine(licenses, part.File + ".txt");
        var about = $"{part.Name}\n{part.By}\n\n";
        return part.IsOfSystem ? $"{about}It is under the license {part.License}. It comes with the system, and so does the text of its license."
            : File.Exists(file) ? about + File.ReadAllText(file) : null;
    }
}
