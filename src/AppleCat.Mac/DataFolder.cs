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

using System.Runtime.InteropServices;
using System.Text;

namespace AppleCat.Mac;

/// <summary>
/// Which data folder a path means. The key for its passwords, its lock and the irc: links go by that,
/// and there can be several ways to the same folder, such as a symbolic link or other capital letters.
/// </summary>
internal static class DataFolder
{
    /// <summary>The one path of a folder that is there, or else the one it was given, in full.</summary>
    public static string Real(string folder)
    {
        folder = Path.GetFullPath(folder);
        if (OperatingSystem.IsWindows())
        {
            // Only the tests run there.
            return folder;
        }

        var found = RealPath([.. Encoding.UTF8.GetBytes(folder), 0], 0);
        if (found == 0)
        {
            return folder;
        }

        try
        {
            return Marshal.PtrToStringUTF8(found) is { Length: > 0 } real ? real : folder;
        }
        finally
        {
            Free(found);
        }
    }

    /// <summary>
    /// The folder that an irc: link belongs to while AppleCat runs with another one, or null when that
    /// is this one. A folder that isn't there, as on a disk that was taken out, gets no links.
    /// </summary>
    /// <param name="here">The folder that AppleCat runs with.</param>
    /// <param name="chosen">The one that was chosen for links, or null for the usual one.</param>
    /// <param name="usual">The one that AppleCat takes by itself.</param>
    public static string? ForLinks(string here, string? chosen, string usual)
    {
        var wanted = Real(chosen ?? usual);
        return wanted == Real(here) || !Directory.Exists(wanted) ? null : wanted;
    }

    /// <summary>The Finder gives files to this window. Only links belong to the other folder.</summary>
    public static (List<string> Here, List<string> Away) ToOpen(IEnumerable<(string Text, bool IsFile)> items, string? other)
    {
        List<string> here = [], away = [];
        foreach (var (text, isFile) in items)
        {
            if (other is not null && !isFile)
            {
                away.Add(text);
            }
            else
            {
                here.Add(text);
            }
        }

        return (here, away);
    }

    [DllImport("libc", EntryPoint = "realpath")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint RealPath(byte[] path, nint buffer);

    [DllImport("libc", EntryPoint = "free")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void Free(nint memory);
}
