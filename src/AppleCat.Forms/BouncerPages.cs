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
using System.Globalization;
using AppleCat.Core;
using AppleCat.Irc.Net;
using AppleCat.Irc.Session;

namespace AppleCat.Forms;

/// <summary>Looking after soju or ZNC: its networks, channels, certificates and users.</summary>
public sealed class BouncerPages
{
    private readonly ChatNetwork _network;
    private readonly ChatApp _app;
    private readonly IDialogs _dialogs;
    private readonly bool _isZnc;
    private readonly Pages _pages;
    private readonly ListField _networks = new("Net_works");
    private readonly ListField _answers = new("A_nswers") { IsShort = true };
    private readonly List<string> _said = [];
    private List<BouncerNetwork> _all = [];

    private BouncerPages(IDialogs dialogs, ChatNetwork network)
    {
        (_dialogs, _app, _network, _isZnc) = (dialogs, network.App, network, network.Config.Bouncer == BouncerKind.Znc);
        _pages = new($"{(_isZnc ? "ZNC" : "soju")}: {network.Title}") { IsReading = true, Below = new Form() };
        _pages.Add("Networks", Networks());
        _pages.Add("Channels", Channels());
        if (_isZnc)
        {
            _pages.Add("Modules", Modules());
        }

        _pages.Add("Certificates", Certificates());
        _pages.Add("Administration", Administration());
        _pages.Below.Add(_answers);
        network.BouncerChanged += Refresh;
        network.ServiceSpoke += Hear;
        _pages.Closed += () =>
        {
            network.BouncerChanged -= Refresh;
            network.ServiceSpoke -= Hear;
        };
        Refresh();
        _ = ListAsync();
    }

    /// <summary>Connects to the new bouncer and opens its window.</summary>
    public static void ConnectAndOpen(IDialogs dialogs, ChatNetwork bouncer)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(bouncer);
        void Show() => Open(dialogs, bouncer, dialogs is IChatWindow window
            ? () => window.Go((bouncer.App.Networks.FirstOrDefault(n => n.IsWholeBouncer && n.IsOnSameBouncer(bouncer)) ?? bouncer).Server, focusesBox: true)
            : null);

        if (bouncer.IsConnected)
        {
            Show();
            return;
        }

        void See(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(ChatNetwork.State) || bouncer.State is not (ConnectionState.Connected or ConnectionState.Disconnected))
            {
                return;
            }

