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

/// <summary>Those whom the user ignores, their friends, and others who are treated in a way of their own.</summary>
public sealed class PeoplePages
{
    /// <summary>The kind that has a color for each. What comes after it is on the server.</summary>
    private const int Colors = 4;
    private const int Blocked = 7;

    private static readonly (string Name, string Note)[] Kinds =
    [
        ("Ignored", "What they send is hidden. A mask such as *!*@host counts for everyone with that address."),
        ("Friends", "You are told when they come online and go offline."),
        ("Accounts whose files are accepted", "Small files from these accounts are received without asking."),
        ("Relay bots", "Bots that pass on messages from elsewhere. Their messages show who wrote them."),
        ("Nick colors", "Nicks that you gave a color. The others have an automatic one, unless that is off in Settings."),
        ("Silenced on the server", "The server doesn't pass on what these masks send, so it doesn't reach your other programs either."),
        ("Allowed to write to you", "While you have user mode +g, only these nicks can send you private messages."),
        ("Blocked in all your programs", "Your bouncer keeps this list for this network. What these nicks say is hidden in every program that uses it."),
    ];

    private static readonly (string Name, string Time)[] Times = [("Until removed", ""), ("30 minutes", "30"), ("1 hour", "1h"), ("1 day", "1d"), ("1 week", "7d")];

    private readonly IDialogs _dialogs;
    private readonly ChatNetwork _network;
    private readonly Pages _pages;
    private readonly ChoiceField _kind;
    private readonly NoteField _note;
    private readonly ListField _list;
    private readonly ButtonsField _buttons;
    private List<Row> _rows = [];

    /// <summary>The numbers of the lists that this server has.</summary>
    private readonly List<int> _kinds;

    /// <summary>What the server said is in its lists, or null as long as it wasn't asked.</summary>
    private readonly Dictionary<ServerListKind, IReadOnlyList<string>?> _onServer = [];

    private PeoplePages(IDialogs dialogs, ChatNetwork network)
    {
        (_dialogs, _network) = (dialogs, network);
        var f = new Form();
        _kinds = [0, .. network.Blocks.IsAvailable ? [Blocked] : Array.Empty<int>(), .. Enumerable.Range(1, Blocked - 1).Where(k => !IsOnServer(k) || network.Lists.Has(OnServer(k)))];
        _kind = f.Choice("_List", [.. _kinds.Select(k => Kinds[k].Name)], 0);
        _note = f.Note("");
        _list = f.Add(new ListField("_Entries") { Empty = "No entries" });
        _buttons = f.Buttons(
            new ButtonAction("_Add…", AddAsync),
            new ButtonAction("C_hange…", ChangeAsync) { CanRun = () => Kind == Colors && _rows.Count > 0 },
            new ButtonAction("_Remove", RemoveAsync) { CanRun = () => _rows.Count > 0 });
        _list.Chosen = ChangeAsync;
        _list.Removed = () => _ = RemoveAsync();
        _kind.Changed += () =>
        {
            Refresh();
            if (IsOnServer(Kind))
            {
                _ = AskServerAsync();
            }
        };
        _pages = new($"Ignored, friends, relay bots and nick colors: {network.Title}") { IsReading = true };
        _pages.Add("", f);
        Refresh();
    }

