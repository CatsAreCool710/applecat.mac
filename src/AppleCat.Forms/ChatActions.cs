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
using AppleCat.Core.Extensions;
using AppleCat.Irc.Net;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;

namespace AppleCat.Forms;

/// <summary>What the window of a system does for the actions. Everything else is here.</summary>
public interface IChatWindow : IDialogs
{
    Conversation? Shown { get; }

    /// <summary>The selected message, or null.</summary>
    ChatLine? Selected { get; }

    bool IsFullScreen { get; set; }

    /// <summary>It can stay in front of other programs.</summary>
    bool CanStayOnTop { get; }

    /// <summary>What is in the message box.</summary>
    string Input { get; set; }

    /// <summary>Opens a conversation.</summary>
    /// <param name="said">What is said about it, when that isn't its own name.</param>
    void Go(Conversation? conversation, bool focusesBox = false, string? said = null);

    void FocusBox();

    void FocusMessages();

    /// <summary>Goes to the next or previous part of the window.</summary>
    void MoveArea(int by);

    /// <summary>Selects another message, and gives it. It says nothing.</summary>
    ChatLine? MoveMessage(int by);

    /// <summary>The user is in the list, where the screen reader reads by itself.</summary>
    bool IsInMessages { get; }

    void GoToLine(ChatLine line);

    /// <summary>Puts a text in the message box, at the cursor.</summary>
    void Insert(string text);

    /// <summary>Puts the character for bold and the like around what is selected, or at the cursor.</summary>
    void Format(char code, string name, string value = "");

    void ShowMessageMenu();

    /// <summary>Whether a conversation can have a window of its own beside this one.</summary>
    bool CanOwnWindow { get; }

    /// <summary>Gives a conversation a window of its own, or takes it back.</summary>
    void ToggleOwnWindow(Conversation conversation);

    /// <summary>Shows a text to read.</summary>
    void ShowText(string title, string text, bool startsAtEnd = false);

    /// <summary>Shows something to read, which can stay open beside the conversation.</summary>
    void ShowPages(Pages pages);

    void ShowSearch(Conversation where, string text);

    void ShowChannels(ChatNetwork network, string text);

    Task ShowSettingsAsync(string page = "");

    Task SetUpAsync();

    void ShowAbout();

    Task BackUpAsync();

    Task RestoreAsync();

    Task InstallAsync(string package);

    /// <summary>Ends AppleCat.</summary>
    Task ExitAsync();
}

/// <summary>An entry of a menu that comes up where the user is. Without a title it is a line between others.</summary>
public sealed record MenuEntry(string Title, Action? Run = null, bool? IsOn = null, IReadOnlyList<MenuEntry>? Entries = null)
{
    public static MenuEntry Line { get; } = new("");
}

/// <summary>Everything that can be done, with its keys, and the menus made from it.</summary>
public sealed class ChatActions : IClientActions, IDisposable
{
    private const string ToolsMenu = "Too_ls";
    private const string NotAKey = "isn't a shortcut. Type it as in Ctrl+Shift+A or F9";

    private static readonly string[] UsualReactions = ["👍", "❤️", "😂", "🎉", "😮", "😢", "👎"];

    /// <summary>The colors of messages, by their numbers.</summary>
    private static readonly string[] Colors =
    [
        "White", "Black", "Blue", "Green", "Red", "Brown", "Purple", "Orange", "Yellow", "Light green", "Teal", "Cyan", "Light blue", "Pink", "Gray", "Light gray",
    ];

    private static readonly (string Title, string[] Ids)[] MenuBar =
    [
        ("Apple_Cat", ["networks", "connect", "reconnect", "disconnect", "log-in", "bouncer", "", "change-nick", "away", "register", "", "settings", "", "exit"]),
        ("E_dit", ["search", "find-older", "find-newer", "", "view-message", "read-as-text", "", "bold", "italic", "underline", "color", "plain"]),
        ("_View", ["full-screen", "own-window", "new-window", "", "nick-list", "topic-bar", "status-bar", "always-on-top", "", "zoom-in", "zoom-out", "default-zoom"]),
        // It has more than there are letters, so what is rarely needed has none.
        ("Co_nversation", ["join", "ask-for-invite", "chat", "channels", "look-up", "", "topic", "change-topic", "channel-modes", "", "send-file", "send-to-person", "direct-chat", "",
            "mark-read", "mark-all-read", "history", "clear", "", "speech-here", "sounds-here", "notifications-here", "mute-here", "mute-for", "pinned", "encryption", "conversation-settings", "",
            "leave", "detach-channel", "close"]),
        ("_Go", ["go-to", "next", "previous", "next-network", "previous-network", "last-window", "last-query", "activity", "", "first-unread", "mentions-window", "links-window", "", "messages", "next-area", "previous-area"]),
        ("_Speech", ["speech", "speech-background", "do-not-disturb", "", "repeat", "status", "lag"]),
        (ToolsMenu, ["files", "scripts", "ignored", "timers", "saved-history", "operator", "raw", "", "backup", "restore"]),
        ("_Help", ["commands", "shortcuts", "setup", "", "whats-new", "about"]),
    ];

    private readonly ChatApp _app;
    private readonly IChatWindow _window;
    private readonly List<AppAction> _all = [];
    private readonly RecentMessages _recent = new(TimeProvider.System);
    private KeyMap _keys;

