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
using AppleCat.Irc.Net;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;

namespace AppleCat.Forms;

/// <summary>One network's settings, and what is asked about networks.</summary>
public sealed class NetworkPages
{
    private readonly ChatApp _app;
    private readonly NetworkConfig _config;
    private readonly IDialogs _dialogs;
    private readonly Pages _pages;

    /// <summary>When two names of channels are the same one here.</summary>
    private readonly IEqualityComparer<string> _names;

    /// <summary>The passwords and commands of servers and channels that are new here, by the names they are kept under.</summary>
    private readonly Dictionary<string, string> _newSecrets = [];

    /// <summary>The fields of what the core may refuse, by the names it has for them.</summary>
    private readonly Dictionary<string, TextField> _checked = [];

    private readonly Dictionary<string, TextField> _secrets = [];

    /// <summary>The fingerprints of certificates that are trusted here. What is there already isn't looked at again.</summary>
    private TextField? _trusted;
    private readonly string _trustedBefore;

    private NetworkPages(ChatApp app, NetworkConfig config, bool isNew, IDialogs dialogs, string? channelKey, IEqualityComparer<string>? names = null)
    {
        (_app, _config, _dialogs, _names) = (app, config, dialogs, names ?? ServerRules.Default.CaseMapping);
        _trustedBefore = string.Join(' ', config.AcceptedCertificates);
        if (channelKey is not null)
        {
            _newSecrets[Secrets.ChannelKey(config.Id, config.Channels[0].Name)] = channelKey;
        }

        _pages = new(isNew ? "Add network" : $"Edit {config}");
        _pages.Add("Connection", Server(), Reconnecting(), Proxy(), Advanced(), Capabilities());
        AddLogin();
        _pages.Add("On connect", OnConnect());
        _pages.Add("Messages", Filters(), Chats(), Routes());
        _pages.Add("Channels", Joining(), Places(), Ops());
        _pages.Add("Speech", Speech());
        _pages.Add("Sounds and notifications", Alerts());
        _pages.Add("Default messages", Defaults(), Replies());
        _pages.Add("History and logs", Logs());
        _pages.WhyNot = WhyNot;
    }

    // ---- What is asked.

    /// <summary>Asks for a new network, and gives it when there is one. It isn't connected to yet.</summary>
    public static async Task<ChatNetwork?> AddAsync(IDialogs dialogs, ChatApp app, NetworkConfig? start = null, string? channelKey = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        var config = start ?? new NetworkConfig();
        NetworkPages? made = null;
        return await dialogs.ShowAsync(own => (made = new(app, config, isNew: true, own, channelKey))._pages) ? NetworkEdits.Add(app, config, made!.SecretsTyped()) : null;
    }

    public static async Task EditAsync(IDialogs dialogs, ChatApp app, ChatNetwork network)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(network);
        var before = network.Config.Copy();
        var config = before.Copy();
        NetworkPages? made = null;
        if (!await dialogs.ShowAsync(own => (made = new(app, config, isNew: false, own, null, network.Names))._pages))
        {
            return;
        }

