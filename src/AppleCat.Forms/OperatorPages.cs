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

/// <summary>What the operators of a server need.</summary>
public sealed class OperatorPages
{
    private readonly IDialogs _dialogs;
    private readonly ChatApp _app;
    private readonly ChatNetwork _network;
    private readonly Pages _pages;

    private OperatorPages(IDialogs dialogs, Conversation where)
    {
        (_dialogs, _app, _network) = (dialogs, where.Network.App, where.Network);
        _pages = new($"IRCop tools: {where.Network.Title}") { IsReading = true };
        _pages.Add("Operator login", Login());
        _pages.Add("Users", Users(where));
        _pages.Add("Server bans", Bans());
        _pages.Add("Channels", Channels(where));
        _pages.Add("Announcements", Announcements());
        _pages.Add("Server notices", Notices());
        _pages.Add("Server", Server());
    }

    public static void Open(IDialogs dialogs, Conversation where)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(where);
        dialogs.Open(own => new OperatorPages(own, where)._pages);
    }

    private Task<bool> RunAsync(string command) => Commands.TypedAsync(_app, _network.Server, "/" + command);

    private ButtonAction Run(string label, string command) => new(label, () => Commands.RunOwnAsync(_app, _network.Server, command, ""));

    /// <summary>Asks first, showing what goes to the server.</summary>
    private async Task AskAsync(params string[] words)
    {
        if (await _dialogs.AgreesAsync($"Send this to the server?\n\n{string.Join(' ', words)}", isRisky: true, yes: "Send")
            && await _network.SendAsync(words[0], words[1..]))
        {
            _dialogs.Say("Sent");
        }
    }

    /// <summary>What is in a field that has to have one word. Says so if it doesn't.</summary>
    private async Task<string?> WordAsync(TextField field, string problem)
    {
        if (Parts.Word(field.Trimmed) is null && field.Trimmed[0] != ':')
        {
            return field.Trimmed;
        }

        await _dialogs.RefuseAsync(_pages, field, problem);
        return null;
    }

    private Form Login()
    {
        var f = new Form();
        var name = f.Text("Operator _name", "");
        var password = f.Secret("Pass_word", "");
        f.Buttons(new ButtonAction("_Log in", async () =>
        {
            if (await WordAsync(name, "Type your operator name.") is not { } who)
            {
                return;
            }

            if (password.Value.Length == 0)
            {
                await _dialogs.RefuseAsync(_pages, password, "Type your operator password.");
                return;
            }

            await RunAsync($"oper {who} {password.Value}");
            password.Value = "";
        }));
        return f;
    }

    private Form Users(Conversation where)
    {
        var f = new Form();
        var nick = f.Text("_Nick", where.Nick);
        var reason = f.Text("_Reason", "");
        var channel = f.Text("C_hannel", where.Kind == ConversationKind.Channel ? where.Name : "");
        var newNick = f.Text("New n_ick", "");
        ButtonAction With(string label, Func<string, Task> act) => new(label, async () =>
        {
            if (await WordAsync(nick, "Type a nick.") is { } who)
            {
                await act(who);
            }
        });
        ButtonAction InChannel(string label, Func<string, string, Task> act) => With(label, async who =>
        {
            if (_network.Rules.ReadChannelName(channel.Trimmed) is { } room)
            {
                await act(who, room);
            }
            else
            {
                await _dialogs.RefuseAsync(_pages, channel, "Type a channel.");
            }
        });
        f.Buttons(
            With("_Whois", who => Commands.RunOwnAsync(_app, _network.Server, "whois", who)),
            With("_Disconnect (kill)…", who => AskAsync("KILL", who, reason.Trimmed.Length > 0 ? reason.Trimmed : "No reason given")),
            InChannel("Make _join…", (who, room) => AskAsync("SAJOIN", who, room)),
            InChannel("Make _leave…", (who, room) => AskAsync(reason.Trimmed.Length > 0 ? ["SAPART", who, room, reason.Trimmed] : ["SAPART", who, room])),
            With("Chan_ge nick…", async who =>
            {
                if (await WordAsync(newNick, "Type the new nick.") is { } wanted)
                {
                    await AskAsync("SANICK", who, wanted);
                }
            }));
        return f;
    }

    private Form Bans()
    {
        var f = new Form();
        var kinds = ServerBans.KindsOf(_network.ServerProgram);
        var kind = f.Choice("_Type", [.. kinds.Select(ServerBans.NameOf)], 0);
        var target = f.Text("_Address or nick, such as *@example.com", "");
        var time = f.Text("Ti_me, such as 30 for minutes, 2h or 1d (blank for good)", "");
        var reason = f.Text("_Reason", "");
        f.Buttons(
            new ButtonAction("_Ban…", async () =>
            {
                if (await WordAsync(target, "Type an address or nick.") is not { } whom)
                {
                    return;
                }

                if (ServerBans.WhyNotTime(time.Value) is { } problem)
                {
                    await _dialogs.RefuseAsync(_pages, time, problem);
                    return;
                }

                await AskAsync([.. ServerBans.Add(kinds[kind.Value], _network.ServerProgram, whom, time.Value, reason.Value)]);
            }),
            new ButtonAction("Remo_ve ban…", async () =>
            {
                if (await WordAsync(target, "Type an address or nick.") is { } whom)
                {
                    await AskAsync([.. ServerBans.Remove(kinds[kind.Value], _network.ServerProgram, whom)]);
                }
            }));
        return f;
    }

    private Form Channels(Conversation where)
    {
        var f = new Form();
        var channel = f.Text("C_hannel", where.Kind == ConversationKind.Channel ? where.Name : "");
        var modes = f.Text("_Modes, such as +o ann", "");
        f.Buttons(new ButtonAction("_Set modes…", async () =>
        {
            var words = modes.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (_network.Rules.ReadChannelName(channel.Trimmed) is not { } room)
            {
                await _dialogs.RefuseAsync(_pages, channel, "Type a channel.");
            }
            else if (words.Length == 0)
            {
                await _dialogs.RefuseAsync(_pages, modes, "Type the modes.");
            }
            else
            {
                await AskAsync(["SAMODE", room, .. words]);
            }
        }));
        return f;
    }

    private Form Announcements()
    {
        var f = new Form();
        string[] commands = ["WALLOPS", "GLOBOPS", "LOCOPS", "OPERWALL"];
        var kind = f.Choice("_To", ["Users who get wallops", "All operators (globops)", "This server's operators (locops)", "All operators (operwall)"], 0);
        var text = f.Text("_Message", "");
        f.Buttons(new ButtonAction("_Send…", () => text.Trimmed.Length > 0 ? AskAsync(commands[kind.Value], text.Trimmed) : _dialogs.RefuseAsync(_pages, text, "Type a message.")));
        return f;
    }

    /// <summary>Where each kind of notice goes. What is chosen counts at once.</summary>
    private Form Notices()
    {
        var f = new Form();
        f.Note("What the server tells its operators can be sorted. A kind can have a window of its own, or be hidden.");
        HashSet<char> letters = ['C'];
        foreach (var kind in ServerNotices.Kinds)
        {
            var choice = f.Choice(Parts.WithLetter(ServerNotices.NameOf(kind), letters), ["Status window", "A window of its own", "Hidden"], (int)_app.Preferences.NoticePlaces.GetValueOrDefault(kind));
            choice.Changed += () =>
            {
                _app.Preferences.NoticePlaces[kind] = (NoticePlace)choice.Value;
                _app.SaveSoon();
            };
        }

        return f;
    }

    private Form Server()
    {
        var f = new Form();
        f.Note("The answers come in the Status window.");
        f.Buttons(Run("Who _runs it", "admin"), Run("_Program", "info"), Run("_Uptime", "uptime"), Run("_Links", "links"), Run("_Map", "map"));
        var letter = f.Text("_Statistics letter, such as u or k", "");
        f.Buttons(
            new ButtonAction("Show s_tatistics", async () =>
            {
                if (await WordAsync(letter, "Type a letter.") is { } which)
                {
                    await Commands.RunOwnAsync(_app, _network.Server, "stats", which);
                }
            }),
            new ButtonAction("R_ead the server's settings again…", () => AskAsync("REHASH")));
        return f;
    }
}
