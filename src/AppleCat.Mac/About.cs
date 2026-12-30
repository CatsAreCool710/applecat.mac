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

namespace AppleCat.Mac;

/// <summary>The version, who made it, and what it is made with.</summary>
internal static class About
{
    private static readonly MadeWith[] Parts =
    [
        new("Concentus", "Copyright © Xiph.Org Foundation, Skype Limited, CSIRO, Microsoft Corporation, Jean-Marc Valin, Gregory Maxwell, Mark Borgerding, Timothy B. Terriberry and Logan Stromberg", "BSD-3-Clause"),
        new("Concentus.OggFile", "Copyright © Logan Stromberg and Andrew Ward", "MIT"),
        new("Microsoft.macOS", "Copyright © .NET Foundation and Contributors", "MIT"),
        new("NVorbis", "Copyright © Andrew Ward", "MIT"),
    ];

    /// <param name="licenses">The folder with the texts of the licenses.</param>
    public static void Open(IDialogs dialogs, ChatApp app, string folder, string licenses) =>
        dialogs.Open(own => AboutPages.Make(own, app, "macOS", folder, Parts, licenses));
}
