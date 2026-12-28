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
using ServiceManagement;

namespace AppleCat.Mac;

/// <summary>What the system knows about AppleCat: whether it starts at login, and whether irc: links open in it.</summary>
internal static class Registration
{
    private static readonly string[] Schemes = ["irc", "ircs"];

    public static bool StartsAtLogin => SMAppService.MainApp.Status == SMAppServiceStatus.Enabled;

    /// <summary>The system starts AppleCat for a link without saying where the data is, so that is known from here.</summary>
    public static string? FolderForLinks => NSUserDefaults.StandardUserDefaults.StringForKey(SavedPlaces.LinksFolder) is { Length: > 0 } folder ? DataFolder.Real(folder) : null;

    /// <summary>Where links open instead of here, or null when they do open here.</summary>
    public static string? PlaceOfLinks(string folder) => DataFolder.ForLinks(folder, FolderForLinks, Start.Folder([]));

    /// <param name="folder">The folder with the data, when it isn't the usual one.</param>
    public static bool OpensLinks(string? folder) => FolderForLinks == folder && Schemes.All(s => NSUrl.FromString(s + "://irc.example.org") is { } link
        && NSWorkspace.SharedWorkspace.UrlForApplication(link)?.Path?.TrimEnd('/') == NSBundle.MainBundle.BundlePath.TrimEnd('/'));

    /// <summary>Gives what went wrong, or null.</summary>
    public static string? SetStartsAtLogin(bool isOn)
    {
        var service = SMAppService.MainApp;
        NSError? error;
        if (isOn ? service.Register(out error) : service.Unregister(out error))
        {
            return isOn && service.Status == SMAppServiceStatus.RequiresApproval
                ? "macOS wants you to allow this first. Turn AppleCat on in System Settings, General, Login Items" : null;
        }

        return $"This couldn't be changed: {error?.LocalizedDescription}. You can do it in System Settings, General, Login Items";
    }

    /// <summary>The system asks the user whether AppleCat may open irc: links.</summary>
    /// <param name="folder">The folder with the data, when it isn't the usual one.</param>
    public static string? SetOpensLinks(bool isOn, string? folder)
    {
        if (!isOn)
        {
            return "To open irc: links in another program, choose it in that program's settings";
        }

        if (folder is null)
        {
            NSUserDefaults.StandardUserDefaults.RemoveObject(SavedPlaces.LinksFolder);
        }
        else
        {
            NSUserDefaults.StandardUserDefaults.SetString(folder, SavedPlaces.LinksFolder);
        }

        _ = AskAsync();
        return null;
    }

    private static async Task AskAsync()
    {
        try
        {
            foreach (var scheme in Schemes)
            {
                await NSWorkspace.SharedWorkspace.SetDefaultApplicationToOpenUrlsAsync(NSBundle.MainBundle.BundleUrl, scheme);
            }
        }
        catch (NSErrorException e)
        {
            // Saying no is one of the reasons.
            ErrorLog.Write(e);
        }
    }
}
