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
using System.ComponentModel;
using AppleCat.Core;
using AppleCat.Irc.Net;
using AppleCat.Irc.Session;

namespace AppleCat.Forms;

/// <summary>The menu of what is open, and the buffers that the user makes.</summary>
public sealed partial class ChatActions
{
    /// <summary>The menu of what is open, which has only what makes sense there.</summary>
    public const string BufferMenuTitle = "_Buffer";

    /// <summary>The connection of a server. In a menu of its own, as its letters are taken in that of the buffer.</summary>
    private const string ConnectionMenu = "Co_nnection";

    private static readonly string[] ConnectionIds = ["connect", "disconnect", "reconnect", "log_in", "change_nick", "away"];

    /// <summary>What is about a channel or a person.</summary>
    private static readonly string[] TalkIds = ["topic", "change_topic", "ask_for_invite", "channel_modes", "whois", "", "send_file", "send_later", "send_to_person", "direct_chat", "encryption"];

    private static readonly string[] HereIds = ["speech_here", "sounds_here", "notifications_here", "mute_here", "mute_for"];

    /// <summary>All that can be in the menu of what is open. An empty one is a line.</summary>
    private static readonly string[] BufferIds =
    [
        "new_window", "join", "chat", "channels", "look_up", "", .. ConnectionIds, "capabilities", "", .. TalkIds, "",
        "mark_read", "mark_all_read", "history", "clear", "", .. HereIds, "pinned", "move_up", "move_down", "layouts", "change_window", "protected", "",
        "conversation_settings", "network_settings", "", "leave", "detach_channel", "close", "reopen",
    ];

    /// <summary>
    /// What makes sense for what is open: a server, a channel, a chat or a buffer of the user's.
    /// Everything has the same letter and is in the same order wherever it is.
    /// </summary>
    public IReadOnlyList<MenuEntry> BufferMenu()
    {
        var (shown, own) = (Shown, Shown?.Buffer.Window is { IsStatus: false } ? Shown.Buffer : null);
        var kind = own is null ? shown?.Kind : ConversationKind.Window;
        var part = own is not null && shown != own ? shown : null;
        bool Fits(string id) => id switch
        {
            "capabilities" or "network_settings" => kind == ConversationKind.Server,
            "ask_for_invite" => shown is { Kind: ConversationKind.Channel, IsIn: false },
            "pinned" => kind != ConversationKind.Server,
            "leave" or "detach_channel" => shown?.Kind == ConversationKind.Channel && own is null,
            "topic" or "change_topic" or "channel_modes" => shown?.Kind == ConversationKind.Channel,
            "whois" or "send_to_person" or "direct_chat" => shown?.IsPrivate == true,
            "send_file" or "send_later" or "encryption" => shown?.IsTalk == true,
            _ => true,
        };
        List<MenuEntry> menu = [];
        void Line()
        {
            if (menu.Count > 0 && menu[^1] != MenuEntry.Line)
            {
                menu.Add(MenuEntry.Line);
            }
        }

        void Put(List<MenuEntry> into, IEnumerable<string> ids, string group = "")
        {
            foreach (var id in ids)
            {
                if (id.Length == 0)
                {
                    if (into == menu)
                    {
                        Line();
                    }

                    continue;
                }

                // A menu with nothing in it would never open, so the first is always there.
                if (_all.Find(a => a.Id == id) is not { } action || !Fits(id) || (!action.CanRun() && id != "new_window"))
                {
                    continue;
                }

                var title = id switch
                {
                    "conversation_settings" => SettingsTitle(shown?.Kind),
                    "close" when own is null && shown is { Kind: ConversationKind.Channel, IsIn: true } && _app.Preferences.JoinedClosing == JoinedClosing.Leave => "Leave and _close",
                    _ => action.Title,
                };

                // It can be that this menu was made a moment ago.
                var entry = new MenuEntry(TitleOf(action, title), () =>
                {
                    if (action.CanRun())
                    {
                        action.Run();
                    }
                }, action.IsOn?.Invoke())
                { Keys = KeysOf(action), CanRun = action.CanRun() };
                var its = group.Length > 0 ? group : action.Group;
                if (its.Length == 0)
                {
                    into.Add(entry);
                }
                else if (into.FindIndex(e => e.Title == its && e.Entries is not null) is >= 0 and var at)
                {
                    into[at] = into[at] with { Entries = [.. into[at].Entries!, entry] };
                }
                else
                {
                    into.Add(new(its, Entries: [entry]));
                }
            }
        }

        Put(menu, ["new_window", "join", "chat", "channels", "look_up", ""]);
        if (kind == ConversationKind.Server)
        {
            Put(menu, ConnectionIds, ConnectionMenu);
            Put(menu, ["capabilities", ""]);
        }
        else if (shown is { IsTalk: true, Network.Server.IsListed: false })
        {
            // Its server has no place in the list where this would be.
            Put(menu, ConnectionIds, ConnectionMenu);
            Line();
        }

        if (part is not null)
        {
            // What is about the one that the user types to, and not the whole buffer.
            List<MenuEntry> its = [];
            Put(its, [.. TalkIds, .. HereIds, "conversation_settings"]);
            menu.Add(new(Field.Escape(part.Title), Entries: its));
            Line();
        }
        else
        {
            Put(menu, [.. TalkIds, ""]);
        }

        Put(menu, ["mark_read", "mark_all_read", "history", "clear", ""]);
        Put(menu, [.. part is null ? HereIds : [], "pinned", "move_up", "move_down", "layouts", "change_window", "protected", ""]);
        if (shown?.Buffer is { Parts.Count: > 0 } several)
        {
            menu.Add(TypeToEntries(several));
        }

        if (part is not null)
        {
            menu.Add(new(SettingsTitle(ConversationKind.Window), () => _ = ConversationPages.ShowAsync(_window, own!)));
        }
        else
        {
            Put(menu, ["conversation_settings", "network_settings"]);
        }

        Put(menu, ["", "leave", "detach_channel", "close", "reopen"]);
        Put(menu, ["", .. _all.Where(a => a.IsAdded && MenuOf(a.Place) == BufferMenuTitle).Select(a => a.Id)]);
        if (menu[^1] == MenuEntry.Line)
        {
            menu.RemoveAt(menu.Count - 1);
        }

        return menu;
    }

