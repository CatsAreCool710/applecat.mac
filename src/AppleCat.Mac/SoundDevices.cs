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

using System.Runtime.CompilerServices;
using CoreFoundation;

namespace AppleCat.Mac;

/// <summary>What can play sounds. AppKit takes one by its id, and only Core Audio has the list of them.</summary>
internal static partial class SoundDevices
{
    private const string CoreAudio = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";

    /// <summary>The object that knows all the others.</summary>
    private const uint Everything = 1;
    private const uint Anywhere = 0x676C_6F62; // glob
    private const uint Output = 0x6F75_7470; // outp
    private const uint AllDevices = 0x6465_7623; // dev#
    private const uint Streams = 0x7374_6D23; // stm#
    private const uint IsHidden = 0x6869_646E; // hidn
    private const uint Name = 0x6C6E_616D; // lnam
    private const uint Id = 0x7569_6420; // uid, and a space

    /// <summary>The names of those that are here now.</summary>
    public static IReadOnlyList<string> Names() => [.. All().Select(d => d.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCulture)];

    /// <summary>The id of the one with a name, or null when it isn't here now.</summary>
    public static string? IdOf(string name) => name.Length == 0 ? null : All().FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Id;

    private static List<(string Name, string Id)> All()
    {
        var found = new List<(string, string)>();
        foreach (var device in Numbers(Everything, new(AllDevices, Anywhere)))
        {
            // One without a way out is a microphone.
            if (Numbers(device, new(Streams, Output)).Length > 0 && Numbers(device, new(IsHidden, Anywhere)) is not [1, ..]
                && Text(device, Name) is { Length: > 0 } name && Text(device, Id) is { Length: > 0 } id)
            {
                found.Add((name, id));
            }
        }

        return found;
    }

    private static uint[] Numbers(uint about, Property property)
    {
        if (AudioObjectGetPropertyDataSize(about, property, 0, 0, out var size) != 0 || size < sizeof(uint))
        {
            return [];
        }

        var all = new uint[size / sizeof(uint)];
        size = (uint)(all.Length * sizeof(uint));
        return AudioObjectGetPropertyData(about, property, 0, 0, ref size, ref Unsafe.As<uint, byte>(ref all[0])) == 0 ? all[..(int)Math.Min(all.Length, size / sizeof(uint))] : [];
    }

    private static string? Text(uint about, uint what)
    {
        nint text = 0;
        var size = (uint)nint.Size;

        // The text is a copy, which whoever asked for it has to let go of.
        return AudioObjectGetPropertyData(about, new(what, Anywhere), 0, 0, ref size, ref Unsafe.As<nint, byte>(ref text)) == 0 ? CFString.FromHandle(text, releaseHandle: true) : null;
    }

    [LibraryImport(CoreAudio)]
    private static partial int AudioObjectGetPropertyDataSize(uint about, in Property property, uint more, nint qualifier, out uint size);

    [LibraryImport(CoreAudio)]
    private static partial int AudioObjectGetPropertyData(uint about, in Property property, uint more, nint qualifier, ref uint size, ref byte data);

    /// <summary>What is asked about something, and about which part of it. The first part is the whole.</summary>
    private readonly record struct Property(uint What, uint Scope, uint Part = 0);
}
