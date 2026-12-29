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

/// <summary>The sizes that the user gave to dialogs. They are kept by the kind of dialog, so that nothing of what one is about is saved.</summary>
public static class DialogSizes
{
    /// <summary>Where they are kept. Null in tests, and before the program is up.</summary>
    public static ChatApp? App { get; set; }

    /// <summary>The size for a dialog that opens, or the one that it has by itself.</summary>
    /// <param name="usual">The size that it has by itself. A height below 0 is as high as what is in it.</param>
    public static (int Width, int Height) Of(Pages pages, (int Width, int Height) usual)
    {
        ArgumentNullException.ThrowIfNull(pages);
        return App is { Preferences: { KeepsDialogSizes: true, TextScale: var scale } } app && app.Settings.DialogSizes.GetValueOrDefault(NameOf(pages, usual)) is { } own
            ? ((int)Math.Round(own.Width * scale), (int)Math.Round(own.Height * scale)) : usual;
    }

    /// <summary>Keeps the size of one that closes, if the user has changed it.</summary>
    /// <param name="opened">The size that it had when it opened.</param>
    public static void Keep(Pages pages, (int Width, int Height) usual, (int Width, int Height) opened, (int Width, int Height) now)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (App is { Preferences: { KeepsDialogSizes: true, TextScale: var scale } } app && (Math.Abs(now.Width - opened.Width) > 1 || Math.Abs(now.Height - opened.Height) > 1))
        {
            app.Settings.DialogSizes[NameOf(pages, usual)] = new(Math.Round(now.Width / scale), Math.Round(now.Height / scale));
            app.SaveSoon();
        }
    }

    private static string NameOf(Pages pages, (int Width, int Height) usual) => string.Create(CultureInfo.InvariantCulture, $"{pages.Kind} {usual.Width}x{Math.Max(0, usual.Height)}");
}
