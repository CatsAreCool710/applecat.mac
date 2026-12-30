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


using System.Collections.Specialized;
using System.ComponentModel;
using AppleCat.Core;
using AppleCat.Irc.Session;

namespace AppleCat.Forms;

/// <summary>What the operators of a channel look after: its topic and modes, its bans and other lists, and its users.</summary>
public sealed class ChannelPages
{
    private static readonly (char Mode, string Label)[] Switches =
    [
        ('i', "_Invite only"), ('m', "_Moderated (only ops and voiced can talk)"), ('n', "_No messages from outside"), ('t', "Only ops change the t_opic"), ('s', "_Secret (not in channel lists)"),
    ];

    private readonly IDialogs _dialogs;
    private readonly Conversation _channel;
    private readonly Pages _pages;
    private readonly Dictionary<char, CheckField> _switches = [];

    /// <summary>What the server said last, to tell what the user changed since.</summary>
    private readonly Dictionary<char, string> _known = [];

    /// <summary>What only operators can use.</summary>
    private readonly List<Field> _forOps = [];
    private bool _isOperator;
    private ButtonsField _actions = null!;

    private readonly List<(char Mode, string Name)> _kinds = [('b', "Bans")];
    private TextField _topic = null!;
    private string _knownTopic = "";
    private TextField _key = null!;
    private TextField _limit = null!;
    private ChoiceField _kind = null!;
    private ListField _entries = null!;
    private List<ChannelListEntry> _shown = [];

    private ChannelPages(IDialogs dialogs, Conversation channel, string? nick)
    {
        (_dialogs, _channel) = (dialogs, channel);
        _pages = new($"Channel tools: {channel.Name}") { IsReading = true };
        _pages.Add("Topic and modes", Modes());
        _pages.Add("Bans and other lists", Lists());
        _pages.Add("Users", Users(nick));
        if (nick is not null)
        {
            _pages.Start = "Users";
        }

        _isOperator = channel.IsOperator;
        channel.RulesChanged += Refresh;
        channel.PropertyChanged += OnChannel;
        channel.People.CollectionChanged += OnPeople;
        _pages.Closed += () =>
        {
            channel.RulesChanged -= Refresh;
            channel.PropertyChanged -= OnChannel;
            channel.People.CollectionChanged -= OnPeople;
        };
        Refresh();
        _ = channel.Network.AskModesAsync(channel);
        Load();
    }

    /// <summary>Opens it beside the window.</summary>
    /// <param name="nick">Whom it is about, or null for the channel.</param>
    public static void Open(IDialogs dialogs, Conversation channel, string? nick = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(channel);
        dialogs.Open(own => new ChannelPages(own, channel, nick)._pages);
    }

    /// <summary>The user can become an operator, or stop being one, while this is open.</summary>
    private void OnPeople(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Whoever gets another status is taken out and put in again. In between, nothing is known.
        if (e.Action == NotifyCollectionChangedAction.Remove || _channel.IsOperator == _isOperator)
        {
            return;
        }

        _isOperator = _channel.IsOperator;
        foreach (var field in _forOps)
        {
            if (field is ButtonsField buttons)
            {
                buttons.Refresh();
            }
            else
            {
                field.IsEnabled = _isOperator;
            }
        }
    }

    private Form Modes()
    {
        var f = new Form();
        _knownTopic = _channel.FormattedTopic;
        _topic = f.Add(new TextField("_Topic", _knownTopic) { HasLines = true });

        // Anyone may change the topic of a channel without +t.
        f.Buttons(new ButtonAction("Set to_pic", SetTopicAsync));
        foreach (var (mode, label) in Switches)
        {
            _switches[mode] = f.Check(label, false);
        }

        _key = f.Text("_Key (blank for none)", "");
        _limit = f.Text("User _limit (blank for none)", "");
        _forOps.AddRange([.. _switches.Values, _key, _limit]);
        _forOps.ForEach(field => field.IsEnabled = _channel.IsOperator);
        _forOps.Add(f.Buttons(new ButtonAction("_Apply modes", ApplyAsync) { CanRun = () => _channel.IsOperator }));
        return f;
    }