    public ChatActions(ChatApp app, IChatWindow window)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(window);
        (_app, _window) = (app, window);
        Make();
        _keys = new KeyMap(_all, app.Preferences.Keys);
        AddExtensions();
        app.Extensions.Changed += AddExtensions;
        app.PreferencesChanged += ReadKeys;
    }

    /// <summary>The window is gone.</summary>
    public void Dispose()
    {
        _app.Extensions.Changed -= AddExtensions;
        _app.PreferencesChanged -= ReadKeys;
    }

    /// <summary>The actions or their keys are new, and with them the menus.</summary>
    public event Action? Changed;

    public IReadOnlyList<AppAction> All => _all;

    /// <summary>How long the user has done nothing, where the system tells.</summary>
    public Func<TimeSpan?> IdleTime { get; set; } = static () => null;

    /// <summary>The menu bar. Null is a line between others.</summary>
    public IReadOnlyList<(string Title, IReadOnlyList<AppAction?> Actions)> Menus => [.. MenuBar.Select(m => (m.Title, (IReadOnlyList<AppAction?>)
    [
        .. m.Ids.Where(id => id.Length == 0 || _all.Exists(a => a.Id == id)).Select(id => id.Length == 0 ? null : _all.First(a => a.Id == id)),
        .. m.Title == ToolsMenu && _all.Exists(a => a.IsAdded) ? _all.Where(a => a.IsAdded).Prepend(null) : [],
    ]))];

    public KeyChord? KeysOf(AppAction action) => _keys.KeysOf(action);

    private Conversation? Shown => _window.Shown;

    /// <summary>The selected message, or the newest one that someone wrote.</summary>
    private ChatLine? Message => _window.Selected ?? Shown?.Lines.LastOrDefault(l => l is { IsChat: true, IsOwn: false });

    // ---- Keys.

    /// <summary>Does what keys are for. False when they are for nothing.</summary>
    /// <param name="isRepeat">They are held down.</param>
    public bool Press(KeyChord keys, bool isRepeat = false)
    {
        if (keys.ConversationNumber is > 0 and var number)
        {
            if (_app.Numbered.ElementAtOrDefault(number - 1) is { } wanted)
            {
                if (wanted == Shown)
                {
                    _window.Say(wanted.Spoken);
                }

                _window.Go(wanted);
            }
            else if (number > 10)
            {
                // The letter can open a menu then.
                return false;
            }
            else
            {
                _window.Say("There is no window " + number);
            }

            return true;
        }

        if (keys.MessageNumber is > 0 and var back)
        {
            // A key held down isn't a key pressed twice.
            if (Shown is not null && !isRepeat)
            {
                var (line, isCopied) = _recent.Ask(Shown, back, TimeSpan.FromMilliseconds(500));
                if (isCopied)
                {
                    Copy(line!);
                }
                else
                {
                    _app.Announcer.Answer(line?.ToString() ?? "No message", line);
                }
            }

            return true;
        }

        if (_keys.Find(keys) is { } action)
        {
            if (action.CanRun())
            {
                action.Run();
            }
            else
            {
                _window.Say($"{action.Name}: not available");
            }

            return true;
        }

        if (Shown is { } here && _app.Preferences.CommandKeys.TryGetValue(keys.ToString(), out var command))
        {
            _ = Commands.KeyedAsync(_app, here, command);
            return true;
        }

        return false;
    }

    private void ReadKeys()
    {
        _keys = new KeyMap(_all, _app.Preferences.Keys);
        Changed?.Invoke();
    }

    /// <summary>Scripts and plugins come and go.</summary>
    private void AddExtensions()
    {
        _all.RemoveAll(a => a.IsAdded);

        // Those of a message, a nick or a conversation are in the menus of these.
        _all.AddRange(_app.Extensions.Actions.Where(a => a.Place == ActionPlace.Tools && !_all.Exists(o => o.Id.Equals(a.Name, StringComparison.OrdinalIgnoreCase))).ToList()
            .Select(a => new AppAction(a.Name, Field.Escape(a.About), a.Keys, () => a.Run()) { IsAdded = true }));
        ReadKeys();
    }

    // ---- For commands and scripts.

    IReadOnlyList<ClientAction> IClientActions.Actions => [.. _all.Select(a => new ClientAction(a.Id, a.Name, _keys.KeysOf(a)?.Shown ?? "", () =>
    {
        if (!a.CanRun())
        {
            return false;
        }

        a.Run();
        return true;
    }))];

    TimeSpan? IClientActions.IdleTime => IdleTime();

    string IClientActions.Input
    {
        get => _window.Input;
        set => _window.Input = value;
    }

    string? IClientActions.Bind(string action, string? keys)
    {
        var changed = _app.Preferences.Keys;
        if (keys is null)
        {
            changed.Remove(action);
        }
        else if (keys.Length == 0)
        {
            changed[action] = "";
        }
        else if (WhyNot(keys, out var chord) is { } problem)
        {
            return problem;
        }
        else
        {
            // Whatever had them has none now.
            if (_keys.Find(chord) is { } other && other.Id != action)
            {
                changed[other.Id] = "";
            }

            changed[action] = chord.ToString();
        }

        _app.ApplyPreferences();
        return null;
    }

    string? IClientActions.BindCommand(string keys, string? command)
    {
        if (WhyNot(keys, out var chord) is { } problem)
        {
            return problem;
        }

        if (command is null)
        {
            _app.Preferences.CommandKeys.Remove(chord.ToString());
        }
        else if (_keys.Find(chord) is { } other)
        {
            return $"{chord.Shown} is the shortcut for {other.Name}. To free it, type /bind {other.Id} none";
        }
        else
        {
            _app.Preferences.CommandKeys[chord.ToString()] = command;
        }

        _app.ApplyPreferences();
        return null;
    }

    async Task<string?> IClientActions.PickFileAsync(string title, IReadOnlyList<string> types)
    {
        // Not inside the script that asks, which would count the time until something is chosen.
        await _app.Pause();
        return await _window.OpenFileAsync(title, [.. types]);
    }

    private static string? WhyNot(string keys, out KeyChord chord)
    {
        chord = KeyChord.Parse(keys) ?? default;
        return chord.Key is null ? $"{keys} {KeyStyle.In(NotAKey)}" : chord.Problem;
    }

    // ---- The actions.

    private void Make()
    {
        void Add(string id, string title, string keys, Action run, Func<bool>? canRun = null, Func<bool>? isOn = null) =>
            _all.Add(new AppAction(id, title, KeyStyle.Usual.GetValueOrDefault(id, keys), run) { CanRun = canRun ?? (static () => true), IsOn = isOn });
        bool HasShown() => Shown is not null;
        bool IsChannel() => Shown?.Kind == ConversationKind.Channel;
        bool HasMessage() => Message is not null;
        bool IsConnected() => Shown?.Network.IsConnected == true;
        void Command(string text) => _ = Commands.TypedAsync(_app, Shown!, text);

        Add("networks", "_Networks…", "Ctrl+N", () => _ = ShowNetworksAsync());
        Add("connect", "_Connect", "", () => _ = Shown!.Network.ConnectAsync(), () => Shown?.Network.State == ConnectionState.Disconnected);
        Add("disconnect", "_Disconnect", "", () => _ = Shown!.Network.DisconnectAsync(), () => Shown is not null && Shown.Network.State != ConnectionState.Disconnected);
        Add("reconnect", "_Reconnect", "", () => Command("/reconnect"), IsConnected);
        Add("change-nick", "Change nic_k…", "", () => _ = ChangeNickAsync(), IsConnected);
        Add("away", "_Away", "", () => Command("/away"), IsConnected, () => Shown?.Network.IsAway == true);
        Add("register", "Re_gister account…", "", () => _ = AccountPages.RegisterAsync(_window, Shown!.Network), () => Shown?.Network is { IsConnected: true, Account: null });
        Add("bouncer", "_Bouncer…", "Ctrl+Shift+B", () => _ = OpenBouncerAsync(),
            () => Shown?.Network is { IsConnected: true } its && (its.Config.Bouncer != Irc.Session.BouncerKind.None || its.FoundBouncer != Irc.Session.BouncerKind.None));
        Add("log-in", "_Log in again", "", () => _ = Shown!.Network.LogInAsync(), () => Shown?.Network is { IsConnected: true, HasLogin: true });
        Add("settings", "_Settings…", "Ctrl+,", () => _ = _window.ShowSettingsAsync());
        Add("exit", "E_xit", "", () => _ = _window.ExitAsync());

        Add("search", "_Search history…", "Ctrl+F", () => _window.ShowSearch(Shown!, ""), HasShown);
        Add("find-older", "Find ol_der", "F3", () => _ = FindAgainAsync(isNewer: false), HasShown);
        Add("find-newer", "Find ne_wer", "Shift+F3", () => _ = FindAgainAsync(isNewer: true), HasShown);
        Add("view-message", "_View message", "F4", () => View(Message!), HasMessage);
        Add("read-as-text", "Read as te_xt", "Ctrl+Shift+T", ReadAsText, HasShown);
        Add("bold", "_Bold", "Ctrl+B", () => _window.Format('\u0002', "Bold"), HasShown);
        Add("italic", "_Italic", "Ctrl+Shift+I", () => _window.Format('\u001d', "Italic"), HasShown);
        Add("underline", "Underli_ne", "Ctrl+U", () => _window.Format('\u001f', "Underline"), HasShown);
        Add("color", "C_olor…", "Ctrl+K", () => _ = ChooseColorAsync(), HasShown);
        Add("plain", "P_lain text", "", () => _window.Format('\u000f', "Plain text"), HasShown);

        Add("full-screen", "_Full screen", "F11", () =>
        {
            _window.IsFullScreen = !_window.IsFullScreen;
            _window.Say("Full screen " + (_window.IsFullScreen ? "on" : "off"));
        }, isOn: () => _window.IsFullScreen);
        Add("new-window", "_New window…", "", () => _ = MakeWindowAsync(), () => _app.Networks.Count > 0);
        Add("nick-list", "Nick l_ist", "Ctrl+Shift+P", () => Toggle("Nick list", p => p.ShowsPeople = !p.ShowsPeople), isOn: () => _app.Preferences.ShowsPeople);
        Add("topic-bar", "Topic _bar", "", () => Toggle("Topic bar", p => p.ShowsTopic = !p.ShowsTopic), isOn: () => _app.Preferences.ShowsTopic);
        Add("status-bar", "Stat_us bar", "", () => Toggle("Status bar", p => p.ShowsStatusBar = !p.ShowsStatusBar), isOn: () => _app.Preferences.ShowsStatusBar);
        Add("zoom-in", "_Zoom in", "Ctrl++", () => Scale(_app.Preferences.TextScale + 0.1));
        Add("zoom-out", "Zoom _out", "Ctrl+-", () => Scale(_app.Preferences.TextScale - 0.1));
        Add("default-zoom", "_Default zoom", "", () => Scale(1));
        if (_window.CanStayOnTop)
        {
            Add("always-on-top", "_Always on top", "", () => Toggle("Always on top", p => p.StaysOnTop = !p.StaysOnTop), isOn: () => _app.Preferences.StaysOnTop);
        }

        if (_window.CanOwnWindow)
        {
            Add("own-window", "Own _window", "Ctrl+Shift+W", () => _window.ToggleOwnWindow(Shown!), HasShown);
        }

        Add("join", "_Join channel…", "Ctrl+J", () => _ = JoinAsync(), HasShown);
        Add("chat", "_Private chat…", "Ctrl+P", () => _ = OpenChatAsync(), HasShown);
        Add("ask-for-invite", "Ask for an invite…", "", () => _ = AskForInviteAsync(), IsConnected);
        Add("look-up", "Look up someone…", "", () => _ = LookUpAsync(), IsConnected);
        Add("channels", "C_hannel list", "Ctrl+Shift+L", () => _window.ShowChannels(Shown!.Network, ""), HasShown);
        Add("topic", "Say _topic", "Ctrl+T", () => _window.Say(Irc.Text.FormattedText.Strip(Shown!.Topic) is { Length: > 0 } topic ? topic : "No topic"), IsChannel);
        Add("change-topic", "Chan_ge topic…", "", () => _ = ChangeTopicAsync(), IsChannel);
        Add("send-file", "_Upload file…", "Ctrl+Shift+U", () => _ = SendFileAsync(), () => Shown?.Network.CanUpload == true);
        Add("channel-modes", "Ch_annel tools…", "Ctrl+Shift+M", () => ChannelPages.Open(_window, Shown!), () => IsChannel() && Shown!.IsIn);
        Add("send-to-person", "DCC sen_d…", "", () => _ = FilePages.SendAsync(_window, Shown!.Network, Shown.Nick), () => Shown is { IsPrivate: true, Network.IsConnected: true });
        Add("direct-chat", "DCC chat", "", () => Command("/dcc chat " + Shown!.Nick),
            () => Shown is { IsPrivate: true, Network.IsConnected: true } and not { Kind: ConversationKind.Direct, IsIn: true });
        Add("mark-read", "Mar_k as read", "", () => Command("/markread"), HasShown);
        Add("mark-all-read", "Mark a_ll as read", "", () => Command("/markread all"), HasShown);
        Add("history", "Load _older messages", "Ctrl+Shift+O", () => _ = Commands.LoadOlderAsync(_app, Shown!, says: true), HasShown);
        Add("clear", "Clea_r", "", () => Command("/clear"), HasShown);
        Add("speech-here", "_Speech here", "Shift+F5", () => SwitchSpeech(Shown!), HasShown, () => Shown?.Speaks == true);
        Add("sounds-here", "_Mute sounds here", "", () => SwitchSounds(Shown!), HasShown, () => Shown?.SoundsMutedUntil is not null);
        Add("notifications-here", "Mute not_ifications here", "", () => SwitchNotifications(Shown!), HasShown, () => Shown?.NotificationsMutedUntil is not null);
        Add("mute-here", "Mute e_verything here", "", () => SwitchMute(Shown!), HasShown, () => Shown?.IsMuted == true);
        Add("mute-for", "Mute everything _for…", "", () => _ = MuteForAsync(Shown!), HasShown);
        Add("encryption", "Encr_yption…", "", () => _ = EncryptionPages.ShowAsync(_window, Shown!), () => Shown is { IsTalk: true, Kind: not ConversationKind.Direct });
        Add("pinned", "Pi_nned", "", () => SwitchPin(Shown!), () => Shown?.IsTalk == true, () => Shown?.IsPinned == true);
        Add("conversation-settings", "Conversation s_ettings…", "Alt+Enter", () => _ = ConversationPages.ShowAsync(_window, Shown!), HasShown);
        Add("leave", "Leave _but keep open", "", () => _ = Shown!.Network.LeaveAsync(Shown, staysOpen: true), () => IsChannel() && Shown!.IsIn);
        Add("detach-channel", "Detach", "", () => _ = DetachAsync(Shown!), () => CanDetach(Shown));
        Add("close", "_Close", "Ctrl+W", () => _ = Shown!.Network.CloseAsync(Shown), () => Shown is { Kind: not ConversationKind.Server });

        Add("go-to", "Go to conversat_ion…", "Ctrl+G", () => _ = GoToAsync(), HasShown);
        Add("next", "_Next conversation", "Ctrl+Tab", () => _window.Go(_app.Neighbor(1)), HasShown);
        Add("previous", "Pre_vious conversation", "Ctrl+Shift+Tab", () => _window.Go(_app.Neighbor(-1)), HasShown);
        Add("next-network", "Next _server", "Ctrl+Page down", () => GoToNetwork(1), HasShown);
        Add("previous-network", "Previous serve_r", "Ctrl+Page up", () => GoToNetwork(-1), HasShown);
        Add("last-window", "L_ast viewed conversation", "", () => _window.Go(_app.Previous), () => _app.Previous is not null);
        Add("last-query", "Last private c_hat", "Ctrl+Q", () => GoOrSay(_app.NextQuery(), "No private chats"));
        Add("activity", "Next _unread", "Ctrl+Shift+A", () => GoOrSay(_app.NextWithActivity(), "Nothing unread"), HasShown);
        Add("first-unread", "_First unread message", "Ctrl+Shift+N", GoToFirstUnread, HasShown);
        Add("mentions-window", "Mentions _of you…", "", () => _ = ShowFoundAsync(isLinks: false));
        Add("links-window", "Lin_ks…", "", () => _ = ShowFoundAsync(isLinks: true));
        Add("messages", "_Messages", "Ctrl+M", _window.FocusMessages);
        Add("next-area", "Next _pane", "F6", () => _window.MoveArea(1));
        Add("previous-area", "Previous pan_e", "Shift+F6", () => _window.MoveArea(-1));

        Add("speech", "_Speech", "Ctrl+Shift+S", () => Toggle("Speech", p => p.Speaks = !p.Speaks), isOn: () => _app.Preferences.Speaks);
        Add("speech-background", "Speech in the bac_kground", "Ctrl+F5", () => Toggle("Speech in the background", p => p.SpeaksInBackground = !p.SpeaksInBackground),
            isOn: () => _app.Preferences.SpeaksInBackground);
        Add("do-not-disturb", "D_o not disturb", "Ctrl+Shift+D", () => Told(_app.Quiet.Toggle, () => _app.Quiet.Text), isOn: () => _app.Quiet.IsOn);
        Add("repeat", "_Repeat last speech", "F12", _app.Announcer.Repeat);
        Add("status", "Say s_tatus", "Ctrl+I", () => _window.Say(Shown is null ? "Not connected" : $"{Shown.Spoken}. {Wording.StateOf(Shown.Network)}"));
        Add("lag", "Say _lag", "Ctrl+Shift+G", () => Command("/lag"), HasShown);

        Add("files", "File trans_fers and direct chats…", "Ctrl+Shift+F", () => FilePages.Open(_window, _app));
        Add("scripts", "_Scripts and plugins…", "", () => ExtensionPages.Open(_window, _app, _window.ShowSettingsAsync));
        Add("ignored", "I_gnored, friends and relay bots…", "", () => PeoplePages.Open(_window, Shown!.Network), HasShown);
        Add("timers", "_Timers…", "", () => TimerPages.Open(_window, _app, Shown!), HasShown);
        Add("saved-history", "Saved _history…", "", () => HistoryPages.Open(_window, _app));
        Add("operator", "_IRCop tools…", "", () => OperatorPages.Open(_window, Shown!), IsConnected);
        Add("raw", "Ra_w log", "", () => RawPages.Open(_window, _app));
        Add("backup", "Bac_k up…", "", () => _ = _window.BackUpAsync());
        Add("restore", "R_estore a backup…", "", () => _ = _window.RestoreAsync());
        Add("commands", "_Commands", "F1", () => _window.ShowPages(MorePages.CommandHelp(_app)));
        Add("shortcuts", "_Keyboard shortcuts", "Ctrl+/", ShowKeys);
        Add("setup", "_Setup…", "", () => _ = _window.SetUpAsync());
        Add("whats-new", "What's _new", "", () => _window.ShowText("What's new in AppleCat", MorePages.WhatIsNew));
        Add("about", "_About AppleCat", "", _window.ShowAbout);

        // Those of a message are in its own menu.
        Add("reply", "_Reply", "Ctrl+R", () => Reply(Message!), () => Message is { IsChat: true });
        Add("react", "R_eact…", "Ctrl+E", () => _ = AskReactionAsync(Message!), () => CanReact(Message));
        Add("copy", "_Copy message", "", () => Copy(Message!), HasMessage);
        Add("copy-link", "Copy lin_k", "Ctrl+Shift+C", () => _ = CopyLinkAsync(Message!), HasMessage);
        Add("copy-words", "Copy only what was _said", "", () => CopyText(Message!.ShownPlainText), HasMessage);
        Add("copy-with-time", "Copy with _time and nick", "", () => CopyText(_app.Wording.Copied(Message!, Wording.CopyFormats[^1].Format)), HasMessage);
        Add("copy-nick", "Copy _nick", "", () => CopyText(Message!.Sender), () => Message is { IsChat: true });
        Add("link", "Open _link", "Ctrl+L", () => _ = OpenOneOfAsync(LinksOf(Message!), Message!), HasMessage);
        Add("delete", "_Delete…", "", () => _ = DeleteAsync(Message!), () => CanDelete(Message));
        Add("message-up", "_Previous message", "Alt+Up", () => Read(-1), HasShown);
        Add("message-down", "_Next message", "Alt+Down", () => Read(1), HasShown);
        Add("message-first", "_First message", "Alt+Home", () => Read(-1_000_000), HasShown);
        Add("message-last", "L_ast message", "Alt+End", () => Read(1_000_000), HasShown);
    }

    /// <summary>Does something and says how it is now.</summary>
    private void Told(Action action, Func<string> text)
    {
        action();
        _window.Say(text());
    }

    private void Toggle(string what, Action<Preferences> change)
    {
        change(_app.Preferences);
        _app.ApplyPreferences();
        _window.Say($"{what} {(_all.Find(a => a.Name == what)?.IsOn?.Invoke() == true ? "on" : "off")}");
    }

    private void Scale(double scale)
    {
        _app.Preferences.TextScale = Math.Round(Math.Clamp(scale, 0.5, 4), 1);
        _app.ApplyPreferences();
        _window.Say(_app.Preferences.TextScale.ToString("P0", CultureInfo.CurrentCulture));
    }

    private void SwitchSpeech(Conversation c) => Told(() => c.Speaks = !c.Speaks, () => c.SpeechText);

    private void SwitchSounds(Conversation c) => Told(() => c.SoundsMutedUntil = c.SoundsMutedUntil is null ? DoNotDisturb.Always : null, () => $"Sounds {(c.SoundsMutedUntil is null ? "on" : "off")} in {c.Title}");

    private void SwitchNotifications(Conversation c) => Told(
        () => c.NotificationsMutedUntil = c.NotificationsMutedUntil is null ? DoNotDisturb.Always : null, () => $"Notifications {(c.NotificationsMutedUntil is null ? "on" : "off")} in {c.Title}");

    private void SwitchMute(Conversation c) => Told(() => c.IsMuted = !c.IsMuted, () => $"{c.Title} {(c.IsMuted ? "muted" : "not muted")}");

    private void SwitchPin(Conversation c) => Told(() => c.IsPinned = !c.IsPinned, () => c.IsPinned ? "Pinned" : "Not pinned");

    // ---- Going places.

    private void GoOrSay(Conversation? to, string otherwise)
    {
        if (to is null)
        {
            _window.Say(otherwise);
            return;
        }

        if (to == Shown)
        {
            _window.Say(to.Spoken);
        }

        _window.Go(to);
    }

    private void GoToNetwork(int step)
    {
        if (_app.NeighborNetwork(step) is { } there)
        {
            _window.Go(there, said: there.Kind == ConversationKind.Server ? null : $"{there.Network.SpokenName}, {there.Spoken}");
        }
        else
        {
            _window.Say("No other server is open");
        }
    }

    public async Task ShowNetworksAsync()
    {
        if (await NetworkPages.ChooseAsync(_window, _app) is { } chosen)
        {
            _window.Go(chosen.Server, focusesBox: true);
        }
    }

    private async Task GoToAsync()
    {
        var found = new List<Conversation>();
        var list = new ListField("_Conversations");
        if (await _window.ShowAsync(_ => Pages.Of("Go to conversation", f =>
        {
            var text = f.Text("_Name", "");
            f.Add(list);
            void Fill()
            {
                found = [.. _app.Search(text.Trimmed)];
                list.Fill(found.Select(c => c.Spoken), 0);
            }

            text.Changed += Fill;
            Fill();
        }, "_Go")))
        {
            _window.Go(found.ElementAtOrDefault(list.Selected), focusesBox: true);
        }
    }

    private async Task JoinAsync()
    {
        // Kept, because another conversation can come up while the question is open.
        var network = Shown!.Network;
        if (await _window.AskAsync($"Join channel on {network.Title}", "_Channel", "#", "_Key (optional)", c => network.Rules.ReadChannelName(c) is null ? "Invalid channel name" : null) is var (name, key))
        {
            await _app.JoinAsync(network, network.Rules.ReadChannelName(name)!, key.Length > 0 ? key : null);
        }
    }

    private async Task OpenChatAsync()
    {
        var network = Shown!.Network;
        if (await _window.AskAsync($"Private chat on {network.Title}", "_Nick", "", n => n.Length == 0 || n.Any(char.IsWhiteSpace) || network.Rules.IsChannel(n) ? "Invalid nick" : null) is { } nick)
        {
            _window.Go(network.OpenChat(nick), focusesBox: true);
        }
    }

    private async Task ChangeTopicAsync()
    {
        var shown = Shown!;
        if (await _window.AskAsync($"Topic of {shown.Name}", "_Topic", shown.Topic) is { } topic && topic != shown.Topic)
        {
            await shown.Network.SetTopicAsync(shown.Name, topic);
        }
    }

    private async Task MakeWindowAsync()
    {
        if (await _window.AskForWindowAsync() is not var (name, levels))
        {
            return;
        }

        if (_app.AddWindow(name, levels) is { } made)
        {
            _window.Go(made, focusesBox: true);
        }
        else
        {
            _window.Say($"There is a window called {name} already");
        }
    }

    private async Task ChangeLevelsAsync(Conversation c)
    {
        if (await _window.ChooseLevelsAsync($"Levels of {c.Title}", c.Levels) is { } levels)
        {
            Told(() => c.Levels = levels, () => LevelText.Write(levels));
        }
    }

    private async Task ChooseColorAsync()
    {
        if (await _window.PickAsync("Color", "_Colors", Colors) is { } color)
        {
            _window.FocusBox();
            _window.Format('\u0003', Colors[color], color.ToString("00", CultureInfo.InvariantCulture));
        }
    }

    private async Task SendFileAsync()
    {
        var where = Shown!;
        if (await _window.OpenFileAsync($"Send a file to {where.Title}") is { } file)
        {
            await _app.Uploads.SendFileAsync(where, file);
        }
    }

    /// <summary>Asks about files that were dropped or pasted, and sends them. It asks as anyone with the link can see them.</summary>
    public async Task OfferAsync(IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var where = Shown;
        List<string> there = [.. files.Where(File.Exists)];
        if (there.Count > 0 && await MaySendAsync(there.Count == 1 ? Path.GetFileName(there[0]) : $"{there.Count} files"))
        {
            foreach (var file in there)
            {
                _ = _app.Uploads.SendFileAsync(where!, file);
            }
        }
    }

    /// <summary>The same for a picture that was copied, as a PNG file.</summary>
    public async Task OfferPictureAsync(byte[] picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var where = Shown;
        if (await MaySendAsync($"the picture, {Uploads.Size(picture.Length)},"))
        {
            await _app.Uploads.SendAsync(where!, new MemoryStream(picture), "picture.png");
        }
    }

    private async Task<bool> MaySendAsync(string what)
    {
        if (Shown is not { } where)
        {
            return false;
        }

        if (!where.Network.CanUpload)
        {
            _window.Say(where.Network.IsConnected ? "This server doesn't support file uploads" : "Not connected");
            return false;
        }

        return await _window.AgreesAsync($"Send {what} to {where.Network.Title}?\n\nAnyone who has the link can see it.") && Shown == where;
    }

    private async Task ChangeNickAsync()
    {
        var network = Shown!.Network;
        if (await _window.AskAsync($"Nick on {network.Title}", "_Nick", network.Nick) is { Length: > 0 } nick && nick != network.Nick)
        {
            await Commands.TypedAsync(_app, network.Server, "/nick " + nick);
        }
    }

    /// <summary>For a channel that only takes people who were invited.</summary>
    private async Task AskForInviteAsync()
    {
        var shown = Shown!;
        TextField channel = new("_Channel", shown is { Kind: ConversationKind.Channel, IsIn: false } ? shown.Name : "")
        {
            WhyNot = t => shown.Network.Rules.IsChannel(t) && !t.Any(char.IsWhiteSpace) ? null : "Type a channel, such as #cats",
        };
        TextField message = new("_Message to them", "");
        if (await _window.AskFieldsAsync("Ask for an invite", "The ops of the channel are asked to let you in. Not every server has this.", channel, message))
        {
            await Commands.TypedAsync(_app, shown, $"/knock {channel.Trimmed} {message.Trimmed}");
        }
    }

    /// <summary>Someone who is there, or who last had a nick.</summary>
    private async Task LookUpAsync()
    {
        var shown = Shown!;
        TextField nick = new("_Nick", shown.Nick) { WhyNot = Parts.Word };
        ChoiceField way = new("_Look for", ["Who has it now", "Who had it before"], 0);
        if (await _window.AskFieldsAsync("Look up someone", null, nick, way))
        {
            await Commands.TypedAsync(_app, shown, $"/{(way.Value == 0 ? "whois" : "whowas")} {nick.Trimmed}");
        }
    }

    private async Task OpenBouncerAsync()
    {
        var network = Shown!.Network;
        if (network.Config.Bouncer == Irc.Session.BouncerKind.None)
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

        BouncerPages.Open(_window, network);
    }

    private static bool CanDetach(Conversation? where) => where is { Kind: ConversationKind.Channel, IsIn: true, Network.CanDetach: true };

    /// <summary>The bouncer stays in the channel and keeps what is said there.</summary>
    private async Task DetachAsync(Conversation where)
    {
        if (await Commands.TypedAsync(_app, where, "/detach " + where.Name))
        {
            _window.Say($"Detached from {where.Name}. The bouncer stays in it. Joining it brings it back");
        }
    }

    private async Task MuteForAsync(Conversation c)
    {
        (string Name, TimeSpan Time)[] times =
        [
            ("30 minutes", TimeSpan.FromMinutes(30)), ("1 hour", TimeSpan.FromHours(1)), ("8 hours", TimeSpan.FromHours(8)), ("1 day", TimeSpan.FromDays(1)), ("1 week", TimeSpan.FromDays(7)),
        ];
        if (await _window.PickAsync($"Mute {c.Title}", "_For", [.. times.Select(t => t.Name)]) is { } picked)
        {
            Told(() => c.MutedUntil = _app.Clock.GetUtcNow() + times[picked].Time, () => $"{c.Title} muted for {times[picked].Name}");
        }
    }

    /// <summary>The channels that we are in and someone isn't.</summary>
    private static List<Conversation> ToInviteTo(ChatNetwork network, string nick) =>
        [.. network.Conversations.Where(c => c is { Kind: ConversationKind.Channel, IsIn: true } && c.FindPerson(nick) is null)];

    private async Task InviteAsync(ChatNetwork network, string nick)
    {
        var channels = ToInviteTo(network, nick);
        if (await _window.PickAsync($"Invite {nick}", "_Channel", [.. channels.Select(c => c.Name)]) is { } picked)
        {
            await Commands.TypedAsync(_app, channels[picked], $"/invite {nick} {channels[picked].Name}");
        }
    }

    // ---- Finding.

    /// <summary>Where the unread messages start.</summary>
    public void GoToFirstUnread()
    {
        if (Shown is not { } shown || !_app.Finding.GoToFirstUnread(shown))
        {
            _window.Say("Nothing unread here");
        }
    }

    private Task ShowFoundAsync(bool isLinks) => FoundPages.ShowAsync(_window, _app, Shown, isLinks, found => _ = GoToFoundAsync(found), link => _ = OpenTargetAsync(link.Target));

    private async Task GoToFoundAsync(FoundLine found)
    {
        if (await _app.OpenAsync(found) is { } line)
        {
            _window.GoToLine(line);
        }
        else
        {
            _window.Say("That message isn't there any more");
        }
    }

    /// <summary>Goes on to the next older or newer message with the same words, or asks for words first.</summary>
    private async Task FindAgainAsync(bool isNewer)
    {
        var shown = Shown!;
        if (!Finding.HasStarted(shown))
        {
            if (await _window.AskAsync($"Find in {shown.Title}", "_Words") is not { Length: > 0 } words)
            {
                return;
            }

            Finding.Start(shown, words);
            isNewer = false;
        }

        if (await _app.Finding.AgainAsync(shown, isNewer) is { } problem)
        {
            _window.Say(problem);
        }
    }

    // ---- Messages.

    private bool CanReact(ChatLine? line) => line is { IsChat: true, IsDeleted: false, MessageId: not null } && Shown is { } shown && ChatApp.HomeOf(shown, line).Network.CanReact;

    private bool CanDelete(ChatLine? line) => line is { IsChat: true, IsDeleted: false, MessageId: not null } && Shown is { } shown
        && ChatApp.HomeOf(shown, line) is var home && home.Network.CanDelete && (line.IsOwn || home.IsOperator);

    private void Read(int by)
    {
        // With focus in the list, the screen reader reads the line that it goes to by itself.
        var line = _window.MoveMessage(by);
        if (!_window.IsInMessages)
        {
            _window.Say(line?.ToString() ?? "No messages");
        }
    }

    private void Reply(ChatLine line)
    {
        // A line in a window of the user's is answered in the channel or chat it is from.
        if (Shown is not { } shown || ChatApp.ReplyPlace(shown, line) is not { } where)
        {
            _window.Say("Can't reply to this message");
            return;
        }

        where.ReplyingTo = line;
        _window.Go(where, focusesBox: true);
    }

    /// <summary>The next message is no reply any more.</summary>
    public void CancelReply()
    {
        if (Shown is { } shown)
        {
            shown.ReplyingTo = null;
            _window.FocusBox();
            _window.Say("Reply canceled");
        }
    }

    private async Task AskReactionAsync(ChatLine line)
    {
        if (Shown is { } shown && await _window.AskAsync("React", "_Emoji") is { Length: > 0 } reaction)
        {
            await shown.Network.ReactAsync(shown, line, reaction);
        }
    }

    private async Task DeleteAsync(ChatLine line)
    {
        if (Shown is { } shown && await _window.AgreesAsync($"Ask the server to delete this message for everyone?\n\n{Wording.Shorten(line.PlainText, 200)}", isRisky: true))
        {
            await shown.Network.DeleteAsync(shown, line);
        }
    }

    /// <summary>Copies something and says what, because it isn't all of the message.</summary>
    private void CopyText(string text) => _window.Copy(text, "Copied " + Wording.Shorten(text, 100));

    /// <summary>One message, to read by letter, word and line, and to copy a part of.</summary>
    public void View(ChatLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var (title, text) = Wording.Viewed(line);
        List<ButtonAction> buttons = [new("_Copy message", () => Copy(line))];
        if (LinksOf(line) is { Count: > 0 } links)
        {
            buttons.Add(new("Open _link", () => OpenOneOfAsync(links, line)));
        }

        _window.Open(_ => Pages.Reading(title, f =>
        {
            f.Reading("_Message", text, fills: true);
            f.Buttons([.. buttons]);
        }));
    }

    public void Copy(ChatLine line) => _window.Copy(_app.Wording.Copied(line), "Copied");

    private void ReadAsText() => _window.ShowText(Shown!.Title, string.Join('\n', Shown.Lines.Select(l => _app.Wording.Line(l, TimePlace.Before))), startsAtEnd: true);

    /// <summary>All shortcuts, by menu.</summary>
    private void ShowKeys()
    {
        List<(string Category, IEnumerable<(string Name, string About)> Entries)> all =
            [.. Menus.Select(m => (Field.Plain(m.Title), m.Actions.OfType<AppAction>().Where(a => KeysOf(a) is not null).Select(a => (KeysOf(a)!.Value.Shown, a.Name))))];
        all.Add(("Messages", _all.Where(a => !a.IsAdded && KeysOf(a) is not null && !Array.Exists(MenuBar, m => m.Ids.Contains(a.Id))).Select(a => (KeysOf(a)!.Value.Shown, a.Name)).Concat(
        [
            (KeyStyle.In("Ctrl+1 to Ctrl+0"), "Say the newest ten messages, and copy them when pressed twice"),
        ])));
        all.Add(("Conversations", [(KeyStyle.In("Alt+1 to Alt+0, Alt+Q to Alt+P, Alt+A to Alt+Semicolon"), "Go to conversations 1 to 30")]));
        all.Add(("Message box",
        [
            ("Enter", "Send"), ("Shift+Enter", "New line"), ("Tab", "Complete a nick, channel or command"), ("Up and Down", "What you sent before"), ("Escape", "Cancel a reply"),
        ]));
        if (_app.Preferences.CommandKeys.Count > 0)
        {
            all.Add(("Your commands", _app.Preferences.CommandKeys.Select(k => (KeyStyle.In(k.Key), k.Value))));
        }

        var pages = new Pages("Keyboard shortcuts") { IsReading = true };
        foreach (var (category, entries) in all.Where(c => c.Entries.Any()))
        {
            var form = new Form();
            form.Add(new ListField(Field.Escape(category))).Fill(entries.Select(e => $"{e.Name}: {e.About}"), 0);
            pages.Add(category, form);
        }

        _window.ShowPages(pages);
    }

    // ---- Links.

    private List<string> LinksOf(ChatLine line) => [.. Links.Find(line.PlainText, ChatApp.HomeOf(Shown!, line).Network.Rules).Select(l => l.Target).Distinct()];

    /// <summary>
    /// Enter on a message: its link, a list when it has more, and its menu when it has none. A
    /// channel's name only counts in the menu, since a slip of the finger would join it.
    /// </summary>
    public void ChooseMessage()
    {
        if (Message is { } line && Shown is { } shown && LinksOf(line).Where(l => !ChatApp.HomeOf(shown, line).Network.Rules.IsChannel(l)).ToList() is { Count: > 0 } links)
        {
            _ = OpenOneOfAsync(links, line);
        }
        else
        {
            _window.ShowMessageMenu();
        }
    }

    private async Task CopyLinkAsync(ChatLine line)
    {
        var links = LinksOf(line);
        if (links.Count == 0)
        {
            _window.Say("No link in this message");
        }
        else if ((links.Count == 1 ? 0 : await _window.PickAsync("Copy link", "_Links", links)) is { } picked)
        {
            CopyText(links[picked]);
        }
    }

    private async Task OpenOneOfAsync(List<string> links, ChatLine line)
    {
        if (links.Count == 0)
        {
            _window.Say("No link in this message");
        }
        else if ((links.Count == 1 ? 0 : await _window.PickAsync("Links", "_Links", links)) is { } picked)
        {
            await OpenTargetAsync(links[picked], line);
        }
    }

    /// <summary>Opens a link. A channel is one of the network that the line with the link is from.</summary>
    public async Task OpenTargetAsync(string target, ChatLine? line = null)
    {
        if (Shown is { } shown && (line is null ? shown : ChatApp.HomeOf(shown, line)).Network is var network && network.Rules.IsChannel(target))
        {
            await _app.JoinAsync(network, target);
        }
        else if (IrcLink.Parse(target) is not null)
        {
            await OpenLinkAsync(target);
        }
        else
        {
            _window.Browse(target);
        }
    }

    /// <summary>Opens an irc: link or a package. They can come from anywhere, so nothing is joined or installed unasked.</summary>
    public async Task OpenLinkAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.EndsWith(ExtensionPackage.Ending, StringComparison.OrdinalIgnoreCase))
        {
            await _window.InstallAsync(text);
            return;
        }

        if (IrcLink.Parse(text) is not { } link)
        {
            return;
        }

        var plan = LinkPlan.For(_app, link);
        if (plan.Place is { } place)
        {
            _window.Go(place);
        }
        else if (plan.ToAdd is { } config)
        {
            if (await NetworkPages.AddAsync(_window, _app, config, link.Channel is null ? null : link.Key) is { } added)
            {
                _ = added.ConnectAsync();
                _window.Go(added.Server, focusesBox: true);
            }
        }
        else if (plan.Network is { } network && await _window.AgreesAsync(plan.Question) && await NetworkPages.HasNickAsync(_window, _app, network))
        {
            var wasConnected = network.IsConnected;
            _ = plan.FollowAsync(link);
            if (!wasConnected)
            {
                _window.Go(network.Server, focusesBox: true);
            }
        }
    }

    // ---- Menus where the user is.

    public IReadOnlyList<MenuEntry> MessageMenu(ChatLine? line)
    {
        if (line is null or { IsSeparator: true } || Shown is not { } shown)
        {
            return [];
        }

        var home = ChatApp.HomeOf(shown, line);
        var menu = new List<MenuEntry>();
        if (line is { IsChat: true, IsDeleted: false, MessageId: not null })
        {
            menu.Add(new("_Reply", () => Reply(line)));
        }

        if (CanReact(line))
        {
            menu.Add(new("R_eact", Entries:
            [
                .. UsualReactions.Select(r => SkinTones.Apply(r, _app.Preferences.SkinTone)).Select(r => new MenuEntry(r, () => _ = shown.Network.ReactAsync(shown, line, r))),
                new("_Other…", () => _ = AskReactionAsync(line)),
            ]));
        }

        if (line is { IsOwn: true, SendState: SendState.Failed or SendState.Unknown })
        {
            menu.Add(new("Send a_gain", () => _ = home.Network.SayAsync(home, line.Text,
                line.Kind switch { LineKind.Action => MessageKind.Action, LineKind.Notice => MessageKind.Notice, _ => MessageKind.Message })));
        }

        var links = LinksOf(line);
        menu.AddRange(links.Take(20).Select(l => new MenuEntry("Open " + Field.Escape(Wording.Shorten(l, 80)), () => _ = OpenTargetAsync(l, line))));
        if (LinkPreviews.LinkIn(line) is not null && line.Preview is null)
        {
            menu.Add(new("Look up the link's _title", () => _ = LookUpTitleAsync(home, line)));
        }

        menu.Add(new("_View message", () => View(line)));
        menu.Add(new("_Copy", () => Copy(line)));
        List<MenuEntry> copies = [.. _app.Wording.CopiesOf(line).Select(c => new MenuEntry(Field.Escape($"{c.Name}, {Wording.Shorten(c.Text, 80)}"), () => CopyText(c.Text)))];
        if (links.Count > 0)
        {
            copies.Add(new(links.Count == 1 ? Field.Escape("Only the link, " + Wording.Shorten(links[0], 80)) : "One of the links…", () => _ = CopyLinkAsync(line)));
        }

        menu.Add(new("Copy _as", Entries: copies));
        menu.Add(new("Read as te_xt", ReadAsText));
        if (line.IsChat && !line.IsOwn && line.Sender.Length > 0)
        {
            // Whoever is behind a bridge isn't on this network, so there is nothing to do to them.
            var who = Writer(line);
            menu.Add(new(Field.Escape(who), Entries: PersonMenu(home, who)));
        }

        if (CanDelete(line))
        {
            menu.Add(new("_Delete…", () => _ = DeleteAsync(line)));
        }

        AddFromExtensions(menu, ActionPlace.Message, new(home, Writer(line), line));
        return menu;
    }

    private static string Writer(ChatLine line) => line.RelayedBy.Length > 0 ? line.RelayedBy : line.Sender;

    private async Task LookUpTitleAsync(Conversation home, ChatLine line) => _window.Say(await _app.LinkPreviews.AskAsync(home, line));

    /// <summary>What scripts and plugins have for a menu.</summary>
    private void AddFromExtensions(List<MenuEntry> menu, ActionPlace place, ActionTarget target)
    {
        if (target.Conversation is { } where && _app.Extensions.ActionsFor(place, where) is { Count: > 0 } actions)
        {
            menu.Add(MenuEntry.Line);
            menu.AddRange(actions.Select(a => new MenuEntry(Field.Escape(a.About), () => a.RunOn!(target))));
        }
    }

    public IReadOnlyList<MenuEntry> PersonMenu(Conversation? where, string? nick)
    {
        if (where is null || nick is null)
        {
            return [];
        }

        var network = where.Network;
        void Run(string command) => _ = Commands.TypedAsync(_app, where, "/" + command);
        MenuEntry Switch(string title, bool isOn, Action<bool> set, string on, string off) => new(title, () => Told(() => set(!isOn), () => isOn ? off : on), isOn);
        var menu = new List<MenuEntry>
        {
            new("_Private chat", () => _window.Go(network.OpenChat(nick), focusesBox: true)),
            new("_Whois", () => _ = network.WhoisAsync(nick)),
            new("_Mention", () =>
            {
                _window.FocusBox();
                _window.Insert(nick);
            }),
            new("_Copy nick", () => _window.Copy(nick, "Copied")),
            new("DCC _send…", () => _ = FilePages.SendAsync(_window, network, nick)),
            new("DCC c_hat", () => _ = Commands.TypedAsync(_app, Shown?.Network == network ? Shown : network.Server, "/dcc chat " + nick)),
            Switch("_Friend", network.Config.Friends.Contains(nick, network.Names), v => network.SetFriend(nick, v), $"{nick} is a friend", $"{nick} is no longer a friend"),
            Switch("I_gnore", network.HasIgnored(nick), v => network.SetIgnored(nick, v), $"Ignoring {nick}", $"No longer ignoring {nick}"),
            Switch("_Allow during Do not disturb", _app.Quiet.Lets(nick), v => _app.Quiet.Let(nick, v), $"{nick} allowed during Do not disturb", $"{nick} no longer allowed during Do not disturb"),
            Switch("Mark as relay _bot", network.IsBridge(nick), v => network.SetBridge(nick, v),
                $"{nick} is marked as a relay bot. Its messages show who wrote them", $"{nick} is no longer marked as a relay bot"),
            new("C_TCP", Entries: [new("_Ping", () => Run($"ping {nick}")), new("_Version", () => Run($"version {nick}")), new("_Time", () => Run($"time {nick}"))]),
        };
        if (ToInviteTo(network, nick).Count > 0)
        {
            menu.Insert(4, new("In_vite to channel…", () => _ = InviteAsync(network, nick)));
        }

        if (where.Kind == ConversationKind.Channel && where.IsOperator)
        {
            var status = where.FindPerson(nick)?.Status ?? "";
            async Task AskAsync(string what, string command)
            {
                if (await _window.AskAsync($"{what} {nick}", "_Reason (optional)") is { } reason)
                {
                    Run($"{command} {nick} {reason}".TrimEnd());
                }
            }

            menu.Add(new("_Operator", Entries:
            [
                status.Contains('@', StringComparison.Ordinal) ? new("De_op", () => Run($"deop {nick}")) : new("_Op", () => Run($"op {nick}")),
                status.Contains('+', StringComparison.Ordinal) ? new("De_voice", () => Run($"devoice {nick}")) : new("_Voice", () => Run($"voice {nick}")),
                new("_Kick…", () => _ = AskAsync("Kick", "kick")),
                new("Kick and _ban…", () => _ = AskAsync("Kick and ban", "kickban")),
                new("_More…", () => ChannelPages.Open(_window, where, nick)),
            ]));
        }

        AddFromExtensions(menu, ActionPlace.Nick, new(where, nick));
        return menu;
    }

    public IReadOnlyList<MenuEntry> ConversationMenu(Conversation? c)
    {
        if (c is null)
        {
            return [];
        }

        var network = c.Network;
        var menu = new List<MenuEntry> { new("_Open", () => _window.Go(c, focusesBox: true)) };
        if (c.Kind == ConversationKind.Server)
        {
            menu.Add(network.State == ConnectionState.Disconnected ? new("_Connect", () => _ = network.ConnectAsync()) : new("_Disconnect", () => _ = network.DisconnectAsync()));
            menu.Add(new("Edit networ_k…", () => _ = NetworkPages.EditAsync(_window, _app, network)));
            menu.Add(new("C_hannel list", () => _window.ShowChannels(network, "")));
        }
        else if (c is { Kind: ConversationKind.Channel, IsIn: false } && network.IsConnected)
        {
            menu.Add(new("_Join", () => _ = _app.JoinAsync(network, c.Name)));
        }
        else if (c is { Kind: ConversationKind.Channel, IsIn: true })
        {
            menu.Add(new("Ch_annel tools…", () => ChannelPages.Open(_window, c)));
        }
        else if (c.IsPrivate)
        {
            menu.Add(new("W_hois", () => _ = network.WhoisAsync(c.Nick)));
        }

        // The same names, letters and order as in the Conversation menu.
        menu.Add(MenuEntry.Line);
        if (_window.CanOwnWindow)
        {
            menu.Add(new("Own _window", () => _window.ToggleOwnWindow(c), _app.HasOwnWindow(c)));
        }

        menu.Add(new("_Speech here", () => SwitchSpeech(c), c.Speaks));
        menu.Add(new("_Mute sounds here", () => SwitchSounds(c), c.SoundsMutedUntil is not null));
        menu.Add(new("Mute not_ifications here", () => SwitchNotifications(c), c.NotificationsMutedUntil is not null));
        menu.Add(new("Mute e_verything here", () => SwitchMute(c), c.IsMuted));
        menu.Add(new("Mute everything _for…", () => _ = MuteForAsync(c)));
        if (c.IsTalk)
        {
            menu.Add(new("Pi_nned", () => SwitchPin(c), c.IsPinned));
        }

        menu.Add(new("_Levels…", () => _ = ChangeLevelsAsync(c)));
        menu.Add(new("Conversation s_ettings…", () => _ = ConversationPages.ShowAsync(_window, c)));
        if (c.Kind != ConversationKind.Server)
        {
            menu.Add(MenuEntry.Line);
            if (c is { Kind: ConversationKind.Channel, IsIn: true })
            {
                menu.Add(new("Leave _but keep open", () => _ = network.LeaveAsync(c, staysOpen: true)));
            }

            if (CanDetach(c))
            {
                menu.Add(new("Detac_h", () => _ = DetachAsync(c)));
            }

            menu.Add(new(c is { Kind: ConversationKind.Channel, IsIn: true } ? "Leave and _close" : "_Close", () => _ = network.CloseAsync(c)));
        }

        AddFromExtensions(menu, ActionPlace.Conversation, new(c));

        return menu;
    }
}