    private static string SettingsTitle(ConversationKind? kind) => kind switch
    {
        ConversationKind.Server => "Server s_ettings…",
        ConversationKind.Channel => "Channel s_ettings…",
        ConversationKind.Window or null => "Buffer s_ettings…",
        _ => "Chat s_ettings…",
    };

    /// <summary>The channels and chats in a buffer, or the servers in the Status window, to choose which one to type to.</summary>
    private MenuEntry TypeToEntries(Conversation own) =>
        new("T_ype to", Entries: [.. own.Parts.Select(p => new MenuEntry(Field.Escape(p.TalkName), () => _window.Go(p, focusesBox: true), p == own.Talk))]);

    /// <summary>The buffer that is open and the user's own ones, to put a channel or chat in one of them.</summary>
    private MenuEntry PutInEntries(Conversation conversation) => new("Put _in buffer", Entries:
    [
        .. Shown is { Buffer: { IsTalk: true } here } && here != conversation ? [new MenuEntry(Field.Escape(here.Title), () =>
        {
            _app.Share(here, conversation);
            _window.Say($"{conversation.Title} and {here.Title} are in one buffer");
        })] : Array.Empty<MenuEntry>(),
        .. _app.Windows.Where(w => !w.IsStatus).Select(w => new MenuEntry(Field.Escape(w.Name), () =>
        {
            _app.Hold(w, conversation);
            _window.Say($"{conversation.Title} is in {w.Name}");
        })),
        new("_New buffer…", () => _ = MakeBufferAsync(conversation)),
    ]);

    /// <summary>Asks what a buffer of the user's is to have, and opens it.</summary>
    private async Task MakeBufferAsync(Conversation? first = null)
    {
        if (await OwnBufferPages.MakeAsync(_window, _app, first) is { } made)
        {
            _window.Go(made, focusesBox: true);
        }
    }

    private void TypeToNext()
    {
        if (_app.NeighborPart(1) is { } part)
        {
            // Which one it is now, the core says.
            _app.Current = part;
        }
        else
        {
            _window.Say(Shown!.Buffer.IsStatus ? "There is no other server in this window" : "There is no other channel in this buffer");
        }
    }

    // ---- Bouncers, which are only in the list when they matter.

    /// <summary>Opens the window of the bouncer that the open network is on, of the only one, or of the one that the user chooses.</summary>
    private async Task OpenBouncerAsync()
    {
        var all = _app.Bouncers;
        ChatNetwork? network = null;
        if (Shown?.Network is { } here && (here.Config.Bouncer != BouncerKind.None || here.FoundBouncer != BouncerKind.None))
        {
            network = here.IsConnected ? here : all.FirstOrDefault(n => n.IsOnSameBouncer(here)) ?? here;
        }

        if (network is null)
        {
            var chosen = all.Count == 1 ? 0
                : await _window.PickAsync("Bouncer", "_Bouncers", [.. all.Select(n => n.IsWholeBouncer ? n.Title : $"{ChatNetwork.NameOf(n.Config.Bouncer)}, with {n.Title}")]);
            if (chosen is not { } at)
            {
                return;
            }

            network = all[at];
        }

        if (!network.IsConnected)
        {
            if (await _window.AgreesAsync($"{network.Title} is {network.StateText}. Do you want to connect?"))
            {
                ConnectAndOpen(network);
            }

            return;
        }

        if (network.Config.Bouncer == BouncerKind.None)
        {
            var name = ChatNetwork.NameOf(network.FoundBouncer);
            if (!await _window.AgreesAsync($"{network.Title} is {name}, a bouncer, but isn't set up as one. Set it up as {name}?\n\nYour login stays the same."))
            {
                return;
            }

            if (network.UseBouncer() is { } problem)
            {
                await _window.TellAsync(problem + ".");
                return;
            }
        }

        OpenBouncer(network);
    }

    /// <summary>Opens the bouncer's window as soon as it is connected, unless it never is.</summary>
    private void ConnectAndOpen(ChatNetwork bouncer)
    {
        void See(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(ChatNetwork.State) || bouncer.State is not (ConnectionState.Connected or ConnectionState.Disconnected))
            {
                return;
            }

            bouncer.PropertyChanged -= See;
            if (bouncer.IsConnected)
            {
                OpenBouncer(bouncer);
            }
        }

        bouncer.PropertyChanged += See;
        _ = bouncer.ConnectAsync();
    }

    private void OpenBouncer(ChatNetwork network) =>
        BouncerPages.Open(_window, network, () => _window.Go((_app.Networks.FirstOrDefault(n => n.IsWholeBouncer && n.IsOnSameBouncer(network)) ?? network).Server, focusesBox: true));
}
