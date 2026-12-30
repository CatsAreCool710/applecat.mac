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

namespace AppleCat.Mac;

/// <summary>What the program is started with, and what it has when it is open.</summary>
internal static class Start
{
    /// <summary>The folder with the settings: the one after <c>--data</c>, or else the usual place for them on a Mac.</summary>
    public static string Folder(IReadOnlyList<string> args)
    {
        var at = args.ToList().IndexOf("--data");
        return at >= 0 && at + 1 < args.Count ? Path.GetFullPath(args[at + 1]) : Path.Combine(Home, "Library", "Application Support", "AppleCat");
    }

    /// <summary>The folder, or null when it is the one that AppleCat takes by itself.</summary>
    public static string? Unusual(string folder) => DataFolder.Real(folder) == DataFolder.Real(Folder([])) ? null : folder;

    /// <summary>The links after each <c>--link</c>, which only AppleCat gives itself.</summary>
    public static List<string> Links(IReadOnlyList<string> args) => [.. args.Skip(1).Where((text, i) => args[i] == "--link" && text.Length > 0)];

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Makes the folder, which only the user can look into.</summary>
    public static void Make(string folder)
    {
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>What asks the keychain.</summary>
    public static SecurityTool Keychain { get; } = new();

    /// <summary>The passwords of a data folder. The keychain can take minutes for its answer.</summary>
    /// <param name="ready">The folder that a backup is made ready in, for them to be written there.</param>
    public static ISecretStore Secrets(string folder, string? ready = null) =>
        MacSecrets.Open(ready ?? folder, folder, Keychain, OldKeychain.Find,

            // It was kept by the path that AppleCat was started with, and for restored passwords by that of their folder.
            folder, Folder([.. Environment.GetCommandLineArgs().Skip(1)]), Path.Combine(folder, "restore.new"));

    /// <summary>Puts the rest of a restored backup in its place, before anything is read. Gives what to tell the user when that didn't work.</summary>
    public static string? Finish(string folder)
    {
        try
        {
            Backup.Finish(folder);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // What it has done so far stays, and the next start goes on with the rest.
            ErrorLog.Write(e);
            return "The backup isn't completely restored yet\n\nAppleCat tries again when it next starts. " + e.Message;
        }
    }

    /// <summary>Opens what is in a data folder. Its settings and history are read, but nothing is connected to yet.</summary>
    /// <param name="secrets">Its passwords. They have to be there first, as some of the settings are kept with them.</param>
    /// <param name="problem">What <see cref="Finish"/> said.</param>
    public static Opened Open(string folder, ISpeaker speaker, ISecretStore secrets, string? problem)
    {
        var store = new SettingsStore(folder);
        var settings = store.Load();
        Closing.Start(settings.Preferences, store.IsNew);
        var app = new ChatApp(settings, store, secrets, new PromiseStore(folder), new HistoryStore(Path.Combine(folder, "history.db")), speaker)
        {
            DataFolder = folder,
            UsualLogFolder = Path.Combine(Home, "Documents", "AppleCat logs"),
            MayCheckForUpdates = true,
            Pause = static async () => await Task.Yield(),
            BouncerPlace = "open Bouncer in the AppleCat menu, or ",
        };
        app.Files.UsualFolder = Path.Combine(Home, "Downloads");
        app.Files.Received += Quarantine.Mark;
        app.Failed += ErrorLog.Write;
        if (store.Problem is { } unread)
        {
            problem = $"Your settings couldn't be read\n\nAppleCat starts with {(store.IsOlder ? "the ones saved before" : "the defaults")}. A copy of the file is in {folder}. {unread}"
                + (problem is null ? "" : "\n" + problem);
        }

        return new(app, problem);
    }
}

/// <param name="Problem">Trouble with the settings or a backup. After an empty line comes what it means.</param>
internal sealed record Opened(ChatApp App, string? Problem);
