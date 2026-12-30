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

namespace AppleCat.Forms;

/// <summary>Chooses which networks to take over from another program's settings.</summary>
public static class ImportPages
{
    private const string Title = "Import networks";

    /// <summary>Asks for files and what to take from them. The networks that were added, or none.</summary>
    public static async Task<IReadOnlyList<ChatNetwork>> AskAsync(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        var files = await dialogs.OpenFilesAsync("File with the list of servers");
        return files.Count == 0 ? [] : await AskAsync(dialogs, app, files);
    }

    public static async Task<IReadOnlyList<ChatNetwork>> AskAsync(IDialogs dialogs, ChatApp app, IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        IReadOnlyList<ImportedNetwork> read = [];
        string? problem = null;
        var notice = "";
        try
        {
            (read, notice) = await Importing.PreviewAsync(files);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problem = e.Message;
        }

        problem ??= read.Count == 0 ? "There are no networks in that file that AppleCat can read."
            : read.All(n => Importing.Known(app, n) is not null) ? "All of its networks are in your list already." : null;
        if (problem is not null)
        {
            await dialogs.TellAsync(notice.Length > 0 ? $"{problem} {notice}." : problem);
            return [];
        }

        // The user's own first, as many programs come with a long list.
        List<ImportedNetwork> found = [.. read.Where(n => Importing.Known(app, n) is null).OrderByDescending(n => n.IsOwn)];
        HashSet<ImportedNetwork> chosen = [.. found.Where(n => n.IsOwn)];
        var connects = ImportConnect.Starting;
        while (await dialogs.ShowAsync(own =>
        {
            ListField? list = null;
            var pages = Pages.Of(Title, f =>
            {
                list = f.Add(new ListField("Networks to _import"));
                void Fill(bool focuses) => list.Fill(found.Select(n => $"{n}{(Importing.Fate(app, n) is { Length: > 0 } fate ? ", " + fate : "")}, {(chosen.Contains(n) ? "on" : "off")}"), Math.Max(0, list.Selected), focuses);
                void Turn()
                {
                    if (list.Selected >= 0)
                    {
                        if (!chosen.Remove(found[list.Selected]))
                        {
                            chosen.Add(found[list.Selected]);
                        }

                        Fill(focuses: true);
                    }
                }

                void TurnAll(bool isOn)
                {
                    chosen.Clear();
                    chosen.UnionWith(isOn ? found : []);
                    Fill(focuses: false);
                    own.Say(isOn ? "All on" : "All off");
                }

                Fill(focuses: false);
                list.Toggled = Turn;
                list.Chosen = () =>
                {
                    Turn();
                    return Task.CompletedTask;
                };
                f.Buttons(new ButtonAction("_Turn on or off", Turn), new ButtonAction("_All on", () => TurnAll(true)), new ButtonAction("All _off", () => TurnAll(false)));
                f.Choice("_Connect now", ["To those that connected by themselves there", "To all that are on", "To none"], (int)connects, v => connects = (ImportConnect)v);
                if (notice.Length > 0)
                {
                    f.Note(Field.Escape(notice + "."));
                }

                if (read.Count > found.Count)
                {
                    f.Note($"{Wording.Count(read.Count - found.Count, "network is", "networks are")} in your list already.");
                }
            });
            pages.WhyNot = () => chosen.Count > 0 ? null : new(list!, "Turn on the networks to import.");
            return pages;
        }))
        {
            List<ImportedNetwork> wanted = [.. found.Where(chosen.Contains)];
            if (!await IsSettledAsync(dialogs, app, wanted))
            {
                // Nothing is imported yet, and the list is there to choose others.
                continue;
            }

            // Together, since several networks of one bouncer have the same address.
            var result = Importing.AddAll(app, wanted, connects);
            dialogs.Say(result.Text);
            _ = result.ConnectAsync(connects);
            return result.Networks;
        }

        return [];
    }

    /// <summary>Asks what only the user can know. False when they go back instead.</summary>
    private static async Task<bool> IsSettledAsync(IDialogs dialogs, ChatApp app, IReadOnlyList<ImportedNetwork> networks)
    {
        foreach (var network in networks)
        {
            while (Importing.Doubt(app, network) is { } doubt)
            {
                if (!await dialogs.ShowAsync(_ => Pages.Of(Title, f =>
                {
                    f.Note(Field.Escape(doubt.Question));

                    // The last one is the careful one, for who only presses Enter.
                    f.Choice("_Answer", [.. doubt.Answers.Select(ImportDoubt.Say)], doubt.Answers.Count - 1, v => doubt.Answer(doubt.Answers[v]));
                })))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
