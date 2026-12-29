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

using System.Globalization;
using AppleCat.Core;

namespace AppleCat.Forms;

/// <summary>The files of the fonts that come with AppleCat, which nobody has to install.</summary>
public static class FontFiles
{
    private static readonly Dictionary<string, string> _faces = [];

    /// <summary>Where they are. A program that keeps them elsewhere says so before its first window.</summary>
    public static string Folder { get; set; } = Path.Combine(AppContext.BaseDirectory, "Fonts");

    /// <summary>All of them that are there.</summary>
    public static IReadOnlyList<string> All => [.. OwnFonts.All.Select(OwnFonts.FilesOf).OfType<OwnFontFiles>().SelectMany(f => f.All.Select(n => PathOf(f, n))).Where(File.Exists)];

    /// <summary>
    /// What a web page needs to have one of them. It is written into the page, since the page is shown by
    /// a process of its own, which doesn't have the fonts that this one loaded. Nothing for any other font.
    /// </summary>
    internal static string Faces(string name)
    {
        if (OwnFonts.Find(name) is not { } own || OwnFonts.FilesOf(own) is not { } files)
        {
            return "";
        }

        if (!_faces.TryGetValue(own, out var css))
        {
            // Pages have hardly anything in italics, and what they have can be slanted.
            _faces[own] = css = Face(own, 400, PathOf(files, files.Regular)) + Face(own, 700, PathOf(files, files.Bold));
        }

        return css;
    }

    private static string PathOf(OwnFontFiles files, string name) => Path.Combine(Folder, files.Folder, name);

    private static string Face(string name, int weight, string file) => !File.Exists(file) ? "" : string.Create(CultureInfo.InvariantCulture,
        $"@font-face{{font-family:\"{name}\";font-weight:{weight};src:url(data:font/{Path.GetExtension(file)[1..]};base64,{Convert.ToBase64String(File.ReadAllBytes(file))})}}\n");
}
