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
using AppleCat.Forms;
using CoreText;

namespace AppleCat.Mac;

/// <summary>Has macOS know the fonts that come with AppleCat. Only this program sees them.</summary>
internal static class FontLoader
{
    public static void Load()
    {
        // In the app, what isn't code can be in a folder of its own.
        if (!Directory.Exists(FontFiles.Folder))
        {
            FontFiles.Folder = Path.Combine(NSBundle.MainBundle.ResourcePath ?? "", "Fonts");
        }

        foreach (var file in FontFiles.All)
        {
            using var url = NSUrl.FromFilename(file);
            if (CTFontManager.RegisterFontsForUrl(url, CTFontManagerScope.Process) is { } problem)
            {
                ErrorLog.Write($"{file}: {problem.LocalizedDescription}");
            }
        }
    }
}