        var needsConnecting = NetworkEdits.Change(network, before, config, made!.SecretsTyped(), made.HasNewTrust ? config.AcceptedCertificates : null);
        if (needsConnecting && await dialogs.AgreesAsync("Reconnect now to use the changes?", yes: "Reconnect"))
        {
            await network.DisconnectAsync();
            await network.ConnectAsync();
        }
    }

    /// <summary>Makes sure there is a nick to connect with. False when the user gave none.</summary>
    public static async Task<bool> HasNickAsync(IDialogs dialogs, ChatApp app, ChatNetwork network)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(network);
        if (network.Config.Nick.Length > 0)
        {
            return true;
        }

        var nick = app.UsualNick is { Length: > 0 } usual ? usual
            : await dialogs.AskAsync("Your nick", "_Nick", "", static n => n.Length == 0 || n.Any(char.IsWhiteSpace) ? "Type a nick, without spaces" : null);
        if (nick is null)
        {
            return false;
        }

        app.UseNick(nick);
        return true;
    }

    /// <summary>
    /// All networks: the common ones, which are there from the start, and those the user added.
    /// Gives the one that was chosen to connect to, or null.
    /// </summary>
    public static async Task<ChatNetwork?> ChooseAsync(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        ListField? list = null;
        Action? end = null;
        ChatNetwork? bouncer = null;
        ChatNetwork? Selected() => list!.Selected < 0 ? null : app.ListedNetworks.ElementAtOrDefault(list.Selected);
        Pages? pages = null;
        var isAgreed = await dialogs.ShowAsync(own => pages = Pages.Of("Networks", f =>
        {
            list = f.Add(new ListField("_Networks") { Empty = "No networks yet" });
            var atStart = f.Check("Auto-connect at _startup", false);
            var onlyUsed = f.Check("On_ly networks that I use", app.Preferences.ListsOnlyUsedNetworks);
            onlyUsed.Changed += () =>
            {
                if (app.Preferences.ListsOnlyUsedNetworks != onlyUsed.Value)
                {
                    var selected = Selected();
                    app.Preferences.ListsOnlyUsedNetworks = onlyUsed.Value;
                    app.SaveSoon();
                    Fill(selected, focuses: false);
                    own.Say(Wording.Count(list.Rows.Count, "network", "networks"));
                }
            };
            var watched = new List<ChatNetwork>();
            void ShowStart() => atStart.Value = Selected()?.Config.ConnectAtStart == true;
            void Fill(ChatNetwork? selected, bool focuses)
            {
                list.Fill(
                    app.ListedNetworks.Select(n => $"{n.Title}, {n.StateText}{(n.Config.ConnectAtStart ? ", auto-connect" : "")}"),
                    Math.Max(0, selected is null ? 0 : app.ListedNetworks.ToList().IndexOf(selected)), focuses);
                ShowStart();
            }

            void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (e.PropertyName is nameof(ChatNetwork.StateText) or nameof(ChatNetwork.State) or nameof(ChatNetwork.Title))
                {
                    Fill(Selected(), focuses: false);
                }
            }

            void Watch()
            {
                end?.Invoke();
                watched = [.. app.Networks];
                watched.ForEach(n => n.PropertyChanged += OnChanged);
                end = () => watched.ForEach(n => n.PropertyChanged -= OnChanged);
            }

            list.Changed += ShowStart;
            Fill(app.Current?.Network, focuses: false);
            Watch();
            atStart.Changed += async () =>
            {
                if (Selected() is not { } network || network.Config.ConnectAtStart == atStart.Value)
                {
                    // Only another network was selected.
                    return;
                }

                // Asked for now, because there may be nobody to ask when it connects.
                var isWanted = atStart.Value && await HasNickAsync(own, app, network);
                network.Config.ConnectAtStart = isWanted;
                atStart.Value = isWanted;
                app.SaveSoon();
                Fill(network, focuses: false);
            };
            async Task EditSelectedAsync()
            {
                if (Selected() is { } network)
                {
                    await EditAsync(own, app, network);
                    Fill(network, focuses: true);
                }
            }

            async Task RemoveAsync()
            {
                if (Selected() is not { } network)
                {
                    return;
                }

                if (await AgreesToRemoveAsync(own, app, network) is not { } forgets || !app.Networks.Contains(network))
                {
                    return;
                }

                var next = app.ListedNetworks.ElementAtOrDefault(list.Selected + 1) ?? app.ListedNetworks.ElementAtOrDefault(list.Selected - 1);
                var removing = RemoveHereAsync(own, app, network, forgets);
                Watch();
                Fill(next, focuses: true);
                await removing;
            }

            async Task AddBouncerAsync()
            {
                if (await MakeBouncerAsync(own, app) is { } added)
                {
                    bouncer = added;
                    pages!.Close();
                }
            }

            // The order here is that of the conversations too.
            void Move(int by)
            {
                if (Selected() is { } network)
                {
                    var hasMoved = app.MoveListedNetwork(network, by);
                    Watch();
                    Fill(network, focuses: false);
                    own.Say(hasMoved ? $"{network.Title} is {list.Selected + 1} of {list.Rows.Count}" : $"{network.Title} is {(by < 0 ? "first" : "last")} already");
                }
            }

            list.Removed = () => _ = RemoveAsync();
            f.Buttons(
                new ButtonAction("_Disconnect", async () =>
                {
                    if (Selected() is { } network)
                    {
                        await network.DisconnectAsync();
                    }
                }),
                new ButtonAction("_Add…", async () =>
                {
                    if (await AddAsync(own, app) is { } added)
                    {
                        Watch();
                        Fill(added, focuses: true);
                    }
                }),
                new ButtonAction("Add _bouncer…", AddBouncerAsync),
                new ButtonAction("_Import…", async () =>
                {
                    if (await ImportPages.AskAsync(own, app) is { Count: > 0 } added)
                    {
                        Watch();
                        Fill(added[0], focuses: true);
                    }
                }));
            f.Buttons(
                new ButtonAction("_Edit…", EditSelectedAsync),
                new ButtonAction("_Remove…", RemoveAsync),
                new ButtonAction("Move _up", () => Move(-1)),
                new ButtonAction("Move do_wn", () => Move(1)));
        }, "_Connect"));
        end?.Invoke();
        if (bouncer is not null)
        {
            BouncerPages.ConnectAndOpen(dialogs, bouncer);
            return bouncer;
        }

        if (!isAgreed || Selected() is not { } chosen)
        {
            return null;
        }

        if (!chosen.IsConnected)
        {
            if (!await HasNickAsync(dialogs, app, chosen))
            {
                return null;
            }

            _ = chosen.ConnectAsync();
        }

        return chosen;
    }

    internal static async Task RemoveHereAsync(IDialogs dialogs, ChatApp app, ChatNetwork network, bool forgets)
    {
        var problem = await app.RemoveNetworkAsync(network, forgets);
        dialogs.Say(problem ?? (forgets ? $"Removed {network.Title} and its history" : $"Removed {network.Title}"));
    }

    /// <summary>Whether its history goes too, or null when it stays.</summary>
    public static async Task<bool?> AgreesToRemoveAsync(IDialogs dialogs, ChatApp app, ChatNetwork network)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(network);
        var (question, hasHistory) = await app.AskBeforeRemovingAsync(network);
        if (!hasHistory)
        {
            return await dialogs.AgreesAsync(question, isRisky: true, yes: "Remove") ? false : null;
        }

        var forgets = false;
        return await dialogs.ShowAsync(_ => Pages.Of("Remove " + network.Title, f =>
        {
            f.Note(Field.Escape(question));
            f.Check("Also delete its _history on this computer (can't be undone)", false, v => forgets = v);
        }, "_Remove")) ? forgets : null;
    }

    /// <summary>Asks for a bouncer itself, without choosing one of its networks. Those come next, in its window.</summary>
    private static async Task<ChatNetwork?> MakeBouncerAsync(IDialogs dialogs, ChatApp app)
    {
        var config = new NetworkConfig();
        TextField? password = null;
        if (!await dialogs.ShowAsync(_ => Pages.Of("Add bouncer", f =>
        {
            f.Choice("_Kind", ["soju", "ZNC"], 0, v => config.Bouncer = v == 0 ? BouncerKind.Soju : BouncerKind.Znc);
            f.Text("Server _address", "", v => config.Host = v, Parts.Word);
            f.Text("_Port", "6697", v => config.Port = Port(v), Parts.Port).Purpose = TextPurpose.Number;
            f.Check("_Encrypt connection (TLS)", true, v => config.UseTls = v);
            f.Text("_Username", "", v => config.BouncerUser = v, Parts.Word);
            password = f.Add(new TextField("Pass_word", "") { IsSecret = true, WhyNot = Parts.Needed });
            f.Text("Client _ID, a name for this computer (optional)", config.Device, v => config.Device = v, static d => d.Length == 0 ? null : Parts.Word(d));
            f.Text("_Nick", app.UsualNick, v => config.Nick = v, Parts.Word).Purpose = TextPurpose.UserName;
        })))
        {
            return null;
        }

        config.Name = ChatNetwork.NameOf(config.Bouncer);
        return NetworkEdits.Add(app, config, new Dictionary<string, string> { [Secrets.Bouncer(config.Id)] = password!.Value });
    }

    // ---- The forms.

    private string? Secret(string name) => _app.Secrets.Find(name);

    private TextField Secret(Form f, string label, string name) => _secrets[name] = f.Secret(label, Secret(name));

    /// <summary>A text that the core looks at too, by what it calls it.</summary>
    private TextField Text(Form f, string label, string value, string name, Action<string> keep)
    {
        var field = f.Text(label, value);
        _checked[name] = field;
        _toConfig.Add(() => keep(field.Trimmed));
        return field;
    }

    /// <summary>What goes into the config before the core looks at it.</summary>
    private readonly List<Action> _toConfig = [];

    private static int Port(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) ? port : 0;

    private Form Server()
    {
        var (f, c) = (new Form("Server"), _config);
        f.Text("_Name", c.Name, v => c.Name = v);
        var host = Text(f, "Server _address", c.Host, nameof(c.Host), v => c.Host = v);
        var port = Text(f, "_Port", c.Port.ToString(CultureInfo.InvariantCulture), nameof(c.Port), v => c.Port = Port(v));
        var tls = f.Check("_Encrypt connection (TLS)", c.UseTls);
        _toConfig.Add(() => c.UseTls = tls.Value);
        var password = f.Secret("Server pass_word (if required)", Secret(Secrets.Server(c.Id)));
        _trusted = f.Text("_Trust the certificate with this fingerprint (blank to need a valid one)", _trustedBefore);
        f.Check("Auto-_connect at startup", c.ConnectAtStart, v => c.ConnectAtStart = v);
        OtherServers(f, host, port, tls, password);
        AddColor(f);
        return f;
    }

    /// <summary>The color that marks the network and its conversations in lists. Their names say which network it is too.</summary>
    private void AddColor(Form f)
    {
        var c = _config;
        var color = f.Text("Co_lor of its mark in the buffer list, such as blue (blank for none)", c.Color, v => c.Color = NickColors.Kept(v), NickColors.WhyNot);
        if (ColorFields.Choose(_dialogs, color, "C_hoose a color…", "Color of the network") is { Length: > 0 } buttons)
        {
            f.Buttons(buttons);
        }
    }

    /// <summary>The servers after the first one, whose fields are above them.</summary>
    private void OtherServers(Form f, TextField host, TextField port, CheckField tls, TextField password)
    {
        var c = _config;
        var firstOptions = c.ServerOptions;
        var options = ServerEntry.Read($"x {firstOptions}");
        var kind = f.Choice("_First server's IP version", ["As for the network", "IPv4 only", "IPv6 only"], (int)(options?.AddressKind ?? AddressKind.Any));
        var local = f.Text("First server's local address (_blank for that of the network)", options?.LocalAddress ?? "", null, WhyNotAddress);
        void Changed() => firstOptions = new ServerEntry("x")
        {
            AddressKind = kind.Value == 0 ? null : (AddressKind)kind.Value,
            LocalAddress = local.Trimmed,
        }.Options;
        kind.Changed += Changed;
        local.Changed += Changed;
        var others = c.Servers.Skip(1).Select(s => new ServerRow(s, Secret(NetworkEdits.PasswordName(c, s)) ?? "")).ToList();
        var list = f.Add(new ListField("_Other servers, tried in turn when that one can't be reached") { IsShort = true, Empty = "No other servers" });
        void Fill(int selected, bool focuses) => list.Fill(others.Select(o => o.Server.Describe(tls.Value) + (o.Password.Length > 0 ? ", with a password" : "")), selected, focuses);

        // The server in the fields, or null while there is none.
        ServerRow? First() => host.Trimmed.Length == 0 || TypedServer.ReadPort(port.Trimmed) is not { } typed ? null
            : new((ServerEntry.Read($"x {firstOptions}") ?? new ServerEntry("x")) with { Host = host.Trimmed, Port = typed.Number, UsesTls = tls.Value }, password.Value);
        List<ServerRow> All() => First() is { } first ? [first, .. others] : [];

        // One password is kept for each address and port, so the same server twice would lose one.
        bool IsSame(ServerEntry one, ServerEntry other) => one.Host.Equals(other.Host, StringComparison.OrdinalIgnoreCase) && one.PortIn(tls.Value) == other.PortIn(tls.Value);

        async Task ChangeAsync(int at)
        {
            var twin = -1;
            string? WhyNot(ServerEntry typed)
            {
                twin = others.FindIndex(o => IsSame(o.Server, typed));
                twin = twin == at ? -1 : twin;
                return twin >= 0 ? $"{typed.Host} is in the list already with that port. Cancel, and edit that one"
                    : First() is { } first && IsSame(first.Server, typed) ? $"{typed.Host} with that port is the first server already. It is in the fields above the list" : null;
            }

            if (await AskServerAsync(at < 0 ? null : others[at], tls.Value, WhyNot) is not { } changed)
            {
                if (twin >= 0)
                {
                    Fill(twin, focuses: true);
                }

                return;
            }

            if (at < 0)
            {
                at = others.Count;
                others.Add(changed);
            }
            else
            {
                others[at] = changed;
            }

            Fill(at, focuses: true);
        }

        Task ChangeSelectedAsync() => list.Selected < 0 ? Task.CompletedTask : ChangeAsync(list.Selected);
        void Remove()
        {
            if (list.Selected >= 0)
            {
                others.RemoveAt(list.Selected);
                Fill(list.Selected, focuses: true);
            }
        }

        // What was in the fields goes into the list.
        var oldPort = port.Value;
        async Task MakeFirstAsync()
        {
            if (list.Selected < 0)
            {
                return;
            }

            var (at, isEncrypted) = (list.Selected, tls.Value);
            var chosen = others[at];
            if (host.Trimmed.Length > 0)
            {
                if (port.Trimmed.Length == 0)
                {
                    port.Value = oldPort;
                }

                if (TypedServer.ReadPort(port.Trimmed) is null)
                {
                    await _dialogs.RefuseAsync(_pages, port, "The port is a number from 1 to 65535, usually 6697");
                    return;
                }
            }

            if (host.Trimmed.Length > 0 && WhyNotAddress(local.Trimmed) is { } wrong)
            {
                await _dialogs.RefuseAsync(_pages, local, wrong);
                return;
            }

            if (First() is { } first)
            {
                others[at] = first;
            }
            else
            {
                others.RemoveAt(at);
            }

            (host.Value, port.Value, password.Value) = (chosen.Server.Host, chosen.Server.PortIn(isEncrypted).ToString(CultureInfo.InvariantCulture), chosen.Password);
            (tls.Value, firstOptions) = (chosen.Server.IsEncrypted(isEncrypted), chosen.Server.Options);
            oldPort = port.Value;
            kind.Value = (int)(chosen.Server.AddressKind ?? AddressKind.Any);
            local.Value = chosen.Server.LocalAddress;
            Fill(at, focuses: true);
            _dialogs.Say($"{chosen.Server.Host} is the first server");
        }

        Fill(0, focuses: false);
        list.Chosen = ChangeSelectedAsync;
        list.Removed = Remove;
        f.Buttons(
            new ButtonAction("Add ser_ver…", () => ChangeAsync(-1)),
            new ButtonAction("E_dit server…", ChangeSelectedAsync),
            new ButtonAction("_Remove server", Remove),
            new ButtonAction("Ma_ke it the first", MakeFirstAsync));

        // Before the fields of the first go into the settings, as the old servers have to be known.
        var before = All();
        _whyNotServers = () => First() is { } first && !before.Contains(first) && others.FindIndex(o => IsSame(o.Server, first.Server)) is >= 0 and var twin
            ? new(host, $"{first.Server.Host} is among the other servers already with that port. Choose it there and make it the first, or remove it") : null;
        var hasPlaced = false;
        _toConfig.Insert(0, () =>
        {
            var now = All();
            if (now.Count > 0 && (hasPlaced || !now.SequenceEqual(before)))
            {
                hasPlaced = true;
                NetworkEdits.PlaceServers(c, [.. now.Select(s => (s.Server, s.Password))], _newSecrets);
            }
        });
    }

    /// <summary>What is wrong with the servers together.</summary>
    private Func<FieldProblem?>? _whyNotServers;

    /// <param name="whyNot">Why it can't be this one.</param>
    private async Task<ServerRow?> AskServerAsync(ServerRow? old, bool isFirstEncrypted, Func<ServerEntry, string?> whyNot)
    {
        ServerRow? made = null;
        var its = old?.Server;
        return await _dialogs.ShowAsync(_ => Pages.Of(old is null ? "Add server" : "Edit server", f =>
        {
            TextField? port = null;
            CheckField? tls = null;
            var host = f.Text("Server _address", its?.Host ?? "", null, t => TypedServer.Read(t) is { Server: null, Problem: { } wrong } ? wrong
                : TypedServer.Read(t).Server is { } typed && (typed.Port ?? TypedServer.ReadPort(port!.Trimmed)?.Number) is { } number ? whyNot(new(typed.Host, number)) : null);
            port = f.Text("_Port", (its?.PortIn(isFirstEncrypted) ?? 6697).ToString(CultureInfo.InvariantCulture), null,
                static t => TypedServer.ReadPort(t.Trim()) is null ? "The port is a number from 1 to 65535, usually 6697" : null);
            tls = f.Check("_Encrypt connection (TLS)", its?.IsEncrypted(isFirstEncrypted) != false);
            var password = f.Secret("Pass_word (if required)", old?.Password);
            var kind = f.Choice("_IP version", ["As for the network", "IPv4 only", "IPv6 only"], (int)(its?.AddressKind ?? AddressKind.Any));
            var local = f.Text("_Local address (blank for that of the network)", its?.LocalAddress ?? "", null, WhyNotAddress);
            f.Keep(() =>
            {
                // An address with its port, or a link, counts more than the field with the usual one.
                var typed = TypedServer.Read(host.Trimmed).Server!;
                made = new(
                    new ServerEntry(typed.Host, typed.Port ?? TypedServer.ReadPort(port.Trimmed)!.Value.Number)
                    {
                        UsesTls = typed.UsesTls ?? tls.Value,
                        AddressKind = kind.Value == 0 ? null : (AddressKind)kind.Value,
                        LocalAddress = local.Trimmed,
                    },
                    password.Value.Length > 0 ? password.Value : typed.Password ?? "");
            });
        })) ? made : null;
    }

    private static string? WhyNotAddress(string text) =>
        text.Trim().Length > 0 && !IsAddress(text.Trim()) ? "Type one of this computer's addresses, such as 192.168.1.20" : null;

    private Form Reconnecting()
    {
        var f = new Form("Reconnecting");
        f.Check("_Reconnect after losing the connection", _config.Reconnects, v => _config.Reconnects = v);
        Own(f, "_Seconds before connecting again (each try after waits twice as long)", "reconnect_seconds");
        Own(f, "_Most seconds between two tries", "reconnect_longest");
        Own(f, "_Give up after this many tries that failed (0 to go on for ever)", "reconnect_tries");
        Own(f, "_Channels to join again", "rejoin_channels", Parts.RejoinKinds);
        Own(f, "Seconds _between two checks that the server is still there", "ping_seconds");
        Own(f, "Seconds that the server has to _answer such a check", "ping_timeout");
        Own(f, "_Lines that go out before the wait between them begins", "send_at_once");
        Own(f, "M_illiseconds between lines when many are sent (0 for no wait)", "send_delay");
        return f;
    }

    private Form Proxy()
    {
        var (f, c) = (new Form("Proxy"), _config);
        var uses = f.Choice("Pro_xy", ["As in Settings", "One of its own", "None"], (int)c.ProxyUse);
        var kind = f.Choice("Proxy _type", ["SOCKS5", "HTTP"], (int)c.ProxyKind);
        var port = 0;
        TextField[] fields =
        [
            Text(f, "Proxy a_ddress", c.ProxyHost, nameof(c.ProxyHost), v => c.ProxyHost = v),
            Text(f, "Proxy po_rt", c.ProxyPort.ToString(CultureInfo.InvariantCulture), nameof(c.ProxyPort), v => port = Port(v)),
            Text(f, "Proxy _username", c.ProxyUser, nameof(c.ProxyUser), v => c.ProxyUser = v),
            Secret(f, "Proxy pa_ssword", Secrets.Proxy(c.Id)),
        ];
        _toConfig.Add(() =>
        {
            c.ProxyUse = (ProxyUse)uses.Value;
            c.ProxyKind = (ProxyKind)kind.Value;
            c.ProxyPort = c.ProxyUse == ProxyUse.On || port > 0 ? port : c.ProxyPort;
        });
        void Show() => Array.ForEach([kind, .. fields], (Field field) => field.IsShown = uses.Value == (int)ProxyUse.On);
        uses.Changed += Show;
        Show();
        return f;
    }

    private Form Advanced()
    {
        var (f, c) = (new Form("Advanced"), _config);
        Own(f, "_IP version", "ip_version", Parts.AddressKinds);
        Own(f, "Go over to IP_v4 when a connection over IPv6 broke, until AppleCat is closed", "ipv4_fallback");
        Own(f, "_Local address (blank for any)", "local_address");
        Own(f, "Seconds that a server has to _take the connection", "connect_timeout");
        f.Choice("_Sending speed", ["Normal", "Slow", "Fast", "Unlimited (your own server)"], (int)c.Pace, v => c.Pace = (NetworkPace)v);
        Text(f, "Fallback encodin_g, such as windows-1251", c.OldEncoding, nameof(c.OldEncoding), v => c.OldEncoding = v);
        f.Check("_Write in that encoding too", c.SendsOldEncoding, v => c.SendsOldEncoding = v);
        return f;
    }

    private static string[] Words(string text) => text.Split((char[])[' ', ','], StringSplitOptions.RemoveEmptyEntries);

    private void AddLogin()
    {
        var c = _config;
        var identity = new Form("Identity");
        Text(identity, "Ni_ck", c.Nick.Length > 0 ? c.Nick : _app.UsualNick, nameof(c.Nick), v => c.Nick = v).Purpose = TextPurpose.UserName;
        Text(identity, "_Alternate nicks, separated by spaces", string.Join(' ', c.OtherNicks), nameof(c.OtherNicks), v => c.OtherNicks = [.. Words(v)]);
        identity.Text("_Real name", c.RealName, v => c.RealName = v).Purpose = TextPurpose.Name;
        identity.Text("_Username (ident)", c.UserName, v => c.UserName = v).Purpose = TextPurpose.UserName;
        identity.Text("Your _modes, such as +ix", c.UserModes, v => c.UserModes = v);

        var login = new Form("Login");
        var byBouncer = login.Note("Your bouncer logs in to this network. How to log in to the bouncer is on the Bouncer tab.");
        var method = login.Choice("_Login method", ["None", "SASL password", "SASL EXTERNAL (certificate)", "NickServ password", "SASL ECDSA (certificate's key)"], (int)c.Login);
        var account = login.Text("Account na_me (blank for your nick)", c.Account, v => c.Account = v);
        var password = Secret(login, "Pass_word", Secrets.Account(c.Id));
        _checked[NetworkEdits.Password] = password;
        var sasl = login.Choice("SASL mec_hanism", ["Automatic", "SCRAM-SHA-512", "SCRAM-SHA-256", "PLAIN"], (int)c.SaslMethod, v => c.SaslMethod = (SaslMethod)v);
        var optional = login.Check("_Stay connected if login fails (others may see your address)", c.ConnectsWithoutLogin, v => c.ConnectsWithoutLogin = v);
        var answers = login.Check("Identify when NickSer_v asks", c.AnswersNickServ, v => c.AnswersNickServ = v);
        var service = Text(login, "Service _name (blank for NickServ)", c.NickServName, nameof(c.NickServName), v => c.NickServName = v);
        var command = Text(login, "Lo_gin command (blank for IDENTIFY), such as AUTH $account $password", c.NickServCommand, nameof(c.NickServCommand), v => c.NickServCommand = v);
        var host = login.Text("Services hos_t (blank to trust the first that answers)", c.NickServAddress, v => c.NickServAddress = v);
        login.Lines("Other hosts that may get my password for _uploads, one per line", c.UploadHosts, v => c.UploadHosts = v);

        var bouncer = new Form("Bouncer");
        var kind = bouncer.Choice("_Bouncer", ["None", "ZNC", "soju"], (int)c.Bouncer);
        List<Field> ofBouncer =
        [
            Text(bouncer, "_Username", c.BouncerUser, nameof(c.BouncerUser), v => c.BouncerUser = v),
            Secret(bouncer, "Pass_word", Secrets.Bouncer(c.Id)),
            bouncer.Text("_Network on the bouncer", c.BouncerNetwork, v =>
            {
                if (c.BouncerNetwork != v)
                {
                    // Another one, whose identifier isn't known.
                    (c.BouncerNetwork, c.BouncerNetworkId) = (v, "");
                }
            }),
            bouncer.Text("Client _ID, a name for this computer (optional)", c.Device, v => c.Device = v),
        ];
        var before = bouncer.Fields.Count;
        Own(bouncer, "_Show the bouncer itself in the buffer list, also when all is well", "show_bouncers");
        ofBouncer.AddRange(bouncer.Fields.Skip(before));
        Field[] ofZnc =
        [
            bouncer.Choice("_Playback", ["Missed messages", "All", "None"], (int)c.Playback, v => c.Playback = (PlaybackRange)v),
            bouncer.Check("Cl_ear playback once received (affects your other clients)", c.ClearsPlayback, v => c.ClearsPlayback = v),
        ];
        var usesCertificate = bouncer.Check("Log in with the _certificate instead of the password", c.UsesBouncerCertificate);
        Field[] ofSoju =
        [
            usesCertificate,
            bouncer.Check("Share _muted buffers with your other clients", c.SharesMutes, v => c.SharesMutes = v),
            bouncer.Check("Share pinned buffers with your _other clients", c.SharesPins, v => c.SharesPins = v),
        ];
        _toConfig.Add(() => (c.Login, c.Bouncer, c.UsesBouncerCertificate) = ((LoginKind)method.Value, (BouncerKind)kind.Value, usesCertificate.Value));

        void Show()
        {
            var hasBouncer = kind.Value > 0;
            var way = hasBouncer ? LoginKind.None : (LoginKind)method.Value;
            var isZnc = kind.Value == (int)BouncerKind.Znc;
            void Shown(bool isShown, params Field[] fields) => Array.ForEach(fields, f => f.IsShown = isShown);
            Shown(hasBouncer, [.. ofBouncer]);
            Shown(isZnc, ofZnc);
            Shown(hasBouncer && !isZnc, ofSoju);
            Shown(hasBouncer, byBouncer);
            Shown(!hasBouncer, method);
            Shown(way != LoginKind.None, account);
            Shown(way is LoginKind.Password or LoginKind.NickServ, password, answers, host);
            Shown(way == LoginKind.NickServ, service, command);
            Shown(way == LoginKind.Password, sasl);
            Shown(way is not (LoginKind.NickServ or LoginKind.None), optional);
        }

        kind.Changed += Show;
        method.Changed += Show;
        Show();
        _pages.Add("Identity and login", identity, login, bouncer, Certificate());
    }

    private Form Certificate()
    {
        var (f, c) = (new Form("Certificate"), _config);
        var file = Text(f, "Certificate _file (blank for none)", c.CertificateFile, nameof(c.CertificateFile), v => c.CertificateFile = v);
        var password = Secret(f, "Certificate pass_word", Secrets.Certificate(c.Id));
        f.Buttons(
            new ButtonAction("_Browse…", async () =>
            {
                if (await _dialogs.OpenFileAsync("Certificate", "pfx", "p12", "pem") is { } path)
                {
                    file.Value = path;
                }
            }),
            new ButtonAction("_Make a certificate", async () =>
            {
                if (file.Trimmed.Length > 0)
                {
                    await _dialogs.TellAsync("This network has a certificate already. Clear the field to make another.");
                    return;
                }

                try
                {
                    (file.Value, password.Value) = OwnCertificate.MakeFor(_app, c);
                    _dialogs.Say("Certificate made");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
                {
                    await _dialogs.TellAsync("The certificate can't be saved: " + e.Message);
                }
            }));
        f.Note("Your account or bouncer has to know the certificate. After connecting with it, type /certificate add.");
        return f;
    }

    private Form OnConnect()
    {
        var (f, c) = (new Form(), _config);
        var channels = c.Channels.Where(NetworkEdits.IsInList)
            .Select(one => new ChannelRow(one.Name, one.HasKey, NetworkEdits.JoinsOnConnect(c, one.Name), one.Bots, Secret(Secrets.ChannelCommand(c.Id, one.Name)) ?? "")).ToList();
        var list = f.Add(new ListField("C_hannels") { Empty = "No channels" });
        void Fill(int selected, bool focuses) => list.Fill(channels.Select(one => one.ToString()), selected, focuses);
        void Forget(ChannelRow gone) => _newSecrets[Secrets.ChannelKey(c.Id, gone.Name)] = _newSecrets[Secrets.ChannelCommand(c.Id, gone.Name)] = "";
        ChannelConfig? Kept(string name) => c.Channels.Find(channel => !NetworkEdits.IsInList(channel) && _names.Equals(channel.Name, name));
        void Remove()
        {
            if (list.Selected >= 0)
            {
                Forget(channels[list.Selected]);
                channels.RemoveAt(list.Selected);
                Fill(list.Selected, focuses: true);
            }
        }

        async Task ChangeAsync(ChannelRow? old)
        {
            var twin = -1;
            string? WhyNot(string typed)
            {
                twin = channels.FindIndex(one => one != old && _names.Equals(one.Name, typed));
                return twin < 0 ? null : $"{channels[twin].Name} is in the list already. Cancel, and edit that one";
            }

            if (await AskChannelAsync(old, WhyNot) is not { } changed)
            {
                if (twin >= 0)
                {
                    Fill(twin, focuses: true);
                }

                return;
            }

            var (row, key) = changed;
            if (old is not null)
            {
                Forget(old);
            }

            // One that is only kept open isn't in the list. What it has isn't lost by what was left blank here.
            if (Kept(row.Name) is { } kept)
            {
                key = key.Length > 0 ? key : Secret(Secrets.ChannelKey(c.Id, kept.Name)) ?? "";
                row = row with
                {
                    HasKey = key.Length > 0,
                    Bots = row.Bots.Length > 0 ? row.Bots : kept.Bots,
                    Commands = row.Commands.Length > 0 ? row.Commands : Secret(Secrets.ChannelCommand(c.Id, kept.Name)) ?? "",
                };
                Forget(new(kept.Name, false, false, "", ""));
            }

            var at = old is null ? channels.Count : channels.IndexOf(old);
            channels.Remove(old!);
            channels.Insert(at, row);
            _newSecrets[Secrets.ChannelKey(c.Id, row.Name)] = key;
            _newSecrets[Secrets.ChannelCommand(c.Id, row.Name)] = row.Commands;
            Fill(at, focuses: true);
        }

        Task ChangeSelectedAsync() => list.Selected < 0 ? Task.CompletedTask : ChangeAsync(channels[list.Selected]);
        Fill(0, focuses: false);
        list.Chosen = ChangeSelectedAsync;
        list.Removed = Remove;
        f.Buttons(new ButtonAction("_Add…", () => ChangeAsync(null)), new ButtonAction("_Edit…", ChangeSelectedAsync), new ButtonAction("_Remove", Remove));

        // Channels that are only open or joined for now aren't in the list, and stay as they are.
        f.Keep(() =>
        {
            c.Channels = NetworkEdits.ChannelsAfter(c, [.. channels.Select(one => (one.Name, one.HasKey, one.Bots, one.Joins))], _names);
            channels.ForEach(one => NetworkEdits.SetJoinsOnConnect(c, one.Name, one.Joins));
        });
        f.Lines("_Commands to run on connect, one per line", c.CommandsOnConnect, v => c.CommandsOnConnect = v);
        f.Variables(_dialogs, _app.AllVariables, hasPlace: false, "_Variables for commands");
        f.Number("_Wait before commands and joins (seconds)", c.JoinDelay, 0, 600, v => c.JoinDelay = v);
        return f;
    }

    /// <summary>A channel with all that goes with it.</summary>
    /// <param name="whyNot">Why it can't have this name.</param>
    private async Task<(ChannelRow Row, string Key)?> AskChannelAsync(ChannelRow? old, Func<string, string?> whyNot)
    {
        (ChannelRow Row, string Key)? made = null;
        var keyName = old is { HasKey: true } ? Secrets.ChannelKey(_config.Id, old.Name) : "";
        return await _dialogs.ShowAsync(_ => Pages.Of(old is null ? "Add channel" : "Edit channel", f =>
        {
            var name = f.Text("_Channel", old?.Name ?? "#", null, n => ServerRules.Default.ReadChannelName(n.Trim()) is not { } typed ? "Invalid channel name" : whyNot(typed));
            var key = f.Secret("_Key (optional)", keyName.Length == 0 ? "" : _newSecrets.GetValueOrDefault(keyName) ?? Secret(keyName));
            var joins = f.Check("_Join when connecting", old?.Joins != false);
            var commands = f.Text("Commands to _run after joining, with ; between them (;; for a ; in one)", old?.Commands ?? "");
            var bots = f.Text("Only when one of these _bots is there, nicks or masks (blank for always, @ in front for an op)", old?.Bots ?? "");
            f.Keep(() => made = (new(ServerRules.Default.ReadChannelName(name.Trimmed)!, key.Value.Length > 0, joins.Value, bots.Trimmed, NetworkDraft.JoinCommands(NetworkDraft.ReadCommands(commands.Trimmed))), key.Value));
        })) ? made : null;
    }

    /// <summary>One that is as in the settings unless it differs from them here.</summary>
    private static void Maybe(Form f, string label, bool? value, bool usual, Action<bool?> keep)
    {
        var now = value ?? usual;
        f.Check(label, now, v =>
        {
            if (v != now)
            {
                keep(v == usual ? null : v);
            }
        });
    }

    /// <summary>The same for a setting of the program, by the name that commands have for it.</summary>
    private void Own(Form f, string label, string name, params string[] choices)
    {
        var option = Options.Overridable.First(o => o.Name == name);
        var usual = option.Read(_app.Preferences);
        var value = _config.Own.GetValueOrDefault(name, usual);
        void Keep(string now)
        {
            if (now == value)
            {
                return;
            }

            if (now == usual)
            {
                _config.Own.Remove(name);
            }
            else
            {
                _config.Own[name] = now;
            }
        }

        if (option.IsSwitch)
        {
            f.Check(label, value == "on", v => Keep(v ? "on" : "off"));
        }
        else if (choices.Length == 0)
        {
            f.Text(label, value, Keep, t => option.Write(new Preferences(), t));
        }
        else
        {
            var at = option.Choices.IndexOf(value);
            if (at < 0 && value.IndexOf(' ', StringComparison.Ordinal) is > 0 and var space)
            {
                at = option.Choices.IndexOf(value[..space]);
            }

            f.NamedChoice(label, choices, option.Choices, at, value, Keep);
        }
    }

    /// <summary>What servers offer besides plain IRC. All of it is used unless it is turned off here.</summary>
    private Form Capabilities()
    {
        var f = new Form("Server features");
        f.Note("What AppleCat uses when the server offers it (IRCv3 capabilities). Turn one off when it makes trouble there. It counts from the next connection, and /cap tells what is used now.");
        foreach (var its in ServerCapabilities.All)
        {
            var isOn = !ServerCapabilities.IsOff(_config, its);
            f.Check(its.IsForBouncers ? $"Bouncers: {Parts.Lower(its.Title)}" : its.Title, isOn, v =>
            {
                if (v != isOn)
                {
                    ServerCapabilities.Turn(_config, its, v);
                }
            });
        }

        return f;
    }

    private Form Filters()
    {
        var (f, c) = (new Form("Highlights and filters"), _config);
        f.Lines("Extra _highlight words, one per line (* is a wildcard)", c.MentionWords, v => c.MentionWords = v);
        f.Lines("Message _filters, one per line (* is a wildcard)", c.Filters, v => c.Filters = v);
        Own(f, "My _nick is a highlight word", "highlight_nick");
        f.Levels(_dialogs, "Hidden _levels", c.Hidden, v => c.Hidden = v);
        f.Levels(_dialogs, "Levels to _show here that Settings hides", c.Shown, v => c.Shown = v);
        Own(f, "Hide _joins, parts, quits and nick changes from inactive nicks", "smart_filter");
        Own(f, "Look up the _titles of links in new messages", "link_titles");
        return f;
    }

    private Form Joining()
    {
        var f = new Form("Joining");
        Own(f, "_Go to a channel when you join it", "focus_joined");
        Own(f, "Show the _topic when you join a channel", "show_topic_on_join");
        Own(f, "_List nicks when you join a channel", "names_on_join");
        Own(f, "Only in channels with at most so many _people (0 for any number)", "names_on_join_limit");
        Own(f, "S_how /names in columns", "names_columns");
        Own(f, "Most colum_ns (0 for as many as fit)", "names_max_columns");
        Own(f, "_Widest line of them, in characters (0 for the width of the list)", "names_max_width");
        Own(f, "Ask the server for addresses, accounts and more of the people in a channel you _join", "channel_sync");
        Own(f, "In channels with at _most so many people", "channel_max_who_sync");
        Own(f, "Look up the accounts of at most so many who join at once, where the server doesn't say them (_0 for none)", "account_max_chase");
        Own(f, "Join any channel when _invited", "join_on_invite");
        Own(f, "Join a channel when invited if it is one that is joined on _connecting", "join_auto_chans_on_invite");
        Own(f, "_Ask whether to join channels when invited", "invite_ask");
        Own(f, "_Rejoin a channel after being kicked", "rejoin_after_kick");
        Own(f, "Try again every five minutes when a channel is _unavailable for now, as after a netsplit", "channels_rejoin_unavailable");
        return f;
    }

    private Form Places()
    {
        var f = new Form("What channels show");
        Own(f, "Show hosts in joins, parts and _quits", "show_hosts");
        Own(f, "_Group joins, parts and quits in a row into one line", "group_traffic");
        Own(f, "Show a quit in only one channel, with the names o_f all of them", "show_quit_once");
        Own(f, "In a buffer with several channels, tell once who joins or leaves more than one of them", "show_joins_once");
        Own(f, "Show in channels when people go away and come bac_k", "show_away");
        Own(f, "_Tell the away message too, also my own", "show_away_message");
        Own(f, "Only in the open _channel, and not in all that you share", "show_away_once");
        Own(f, "Tell changes of mo_des in words", "show_modes_in_words");
        Own(f, "Show the account and _real name of who joins", "show_extended_join");
        Own(f, "Show who _logs in to an account or out of it", "show_account_notify");
        Own(f, "Show _your own new nick only once", "show_own_nickchange_once");
        Own(f, "Show a _notice to you about a channel, such as [#cats], in that channel", "notice_channel_context");
        Own(f, "Look for who left when /_whois finds nobody", "auto_whowas");
        return f;
    }

    private Form Ops()
    {
        var f = new Form("For ops");
        Own(f, "_Ban by default", "ban_type", Parts.BanKinds);
        Own(f, "With /kickban, _kick before the ban", "kick_first_on_kickban");
        Own(f, "/kn_ockout lets someone in again after (minutes)", "knockout_time");
        Own(f, "Most people that a _wildcard may stand for, as in /kick ann* (0 for any number)", "max_wildcard_modes");
        Own(f, "/wall writes to other ops _as ($0 is the channel and $1- the message)", "wall_format");
        Own(f, "Your own modes after becoming a _server operator, such as +s", "opermode");
        return f;
    }

    private Form Chats()
    {
        var (f, c) = (new Form("Private chats"), _config);
        Own(f, "_Open a private chat when you use /msg", "autocreate_own_query");
        Own(f, "Go to a pri_vate chat when it opens", "autofocus_query");
        Own(f, "_Levels that open a private chat", "autocreate_query_level");
        Own(f, "_Keep the chat when someone writes from another nick, but the same address", "query_track_nick_changes");
        f.Lines("People whose messages never wait as _requests, one nick per line", c.Known, v => c.Known = v);
        Own(f, "Mark me back when I _send a message", "back_on_message");
        Own(f, "Answer private messages while I'm _away, once for each person", "away_answer");
        Own(f, "Ans_wer", "away_answer_text");
        Own(f, "Answer the same person a_gain after (minutes, 0 for once until I'm back)", "away_answer_again");
        Own(f, "Show someone's away _message only once", "away_reply_once");
        Maybe(f, "Send t_yping notifications", _config.SendsTyping, _app.Preferences.SendsTyping, v => _config.SendsTyping = v);
        return f;
    }

    private Form Routes()
    {
        var f = new Form("Routing");
        Own(f, "Show _errors in", "route_errors", Parts.Routes);
        Own(f, "Also show _channel errors in", "route_channel_errors", Parts.ErrorRoutes);
        Own(f, "Show _invites in", "route_invites", Parts.Routes);
        Own(f, "Show _wallops in", "route_wallops", Parts.Routes);
        Own(f, "Show message of the _day (MOTD)", "show_motd");
        Own(f, "Show the server's _greeting, such as its version and how many people are there", "show_greeting");
        Own(f, "Show what the server s_upports when connecting (005)", "show_server_support");
        Own(f, "Show what the server _offers and what is used of it (IRCv3 capabilities)", "show_capabilities");
        return f;
    }

    private Form Speech()
    {
        var (f, c) = (new Form(), _config);
        var formats = c.SpeechFormats;
        f.Check("_Speech", c.Spoken.IsOn ?? true, v => c.Spoken.IsOn = v ? null : false);
        var usual = _app.Preferences.SpokenLevels;
        var spoken = (usual | c.AlsoSpoken) & ~c.Unspoken;
        f.Levels(_dialogs, "Spo_ken levels", spoken, v =>
        {
            if (v != spoken)
            {
                (c.AlsoSpoken, c.Unspoken) = (v & ~usual, usual & ~v);
            }
        });
        Own(f, "Messages in the _current buffer", "speech_open");
        Maybe(f, "Messages in _other channels", c.Spoken.WhenNotOpen, _app.Preferences.SpeaksOtherChannels, v => c.Spoken.WhenNotOpen = v);
        Own(f, "What ser_vers say while another buffer is open", "speech_servers");
        Own(f, "_Mentions", "speech_mentions");
        Own(f, "_Private messages", "speech_private");
        Own(f, "Your o_wn messages", "speech_own");
        Own(f, "Say formatt_ing", "speech_formatting", SettingsPages.FormattingChoices);
        Own(f, "Connec_tion status", "speech_connection");
        Own(f, "_Friends going online and offline", "speech_friends");
        Own(f, "Topic when you _join a channel", "speech_topic_on_join");
        Own(f, "T_yping in", "speech_typing", SettingsPages.TypingChoices);
        Own(f, "Who is typing, in the background", "speech_typing_background");
        Own(f, "Who goes _away and comes back, where that is shown", "speech_away");
        Own(f, "Who goes away and comes back, in the back_ground", "speech_away_background");
        f.Lines("_Don't speak messages containing (one per line, * is a wildcard)", c.SpeechFilters, v => c.SpeechFilters = v);
        f.Presets(_dialogs, "M_essages are read as", "Speech fo_rmats…", SpeechFormats.Speech, () => formats, v => formats = v, _app.Preferences.SpeechFormats);
        f.Text("Spoken _name (blank for network name)", c.SpokenName, v => c.SpokenName = v);
        f.Check("Don't speak in the _background", c.Spoken.InBackground == false, v => c.Spoken.InBackground = v ? false : null);
        Own(f, "S_ummarize busy channels", "speech_summary");
        Own(f, "Read this many messages of a busy channe_l before summarizing", "speech_busy_count");
        Own(f, "Counted in t_his many seconds", "speech_busy_seconds");
        f.Keep(() => c.SpeechFormats = formats);
        return f;
    }

    private Form Alerts()
    {
        var (f, c) = (new Form(), _config);
        f.Check("S_ounds", !c.MutesSounds, v => c.MutesSounds = !v);
        f.Check("System no_tifications", !c.MutesNotifications, v => c.MutesNotifications = !v);
        Own(f, "_Mentions and highlight words", "notify_mentions");
        Own(f, "_Private messages", "notify_private");
        Own(f, "When you are _kicked", "notify_kicks");
        Own(f, "When a _connection is lost", "notify_connection");
        Own(f, "When it is connected _again", "notify_reconnect");
        Own(f, "Errors from ser_vers and connections", "notify_errors");
        Own(f, "When a _login fails", "notify_login");
        Own(f, "When fri_ends come online", "notify_friends");
        Own(f, "On servers that don't tell, ask who is online every (minutes)", "notify_check_time");
        Own(f, "And ask whether friends are away every (minutes, 0 for never)", "notify_whois_time");
        Own(f, "_Reactions to your messages", "notify_reactions");
        Own(f, "Sho_w encrypted message text in notifications", "notify_encrypted");
        f.Lines("_Friends, one nick per line", c.Friends, v => c.Friends = v);
        return f;
    }

    /// <summary>What others there get to see without the user typing it. What is empty is as in the settings.</summary>
    private Form Defaults()
    {
        var (f, c) = (new Form("Quit, part, kick and away"), _config);
        f.Text("_Quit message (blank for default)", c.QuitMessage, v => c.QuitMessage = v);
        f.Text("_Part message (blank for default)", c.PartMessage, v => c.PartMessage = v);
        f.Text("_Kick message (blank for default)", c.KickMessage, v => c.KickMessage = v);
        f.Text("_Away message (blank for default)", c.AwayMessage, v => c.AwayMessage = v);
        f.Text("_Nick while I'm away, such as $N|away (blank for default)", c.AwayNick, v => c.AwayNick = string.Concat(v.Where(x => !char.IsWhiteSpace(x))));
        f.Variables(_dialogs, _app.AllVariables, hasPlace: true);
        return f;
    }

    private Form Replies()
    {
        var f = new Form("CTCP replies");
        var replies = f.Add(new TextField("C_TCP replies, one per line, such as VERSION AppleCat (a name alone for no reply)", CtcpText.Write(_config.CtcpReplies)) { HasLines = true });
        f.Keep(() => _config.CtcpReplies = CtcpText.Read(replies.Value));
        f.Variables(_dialogs, _app.AllVariables, hasPlace: false);
        return f;
    }

    private Form Logs()
    {
        var (f, c) = (new Form(), _config);
        Maybe(f, "_Save message history", c.KeepsHistory, _app.Preferences.KeepsHistory, v => c.KeepsHistory = v);
        Own(f, "Messages to _get from the server after being away (0 for none)", "history_fetch");
        Own(f, "Save _encrypted messages", "keep_encrypted");
        Own(f, "Save _joins, parts, quits and other events", "keep_events");
        Maybe(f, "Log to _text files", c.Logs, _app.Preferences.WritesLogs, v => c.Logs = v);
        f.Text("Log file _name pattern (blank for the same as other networks)", c.LogName ?? "", v => c.LogName = v.Length > 0 ? v : null, static t => t.Length == 0 ? null : LogStyle.WhyNotName(t));
        return f;
    }

    // ---- What becomes of it.

    /// <summary>The config is a copy, so it can have what is typed before it is known to be right.</summary>
    private FieldProblem? WhyNot()
    {
        if (_whyNotServers?.Invoke() is { } twice)
        {
            return twice;
        }

        _toConfig.ForEach(k => k());
        if (NetworkEdits.WhyNot(_config, _secrets[Secrets.Account(_config.Id)].Value.Length > 0, _app.DataFolder) is { } problem)
        {
            return new(_checked.GetValueOrDefault(problem.Field) ?? _checked[NetworkEdits.Password], problem.Text);
        }

        if (HasNewTrust)
        {
            if (OwnCertificate.ReadFingerprints(_trusted!.Value) is not { } trusted)
            {
                return new(_trusted, OwnCertificate.NoFingerprint);
            }

            _config.AcceptedCertificates = trusted;
        }

        return null;
    }

    private bool HasNewTrust => _trusted!.Trimmed != _trustedBefore;

    /// <summary>Every secret as it is in the forms, by the name it is kept under.</summary>
    private Dictionary<string, string> SecretsTyped()
    {
        var typed = _secrets.ToDictionary(s => s.Key, s => s.Value.Value);
        foreach (var (name, value) in _newSecrets)
        {
            typed.TryAdd(name, value);
        }

        return typed;
    }

    private static bool IsAddress(string text) => System.Net.IPAddress.TryParse(text, out _);

    private sealed record ServerRow(ServerEntry Server, string Password);

    private sealed record ChannelRow(string Name, bool HasKey, bool Joins, string Bots, string Commands)
    {
        public override string ToString() => $"{Name}{(HasKey ? ", with a key" : "")}{(Commands.Length > 0 ? ", with commands" : "")}{(Joins ? "" : ", not joined when connecting")}";
    }
}