    /// <summary>Sends the topic with its colors and styles, when it was changed.</summary>
    private Task SetTopicAsync()
    {
        var topic = string.Join(' ', _topic.Lines);
        if (topic == _channel.FormattedTopic.Trim())
        {
            _dialogs.Say("The topic is the same as before");
            return Task.CompletedTask;
        }

        return _channel.Network.SetTopicAsync(_channel.Name, topic);
    }

    private void OnChannel(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or "" or nameof(Conversation.Topic))
        {
            // What the user is writing stays.
            var now = _channel.FormattedTopic;
            if (_topic.Value == _knownTopic)
            {
                _topic.Value = now;
            }

            _knownTopic = now;
        }
    }

    private async Task ApplyAsync()
    {
        if (_limit.Trimmed.Length > 0 && !(int.TryParse(_limit.Trimmed, out var users) && users > 0))
        {
            await _dialogs.RefuseAsync(_pages, _limit, "The limit is a number, such as 50.");
        }
        else if (_key.Trimmed.Any(char.IsWhiteSpace))
        {
            await _dialogs.RefuseAsync(_pages, _key, "A key can't have spaces.");
        }
        else
        {
            await _channel.Network.SetModesAsync(_channel, _switches.ToDictionary(s => s.Key, s => s.Value.Value), _key.Trimmed, _limit.Trimmed);
        }
    }

    // ---- Bans and what is like them.

    private char Kind => _kinds[_kind.Value].Mode;

    private Form Lists()
    {
        var f = new Form();
        foreach (var kind in new[] { ('e', "Ban exceptions"), ('I', "Invite exceptions"), ('q', "Mutes") })
        {
            if (_channel.Network.Rules.ListModes.Contains(kind.Item1, StringComparison.Ordinal))
            {
                _kinds.Add(kind);
            }
        }

        _kind = f.Choice("_List", [.. _kinds.Select(k => k.Name)], 0);
        _kind.Changed += Load;
        _entries = f.Add(new ListField("_Entries") { Empty = "No entries" });
        _entries.Removed = () => _ = RemoveAsync();
        _forOps.Add(f.Buttons(
            new ButtonAction("_Add…", async () =>
            {
                var kind = Kind;
                if (await _dialogs.AskAsync("Add to " + Parts.Lower(_kinds[_kind.Value].Name), "_Nick or mask", "",
                    static m => Parts.Word(m) is null ? null : "Type a nick or a mask, such as *!*@host") is { } mask)
                {
                    if (kind is 'e' or 'I')
                    {
                        // The command knows how these are written, also for a nick alone.
                        await Commands.RunOwnAsync(_channel.Network.App, _channel, kind == 'e' ? "exceptions" : "invites", $"add {_channel.Name} {mask}");
                        await _channel.Network.AskListAsync(_channel, kind);
                        return;
                    }

                    await _channel.Network.ChangeListAsync(_channel, kind, mask.IndexOfAny(['!', '@', '*', '$', '~', ':']) < 0 ? mask + "!*@*" : mask, isAdded: true);
                }
            })
            { CanRun = () => _channel.IsOperator },
            new ButtonAction("_Remove", RemoveAsync) { CanRun = () => _channel.IsOperator }));
        return f;
    }

    private async Task RemoveAsync()
    {
        if (_shown.ElementAtOrDefault(_entries.Selected) is { } entry && _channel.IsOperator)
        {
            await _channel.Network.ChangeListAsync(_channel, Kind, entry.Mask, isAdded: false);
        }
        else
        {
            _dialogs.Say("Nothing selected");
        }
    }

    private void Load()
    {
        Refresh();
        _ = _channel.Network.AskListAsync(_channel, Kind);
    }

    private void Refresh()
    {
        foreach (var (mode, field) in _switches)
        {
            var now = _channel.HasMode(mode);
            if (field.Value == (_known.GetValueOrDefault(mode, "") == "on"))
            {
                field.Value = now;
            }

            if (mode == 'i' && now != (_known.GetValueOrDefault(mode, "") == "on"))
            {
                _actions.Refresh();
            }

            _known[mode] = now ? "on" : "";
        }

        // What the user changed and didn't apply yet stays.
        foreach (var (mode, field) in new[] { ('k', _key), ('l', _limit) })
        {
            var now = _channel.ModeValue(mode) ?? "";
            if (field.Value == _known.GetValueOrDefault(mode, ""))
            {
                field.Value = now;
            }

            _known[mode] = now;
        }

        // With who added it and when, if the server tells.
        var before = _shown.ElementAtOrDefault(_entries.Selected)?.Mask;
        _shown = [.. _channel.EntriesOf(Kind)];
        List<string> rows = [.. _shown.Select(e => e.Mask + (e.SetBy is { Length: > 0 } by ? $", by {by.Split('!')[0]}" : "") + (e.SetAt is { } at ? $", {Wording.Moment(at)}" : ""))];
        if (!rows.SequenceEqual(_entries.Rows))
        {
            _entries.Fill(rows, _shown.FindIndex(e => e.Mask == before) is >= 0 and var at ? at : Math.Max(0, _entries.Selected));
            _dialogs.Say(Wording.Count(rows.Count, "entry", "entries"));
        }
    }

    // ---- People.

    /// <summary>What operators do to someone. It all goes through the commands, which say what came of it.</summary>
    private Form Users(string? who)
    {
        var f = new Form();
        var app = _channel.Network.App;
        var nick = f.Text("_Nick or mask", who ?? "");
        var reason = f.Text("_Reason (blank for default)", "");
        var by = f.Choice("Ban b_y", Parts.BanKinds, (int)_channel.Network.Preferences.BanType);
        var time = f.Text("Time, _such as 30 for minutes, 2h or 1d (blank for good)", "");
        string[] kinds = ["-host", "-nick", "-user", "-domain", "-account", "-normal", "-custom"];
        ButtonAction Do(string label, string command, bool hasOptions = false, bool hasReason = false, bool canBeMask = false) => new(label, async () =>
        {
            var name = nick.Trimmed;
            if (Parts.Word(name) is not null || (!canBeMask && name.IndexOfAny(['!', '@', '*']) >= 0))
            {
                await _dialogs.RefuseAsync(_pages, nick, canBeMask ? "Type a nick or a mask, such as *!*@host." : "Type a nick.");
                return;
            }

            if (hasOptions && ServerBans.WhyNotTime(time.Value) is { } problem)
            {
                await _dialogs.RefuseAsync(_pages, time, problem);
                return;
            }

            var options = hasOptions ? $"{kinds[by.Value]} {(time.Trimmed.Length > 0 ? $"-time {time.Trimmed} " : "")}" : "";
            await Commands.RunOwnAsync(app, _channel, command, $"{options}{name}{(hasReason ? " " + reason.Trimmed : "")}".TrimEnd());
        })
        { CanRun = () => _channel.IsOperator || (command == "invite" && !_channel.HasMode('i')) };
        _forOps.Add(f.Buttons(
            Do("_Kick", "kick", hasReason: true), Do("_Ban", "ban", hasOptions: true, canBeMask: true), Do("Kick _and ban", "kickban", hasOptions: true, hasReason: true),
            Do("_Mute", "mute", hasOptions: true, canBeMask: true), Do("_Unban", "unban", canBeMask: true), Do("Unmut_e", "unmute", canBeMask: true)));
        _actions = f.Buttons(
            Do("_Op", "op"), Do("_Deop", "deop"), Do("_Voice", "voice"), Do("Devo_ice", "devoice"), Do("Invi_te", "invite"));
        _forOps.Add(_actions);
        return f;
    }
}