            bouncer.PropertyChanged -= See;
            if (bouncer.IsConnected)
            {
                Show();
            }
        }

        bouncer.PropertyChanged += See;
        _ = bouncer.ConnectAsync();
    }

    /// <summary>Opens it beside the window.</summary>
    /// <param name="hears">Opens what the bouncer itself said, which isn't in the list otherwise.</param>
    public static void Open(IDialogs dialogs, ChatNetwork network, Action? hears = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(network);
        dialogs.Open(own =>
        {
            var pages = new BouncerPages(own, network)._pages;
            if (hears is not null)
            {
                pages.Extras.Add(new ButtonAction("Messages from the _bouncer", () =>
                {
                    pages.Close();
                    hears();
                }));
            }

            return pages;
        });
    }

    private async Task ListAsync()
    {
        if (await _network.ListBouncerNetworksAsync(isAsked: false) && !_pages.IsClosed && _network.BouncerNetworks.Count == 0)
        {
            _app.Announcer.Hint("No networks yet. New network adds one");
        }
    }

    private BouncerNetwork? Selected => _all.ElementAtOrDefault(_networks.Selected);

    private ChatNetwork? Here(BouncerNetwork network) => NetworkEdits.FindBouncerNetwork(_app, _network, network);

    private void Refresh()
    {
        var before = Selected?.Id;
        _all = [.. _network.BouncerNetworks.Values.OrderBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase)];
        List<string> rows = [.. _all.Select(n => string.Join(", ", new[]
        {
            n.Name, n.State.Length > 0 ? n.State : null, n.Error, Here(n) is null ? null : "in AppleCat",
        }.OfType<string>()))];
        if (!rows.SequenceEqual(_networks.Rows))
        {
            _networks.Fill(rows, _all.FindIndex(n => n.Id == before) is >= 0 and var at ? at : Math.Max(0, _networks.Selected));
        }
    }

    private void Hear(string who, string text)
    {
        // Someone who reads them stays where they are, also at the last one.
        var stays = _pages.FindFocus?.Invoke() == _answers || _answers.Selected < _said.Count - 1;
        var at = _answers.Selected;
        _said.Add(text);
        if (_said.Count > 500)
        {
            _said.RemoveAt(0);
            at--;
        }

        _answers.Fill(_said, stays ? Math.Max(0, at) : _said.Count - 1);
    }

    /// <summary>Does what /bouncer does with this, which says itself what came of it.</summary>
    private async Task RunAsync(string command)
    {
        await Commands.TypedAsync(_app, _network.Server, "/bouncer " + command);
        Refresh();
    }

    private async Task UseAsync(string command)
    {
        await Commands.RunOwnAsync(_app, _network.Server, "bouncer", command);
        Refresh();
    }

    private async Task TellAsync(string command)
    {
        await _network.TellBouncerAsync(command);
        Refresh();
    }

    private ButtonAction Run(string label, string command) => new(label, () => RunAsync(command));

    private ButtonAction Tell(string label, string command) => new(label, () => TellAsync(command));

    /// <summary>Does something with the selected network, or says that there is none.</summary>
    private async Task WithAsync(Func<BouncerNetwork, Task> act)
    {
        if (Selected is { } its)
        {
            await act(its);
        }
        else
        {
            _dialogs.Say("No networks");
        }
    }

    // ---- Networks.

    private Form Networks()
    {
        var f = new Form();
        f.Add(_networks);
        _networks.Chosen = BringAsync;
        _networks.Menu = Menu;
        f.Buttons(
            new ButtonAction("_Add to AppleCat", BringAsync), new ButtonAction("Add a_ll", () => UseAsync("import all")), new ButtonAction("New networ_k…", MakeNetworkAsync),
            new ButtonAction("_Edit…", () => WithAsync(EditNetworkAsync)), new ButtonAction("_Remove…", () => WithAsync(RemoveNetworkAsync)));
        f.Buttons(new ButtonAction("_More…", () => WithAsync(async _ =>
        {
            var menu = Menu();
            if (await _dialogs.PickAsync("More", "_What to do", [.. menu.Select(m => Field.Plain(m.Title))]) is { } picked)
            {
                menu[picked].Run!();
            }
        })));
        return f;
    }

    private List<MenuEntry> Menu()
    {
        if (Selected is not { } its)
        {
            return [];
        }

        var name = its.Name;
        MenuEntry Run(string title, string command) => new(title, () => _ = UseAsync(command));
        List<MenuEntry> menu =
        [
            Run("_Connect", "on " + name),
            Run("_Disconnect", "off " + name),
            new("_Login…", () => _ = LoginAsync()),
            Run("Log _out", "logout " + name),
            new("Commands on co_nnect…", () => _ = CommandsAsync()),
        ];
        if (!_isZnc)
        {
            menu.Add(Run("_Away while no client is connected", $"away {name} on"));
            menu.Add(Run("Never away by _itself", $"away {name} off"));
            menu.Add(new("_Make a certificate", () => _ = TellAsync(SojuCommands.MakeCertificate(name))));
            menu.Add(new("_Show the certificate's fingerprint", () => _ = TellAsync(SojuCommands.ShowCertificate(name))));
        }

        return menu;

        async Task LoginAsync()
        {
            TextField account = new("_Account", "") { WhyNot = Parts.Word };
            TextField password = new("Pass_word", "") { IsSecret = true, WhyNot = Parts.Needed };
            if (await _dialogs.AskFieldsAsync($"Login of {name}", "The bouncer logs in to the network with this.", account, password))
            {
                await RunAsync($"login {name} {account.Trimmed} {password.Value}");
            }
        }

        async Task CommandsAsync()
        {
            TextField lines = new("_Commands, one per line", "") { HasLines = true };
            if (await _dialogs.AskFieldsAsync($"Commands of {name}", "These replace the commands the bouncer has for this network.", lines))
            {
                await DoAsync(Commands.SetBouncerCommandsAsync(_network, name, lines.Lines));
            }
        }
    }

    private Task BringAsync() => WithAsync(async its =>
    {
        if (Here(its) is not null)
        {
            _dialogs.Say($"{its.Name} is already in AppleCat");
        }
        else
        {
            await UseAsync("import " + its.Name);
        }
    });

    /// <summary>What was left blank is up to the bouncer.</summary>
    private static string? Filled(TextField field) => field.Trimmed is { Length: > 0 } filled ? filled : null;

    /// <summary>Does something that says itself what came of it.</summary>
    private async Task<bool> DoAsync(Task<bool> work)
    {
        var done = await work;
        Refresh();
        return done;
    }

    private async Task MakeNetworkAsync()
    {
        TextField name = new(_isZnc ? "_Name" : "_Name (blank for its address)", "") { WhyNot = _isZnc ? Parts.Word : null };
        TextField host = new("Server _address, such as irc.libera.chat", "") { WhyNot = Parts.Word };
        TextField port = new("_Port", "6697") { WhyNot = Parts.Port };
        CheckField tls = new("_Encrypt connection (TLS)", true);
        TextField nick = new("Ni_ck (blank for the bouncer's)", "");
        TextField user = new("_Username (blank for the bouncer's)", "");
        TextField real = new("_Real name (blank for the bouncer's)", "");
        TextField password = new("Server pass_word (if required)", "") { IsSecret = true };
        CheckField isWanted = new("Add _it to AppleCat too", true);
        if (!await _dialogs.AskFieldsAsync("New network on the bouncer", null, name, host, port, tls, nick, user, real, password, isWanted))
        {
            return;
        }

        var draft = new BouncerDraft
        {
            Name = Filled(name),
            Address = host.Trimmed,
            Port = ushort.Parse(port.Trimmed, CultureInfo.InvariantCulture),
            UsesTls = tls.Value,
            Nick = Filled(nick),
            UserName = Filled(user),
            RealName = Filled(real),
            Password = password.Value.Length > 0 ? password.Value : null,
        };
        await DoAsync(Commands.AddToBouncerAsync(_app, _network, draft, isWanted.Value));
    }

    private Task EditNetworkAsync(BouncerNetwork its) => _isZnc ? EditZncAsync(its) : EditSojuAsync(its);

    private async Task EditZncAsync(BouncerNetwork its)
    {
        TextField nick = new("Ni_ck", ""), other = new("_Alternate nick", ""), user = new("_Username (ident)", ""), real = new("_Real name", "");
        TextField server = new("Add a _server, such as irc.example.org +6697", "") { WhyNot = static s => s.Length == 0 ? null : TypedServer.Read(s).Problem };
        if (!await _dialogs.AskFieldsAsync($"Edit {its.Name}", "What is left blank stays as it is.", nick, other, user, real, server))
        {
            return;
        }

        // ZNC's own way to write a server has a plus where it is encrypted.
        var added = server.Trimmed.Length > 0 ? TypedServer.Read(server.Trimmed).Server : null;
        var changes = new BouncerDraft
        {
            Nick = Filled(nick),
            OtherNick = Filled(other),
            UserName = Filled(user),
            RealName = Filled(real),
            Address = added?.Host,
            Port = added?.Port,
            UsesTls = added is null ? null : added.UsesTls ?? added.Port is null or 6697,
            Password = added?.Password,
        };
        if (changes != new BouncerDraft())
        {
            await DoAsync(Commands.ChangeOnBouncerAsync(_app, _network, its.Name, changes));
        }
    }

    private async Task EditSojuAsync(BouncerNetwork its)
    {
        string Now(string key) => its.Attributes.GetValueOrDefault(key, "");
        TextField Same(string label, string key) => new(label, Now(key));
        TextField name = new("_Name", its.Name) { WhyNot = Parts.Needed };
        TextField host = new("Server _address", Now("host")) { WhyNot = Parts.Word };
        var shownPort = Now("port") is { Length: > 0 } given ? given : new ServerEntry(its.Name).PortIn(Now("tls") != "0").ToString(CultureInfo.InvariantCulture);
        TextField port = new("_Port", shownPort) { WhyNot = Parts.Port };
        CheckField tls = new("_Encrypt connection (TLS)", Now("tls") != "0");
        TextField nick = Same("Ni_ck", "nickname"), user = Same("_Username", "username"), real = Same("_Real name", "realname");
        TextField password = new("New server pass_word (blank to keep it)", "") { IsSecret = true };
        TextField trusted = new("Trust the certificate with this _fingerprint (blank to change nothing)", "")
        {
            WhyNot = static f => f.Length == 0 || OwnCertificate.ReadFingerprint(f) is not null ? null : OwnCertificate.NoFingerprint,
        };
        if (!await _dialogs.AskFieldsAsync($"Edit {its.Name}", null, name, host, port, tls, nick, user, real, password, trusted))
        {
            return;
        }

        if (OwnCertificate.ReadFingerprint(trusted.Trimmed) is { } fingerprint)
        {
            // First, while the network still has the name that it had.
            await _network.TellBouncerAsync(SojuCommands.TrustCertificate(its.Name, fingerprint));
        }

        static string? Changed(TextField field, string before) => field.Trimmed == before ? null : field.Trimmed;
        var changes = new BouncerDraft
        {
            Name = Changed(name, its.Name),
            Address = Changed(host, Now("host")),
            Port = Changed(port, shownPort) is { } changed ? ushort.Parse(changed, CultureInfo.InvariantCulture) : null,
            UsesTls = tls.Value == (Now("tls") != "0") ? null : tls.Value,
            Nick = Changed(nick, Now("nickname")),
            UserName = Changed(user, Now("username")),
            RealName = Changed(real, Now("realname")),
            Password = password.Value.Length > 0 ? password.Value : null,
        };
        if (changes != new BouncerDraft())
        {
            await DoAsync(Commands.ChangeOnBouncerAsync(_app, _network, its.Name, changes));
        }
    }

    private async Task RemoveNetworkAsync(BouncerNetwork its)
    {
        var source = _network.Config;
        var here = Here(its);
        var local = here?.Config;
        var stayed = _network.IsConnected;
        void Check(object? sender, PropertyChangedEventArgs e) => stayed &= _network.IsConnected;

        _network.PropertyChanged += Check;
        try
        {
            if (!await _dialogs.AgreesAsync($"Remove {its.Name} from the bouncer?\n\nWhat the bouncer saved for it may be deleted too.", isRisky: true, yes: "Remove"))
            {
                return;
            }
        }
        finally
        {
            _network.PropertyChanged -= Check;
        }

        if (_pages.IsClosed)
        {
            return;
        }

        // A new entry may already have the same name or number.
        if (!stayed || source != _network.Config || !_app.Networks.Contains(_network) ||
            !_network.BouncerNetworks.TryGetValue(its.Id, out var current) || current.Name != its.Name)
        {
            _dialogs.Say("The connection or the list of networks changed. Check the list before removing a network");
            return;
        }

        if (!await DoAsync(Commands.RemoveFromBouncerAsync(_app, _network, its.Name)) || here is null || here == _network)
        {
            return;
        }

        bool SameEntry() => !_pages.IsClosed && here.Config == local && Here(its) == here
            && (here.Config.BouncerNetworkId.Length == 0 || here.Config.BouncerNetworkId == its.Id);
        if (SameEntry() && await NetworkPages.AgreesToRemoveAsync(_dialogs, _app, here) is { } forgets && SameEntry())
        {
            await NetworkPages.RemoveHereAsync(_dialogs, _app, here, forgets);
        }
    }

    // ---- The rest.

    private Form Channels()
    {
        var f = new Form();
        var channel = f.Text("Chann_el", _app.Current is { Kind: ConversationKind.Channel } open && open.Network == _network ? open.Name : "");
        async Task OnAsync(Func<string, Task> act)
        {
            var name = _network.Rules.ReadChannelName(channel.Trimmed);
            if ((name is null ? "Type a channel, such as #applecat" : _network.WhyNotOnBouncer(name)) is { } problem)
            {
                await _dialogs.RefuseAsync(_pages, channel, problem);
            }
            else
            {
                await act(name!);
            }
        }

        if (_isZnc)
        {
            var lines = f.Text("_Lines ZNC keeps", "500");
            f.Buttons(
                new ButtonAction("_Set", () => OnAsync(name => uint.TryParse(lines.Trimmed, out var count) ? TellAsync($"SetBuffer {name} {count}")
                    : _dialogs.RefuseAsync(_pages, lines, "Type a number of lines"))),
                new ButtonAction("Clear the_m", () => OnAsync(name => TellAsync("ClearBuffer " + name))),
                new ButtonAction("_Detach", () => OnAsync(name => TellAsync("Detach " + name))),
                new ButtonAction("_Attach", () => OnAsync(name => TellAsync("Attach " + name))),
                Tell("S_how channels", "ListChans"));
            return f;
        }

        // soju's own words for these are in SojuCommands.Filters, and the first leaves things as they are.
        string[] filters = ["No change", "soju's default", "Nothing", "Highlights", "All messages"];
        var relay = f.Choice("While detached, _pass on", filters, 0);
        var reattach = f.Choice("_Reattach on", filters, 0);
        var detach = f.Choice("_Stay attached because of", filters, 0);
        var after = f.Text("_Detach after being quiet for (such as 2h30m, 0 for never, blank for no change)", "");
        static string? Of(ChoiceField field) => field.Value == 0 ? null : SojuCommands.Filters[field.Value - 1];
        f.Buttons(
            new ButtonAction("Appl_y", () => OnAsync(async name =>
            {
                var time = after.Trimmed;
                if (time.Length > 0 && SojuCommands.WhyNotTime(time) is { } problem)
                {
                    await _dialogs.RefuseAsync(_pages, after, problem);
                }
                else if (SojuCommands.Channel(name, Of(relay), Of(reattach), Of(detach), time.Length > 0 ? time : null) is { } command)
                {
                    await TellAsync(command);
                }
                else
                {
                    _dialogs.Say("Nothing to change");
                }
            })),
            Tell("S_how channels", "channel status"));
        return f;
    }

    private Form Modules()
    {
        var f = new Form();
        var name = f.Text("_Module, such as playback", "");
        var arguments = f.Text("_Arguments (optional)", "");
        var scope = f.Choice("Load _for", ["This network", "All your networks"], 0);
        ButtonAction On(string label, Func<string, string> command) => new(label, () => Parts.Word(name.Trimmed) is null
            ? TellAsync(command($"--type={(scope.Value == 1 ? "user" : "network")} {name.Trimmed}"))
            : _dialogs.RefuseAsync(_pages, name, "Type a module's name"));
        f.Buttons(
            On("_Load", m => $"LoadMod {m} {arguments.Trimmed}".TrimEnd()), On("_Unload", m => "UnloadMod " + m), On("R_eload", m => "ReloadMod " + m),
            Tell("_Show loaded", "ListMods"), Tell("Show a_vailable", "ListAvailMods"));
        return f;
    }

    private Form Certificates()
    {
        var f = new Form();
        f.Note("With a certificate, AppleCat can log in to the bouncer without a password. Make one in this network's settings, on the Certificate tab.");
        f.Buttons(
            Run("_Use this computer's certificate", "certificate add"),
            Run("_Show certificates", "certificate list"),
            Ask("_Remove…", "Remove certificate", _isZnc ? "_Number, as listed" : "_Fingerprint, as listed", which => RunAsync("certificate remove " + which)));
        return f;
    }

    private ButtonAction Ask(string label, string title, string field, Func<string, Task> act, Func<string, string?>? whyNot = null) => new(label, async () =>
    {
        if (await _dialogs.AskAsync(title, field, "", whyNot ?? Parts.Word) is { } text)
        {
            await act(text);
        }
    });

    private Form Administration()
    {
        var f = new Form();
        List<ButtonAction> users =
        [
            new ButtonAction("_Show users", () => UseAsync("users")),
            new("_Add user…", async () =>
            {
                TextField name = new("_Name", "") { WhyNot = Parts.Word };
                TextField password = new("Pass_word", "") { IsSecret = true, WhyNot = Parts.Word };
                CheckField isAdmin = new("_Administrator", false);
                if (await _dialogs.AskFieldsAsync("Add user", null, name, password, isAdmin))
                {
                    await DoAsync(Commands.AddBouncerUserAsync(_app, _network, name.Trimmed, password.Value, isAdmin.Value));
                }
            }),
            new("_Remove user…", async () =>
            {
                TextField name = new("_Name", "") { WhyNot = Parts.Word };
                if (await _dialogs.AskFieldsAsync("Remove user", "The user's networks and settings on the bouncer are deleted too. This can't be undone.", name)
                    && await _dialogs.AgreesAsync($"Delete the user {name.Trimmed}?", isRisky: true, yes: "Delete"))
                {
                    await UseAsync("user remove -yes " + name.Trimmed);
                }
            }),
        ];
        List<ButtonAction> others = [Ask("Sen_d a notice…", "Notice to all users", "_Message", text => UseAsync("notice " + text), Parts.Needed), new ButtonAction("Sho_w status", () => UseAsync("status"))];
        if (_isZnc)
        {
            others.AddRange([Tell("Connected c_lients", "ListClients"), Tell("_Version", "Version"), Tell("_Uptime", "Uptime"), Tell("Save ZNC's se_ttings", "SaveConfig")]);
        }
        else
        {
            users.AddRange([Ask("Turn user o_ff…", "Turn user off", "_Name", name => UseAsync("user off " + name)), Ask("Turn user _on…", "Turn user on", "_Name", name => UseAsync("user on " + name))]);
        }

        f.Buttons([.. users]);
        f.Buttons([.. others]);
        return f;
    }
}
