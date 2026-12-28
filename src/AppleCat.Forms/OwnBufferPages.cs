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

/// <summary>A buffer of the user's: its name, the channels and chats it shows, and the levels it takes from elsewhere.</summary>
public static class OwnBufferPages
{
    /// <summary>Asks for a new one. Null when it was cancelled.</summary>
    /// <param name="first">What it starts with.</param>
    public static Task<Conversation?> MakeAsync(IDialogs dialogs, ChatApp app, Conversation? first = null) => AskAsync(dialogs, app, null, first);

    public static Task ChangeAsync(IDialogs dialogs, ChatApp app, Conversation buffer) => AskAsync(dialogs, app, buffer, null);

    private static async Task<Conversation?> AskAsync(IDialogs dialogs, ChatApp app, Conversation? buffer, Conversation? first)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        List<Conversation> chosen = buffer is not null ? [.. buffer.Parts] : first is { IsTalk: true } ? [first] : [];
        List<ChatNetwork> networks = [.. app.Networks.Where(n => n.IsShown)];
        List<Conversation> all = [.. networks.SelectMany(n => n.Conversations).Where(c => c.IsTalk)];
        var (name, levels, from) = (buffer?.Name ?? "", buffer?.Levels ?? Levels.None, 0);
        if (!await dialogs.ShowAsync(own => Pages.Of(buffer is null ? "New buffer" : "Change " + buffer.Name, f =>
        {
            f.Text("_Name", name, v => name = v.Trim(), t => t.Trim().Length == 0 ? "Type a name for the buffer"
                : app.Windows.Any(w => w != buffer && w.Name.Equals(t.Trim(), StringComparison.OrdinalIgnoreCase)) ? $"There is a buffer called {t.Trim()} already" : null);
            var list = f.Add(new ListField("_Channels and chats to show in it") { Empty = "No channel or chat is open" });

            // What is in another buffer comes over from there, so that is said.
            string RowOf(Conversation c) => $"{c.Title}, {c.Network.Title}, {(chosen.Contains(c) ? "on" : "off")}{(c.IsPart && c.Buffer != buffer ? $", now in {c.Buffer.Name}" : "")}";
            void Fill(bool focuses) => list.Fill(all.Select(RowOf), Math.Max(0, list.Selected), focuses);
            void Turn()
            {
                if (all.ElementAtOrDefault(list.Selected) is not { } turned)
                {
                    return;
                }

                if (!chosen.Remove(turned))
                {
                    chosen.Add(turned);
                }

                Fill(focuses: true);
            }

            list.Toggled = Turn;
            list.Chosen = () =>
            {
                Turn();
                return Task.CompletedTask;
            };
            Fill(focuses: false);
            f.Levels(own, "Also show other lines of these _levels", levels, v => levels = v);
            f.Choice("_From", ["Every network", .. networks.Select(n => n.Title)],
                buffer?.Window is { Network.Length: > 0 } config ? networks.FindIndex(n => n.Config.Id == config.Network) + 1 : 0, v => from = v);
        })))
        {
            return null;
        }

        var made = buffer ?? app.AddWindow(name, levels);
        if (made is null)
        {
            // One of that name came while the question was open.
            dialogs.Say($"There is a buffer called {name} already");
            return null;
        }

        if (made.Name != name)
        {
            app.RenameWindow(made, name);
        }

        made.Levels = levels;
        var network = from > 0 ? networks[from - 1] : null;
        if (made.Window!.Network != (network?.Config.Id ?? ""))
        {
            app.BindWindow(made, network);
        }

        foreach (var gone in made.Parts.Except(chosen).ToList())
        {
            app.Release(gone);
        }

        // Some can have been closed meanwhile.
        foreach (var part in chosen.Where(c => c.Network.Conversations.Contains(c)))
        {
            app.Hold(made, part);
        }

        return made;
    }
}