    public static void Open(IDialogs dialogs, ChatNetwork network)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(network);
        dialogs.Open(own => new PeoplePages(own, network)._pages);
    }

    private int Kind => _kinds[_kind.Value];

    private static bool IsOnServer(int kind) => kind is > Colors and < Blocked;

    private static ServerListKind OnServer(int kind) => kind == 5 ? ServerListKind.Silence : ServerListKind.Accept;

    /// <summary>Asks for the list again, since the server can shorten or refuse what it was sent.</summary>
    private async Task AskServerAsync(string? to = null)
    {
        var kind = Kind;
        var found = await _network.Lists.AskAsync(OnServer(kind));
        _onServer[OnServer(kind)] = found;
        if (Kind == kind && !_pages.IsClosed)
        {
            Refresh(to);
            _dialogs.Say(found is null ? "The server didn't send its list" : Wording.Count(found.Count, "entry", "entries"));
        }
    }

    private void Refresh(string? to = null, bool focuses = false)
    {
        var c = _network.Config;
        static List<Row> Plain(IEnumerable<string> names) => [.. names.Select(n => new Row(n, n))];
        _rows = Kind switch
        {
            0 => [.. _network.IgnoredEntries.Select(i => new Row(i.Mask, i.Description + (i.IsEverywhere ? ", on every network" : ""), i))],
            1 => Plain(c.Friends),
            2 => Plain(c.TrustedSenders),
            3 => Plain(c.Bridges),
            Colors => [.. c.NickColors.Select(n => new Row(n.Nick, n.ToString()))],
            Blocked => Plain(_network.Blocks.Nicks),
            _ => Plain(_onServer.GetValueOrDefault(OnServer(Kind)) ?? []),
        };
        _note.Text = Kinds[Kind].Note;
        _list.Fill(_rows.Select(r => r.Text), _rows.FindIndex(r => r.Name.Equals(to, StringComparison.OrdinalIgnoreCase)) is >= 0 and var at ? at : Math.Max(0, _list.Selected), focuses);
        _buttons.Refresh();
    }

    private async Task AddAsync()
    {
        var kind = Kind;
        if (kind == 0)
        {
            await IgnoreAsync();
            return;
        }

        if (kind == Colors)
        {
            await ChangeColorAsync("");
            return;
        }

        if (await _dialogs.AskAsync("Add", kind switch { 2 => "_Account", 5 => "_Mask, such as ann!*@* or *!*@example.org", _ => "_Nick" }, "", kind == Blocked ? _network.Blocks.WhyNotNick : Parts.Word) is not { } name || !await CanChangeAsync())
        {
            return;
        }

        if (IsOnServer(kind))
        {
            await _network.Lists.ChangeAsync(OnServer(kind), name, isAdded: true);
            await AskServerAsync(name);
            return;
        }

        Set(name, isOn: true);
        Refresh(name, focuses: true);
    }

    private Task ChangeAsync() => Kind == Colors && _rows.ElementAtOrDefault(_list.Selected) is { } row ? ChangeColorAsync(row.Name) : Task.CompletedTask;

    /// <summary>Another color for a nick, or a color for one that has none yet.</summary>
    private async Task ChangeColorAsync(string nick)
    {
        if (await NickColorPages.ChangeAsync(_dialogs, _network, nick) is { } its)
        {
            Refresh(its, focuses: true);
            _dialogs.Say(NickColorPages.SaidOf(_network, its));
        }
    }

    private async Task IgnoreAsync()
    {
        TextField mask = new("_Nick or mask, such as ann or *!*@example.org", "") { WhyNot = Parts.Word };
        TextField levels = new("_Levels", "ALL") { WhyNot = Parts.WhyNotLevels };
        ChoiceField time = new("_For how long", [.. Times.Select(t => t.Name)], 0);
        CheckField isEverywhere = new("On _every network", false);
        if (!await _dialogs.AskFieldsAsync("Ignore", null, mask, levels, time, isEverywhere))
        {
            return;
        }

        // There is one entry for each mask, so this one would take the place of what is there. One for
        // lines with a certain text is another entry.
        if (_network.IgnoredEntries.FirstOrDefault(i => i.IsEverywhere == isEverywhere.Value && i.Mask.Equals(mask.Trimmed, StringComparison.OrdinalIgnoreCase) && !i.Description.Contains(", lines with ", StringComparison.Ordinal)) is { } known
            && !await _dialogs.AgreesAsync($"There is an entry for this already:\n\n{known.Description}\n\nReplace it?", isRisky: true, yes: "Replace"))
        {
            Refresh(known.Mask);
            return;
        }

        var until = Times[time.Value].Time;
        if (await Commands.RunOwnAsync(_network.App, _network.Server, "ignore", $"{(isEverywhere.Value ? "-all " : "")}{(until.Length > 0 ? $"-time {until} " : "")}{mask.Trimmed} {levels.Trimmed}"))
        {
            Refresh(mask.Trimmed);
        }
        else
        {
            await _dialogs.TellAsync(_network.App.Announcer.Last + ".");
        }
    }

    private async Task RemoveAsync()
    {
        if (_rows.ElementAtOrDefault(_list.Selected) is not { } row || !await CanChangeAsync())
        {
            return;
        }

        if (IsOnServer(Kind))
        {
            await _network.Lists.ChangeAsync(OnServer(Kind), row.Name, isAdded: false);
            await AskServerAsync();
            return;
        }

        if (row.Ignored is { } ignored)
        {
            _network.StopIgnoring(ignored);
        }
        else
        {
            Set(row.Name, isOn: false);
        }

        Refresh(focuses: true);
        _dialogs.Say($"{row.Name} removed");
    }

    /// <summary>The bouncer keeps its list, so nothing in it changes without it.</summary>
    private async Task<bool> CanChangeAsync()
    {
        if (Kind != Blocked || _network.Blocks.WhyNot is not { } why)
        {
            return true;
        }

        await _dialogs.TellAsync(why + ".");
        return false;
    }

    private void Set(string name, bool isOn)
    {
        switch (Kind)
        {
            case 1:
                _network.SetFriend(name, isOn);
                break;
            case 2:
                _network.SetTrustedSender(name, isOn);
                break;
            case Blocked:
                _network.Blocks.Set(name, isOn);
                break;
            case Colors:
                _network.SetNickColor(name, "");
                break;
            default:
                _network.SetBridge(name, isOn);
                break;
        }
    }

    private sealed record Row(string Name, string Text, IgnoredEntry? Ignored = null);
}
