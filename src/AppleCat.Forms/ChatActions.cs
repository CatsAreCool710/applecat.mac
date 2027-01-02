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

using System.Collections.Immutable;
using System.Globalization;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Irc.Net;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;
using AppleCat.Irc.Text;

namespace AppleCat.Forms;

public enum EditCommand
{
    Undo,
    Redo,
    Cut,
    Copy,
    Paste,
    SelectAll,
}

/// <summary>Edits whatever had the keyboard before the menu.</summary>
public interface IEditing
{
    bool CanEdit(EditCommand command);

    void Edit(EditCommand command);
}

/// <summary>What the window of a system does for the actions. Everything else is here.</summary>
public interface IChatWindow : IDialogs
{
    Conversation? Shown { get; }

    /// <summary>The conversation that the user is at in the list or the tabs. Null when they are somewhere else.</summary>
    Conversation? Chosen => null;

    /// <summary>The selected message, or null.</summary>
    ChatLine? Selected { get; }

    /// <summary>What is selected when it is more than one message, without what only divides them. Otherwise nothing.</summary>
    IReadOnlyList<ChatLine> Several { get; }

    /// <summary>What gets newer versions of AppleCat. Null where the system does that.</summary>
    IProgramUpdates? Updates => null;

    /// <summary>What this window can do, on the desktop that it is on now.</summary>
    WindowTraits Traits => (WindowTraits)(-1);

    /// <summary>What the system remembers about AppleCat.</summary>
    IReadOnlyList<SystemSwitch> Switches => [];

    Func<string?>? MissingDevice => null;

    /// <summary>What does the usual editing in the menus. Null where the system puts that there.</summary>
    IEditing? Editing => null;

    /// <summary>How soon a second click counts as a double click, which people who need longer have set.</summary>
    TimeSpan DoubleClickTime => TimeSpan.FromMilliseconds(500);

    /// <summary>What this system has for settings, such as what plays sounds.</summary>
    SettingsHost Host { get; }

    bool IsFullScreen { get; set; }

    /// <summary>Makes the lists that are shown as wide as their longest name. What to say then, or nothing when there are none.</summary>
    string FitLists() => "";

    /// <summary>It can stay in front of other programs.</summary>
    bool CanStayOnTop { get; }

    /// <summary>What is in the message box.</summary>
    string Input { get; set; }

    /// <summary>Sends what is in the message box of this pane.</summary>
    Task SendAsync();

    /// <summary>Opens a conversation.</summary>
    /// <param name="said">What is said about it, when that isn't its own name.</param>
    void Go(Conversation? conversation, bool focusesBox = false, string? said = null);

    void FocusBox();

    void FocusMessages();

    /// <summary>Goes to the next or previous part of the window.</summary>
    void MoveArea(int by);

    /// <summary>Selects another message, and gives it. It says nothing.</summary>
    ChatLine? MoveMessage(int by);

    /// <summary>The same for the nearest message of a kind. Without one that way nothing moves, and it is what to say.</summary>
    (ChatLine? Line, string Problem) MoveTo(StepTo kind, bool isBack);

    /// <summary>The user is in the list, where the screen reader reads by itself.</summary>
    bool IsInMessages { get; }

    void GoToLine(ChatLine line);

    /// <summary>Loads older messages above those in the list. Whoever is reading there stays where they are.</summary>
    void LoadOlder();

    /// <summary>Puts a text in the message box, at the cursor.</summary>
    void Insert(string text);

    /// <summary>The same, with nothing added around it.</summary>
    void InsertAsIs(string text);

    /// <summary>Puts the character for bold and the like around what is selected, or at the cursor.</summary>
    void Format(char code, string name, string value = "");

    /// <summary>Says how the next letter in the message box will look, which <see cref="Writing.SayFormatting"/> does.</summary>
    void SayFormatting();

    void ShowMessageMenu();

    /// <summary>Whether a conversation can have a window of its own beside this one.</summary>
    bool CanOwnWindow { get; }

    /// <summary>This one is a window of its own.</summary>
    bool IsOwnWindow => false;

    /// <summary>Gives a conversation a window of its own, or takes it back.</summary>
    void ToggleOwnWindow(Conversation conversation);

    /// <summary>Shows a text to read.</summary>
    void ShowText(string title, string text, bool startsAtEnd = false, IReadOnlyList<TextSpan>? parts = null);

    /// <summary>Shows something to read, which can stay open beside the conversation.</summary>
    void ShowPages(Pages pages);

    void ShowSearch(Conversation where, string text);

    void ShowChannels(ChatNetwork network, string text);

    Task ShowSettingsAsync(string page = "");

    Task SetUpAsync();

    void ShowAbout();

    Task BackUpAsync();

    Task RestoreAsync();

    /// <summary>Has a backup take the place of what is here, and starts AppleCat again, a moment after this is done.</summary>
    Task RestoreAsync(string path, string password);

    Task InstallAsync(string package);

    /// <summary>Does what the window's own button to close it does.</summary>
    void CloseWindow();

    /// <summary>Ends AppleCat.</summary>
    Task ExitAsync();
}

/// <summary>An entry of a menu that comes up where the user is. Without a title it is a line between others.</summary>
public sealed record MenuEntry(string Title, Action? Run = null, bool? IsOn = null, IReadOnlyList<MenuEntry>? Entries = null)
{
    /// <summary>The shortcut that does the same.</summary>
    public KeyChord? Keys { get; init; }

    public bool CanRun { get; init; } = true;

    public static MenuEntry Line { get; } = new("");
}

/// <summary>Everything that can be done, with its keys, and the menus made from it.</summary>
public sealed partial class ChatActions : IClientActions, IDisposable
{
    private const string ToolsMenu = "Too_ls";

    /// <summary>What goes from person to person, past the server.</summary>
    private const string DirectMenu = "DCC ch_at and files";

    /// <summary>Where the open conversation is among the others.</summary>
    private const string OrderMenu = "Order and vie_w";

    private const string MuteMenu = "_Mute";

    /// <summary>How the text in the message box looks.</summary>
    private const string FormatMenu = "_Format";

    private const string ExtrasMenu = "E_xtras";
    private const string NewsTitle = "What's new";
    private const string NotAKey = "isn't a shortcut. Type it as in Ctrl+Shift+A or F9";

    private static readonly string[] UsualReactions = ["👍", "❤️", "😂", "🎉", "😮", "😢", "👎"];

    private static readonly (string Title, string[] Ids)[] MenuBar =
    [
        ("Apple_Cat", ["networks", "network_settings", "connect", "reconnect", "disconnect", "log_in", "bouncer", "", "change_nick", "real_name", "own_profile", "away", "register", "", "settings", "", "close_window", "exit"]),
        ("E_dit", ["undo", "redo", "", "cut", "copy_text", "copy_link", "paste", "select_all", "", "send", "", "search", "find_older", "find_newer", "", "view_message", "read_as_text", "show_picture", "bookmark", "", "emoji", "say_formatting", "bold", "italic", "underline", "strikethrough", "monospace", "reverse", "color", "plain"]),
        ("_View", ["full_screen", "own_window", "split_beside", "split_below", "next_split", "previous_split", "swap_splits", "split_grid", "close_split", "", "conversation_list", "unread_only", "nick_list", "fit_lists", "topic_bar", "status_bar", "always_on_top", "", "zoom_in", "zoom_out", "default_zoom"]),
        (BufferMenuTitle, BufferIds),
        ("_Go", ["go_to", "next", "previous", "next_network", "previous_network", "last_window", "last_query", "next_channel", "status_window", "activity", "previous_activity", "", "first_unread", "mentions_window", "links_window", "bookmarks", "", "messages", "next_area", "previous_area"]),
        ("_Speech", ["speech", "speech_background", "do_not_disturb", "", "repeat", "earlier_speech", "status", "lag"]),
        (ToolsMenu, ["files", "scripts", "ignored", "message_requests", "spam_caught", "timers", "scheduled", "saved_history", "import_logs", "operator", "capabilities", "raw", "", "backup", "restore"]),
        (ExtrasMenu, []),
        ("_Help", ["help", "commands", "shortcuts", "setup", "", "update", "whats_new", "about"]),
    ];

    private readonly ChatApp _app;
    private readonly IChatWindow _window;
    private readonly List<AppAction> _all = [];
    private readonly RecentMessages _recent = new(TimeProvider.System);
    private KeyMap _keys;
    private Dictionary<string, string> _commands = [];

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

    /// <summary>What this system knows of its notifications, one thing on each line.</summary>
    public Func<string?> Notified { get; set; } = static () => null;

    /// <summary>
    /// The menu bar. Null is a line between others. The one with the title <see cref="BufferMenuTitle"/>
    /// has all that can ever be in it, and is shown as <see cref="BufferMenu"/> has it now.
    /// </summary>
    public IReadOnlyList<(string Title, IReadOnlyList<AppAction?> Actions)> Menus => [.. MenuBar.Select(m => (m.Title, (IReadOnlyList<AppAction?>)
    [
        .. m.Ids.Where(id => id.Length == 0 || _all.Exists(a => a.Id == id)).Select(id => id.Length == 0 ? null : _all.First(a => a.Id == id)),
        .. AddedTo(m.Title, hasOthers: m.Ids.Length > 0),
    ])).Where(m => m.Item2.Count > 0)];

    /// <summary>What scripts and plugins have for a menu, below what is there.</summary>
    private IEnumerable<AppAction?> AddedTo(string menu, bool hasOthers)
    {
        List<AppAction?> added = [.. _all.Where(a => a.IsAdded && a.Place is not (ActionPlace.Message or ActionPlace.Nick) && MenuOf(a.Place) == menu)];
        return hasOthers && added.Count > 0 ? added.Prepend(null) : added;
    }

    private static string MenuOf(ActionPlace place) => place switch
    {
        ActionPlace.Program => MenuBar[0].Title,
        ActionPlace.Edit => MenuBar[1].Title,
        ActionPlace.View => MenuBar[2].Title,
        ActionPlace.Conversation => BufferMenuTitle,
        ActionPlace.Go => MenuBar[4].Title,
        ActionPlace.Speech => MenuBar[5].Title,
        ActionPlace.Help => MenuBar[^1].Title,
        ActionPlace.Extras => ExtrasMenu,
        _ => ToolsMenu,
    };

    public KeyChord? KeysOf(AppAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return _keys.KeysOf(action) ?? KeyChord.Parse(action.Gesture);
    }

    /// <summary>What a menu calls it. A shortcut of several keys is in the text, as menus have a place for only one.</summary>
    public string TitleOf(AppAction action, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        return (title ?? action.Title) + (KeysOf(action) is null && SeveralKeysOf(action) is { } keys ? Field.Escape($" ({KeyStyle.In(keys)})") : "");
    }

    private string? SeveralKeysOf(AppAction action) =>
        _commands.Concat(_longer)
            .Where(k => k.Value == "/" + action.Id).Select(k => k.Key).Order(StringComparer.Ordinal).FirstOrDefault();

    private Conversation? Shown => _window.Shown;

    /// <summary>The selected message, or the newest one that someone wrote.</summary>
    private ChatLine? Message => _window.Selected ?? Shown?.Buffer.Lines.LastOrDefault(l => l is { IsChat: true, IsOwn: false });

    // ---- Keys.

    // Also on the Mac, where Fn may be needed to use the top row of keys.
    private static readonly Dictionary<KeyChord, string> OtherMacKeys = new()
    {
        [new("F3", KeyModifiers.None)] = "find_older",
        [new("F3", KeyModifiers.Shift)] = "find_newer",
        [new("N", KeyModifiers.Ctrl | KeyModifiers.Alt)] = "next_area",
        [new("P", KeyModifiers.Ctrl | KeyModifiers.Alt)] = "previous_area",
        [new("V", KeyModifiers.Ctrl | KeyModifiers.Alt)] = "view_message",
        [new("R", KeyModifiers.Ctrl | KeyModifiers.Alt)] = "repeat",
    };

    private AppAction? AlsoFind(KeyChord keys)
    {
        if (!KeyStyle.OnMac || !OtherMacKeys.TryGetValue(keys, out var id) || _app.Preferences.Keys.ContainsKey(id)
            || _keys.Find(keys) is not null || CommandOf(keys.ToString()) is not null || IsStart(keys.ToString()))
        {
            return null;
        }

        return _all.Find(a => a.Id == id);
    }

    /// <summary>Does what keys are for. False when they are for nothing.</summary>
    /// <param name="isRepeat">They are held down.</param>
    public bool Press(KeyChord keys, bool isRepeat = false)
    {
        if (HasBegun)
        {
            // The next key of a shortcut such as Ctrl+K, C, whatever it does by itself.
            if (!isRepeat)
            {
                GoOn(keys);
            }

            return true;
        }

        if (IsStart(keys.ToString()))
        {
            Begin(keys.ToString());
            return true;
        }

        // What the user put on keys goes before the numbers.
        if ((_keys.Find(keys) ?? AlsoFind(keys)) is { } action)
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

        if (CommandOf(keys.ToString()) is { } command)
        {
            return Run(command);
        }

        if (keys.ConversationNumber is > 0 and var number)
        {
            if (_app.Numbered.ElementAtOrDefault(number - 1) is { } wanted)
            {
                if (wanted == Shown?.Buffer)
                {
                    _app.Announcer.Arrived(wanted.Spoken);
                }

                _window.Go(wanted);
            }
            else
            {
                _window.Say("There is no buffer " + number);
            }

            return true;
        }

        if (keys.MessageNumber is > 0 and var back)
        {
            // A key held down isn't a key pressed twice.
            if (Shown is not null && !isRepeat)
            {
                var (line, presses) = _recent.Ask(Shown, back, keys.IsOther, TimeSpan.FromMilliseconds(Math.Max(500, _window.DoubleClickTime.TotalMilliseconds)));
                if (line is null)
                {
                    _app.Announcer.Answer("No message");
                }
                else
                {
                    Do(_app.Preferences.ActionFor(keys.IsOther, presses), line);
                }
            }

            return true;
        }

        return false;
    }

    /// <summary>The first keys of a shortcut that has several, such as Ctrl+K of Ctrl+K, C, or empty.</summary>
    private string _begun = "";

    /// <summary>The next key belongs to a shortcut, even if it is Escape or a letter.</summary>
    public bool HasBegun => _begun.Length > 0;

    /// <summary>The user went elsewhere in the middle of a shortcut.</summary>
    public void ForgetKeys() => _begun = "";

    /// <summary>What was saved for actions with several keys, beside the commands.</summary>
    private Dictionary<string, string> _longer = [];

    private string? CommandOf(string keys) => _commands.GetValueOrDefault(keys) ?? _longer.GetValueOrDefault(keys);

    private bool IsStart(string keys) => _commands.Keys.Concat(_longer.Keys).Any(k => Shortcuts.IsStart(keys, k));

    private void Begin(string keys)
    {
        _begun = keys;
        _window.Say(KeyStyle.In(keys) + ", next key");
    }

    private void GoOn(KeyChord keys)
    {
        var all = $"{_begun}, {keys}";
        _begun = "";
        if (keys == new KeyChord("Escape", KeyModifiers.None))
        {
            _window.Say("Canceled");
        }
        else if (IsStart(all))
        {
            Begin(all);
        }
        else if (CommandOf(all) is { } command)
        {
            Run(command);
        }
        else
        {
            _window.Say(KeyStyle.In(all) + " isn't a shortcut");
        }
    }

    private bool Run(string command)
    {
        if (Shown is { } here)
        {
            _ = Commands.KeyedAsync(_app, here, command);
        }

        return Shown is not null;
    }

    /// <summary>What a number key does with a message.</summary>
    private void Do(MessageAction action, ChatLine line)
    {
        switch (action)
        {
            case MessageAction.Read:
                _app.Announcer.Answer(line.ToString(), line);
                break;
            case MessageAction.Copy:
                Copy(line);
                break;
            case MessageAction.CopyOther:
                CopyText(_app.Wording.CopiedOtherwise(line));
                break;
            case MessageAction.CopyLink:
                _ = CopyLinkAsync(line);
                break;
            case MessageAction.OpenLink:
                _ = OpenOneOfAsync(LinksOf(line), line);
                break;
            case MessageAction.GoTo:
                _window.GoToLine(line);
                break;
            case MessageAction.View:
                View(line);
                break;
            case MessageAction.Reply:
                Reply(line);
                break;
            case MessageAction.Picture:
                _ = ShowPictureAsync(line);
                break;
        }
    }

    private void ReadKeys()
    {
        var p = _app.Preferences;
        NumberKeyUses.CheckMore(p);
        KeyStyle.Numbers = (p.ConversationKeys, p.MessageKeys, p.OtherMessageKeys, p.MoreConversationKeys);
        _commands = Shortcuts.CommandsFor(p, ClientKind.Gui);

        // Earlier versions let one save Shift+Plus. Leave it alone if Plus already has a command.
        foreach (var name in _commands.Keys.Where(k => k.Contains("Shift+Plus", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            if (KeyChord.Sequence(name, saved: true, keep: true) is { } keys && _commands.TryAdd(keys, _commands[name]))
            {
                _commands.Remove(name);
                Shortcuts.SetCommands(p, ClientKind.Gui, _commands);
            }
        }

        _keys = new KeyMap(_all, p.Keys, _commands.Keys);
        _longer = KeyMap.Longer(p.Keys).GroupBy(k => k.Keys).ToDictionary(k => k.Key, k => k.First().Command);
        Changed?.Invoke();
    }

    /// <summary>Scripts and plugins come and go.</summary>
    private void AddExtensions()
    {
        _all.RemoveAll(a => a.IsAdded);

        // An item in the menu for a message or a nick can still be used by name and by key.
        _all.AddRange(_app.Extensions.Actions.Where(a => !_all.Exists(o => o.Id.Equals(a.Name, StringComparison.OrdinalIgnoreCase))).ToList()
            .Select(a => new AppAction(
                a.Name, Field.Escape(a.About), a.Keys, () => _ = a.RunOn is { } on ? on(Here) : a.Run())
            {
                IsAdded = true,
                Place = a.Place,
                Group = Field.Escape(a.Group),
                CanRun = () => a.Place is ActionPlace.Conversation or ActionPlace.Message or ActionPlace.Nick
                    ? _app.Extensions.ActionsFor(a.Place, Here).Any(o => o.Name == a.Name) : a.IsFor?.Invoke(Here) != false,
                IsOn = a.IsOn is { } isOn ? () => isOn(Here) : null,
            }));
        ReadKeys();
    }

    /// <summary>What something from a script or plugin is about when it isn't used in the menu of a row.</summary>
    private ActionTarget Here => new(Shown, Shown is { Kind: ConversationKind.Chat } chat ? chat.Name : "");

    // ---- For commands and scripts.

    IReadOnlyList<ClientAction> IClientActions.Actions => [.. _all.Select(a => new ClientAction(a.Id, a.Name, _keys.KeysOf(a)?.Shown ?? (SeveralKeysOf(a) is { } several ? KeyStyle.In(several) : ""), () =>
    {
        if (!a.CanRun())
        {
            return false;
        }

        a.Run();
        return true;
    }))];

    bool IClientActions.Can(ClientAbility ability) => ability switch
    {
        ClientAbility.Updates => _window.Updates is not null,
        ClientAbility.TitleBar => _window.Traits.HasFlag(WindowTraits.TitleBar),
        ClientAbility.SeeThrough => _window.Traits.HasFlag(WindowTraits.SeeThrough),
        _ => true,
    };

    TimeSpan? IClientActions.IdleTime => IdleTime();

    string? IClientActions.DescribeNotifications() => Notified();

    Task<string?> IClientActions.CheckBackgroundAsync(string path) => Task.Run(() => _window.WhyNotPicture(path));

    string IClientActions.Input
    {
        get => _window.Input;
        set => _window.Input = value;
    }

    void IClientActions.Insert(string text) => _window.InsertAsIs(text);

    string? IClientActions.Bind(string action, string? keys)
    {
        var changed = _app.Preferences.Keys;
        var commands = Shortcuts.CommandsFor(_app.Preferences, ClientKind.Gui);
        RemoveAction(commands, action);
        if (keys is null)
        {
            changed.Remove(action);
        }
        else if (keys.Length == 0)
        {
            changed[action] = "";
        }
        else if (Shortcuts.Split(keys).Length > 1 && KeyChord.Sequence(keys) is { } several)
        {
            if (WhyBlocked(several, action) is { } blocked)
            {
                return blocked;
            }

            // Those of several keys are kept as those of a command, which every action is.
            changed[action] = "";
            commands[several] = "/" + action;
        }
        else if ((WhyNot(keys, out var chord) ?? WhyBlocked(chord.ToString(), action)) is { } problem)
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

            commands.Remove(chord.ToString());
            changed[action] = chord.ToString();
        }

        Shortcuts.SetCommands(_app.Preferences, ClientKind.Gui, commands);
        _app.ApplyPreferences();
        return null;
    }

    string? IClientActions.BindCommand(string keys, string? command)
    {
        if (KeyChord.Sequence(keys, saved: true, keep: command is null) is not { } known)
        {
            return WhyNot(keys, out _) ?? $"{keys} {KeyStyle.In(NotAKey)}";
        }

        var commands = _app.Preferences.CommandKeys;
        if (command is null)
        {
            commands.Remove(known);
        }
        else if (WhyBlocked(known) is { } blocked)
        {
            return blocked;
        }
        else
        {
            // Whatever had them has none now.
            if (KeyChord.Parse(known) is { } chord && _keys.Find(chord) is { } other)
            {
                _app.Preferences.Keys[other.Id] = "";
            }

            commands[known] = command;
        }

        _app.ApplyPreferences();
        return null;
    }

    /// <summary>Why keys can't be had beside another shortcut: one of them is only the start of the other.</summary>
    /// <param name="action">What gets them, whose own keys don't count.</param>
    private string? WhyBlocked(string known, string? action = null)
    {
        var all = new ShortcutEdits(_all, _app.Preferences);
        if (action is not null)
        {
            RemoveAction(all.OfCommands, action);
        }

        return all.Blocker(known, action is null ? null : all.All.FirstOrDefault(s => s.Action?.Id == action)) is { } other
            ? KeyStyle.In($"{other} is a shortcut, so {known} can't be one. To free it, type /bind -delete {other}") : null;
    }

    private static void RemoveAction(Dictionary<string, string> commands, string action)
    {
        foreach (var key in commands.Where(k => k.Value.Equals("/" + action, StringComparison.OrdinalIgnoreCase)).Select(k => k.Key).ToList())
        {
            commands.Remove(key);
        }
    }

    // A previously saved command can still be looked up and removed.
    string? IClientActions.KeyOf(string text) => KeyChord.Sequence(text, saved: false, keep: true);

    ClientAction? IClientActions.ActionWith(string keys) =>
        KeyChord.Parse(keys) is { } chord && _keys.Find(chord) is { } action ? ((IClientActions)this).Actions.First(a => a.Name == action.Id) : null;

    ClientAction? IClientActions.ResetKeys(string keys)
    {
        if (KeyChord.Parse(keys) is not { } chord)
        {
            return null;
        }

        var usual = _all.Find(a => KeyChord.Parse(a.UsualKeys) == chord);
        if (_keys.Find(chord) is { } other && other != usual)
        {
            _app.Preferences.Keys.Remove(other.Id);
        }

        _app.Preferences.CommandKeys.Remove(chord.ToString());
        if (usual is not null)
        {
            _app.Preferences.Keys.Remove(usual.Id);
        }

        _app.ApplyPreferences();
        return usual is null ? null : ((IClientActions)this).Actions.First(a => a.Name == usual.Id);
    }

    async Task<string?> IClientActions.PickFolderAsync(string title)
    {
        await _app.Pause();
        return await _window.OpenFolderAsync(title);
    }

    bool IClientActions.ShowList(ListContent list) => Show(list, list.IsOpen, () => ScriptPages.Of(list, _window));

    bool IClientActions.OpensHelp => _app.Preferences.HelpOpensWindow;

    bool IClientActions.ShowHelp(HelpText text)
    {
        ShowHelp(text, []);
        return true;
    }

    bool IClientActions.ShowScreen(ScreenContent screen) => Show(screen, screen.IsOpen, () => ScriptPages.Of(screen));

    async Task<IReadOnlyList<string>?> IClientActions.AskAsync(Question question)
    {
        await _app.Pause();
        return await ScriptPages.AskAsync(_window, _app, question);
    }

    bool IClientActions.EditScript(string name)
    {
        ScriptEditor.Open(_window, _app, name);
        return true;
    }

    bool IClientActions.ShowPage(string title, string markdown)
    {
        ShowHelp(title, own => WebPages.OfMarkdown(own, title, markdown, OpenFromPage), markdown);
        return true;
    }

    private readonly Dictionary<string, (Pages Pages, string Content)> _help = [];

    /// <summary>The window with what /help said last.</summary>
    private Pages? _answer;

    /// <summary>Shows what /help says about something, in place of what it said before.</summary>
    /// <param name="before">What the user came from by its links, the last one first.</param>
    private void ShowHelp(HelpText text, ImmutableStack<HelpText> before)
    {
        if (_answer is { IsClosed: false } there)
        {
            there.Close();
        }

        _window.Open(own =>
        {
            var pages = WebPages.Of(own, text, OpenFromPage, asked => _ = GoAsync(asked));
            if (!before.IsEmpty)
            {
                pages.Extras.Add(new ButtonAction("_Back", () => ShowHelp(before.Peek(), before.Pop())));
            }

            pages.Extras.Add(new ButtonAction("_All commands", ShowCommands));
            return _answer = pages;
        });

        async Task GoAsync(string asked)
        {
            // The page with the link is still telling about it.
            await Task.Yield();
            if (text.Find(asked) is { } next)
            {
                ShowHelp(next, before.Push(text));
            }
        }
    }

    /// <summary>Shows something to read, or brings it up when it is open already. There is one window of each.</summary>
    /// <param name="content">What it says, where that isn't always the same. One that says something else goes away.</param>
    private void ShowHelp(string title, Func<IDialogs, Pages> make, string content = "")
    {
        if (_help.TryGetValue(title, out var there) && !there.Pages.IsClosed)
        {
            if (there.Content == content)
            {
                there.Pages.BringUp();
                return;
            }

            there.Pages.Close();
        }

        _window.Open(own =>
        {
            var pages = make(own);
            _help[title] = (pages, content);
            pages.Closed += () =>
            {
                if (_help.TryGetValue(title, out var current) && current.Pages == pages)
                {
                    _help.Remove(title);
                }
            };
            return pages;
        });
    }

    public void ShowCommands() => ShowHelp("Commands", own => own.HasWebPages ? WebPages.Commands(_app, OpenFromPage) : MorePages.CommandHelp(_app));

    /// <summary>Shows what changed in all versions, or since the one that the user had before.</summary>
    /// <param name="news">In Markdown.</param>
    public void ShowNews(string news) => ShowHelp(NewsTitle, own => WebPages.OfMarkdown(own, NewsTitle, news, OpenFromPage), news);

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Pages> _open = [];

    /// <summary>Shows a window of a script, or brings it up when it is there already.</summary>
    private bool Show(object content, bool isOpen, Func<Pages> make)
    {
        if (isOpen && _open.TryGetValue(content, out var there) && !there.IsClosed)
        {
            there.BringUp();
            return true;
        }

        var pages = make();
        _open.AddOrUpdate(content, pages);
        _window.ShowPages(pages);
        return true;
    }

    Task<ClientAnswer>? IClientActions.UpdateAsync() => _window.Updates is { } updates ? UpdateAsync(updates) : null;

    private async Task<ClientAnswer> UpdateAsync(IProgramUpdates updates)
    {
        if (updates.WhyNot is { } reason)
        {
            return new(false, reason);
        }

        if (await updates.CheckAsync() is { } problem)
        {
            return new(false, problem);
        }

        if (updates.Found is not { } found)
        {
            return new(true, updates.NoneNewer);
        }

        _window.Say($"Downloading AppleCat {found.Version}");
        try
        {
            await updates.GetAsync(found, new Progress<int>(), CancellationToken.None);
        }
        catch (Exception e) when (Download.IsTrouble(e))
        {
            return new(false, $"AppleCat couldn't be updated: {Download.WordsOf(e)}");
        }

        if (await UpdatePages.BeforeInstallingAsync(_window, updates, _app) is { } wait)
        {
            return new(false, wait);
        }

        updates.Install();
        return new(true, $"AppleCat restarts to update to {found.Version}");
    }

    Task<ClientAnswer>? IClientActions.SkipUpdateAsync() => _window.Updates is { } updates ? SkipUpdateAsync(updates) : null;

    private static async Task<ClientAnswer> SkipUpdateAsync(IProgramUpdates updates) =>
        updates.Found is null && await updates.CheckAsync() is { } problem ? new(false, problem)
            : new(true, updates.Found is { } found ? updates.Skip(found) : updates.NoneNewer);

    async Task<ClientAnswer> IClientActions.RestoreBackupAsync(string path, string password)
    {
        if (!await Writing.MayLeaveAsync(_app, question => _window.AgreesAsync(question, isRisky: true, yes: "Quit anyway")))
        {
            return new(false, "AppleCat stays open");
        }

        if (!await ScriptEditor.MayCloseAllAsync(_window, static () => { }))
        {
            return new(false, "AppleCat stays open for the changes in the script editor");
        }

        await _window.RestoreAsync(path, password);
        return new(true, "The backup is ready. AppleCat restarts to use it");
    }

    bool IClientActions.ShowInFolder(string path)
    {
        if (Path.GetDirectoryName(path) is not { } folder || !Directory.Exists(folder))
        {
            return false;
        }

        _window.ShowFile(path);
        return true;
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
        void Add(string id, string title, string keys, Action run, Func<bool>? canRun = null, Func<bool>? isOn = null, string group = "") =>
            _all.Add(new AppAction(id, title, KeyStyle.Usual.GetValueOrDefault(id, keys), run) { CanRun = canRun ?? (static () => true), IsOn = isOn, Group = group });
        bool HasShown() => Shown is not null;
        bool IsChannel() => Shown?.Kind == ConversationKind.Channel;
        bool HasMessage() => Message is not null;
        bool IsConnected() => Shown?.Network.IsConnected == true;
        void Command(string name, string rest = "") => _ = Commands.RunOwnAsync(_app, Shown!, name, rest);

        if (_window.Editing is { } editing)
        {
            void Edit(string id, string title, string gesture, EditCommand command) => _all.Add(
                new AppAction(id, title, "", () => editing.Edit(command)) { CanRun = () => editing.CanEdit(command), Gesture = gesture });
            Edit("undo", "_Undo", "Ctrl+Z", EditCommand.Undo);
            Edit("redo", "R_edo", "Ctrl+Shift+Z", EditCommand.Redo);
            Edit("cut", "Cu_t", "Ctrl+X", EditCommand.Cut);
            Edit("copy_text", "_Copy", "Ctrl+C", EditCommand.Copy);
            Edit("paste", "_Paste", "Ctrl+V", EditCommand.Paste);
            Edit("select_all", "Select _all", "Ctrl+A", EditCommand.SelectAll);
        }

        Add("networks", "_Networks…", "Ctrl+N", () => _ = ShowNetworksAsync());
        Add("network_settings", "Ne_twork settings…", "", () => _ = NetworkPages.EditAsync(_window, _app, Shown!.Network), HasShown);
        Add("connect", "_Connect", "", () => _ = Shown!.Network.ConnectAsync(), () => Shown?.Network.State is ConnectionState.Disconnected or ConnectionState.WaitingToReconnect);
        Add("disconnect", "_Disconnect", "", () => _ = Shown!.Network.DisconnectAsync(), () => Shown is not null && Shown.Network.State != ConnectionState.Disconnected);
        Add("reconnect", "_Reconnect", "", () => Command("reconnect"), IsConnected);
        Add("change_nick", "Change nic_k…", "", () => _ = ChangeNickAsync(), IsConnected);
        Add("real_name", "Real na_me and modes…", "", () => _ = ChangeRealNameAsync(Shown!.Network), IsConnected);
        Add("own_profile", "Your _profile…", "", () => _ = ChangeProfileAsync(Shown!.Network), () => Shown?.Network.Profiles.IsOffered == true);
        Add("away", "_Away", "", () => Command("away"), IsConnected, () => Shown?.Network.IsAway == true);
        Add("register", "Re_gister account…", "", () => _ = AccountPages.RegisterAsync(_window, Shown!.Network), () => Shown?.Network is { IsConnected: true, Account: null });
        Add("bouncer", "_Bouncer…", "Ctrl+Shift+B", () => _ = OpenBouncerAsync(),
            () => _app.Bouncers.Count > 0);
        Add("log_in", "_Log in again", "", () => _ = Shown!.Network.LogInAsync(), () => Shown?.Network is { IsConnected: true, HasLogin: true });
        Add("settings", "_Settings…", "Ctrl+,", () => _ = _window.ShowSettingsAsync());
        Add("exit", "_Quit", "Ctrl+Q", () => _ = _window.ExitAsync());

        Add("send", "Se_nd", "", () => _ = _window.SendAsync(), () => _window.Input.Length > 0);
        Add("search", "_Search history…", "Ctrl+F", () => _window.ShowSearch(Shown!, ""), HasShown);
        Add("find_older", "Find ol_der", "F3", () => _ = FindAgainAsync(isNewer: false), HasShown);
        Add("find_newer", "Find ne_wer", "Shift+F3", () => _ = FindAgainAsync(isNewer: true), HasShown);
        Add("view_message", "_View message", "F4", () => View(Message!), HasMessage);
        Add("read_as_text", "Read as te_xt", "Ctrl+Shift+Y", ReadAsText, HasShown);
        Add("show_picture", "Show pictu_re", "", () => _ = ShowPictureAsync(Message!), () => Message is { } line && PicturePages.Has(line));
        Add("bookmark", "Book_mark message", "", () => AddBookmark(Message!), HasMessage);
        Add("say_formatting", "Say formatting at the _caret", "", _window.SayFormatting, HasShown, group: FormatMenu);
        Add("bold", "_Bold", "Ctrl+B", () => _window.Format('\u0002', "Bold"), HasShown, group: FormatMenu);
        Add("italic", "_Italic", "Ctrl+Shift+I", () => _window.Format('\u001d', "Italic"), HasShown, group: FormatMenu);
        Add("underline", "Underli_ne", "Ctrl+U", () => _window.Format('\u001f', "Underline"), HasShown, group: FormatMenu);
        Add("strikethrough", "_Strikethrough", "Ctrl+Shift+X", () => _window.Format('\u001e', "Strikethrough"), HasShown, group: FormatMenu);
        Add("monospace", "_Monospace", "", () => _window.Format('\u0011', "Monospace"), HasShown, group: FormatMenu);
        Add("reverse", "Re_verse colors", "", () => _window.Format('\u0016', "Reverse colors"), HasShown, group: FormatMenu);
        Add("color", "C_olor…", "Ctrl+K", () => _ = ChooseColorAsync(), HasShown, group: FormatMenu);
        Add("emoji", "Emo_ji…", "Ctrl+Shift+J", () => _ = ChooseEmojiAsync(), HasShown);
        Add("plain", "P_lain text", "Ctrl+O", () => _window.Format('\u000f', "Plain text"), HasShown, group: FormatMenu);

        Add("full_screen", "_Full screen", "F11", () =>
        {
            // It can take a moment to get there.
            var isOn = !_window.IsFullScreen;
            _window.IsFullScreen = isOn;
            _window.Say("Full screen " + (isOn ? "on" : "off"));
        }, isOn: () => _window.IsFullScreen);
        Add("new_window", "New _buffer…", "", () => _ = MakeBufferAsync(), () => _app.Networks.Count > 0);
        Add("change_window", "Chan_ge buffer…", "", () => _ = OwnBufferPages.ChangeAsync(_window, _app, Shown!.Buffer), () => Shown is { IsTalk: true } or { Buffer.Window.IsStatus: false }, group: OrderMenu);
        Add("nick_list", "Nick l_ist", "Ctrl+Shift+P", () => Toggle("Nick list", p => p.ShowsPeople = !p.ShowsPeople), isOn: () => _app.Preferences.ShowsPeople);
        Add("conversation_list", "Buffer li_st", "", () => Toggle("Buffer list", p => p.ShowsConversations = !p.ShowsConversations), isOn: () => _app.Preferences.ShowsConversations);
        Add("unread_only", "Only unr_ead buffers in the list", "", () => Toggle("Only unread buffers in the list", p => p.TreeFilter = p.TreeFilter == TreeFilter.All ? TreeFilter.Unread : TreeFilter.All),
            isOn: () => _app.Preferences.TreeFilter == TreeFilter.Unread);
        Add("fit_lists", "Fit _lists to their names", "", () => _window.Say(_window.FitLists() is { Length: > 0 } fitted ? fitted : "No list is shown"));
        Add("topic_bar", "Topic _bar", "", () => Toggle("Topic bar", p => p.ShowsTopic = !p.ShowsTopic), isOn: () => _app.Preferences.ShowsTopic);
        Add("status_bar", "Stat_us bar", "", () => Toggle("Status bar", p => p.ShowsStatusBar = !p.ShowsStatusBar), isOn: () => _app.Preferences.ShowsStatusBar);
        Add("zoom_in", "_Zoom in", "Ctrl++", () => Scale(_app.Preferences.TextScale + 0.1));
        Add("zoom_out", "Zoom _out", "Ctrl+-", () => Scale(_app.Preferences.TextScale - 0.1));
        Add("default_zoom", "_Default zoom", "", () => Scale(1));
        if (_window.CanStayOnTop)
        {
            Add("always_on_top", "_Always on top", "", () => Toggle("Always on top", p => p.StaysOnTop = !p.StaysOnTop), isOn: () => _app.Preferences.StaysOnTop);
        }

        if (_window.CanOwnWindow)
        {
            Add("own_window", "Own _window", "Ctrl+Shift+W", () => _window.ToggleOwnWindow(Shown!), HasShown, () => _window.IsOwnWindow);
        }

        MakeSplitActions();
        Add("join", "_Join channel…", "Ctrl+J", () => _ = JoinAsync(), HasShown);
        Add("chat", "_Private chat…", "Ctrl+P", () => _ = OpenChatAsync(), HasShown);
        Add("ask_for_invite", "Ask for an in_vite…", "", () => _ = AskForInviteAsync(), IsConnected);
        Add("look_up", "Look _up someone…", "", () => _ = LookUpAsync(), IsConnected);
        Add("channels", "Channel l_ist", "Ctrl+Shift+L", () => _window.ShowChannels(Shown!.Network, ""), HasShown);
        Add("topic", "Say _topic", "Ctrl+T", () => _window.Say(Irc.Text.FormattedText.Strip(Shown!.Topic) is { Length: > 0 } topic ? topic : "No topic"), IsChannel);
        Add("change_topic", "Chan_ge topic…", "F2", () => _ = ChangeTopicAsync(), IsChannel);
        Add("send_file", "Upload _file…", "Ctrl+Shift+U", () => _ = SendFileAsync(), () => Shown?.Network.CanSendFiles == true);
        Add("send_later", "Send later…", "", () => _ = SendLaterAsync(), () => Shown is { IsTalk: true, Kind: not ConversationKind.Direct });
        Add("channel_modes", "Ch_annel tools…", "Ctrl+Shift+M", () => ChannelPages.Open(_window, Shown!), () => IsChannel() && Shown!.IsIn);
        Add("rejoin", "Rejoin", "", () => _ = RejoinAsync(Shown!), () => IsChannel() && IsConnected());
        Add("whois", "W_hois", "", () => _ = Shown!.Network.WhoisAsync(Shown.Nick), () => Shown is { IsPrivate: true, Network.IsConnected: true });
        Add("send_to_person", "DCC _send…", "", () => _ = FilePages.SendAsync(_window, Shown!.Network, Shown.Nick), () => Shown is { IsPrivate: true, Network.IsConnected: true }, group: DirectMenu);
        Add("direct_chat", "DCC _chat", "", () => Command("dcc", "chat " + Shown!.Nick),
            () => Shown is { IsPrivate: true, Network.IsConnected: true } and not { Kind: ConversationKind.Direct, IsIn: true }, group: DirectMenu);
        Add("mark_read", "Mar_k as read", "", () => Command("markread"), HasShown);
        Add("mark_all_read", "Mark a_ll as read", "Ctrl+Shift+R", () => Command("markread", "all"), HasShown);
        Add("history", "Load _older messages", "Ctrl+Shift+O", _window.LoadOlder, HasShown);
        Add("clear", "Clea_r", "", () => Command("clear"), HasShown);
        Add("speech_here", "_Speech here", "Shift+F5", () => SwitchSpeech(Shown!), HasShown, () => Shown?.Speaks == true);
        Add("sounds_here", "Mute _sounds here", "", () => SwitchSounds(Shown!), HasShown, () => Shown?.SoundsMutedUntil is not null, MuteMenu);
        Add("notifications_here", "Mute _notifications here", "", () => SwitchNotifications(Shown!), HasShown, () => Shown?.NotificationsMutedUntil is not null, MuteMenu);
        Add("mute_here", "Mute _everything here", "", () => SwitchMute(Shown!), HasShown, () => Shown?.IsMuted == true, MuteMenu);
        Add("mute_for", "Mute everything _for…", "", () => _ = MuteForAsync(Shown!), HasShown, group: MuteMenu);
        Add("encryption", "Encr_yption…", "", () => _ = EncryptionPages.ShowAsync(_window, Shown!), () => Shown is { IsTalk: true, Kind: not ConversationKind.Direct });
        Add("pinned", "Pi_nned", "", () => SwitchPin(Shown!.Buffer), () => Shown is { IsTalk: true, IsPart: false }, () => Shown?.IsPinned == true, OrderMenu);
        Add("move_up", "Move _up", "Ctrl+Shift+Page up", () => Move(-1), HasShown, group: OrderMenu);
        Add("move_down", "Move _down", "Ctrl+Shift+Page down", () => Move(1), HasShown, group: OrderMenu);
        Add("layouts", "_Layouts…", "", () => LayoutPages.Open(_window, _app), group: OrderMenu);
        Add("protected", "Protect _from closing", "", () => SwitchProtection(Shown!.Buffer), HasShown, () => Shown?.Buffer.IsProtected == true, OrderMenu);
        Add("conversation_settings", "Buffer s_ettings…", "Alt+Enter", () => _ = ConversationPages.ShowAsync(_window, Shown!), HasShown);
        Add("leave", "Lea_ve but keep open", "", () => _ = Shown!.Network.LeaveAsync(Shown, staysOpen: true), () => IsChannel() && Shown!.IsIn);
        Add("detach_channel", "Detach", "", () => _ = DetachAsync(Shown!), () => CanDetach(Shown));
        var closesWindow = KeyStyle.OnMac && _window.IsOwnWindow;
        Add("close", "_Close", closesWindow ? "" : "Ctrl+W", () => _ = Shown!.Buffer.Network.CloseByHandAsync(Shown.Buffer), HasShown);
        Add("reopen", "Reopen close_d buffer", "Ctrl+Shift+T", () => _ = _app.ReopenBufferAsync(), () => _app.CanReopen);
        Add("close_window", "Close _window", closesWindow ? "Ctrl+W" : "", _window.CloseWindow);

        Add("go_to", "_Go to buffer…", "Ctrl+G", () => _ = GoToAsync(), HasShown);
        Add("next", "_Next buffer", "Ctrl+Tab", () => _window.Go(_app.Neighbor(1)), HasShown);
        Add("previous", "Pre_vious buffer", "Ctrl+Shift+Tab", () => _window.Go(_app.Neighbor(-1)), HasShown);
        Add("next_network", "Next _server", "Ctrl+Page down", () => GoToNetwork(1), HasShown);
        Add("previous_network", "Previous serve_r", "Ctrl+Page up", () => GoToNetwork(-1), HasShown);
        Add("last_window", "L_ast viewed buffer", "Ctrl+Shift+Q", () => _window.Go(_app.GoingBack()), () => _app.Previous is not null);
        Add("last_query", "Last private c_hat", "Ctrl+D", () => GoOrSay(_app.NextQuery(), "No private chats"));
        Add("next_channel", "Type to ne_xt channel", "Ctrl+Shift+K", TypeToNext, HasShown);
        Add("status_window", "Status windo_w", "", () => _app.OpenStatus(Shown!.Network), HasShown);
        Add("activity", "Next _unread", "Ctrl+Shift+A", () => GoOrSay(_app.NextWithActivity(), "Nothing unread"), HasShown);
        Add("previous_activity", "Previous unrea_d", "Ctrl+Shift+E", () => GoOrSay(_app.NextWithActivity(isBack: true), "Nothing unread"), HasShown);
        Add("first_unread", "_First unread message", "Ctrl+Shift+N", GoToFirstUnread, HasShown);
        Add("mentions_window", "Mentions _of you…", "Ctrl+Shift+H", () => _ = ShowFoundAsync(isLinks: false));
        Add("links_window", "Lin_ks…", "", () => _ = ShowFoundAsync(isLinks: true));
        Add("bookmarks", "_Bookmarks…", "", () => _ = BookmarkPages.ShowAsync(_window, _app, found => _ = GoToFoundAsync(found)));
        Add("messages", "_Messages", "Ctrl+M", _window.FocusMessages);
        Add("next_area", "Next _pane", "F6", () => _window.MoveArea(1));
        Add("previous_area", "Previous pan_e", "Shift+F6", () => _window.MoveArea(-1));

        Add("speech", "_Speech", "Ctrl+Shift+S", () => Toggle("Speech", p => p.Speaks = !p.Speaks), isOn: () => _app.Preferences.Speaks);
        Add("speech_background", "Speech in the bac_kground", "Ctrl+F5", () => Toggle("Speech in the background", p => p.SpeaksInBackground = !p.SpeaksInBackground),
            isOn: () => _app.Preferences.SpeaksInBackground);
        Add("do_not_disturb", "D_o not disturb", "Ctrl+Shift+D", () => Told(_app.Quiet.Toggle, () => _app.Quiet.Text), isOn: () => _app.Quiet.IsOn);
        Add("repeat", "_Repeat last speech", "F12", _app.Announcer.Repeat);
        Add("earlier_speech", "Repeat _earlier speech", "Shift+F12", _app.Announcer.Earlier);
        Add("status", "Say s_tatus", "Ctrl+I", () => _window.Say(string.Join(". ",
            [Shown is null ? "Not connected" : $"{Shown.Spoken}. {Wording.StateOf(Shown.Network)}", .. _app.Extensions.StatusTexts, .. _window.MissingDevice?.Invoke() is { } missing ? new[] { missing } : Array.Empty<string>()])));
        Add("lag", "Say _lag", "Ctrl+Shift+G", () => Command("lag"), HasShown);

        Add("files", "File trans_fers and direct chats…", "Ctrl+Shift+F", () => FilePages.Open(_window, _app));
        Add("scripts", "_Scripts and plugins…", "", () => ExtensionPages.Open(_window, _app, _window.ShowSettingsAsync, OpenFromPage));
        Add("ignored", "I_gnored, friends, relay bots and nick colors…", "", () => PeoplePages.Open(_window, Shown!.Network), HasShown);
        Add("message_requests", "Message re_quests…", "", () => Command("requests"), HasShown);
        Add("spam_caught", "Caught s_pam…", "", () => SpamPages.Open(_window, _app));
        Add("timers", "_Timers…", "", () => TimerPages.Open(_window, _app, Shown!), HasShown);
        Add("scheduled", "Sche_duled messages…", "", () => LaterPages.Open(_window, _app));
        Add("saved_history", "Closed buffers and _history…", "", () => HistoryPages.Open(_window, _app));
        Add("import_logs", "Import old _logs…", "", () => ImportLogPages.Open(_window, _app));
        Add("operator", "_IRCop tools…", "", () => OperatorPages.Open(_window, Shown!), IsConnected);
        Add("capabilities", "Ser_ver features", "", () => Command("cap", "info"), HasShown);
        Add("raw", "Ra_w log", "", () => RawPages.Open(_window, _app));
        Add("backup", "Bac_k up…", "", () => _ = _window.BackUpAsync());
        Add("restore", "R_estore a backup…", "", () => _ = _window.RestoreAsync());
        foreach (var its in _window.Switches)
        {
            // Only commands: the settings have them too.
            Add(its.Id, its.Label, "", () => _window.Say(its.Write(!its.Read()) ?? $"{Field.Plain(its.Label)}: {(its.Read() ? "on" : "off")}"), isOn: its.Read);
        }

        Add("help", "AppleCat _help", "F1", () => ShowHelp("AppleCat help", own => GuidePages.Of(own, OpenFromPage)));
        Add("commands", "_Commands", KeyStyle.OnMac ? "Ctrl+Shift+/" : "Ctrl+/", ShowCommands);
        Add("shortcuts", "_Keyboard shortcuts", KeyStyle.OnMac ? "Ctrl+/" : "Ctrl+Shift+/", ShowKeys);
        Add("setup", "_Setup…", "", () => _ = _window.SetUpAsync());
        if (_window.Updates is { } updates)
        {
            Add("update", "Check for _updates…", "", () => _ = UpdatePages.CheckAsync(_window, updates, OpenFromPage, _app));
        }

        Add("whats_new", "What's _new", "", () => ShowNews(MorePages.AllNews(_app)));
        Add("about", "_About AppleCat", "", _window.ShowAbout);

        // Those of a message are in its own menu.
        Add("reply", "_Reply", "Ctrl+R", () => Reply(Message!), () => Message is { IsChat: true });
        Add("react", "R_eact…", "Ctrl+E", () => _ = AskReactionAsync(Message!), () => CanReact(Message));
        Add("copy", "_Copy message", "", () => CopySelected(Message!), HasMessage);
        Add("copy_link", "Copy lin_k", "Ctrl+Shift+C", () => _ = CopyLinkAsync(Message!), HasMessage);
        Add("copy_words", "Copy only what was _said", "", () => CopyText(Message!.ShownPlainText), HasMessage);
        Add("copy_with_time", "Copy with _time and nick", "", () => CopyText(_app.Wording.Copied(Message!, Wording.CopyFormats[^1].Format)), HasMessage);
        Add("copy_nick", "Copy _nick", "", () => CopyText(Message!.Sender), () => Message is { IsChat: true });
        Add("link", "Open _link", "Ctrl+L", () => _ = OpenOneOfAsync(LinksOf(Message!), Message!), HasMessage);
        Add("delete", "_Delete…", "", () => _ = DeleteAsync(Message!), () => CanDelete(Message));
        Add("message_up", "_Previous message", "Alt+Up", () => Read(-1), HasShown);
        Add("message_down", "_Next message", "Alt+Down", () => Read(1), HasShown);
        Add("message_first", "_First message", "Alt+Home", () => Read(-1_000_000), HasShown);
        Add("message_last", "L_ast message", "Alt+End", () => Read(1_000_000), HasShown);
        Add("mention_up", "Previous mention", "Alt+Shift+Up", () => ReadTo(StepTo.Mention, isBack: true), HasShown);
        Add("mention_down", "Next mention", "Alt+Shift+Down", () => ReadTo(StepTo.Mention, isBack: false), HasShown);
        Add("person_up", "Previous message of the same person", "Alt+Page up", () => ReadTo(StepTo.SamePerson, isBack: true), HasShown);
        Add("person_down", "Next message of the same person", "Alt+Page down", () => ReadTo(StepTo.SamePerson, isBack: false), HasShown);
        Add("link_up", "Previous message with a link", "Alt+Shift+Page up", () => ReadTo(StepTo.Link, isBack: true), HasShown);
        Add("link_down", "Next message with a link", "Alt+Shift+Page down", () => ReadTo(StepTo.Link, isBack: false), HasShown);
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

    private void SwitchProtection(Conversation c) => Told(() => c.IsProtected = !c.IsProtected, () => c.IsProtected ? "Protected from closing" : "Not protected from closing");

    // ---- Going places.

    /// <summary>A double click or Enter on a nick.</summary>
    public void ChooseNick(string nick)
    {
        if (Shown is not { } shown)
        {
            return;
        }

        switch (_app.Preferences.NickClick)
        {
            case NickAction.Whois:
                _ = shown.Network.WhoisAsync(nick);
                break;
            case NickAction.Mention:
                _window.FocusBox();
                _window.Insert(nick);
                break;
            default:
                _window.Go(shown.Network.OpenChat(nick), focusesBox: true);
                break;
        }
    }

    /// <summary>The middle button of the mouse was clicked on a conversation in the list.</summary>
    public void MiddleClick(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        switch (_app.Preferences.MiddleClick)
        {
            case Core.MiddleClick.Close:
                _ = conversation.Network.CloseByHandAsync(conversation);
                break;
            case Core.MiddleClick.OwnWindow when _window.CanOwnWindow:
                _window.ToggleOwnWindow(conversation);
                break;
        }
    }

    /// <summary>The wheel was turned with what is held down for zooming. False when that does nothing.</summary>
    public bool Zoom(bool isLarger)
    {
        if (_app.Preferences.ZoomsWithWheel)
        {
            Scale(_app.Preferences.TextScale + (isLarger ? 0.1 : -0.1));
        }

        return _app.Preferences.ZoomsWithWheel;
    }

    private void GoOrSay(Conversation? to, string otherwise)
    {
        if (to is null)
        {
            _window.Say(otherwise);
            return;
        }

        if (to == Shown)
        {
            _app.Announcer.Arrived(to.Spoken);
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
        var list = new ListField("_Buffers") { Empty = "Nothing found" };
        Pause? pause = null;
        if (await _window.ShowAsync(_ => Pages.Of("Go to buffer", f =>
        {
            var text = f.Text("_Name", "");
            text.Finds = list;
            f.Add(list);
            void Fill()
            {
                found = [.. _app.Search(text.Trimmed)];
                list.Fill(found.Select(NameOf), 0);
            }

            // Two networks can have channels of the same name.
            string NameOf(Conversation c) => !c.IsTalk || _app.Networks.Count(n => n.IsShown) == 1 ? c.Spoken : $"{c.Spoken}, {c.Network.Title}";
            text.Changed += Fill;
            pause = Pause.Saying(text, _window, () => found.Count == 0 ? "Nothing found" : $"{NameOf(found[0])}, 1 of {found.Count}");
            Fill();
        }, "_Go").Needs(list, "No buffer selected")))
        {
            _window.Go(found.ElementAtOrDefault(list.Selected), focusesBox: true);
        }

        pause?.Stop();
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
        var before = shown.FormattedTopic;
        if (await _window.AskAsync($"Topic of {shown.Name}", "_Topic", before) is not { } topic || topic == before.Trim())
        {
            return;
        }

        while (shown.FormattedTopic != before)
        {
            before = shown.FormattedTopic;
            if (topic == before || !await _window.AgreesAsync($"The topic was changed meanwhile to: {shown.Topic}\n\nReplace it?", isRisky: true, yes: "Replace"))
            {
                return;
            }
        }

        await shown.Network.SetTopicAsync(shown.Name, topic);
    }

    private async Task ChangeLevelsAsync(Conversation c)
    {
        if (await _window.ChooseLevelsAsync($"Levels of {c.Title}", c.Levels) is { } levels)
        {
            Told(() => c.Levels = levels, () => LevelText.Write(levels));
        }
    }

    /// <summary>What is on the buttons beside the message box, and the letter that each shows. Color and emoji open a window.</summary>
    public IReadOnlyList<(AppAction Action, string Sign, char Code)> FormatBar =>
    [
        .. new (string Id, string Sign, char Code)[]
        {
            ("bold", "B", '\u0002'), ("italic", "I", '\u001d'), ("underline", "U", '\u001f'), ("strikethrough", "S", '\u001e'), ("color", "A", '\0'), ("emoji", "\u263A", '\0'),
        }.Select(b => (_all.First(a => a.Id == b.Id), b.Sign, b.Code)),
    ];

    private bool CanInsertIn(Conversation? where)
    {
        if (where is not null && where == Shown)
        {
            return true;
        }

        _window.Say("The buffer changed, so nothing was put in");
        return false;
    }

    private async Task ChooseColorAsync()
    {
        var where = Shown;
        if (await ColorPages.AskForTextAsync(_window, _app.Preferences) is { } color && CanInsertIn(where))
        {
            _window.FocusBox();
            _window.Format(color.Code, color.Said, color.Value);
        }
    }

    private async Task ChooseEmojiAsync()
    {
        var where = Shown;
        if (await EmojiPages.AskAsync(_window, "Emoji", _app.Preferences.SkinTone) is { } emoji && CanInsertIn(where))
        {
            _window.FocusBox();
            _window.InsertAsIs(emoji);
        }
    }

    private async Task SendFileAsync()
    {
        var where = Shown!;
        var files = await _window.OpenFilesAsync($"Send a file to {where.Title}");

        // Choosing it was the yes to it, but where the rest is encrypted, there is one thing more to know.
        await SendAllAsync(where, files, isAsked: !Uploads.IsEncryptedChat(where));
    }

    /// <summary>Asks about files, and for pictures what is in them, and sends them.</summary>
    /// <param name="isAsked">The user said yes already, so that only pictures need a question.</param>
    private async Task SendAllAsync(Conversation where, IReadOnlyList<string> files, bool isAsked)
    {
        if (files.Count == 0)
        {
            return;
        }

        List<string> pictures = [.. files.Where(f => MimeMapping.MimeUtility.GetMimeMapping(f).StartsWith("image/", StringComparison.Ordinal)).Distinct()];
        var descriptions = pictures.Count > 0 ? await DescribeAsync(where, NameOf(files), pictures)
            : isAsked || await MaySendAsync(where, NameOf(files)) ? [] : null;
        if (descriptions is not null)
        {
            foreach (var file in files)
            {
                _ = SendAsync(where, file, descriptions.GetValueOrDefault(file, ""));
            }
        }
    }

    /// <summary>
    /// Asks whether pictures may go, and what they show, for people who can't see them. Enter alone sends them
    /// without that. Null when they may not go.
    /// </summary>
    private async Task<Dictionary<string, string>?> DescribeAsync(Conversation where, string what, List<string> pictures)
    {
        if (!CanSendTo(where))
        {
            return null;
        }

        var descriptions = new Dictionary<string, string>();
        return await _window.ShowAsync(own =>
        {
            NoteField? question = null;
            var pages = Pages.Of(pictures.Count == 1 ? "Send picture" : "Send pictures", f =>
            {
                question = f.Note(Field.Escape(QuestionOf(where, what)));
                foreach (var picture in pictures)
                {
                    f.Text($"{(pictures.Count == 1 ? "_Description" : "Description of " + Field.Escape(Path.GetFileName(picture)))}, for people who can't see it (optional)", "", d => descriptions[picture] = d);
                }
            }, "_Send");

            // The question comes first, and not the field.
            pages.StartField = question;
            if (Uploads.IsEncryptedChat(where))
            {
                pages.MayAccept = () => own.AgreesAsync($"Send it all the same?\n\n{Uploads.NotEncrypted}.", isRisky: true, yes: "Send");
            }

            return pages;
        }) && CanSendTo(where) ? descriptions : null;
    }

    private async Task SendLaterAsync()
    {
        var where = Shown!;
        var before = _window.Input;
        if (await LaterPages.AddAsync(_window, _app, where, before) && Shown == where && before.Length > 0
            && _window.Input.StartsWith(before, StringComparison.Ordinal))
        {
            var left = _window.Input[before.Length..];
            _window.Input = !char.IsWhiteSpace(before[^1]) && left.StartsWith(' ') ? left[1..] : left;
        }
    }

    /// <summary>Asks about files that were dropped or pasted, and sends them. It asks as anyone with the link can see them.</summary>
    public Task OfferAsync(IReadOnlyList<string> files) => OfferAsync(Shown, files);

    /// <summary>The place that was open before waiting for the clipboard.</summary>
    public async Task OfferAsync(Conversation? where, IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Any(Directory.Exists))
        {
            _window.Say("Folders can't be sent");
        }

        List<string> there = [.. files.Where(File.Exists)];
        if (where is not null)
        {
            await SendAllAsync(where, there, isAsked: false);
        }
    }

    private static string NameOf(IReadOnlyList<string> files) => files.Count == 1 ? Path.GetFileName(files[0]) : $"{files.Count} files";

    /// <summary>The last question about such a file. There can be several files, and there is one question at a time.</summary>
    private Task _asksAboutHidden = Task.CompletedTask;

    /// <summary>Sends a file. When it has something hidden that can't be taken out, the user decides whether it goes all the same.</summary>
    private async Task SendAsync(Conversation where, string file, string description)
    {
        var (name, before) = (Path.GetFileName(file), _app.Uploads.HeldBack);

        // Looked at right after it, since another file can be held back next.
        if (!await _app.Uploads.SendFileAsync(where, file, description) && _app.Uploads.HeldBack is { Why: { Length: > 0 } why } held
            && !ReferenceEquals(held, before) && held.Where == where && held.Name == name)
        {
            await (_asksAboutHidden = AskAsync(_asksAboutHidden));
        }

        async Task AskAsync(Task before)
        {
            await before;
            if (await _window.AgreesAsync($"Send {name} as it is?\n\n{char.ToUpperInvariant(why[0])}{why[1..]}.", isRisky: true, yes: "Send"))
            {
                _ = ReferenceEquals(_app.Uploads.HeldBack, held) ? _app.Uploads.SendHeldBackAsync(where) : _app.Uploads.SendFileAsync(where, file, keepsHidden: true, description: description);
            }
        }
    }

    /// <summary>The same for a picture that was copied, as a PNG file.</summary>
    public Task OfferPictureAsync(byte[] picture) => OfferPictureAsync(Shown, picture);

    public async Task OfferPictureAsync(Conversation? where, byte[] picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        const string Name = "picture.png";
        if (where is null || await DescribeAsync(where, $"the picture, {Uploads.Size(picture.Length)},", [Name]) is not { } descriptions)
        {
            return;
        }

        if (descriptions.GetValueOrDefault(Name) is not { Length: > 0 } description)
        {
            await _app.Uploads.SendPictureAsync(where, picture, Name);
            return;
        }

        // The core takes a description only with a file, which nobody else can read here.
        var folder = Directory.CreateTempSubdirectory("applecat-picture-").FullName;
        try
        {
            var file = Path.Combine(folder, Name);
            await File.WriteAllBytesAsync(file, picture);
            await SendAsync(where, file, description);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _window.Say($"The picture wasn't sent: {e.Message}");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private bool CanSendTo(Conversation where)
    {
        if (where.IsClosed)
        {
            _window.Say("The buffer closed, so nothing was sent");
            return false;
        }

        if (!where.Network.CanSendFiles)
        {
            _window.Say(where.Network.IsConnected ? "This server doesn't support file uploads" : "Not connected");
            return false;
        }

        return true;
    }

    private async Task<bool> MaySendAsync(Conversation where, string what) =>
        CanSendTo(where) && await _window.AgreesAsync(QuestionOf(where, what), isRisky: Uploads.IsEncryptedChat(where), yes: "Send") && CanSendTo(where);

    private string QuestionOf(Conversation where, string what) =>
        $"Send {what} to {where.Title} through {_app.Uploads.Place(where.Network)}?\n\nAnyone who has the link can see it.{(Uploads.IsEncryptedChat(where) ? $" {Uploads.NotEncrypted}." : "")}";

    private async Task ChangeNickAsync()
    {
        var network = Shown!.Network;
        if (await _window.AskAsync($"Nick on {network.Title}", "_Nick", network.Nick) is { Length: > 0 } nick && nick != network.Nick)
        {
            await Commands.RunOwnAsync(_app, network.Server, "nick", nick);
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
            await Commands.RunOwnAsync(_app, shown, "knock", $"{channel.Trimmed} {message.Trimmed}".TrimEnd());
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
            await Commands.RunOwnAsync(_app, shown, way.Value == 0 ? "whois" : "whowas", nick.Trimmed);
        }
    }

    private static bool CanDetach(Conversation? where) => where is { Kind: ConversationKind.Channel, IsIn: true, Network.CanDetach: true };

    /// <summary>The bouncer stays in the channel and keeps what is said there.</summary>
    private async Task DetachAsync(Conversation where)
    {
        if (await Commands.RunOwnAsync(_app, where, "detach", where.Name))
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
    private static List<Conversation> ToInviteTo(ChatNetwork network, params IReadOnlyList<string> nicks) =>
        [.. network.Conversations.Where(c => c is { Kind: ConversationKind.Channel, IsIn: true } && nicks.Any(n => c.FindPerson(n) is null))];

    private async Task InviteAsync(ChatNetwork network, params IReadOnlyList<string> nicks)
    {
        var channels = ToInviteTo(network, nicks);
        if (await _window.PickAsync(nicks.Count == 1 ? $"Invite {nicks[0]}" : $"Invite {nicks.Count} nicks", "_Channel", [.. channels.Select(c => c.Name)]) is { } picked)
        {
            foreach (var nick in nicks.Where(n => channels[picked].FindPerson(n) is null))
            {
                await Commands.RunOwnAsync(_app, channels[picked], "invite", $"{nick} {channels[picked].Name}");
            }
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
        var place = await _app.OpenAsync(found, _app.Ask());
        if (place is null)
        {
            _window.Say("That message isn't there any more");
        }
        else if (place is { Went: true } opened)
        {
            _window.GoToLine(opened.Line);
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

    private void AddBookmark(ChatLine line) => _window.Say(_app.Bookmarks.Add(Shown!, line) ?? "Bookmarked");

    private async Task FindTheirsAsync(ChatLine line)
    {
        if (await _app.Finding.SamePersonAsync(Shown!, line, isNewer: false) is { } problem)
        {
            _window.Say(problem);
        }
    }

    // ---- Messages.

    private bool CanReact(ChatLine? line) => line is not null && Shown is { } shown && ChatNetwork.CanReactTo(shown, line);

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

    private void ReadTo(StepTo to, bool isBack)
    {
        var (line, problem) = _window.MoveTo(to, isBack);
        if (line is null || !_window.IsInMessages)
        {
            _window.Say(line?.ToString() ?? problem);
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
        if (Shown is { } shown && await EmojiPages.AskAsync(_window, "React", _app.Preferences.SkinTone) is { } reaction)
        {
            await shown.Network.ReactAsync(shown, line, reaction);
        }
    }

    private async Task DeleteAsync(ChatLine line)
    {
        if (Shown is { } shown && await _window.AgreesAsync($"Ask the server to delete this message for everyone?\n\n{Wording.Shorten(line.PlainText, 200)}", isRisky: true, yes: "Delete"))
        {
            await shown.Network.DeleteAsync(shown, line);
        }
    }

    /// <summary>Copies something and says what, because it isn't all of the message.</summary>
    private void CopyText(string text) => _window.Copy(text, "Copied " + Wording.Shorten(text, 100) + _app.CopyNotice(text));

    /// <summary>One message, to read by letter, word and line, and to copy a part of.</summary>
    public void View(ChatLine line) => View(line, Shown);

    private void View(ChatLine line, Conversation? shown)
    {
        ArgumentNullException.ThrowIfNull(line);
        var (title, text) = Wording.Viewed(line, out var parts);
        List<ButtonAction> buttons = [new("_Copy message", () => Copy(line))];
        if (shown is not null && LinksOf(line, shown) is { Count: > 0 } links)
        {
            var home = ChatApp.HomeOf(shown, line);
            buttons.Add(new("Open _link", () => OpenOneOfAsync(links, line, home)));
        }

        _window.Open(_ => Pages.Reading(title, f =>
        {
            f.Reading("_Message", text, fills: true).Parts = parts;
            f.Buttons([.. buttons]);
        }));
    }

    /// <summary>One message, or all that are selected.</summary>
    public void CopySelected(ChatLine line)
    {
        if (_window.Several is { Count: > 1 } several)
        {
            CopyMany(several.Select(l => _app.Wording.Copied(l)), several.Count);
        }
        else
        {
            Copy(line);
        }
    }

    private void CopyMany(IEnumerable<string> texts, int count)
    {
        var text = string.Join(Environment.NewLine, texts);
        _window.Copy(text, $"Copied {count} messages" + _app.CopyNotice(text));
    }

    /// <summary>Every message was selected, which a screen reader doesn't tell by itself.</summary>
    public void SaySelected() => _window.Say($"{Wording.Count(_window.Several.Count, "message", "messages")} selected");

    public void Copy(ChatLine line)
    {
        var text = _app.Wording.Copied(line);
        _window.Copy(text, "Copied" + _app.CopyNotice(text));
    }

    private async Task ShowPictureAsync(ChatLine line, Conversation? home = null)
    {
        var pictures = PicturePages.Below(line).ToList();
        if (pictures.Count > 1)
        {
            var names = pictures.Select(p => $"{PicturePages.Shown(p).Title}, {Uploads.Size(p.Image.Length)}").ToList();
            foreach (var same in names.Index().GroupBy(n => n.Item).Where(g => g.Count() > 1))
            {
                foreach (var (at, name) in same)
                {
                    var picture = pictures[at];
                    names[at] = $"{name}, {(picture.PictureText.Length > 0 ? picture.PictureText + ", " : "")}{picture.Target}";
                }
            }

            if (await _window.PickAsync("Pictures", "_Pictures", names) is { } picked && !line.IsDeleted)
            {
                if (PicturePages.Below(line).Contains(pictures[picked]))
                {
                    Enlarge(pictures[picked]);
                }
                else
                {
                    _window.Say("The picture is no longer there");
                }
            }

            return;
        }

        if (pictures is [var only])
        {
            Enlarge(only);
            return;
        }

        home ??= Shown is { } shown ? ChatApp.HomeOf(shown, line) : null;
        if (home is not null && await _app.ShowPictureAsync(home, line) is { } problem)
        {
            _window.Say(problem);
        }
    }

    /// <summary>A picture below a message was clicked, to see it larger.</summary>
    public void Enlarge(LinkPreview picture) => ((IClientActions)this).ShowPicture(PicturePages.Shown(picture));

    bool IClientActions.ShowPicture(ShownPicture picture)
    {
        _window.ShowPages(PicturePages.Of(_window, picture, link => _ = BrowseAsync(link), _app.Preferences.Animations));
        return true;
    }

    /// <summary>What everyone on a network can see about the user.</summary>
    /// <summary>Leaves a channel and joins it again, or only joins it after a part or kick.</summary>
    private Task RejoinAsync(Conversation channel) =>
        channel.IsIn ? Commands.RunOwnAsync(_app, channel, "cycle", "") : _app.JoinAsync(channel.Network, channel.Name);

    /// <summary>What the network's settings have for connecting, for the connection that is there now.</summary>
    private async Task ChangeRealNameAsync(ChatNetwork network)
    {
        // A channel that we are in knows what it is now, if it was changed since connecting.
        var before = network.Conversations.Select(c => c.FindPerson(network.Nick)?.Member.User.RealName).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? network.Config.RealName;
        TextField name = new("_Real name", before) { Purpose = TextPurpose.Name };
        TextField modes = new("_Change your modes, such as +i or -w", "") { WhyNot = t => t.Length == 0 || t[0] is '+' or '-' ? null : "Start with + to turn modes on, or - to turn them off" };
        if (!await _window.AskFieldsAsync($"Real name and modes on {network.Title}",
            $"This is for as long as you are connected. The network's settings have what it starts with. Not every server lets you change your real name.\n\n{network.OwnModeText}.", name, modes))
        {
            return;
        }

        var isNew = name.Trimmed.Length > 0 && name.Trimmed != before.Trim();
        var isSent = (!isNew || await Commands.RunOwnAsync(_app, network.Server, "setname", name.Trimmed))
            && (modes.Trimmed.Length == 0 || await Commands.RunOwnAsync(_app, network.Server, "umode", modes.Trimmed));
        if (isSent && (isNew || modes.Trimmed.Length == 0))
        {
            // The server tells about modes.
            _window.Say(isNew ? "Real name sent" : "Nothing changed");
        }
    }

    private async Task ChangeProfileAsync(ChatNetwork network)
    {
        string[] labels = ["_Display name", "_Pronouns", "_Status", "_About you", "_Homepage", "Nick _color, such as 33AA55", "Address of a pic_ture"];
        List<(ProfileDetail Detail, string Value)> changes = [];
        if (!await _window.ShowAsync(_ => Pages.Of($"Your profile on {network.Title}", f =>
        {
            f.Note("Everyone on this network can see it. Leave out what you don't want to tell.");
            foreach (var (detail, label) in ProfileDetail.All.Zip(labels))
            {
                var before = network.Profiles.Own(detail);
                f.Text(label, before, v =>
                {
                    if (v != before)
                    {
                        changes.Add((detail, v));
                    }
                }, detail.WhyNot);
            }
        })))
        {
            return;
        }

        var isSent = false;
        foreach (var (detail, value) in changes)
        {
            isSent |= await network.Profiles.SetAsync(detail, value);
        }

        _window.Say(isSent ? "Profile sent" : "Nothing changed");
    }

    private void ReadAsText()
    {
        var buffer = Shown!.Buffer;
        var parts = new List<TextSpan>();
        for (var i = 0; i < buffer.Lines.Count; i++)
        {
            if (i > 0)
            {
                parts.Add(new("\n", default));
            }

            parts.AddRange(_app.Wording.MarkedLine(buffer.Lines[i], TimePlace.Before));
        }

        _window.ShowText(buffer.Title, string.Concat(parts.Select(p => p.Text)), startsAtEnd: true, parts);
    }

    private void ShowKeys() => ShowHelp("Keyboard shortcuts", own =>
    {
        const string Fn = "On most Mac keyboards, hold Fn (Globe) with the F keys, or turn on Use F1, F2, etc. keys as standard function keys in System Settings, Keyboard, Keyboard Shortcuts, Function Keys.";
        var all = KeysByMenu().Where(c => c.Entries.Any());
        if (own.HasWebPages)
        {
            var intro = (KeyStyle.OnMac ? Fn + " " : "") + "Most of these can be changed on the Keyboard shortcuts page of Settings, which can also give one to anything else, or to a command.";
            return WebPages.Of("Keyboard shortcuts", HelpPage.Lists(intro, all), OpenFromPage);
        }

        var pages = new Pages("Keyboard shortcuts") { IsReading = true };
        foreach (var (category, entries) in all)
        {
            var form = new Form();
            if (KeyStyle.OnMac && pages.All.Count == 0)
            {
                form.Note(Fn);
            }

            form.Add(new ListField(Field.Escape(category))).Fill(entries.Select(e => $"{e.Name}: {e.About}"), 0);
            pages.Add(category, form);
        }

        return pages;
    });

    /// <summary>All shortcuts, by menu.</summary>
    private List<(string Category, IEnumerable<(string Name, string About)> Entries)> KeysByMenu()
    {
        var p = _app.Preferences;
        var numbers = new List<(string, string)>();
        if (KeyStyle.Range(KeyStyle.Numbers.Conversations) is { } conversations)
        {
            numbers.Add((conversations, "Buffers 1 to 10"));
        }

        if (KeyStyle.Range(KeyStyle.Numbers.More) is { } more)
        {
            numbers.Add((more, "Buffers 11 to 20"));
        }

        if (KeyStyle.Numbers.Messages != KeyStyle.Numbers.Conversations && KeyStyle.Range(KeyStyle.Numbers.Messages) is { } messages)
        {
            numbers.Add((messages, "The last ten messages, the newest first. " + MessageActions.About(p, isOther: false)));
        }

        if (KeyStyle.Numbers.Others != KeyStyle.Numbers.Conversations && KeyStyle.Numbers.Others != KeyStyle.Numbers.Messages && KeyStyle.Range(KeyStyle.Numbers.Others) is { } others)
        {
            numbers.Add((others, "The same messages. " + MessageActions.About(p, isOther: true)));
        }

        IEnumerable<(string, string)> Entries(IEnumerable<AppAction> some)
        {
            foreach (var action in some)
            {
                if (KeysOf(action) is { } keys)
                {
                    yield return (keys.Shown, action.Name);
                }

                foreach (var (other, id) in OtherMacKeys)
                {
                    if (action.Id == id && AlsoFind(other) == action)
                    {
                        yield return (other.Shown, action.Name);
                    }
                }
            }
        }

        return
        [
            ("Message box",
            [
                (KeyStyle.In(p.SendsOnEnter ? "Enter" : "Ctrl+Enter"), "Sends the message"), (KeyStyle.In(p.SendsOnEnter ? "Shift+Enter" : "Enter"), "New line in the message"), ("Tab", "Finishes a nick, channel, command or :emoji: name"),
                ("Up and Down", "Messages you sent, from the first and last line"), ("Escape", "Cancels a reply"),
            ]),
            ("Message list",
            [
                (KeyStyle.In("Enter"), "Opens the link in a message, or its menu when it has none"), ("Up on the first message", "Loads older messages"),
                ("Shift+Up and Shift+Down", KeyStyle.In("Select several messages, which Ctrl+C copies")), (KeyStyle.In("Ctrl+A"), "Selects all messages"), ("Letters", "Go on in the message box"), ("Escape", "Goes to the message box"),
            ]),
            ("By number", numbers),
            .. Menus.Select(m => (Field.Plain(m.Title) + " menu", Entries(m.Actions.OfType<AppAction>().Where(a => !a.IsAdded && (m.Title != BufferMenuTitle || !MenuBar[0].Ids.Contains(a.Id)))))),
            ("Not in a menu", Entries(_all.Where(a => !a.IsAdded && !Array.Exists(MenuBar, m => m.Ids.Contains(a.Id))))),
            ("From scripts and plugins", Entries(_all.Where(a => a.IsAdded))),
            ("Your own, for commands", new ShortcutEdits(_all, p).All.Where(s => s.Action is null).Select(s => (KeyStyle.In(s.Keys), s.Name))),
        ];
    }

    // ---- Links.

    private List<string> LinksOf(ChatLine line, Conversation? shown = null) => [.. _app.LinksOf(line, ChatApp.HomeOf(shown ?? Shown!, line).Network.Rules).Select(l => l.Target).Distinct()];

    /// <summary>
    /// Enter on a message: its link, a list when it has more, and its menu when it has none. A
    /// channel's name only counts in the menu, since a slip of the finger would join it.
    /// </summary>
    public void ChooseMessage(ChatLine? chosen = null)
    {
        var line = chosen ?? Message;
        if (line is not null && Unfold(line))
        {
            return;
        }

        if (line is not null && Shown is { } shown && LinksOf(line).Where(l => !ChatApp.HomeOf(shown, line).Network.Rules.IsChannel(l)).ToList() is { Count: > 0 } links)
        {
            _ = OpenOneOfAsync(links, line);
        }
        else
        {
            if (chosen is not null && _window.Selected != chosen)
            {
                _window.GoToLine(chosen);
            }

            _window.ShowMessageMenu();
        }
    }

    /// <summary>Shows each line of a group, or all of a long message. False when it is neither.</summary>
    private bool Unfold(ChatLine line)
    {
        if (line.IsFolded)
        {
            line.Unfold();
            _app.Announcer.Answer(line.ToString(), line);
            return true;
        }

        var count = Shown?.ShowEach(line) ?? 0;
        if (count > 0)
        {
            _window.Say(Wording.Count(count, "line", "lines"));
        }

        return count > 0;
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

    private async Task OpenOneOfAsync(List<string> links, ChatLine line, Conversation? home = null)
    {
        home ??= ChatApp.HomeOf(Shown!, line);
        if (links.Count == 0)
        {
            _window.Say("No link in this message");
        }
        else if ((links.Count == 1 ? 0 : await _window.PickAsync("Links", "_Links", links)) is { } picked)
        {
            await OpenTargetAsync(links[picked], line, home);
        }
    }

    /// <summary>Opens a link. A channel is one of the network that the line with the link is from.</summary>
    public async Task OpenTargetAsync(string target, ChatLine? line = null, Conversation? home = null)
    {
        home ??= line is not null && Shown is { } shown ? ChatApp.HomeOf(shown, line) : Shown;
        if (target == LineComposer.More && line is not null)
        {
            Unfold(line);
        }
        else if (home?.Network is { } network && network.Rules.IsChannel(target))
        {
            await _app.JoinAsync(network, target);
        }
        else
        {
            await BrowseAsync(target);
        }
    }

    /// <summary>A link on a page to read, which can also be one to a server.</summary>
    public void OpenFromPage(string target) => _ = OpenTargetAsync(target);

    /// <summary>Opens an address, here or in another program. What there is to ask about it is asked first.</summary>
    public async Task BrowseAsync(string address)
    {
        var opening = _app.OpeningOf(address);
        if (opening.Problem is { } problem)
        {
            _window.Say(problem);
        }
        else if (opening.Question is not { } question || await _window.AgreesAsync(question, isRisky: true, "_Open"))
        {
            if (opening.IsHere)
            {
                await OpenLinkAsync(opening.Target);
            }
            else
            {
                _window.Browse(opening.Target);
            }
        }
    }

    private async Task<bool> IsTrustedAsync(string address) => _app.WarningAbout(address) is not { } warning || await _window.AgreesAsync(warning.Question, isRisky: true, "_Open");

    /// <summary>When the address fits more than one network, let the user choose one.</summary>
    public static async Task<LinkPlan?> ChooseNetworkAsync(ChatApp app, IrcLink link, Func<string, IReadOnlyList<string>, Task<int?>> pick)
    {
        ArgumentNullException.ThrowIfNull(pick);
        var plan = LinkPlan.For(app, link);
        if (plan.Choices.Count == 0)
        {
            return plan;
        }

        if (await pick(plan.Question, [.. plan.Choices.Select(n => n.Title)]) is not { } at || at < 0 || at >= plan.Choices.Count)
        {
            return null;
        }

        // A network may have gone or its address may have changed while the question was open.
        var chosen = plan.Choices[at];
        return StillMatches(chosen, link) ? LinkPlan.For(chosen, link) : null;
    }

    /// <summary>Asks whether to follow the link and, if needed, for a nick.</summary>
    public static async Task<bool> MayFollowAsync(ChatNetwork network, IrcLink link, Func<Task<bool>> agrees, Func<Task<bool>>? hasNick = null)
    {
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(agrees);
        if (!await agrees() || !StillMatches(network, link))
        {
            return false;
        }

        return hasNick is null || (await hasNick() && StillMatches(network, link));
    }

    private static bool StillMatches(ChatNetwork network, IrcLink link)
    {
        var now = LinkPlan.For(network.App, link);
        return now.Network == network || now.Choices.Contains(network);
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

        if (await ChooseNetworkAsync(_app, link, (question, choices) => _window.PickAsync(question, "_Network", choices)) is not { } plan)
        {
            return;
        }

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
        else if (plan.Network is { } network && await MayFollowAsync(network, link,
            () => _window.AgreesAsync(plan.Question, yes: network.IsConnected ? "Join" : link.Channel is null ? "Connect" : "Connect and join"),
            () => NetworkPages.HasNickAsync(_window, _app, network)))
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

    /// <summary>The usual reactions, and a way to all others.</summary>
    private IReadOnlyList<MenuEntry> Reactions(Conversation shown, ChatLine line) =>
    [
        .. UsualReactions.Select(r => SkinTones.Apply(r, _app.Preferences.SkinTone)).Select(r => new MenuEntry(r, () => _ = shown.Network.ReactAsync(shown, line, r))),
        new("_Other…", () => _ = AskReactionAsync(line)),
    ];

    /// <summary>
    /// Does what a button on the message under the mouse is for. What it gives back is a menu to show
    /// there, if there is any.
    /// </summary>
    public IReadOnlyList<MenuEntry> Press(MessageButton button, ChatLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        switch (button)
        {
            case MessageButton.Reply:
                Reply(line);
                return [];
            case MessageButton.React:
                return Shown is { } shown ? Reactions(shown, line) : [];
            case MessageButton.Copy:
                Copy(line);
                return [];
            default:
                return MessageMenu(line);
        }
    }

    public IReadOnlyList<MenuEntry> MessageMenu(ChatLine? line)
    {
        if (line is null or { IsSeparator: true } || Shown is not { } shown)
        {
            return [];
        }

        if (_window.Several is { Count: > 1 } several)
        {
            // What is about one message would leave open which.
            return
            [
                new($"_Copy {several.Count} messages", () => CopySelected(line)),
                new("Copy only what was _said", () => CopyMany(several.Select(l => l.ShownPlainText), several.Count)),
            ];
        }

        var home = ChatApp.HomeOf(shown, line);
        var menu = new List<MenuEntry>();
        if (line is { IsChat: true, IsDeleted: false })
        {
            menu.Add(new("_Reply", () => Reply(line)));
        }

        if (CanReact(line))
        {
            menu.Add(new("R_eact", Entries: Reactions(shown, line)));
        }

        if (ChatApp.CanSendAgain(line))
        {
            menu.Add(new("Send a_gain", () => _ = ChatApp.SendAgainAsync(home, line)));
        }

        if (line.IsFolded || !line.Group.IsEmpty)
        {
            menu.Add(new(line.IsFolded ? "S_how all of it" : "S_how each line", () => Unfold(line)));
        }

        var links = LinksOf(line);
        menu.AddRange(links.Take(20).Select(l => new MenuEntry("Open " + Field.Escape(Wording.Shorten(l, 80)), () => _ = OpenTargetAsync(l, line, home))));
        if (LinkPreviews.LinkIn(line) is not null && line.Preview is null)
        {
            menu.Add(new("Look up the link's _title", () => _ = LookUpTitleAsync(home, line)));
        }

        if (PicturePages.Has(line))
        {
            menu.Add(new("Show _picture", () => _ = ShowPictureAsync(line, home)));
            if (PicturePages.Below(line).Any())
            {
                menu.Add(new("Hide pict_ure", () => LinkPreviews.Hide(line)));
            }
        }

        menu.Add(new("_View message", () => View(line, home)));
        menu.Add(new("_Copy", () => Copy(line)));
        List<MenuEntry> copies = [.. _app.Wording.CopiesOf(line).Select(c => new MenuEntry(Field.Escape($"{c.Name}, {Wording.Shorten(c.Text, 80)}"), () => CopyText(c.Text)))];
        if (links.Count > 0)
        {
            copies.Add(new(links.Count == 1 ? Field.Escape("Only the link, " + Wording.Shorten(links[0], 80)) : "One of the links…", () => _ = CopyLinkAsync(line)));
        }

        menu.Add(new("Copy _as", Entries: copies));
        menu.Add(new("Read as te_xt", ReadAsText));
        if (line is { IsChat: true, IsDeleted: false })
        {
            menu.Add(new("_Bookmark message", () => AddBookmark(line)));
            menu.Add(new("F_ind their messages", () => _ = FindTheirsAsync(line)));
        }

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
        var actions = _app.Extensions.ActionsFor(place, target);
        if (actions.Count == 0)
        {
            return;
        }

        MenuEntry Entry(ClientAction a) => new(Field.Escape(a.About), () => a.RunOn!(target), a.IsOn?.Invoke(target));
        menu.Add(MenuEntry.Line);
        foreach (var group in actions.GroupBy(a => a.Group))
        {
            menu.AddRange(group.Key.Length == 0 ? group.Select(Entry) : [new(Field.Escape(group.Key), Entries: [.. group.Select(Entry)])]);
        }
    }

    /// <summary>The menu of the nick list, which is about all that are selected.</summary>
    public IReadOnlyList<MenuEntry> PeopleMenu(Conversation? where, IReadOnlyList<string> nicks)
    {
        ArgumentNullException.ThrowIfNull(nicks);
        if (nicks.Count < 2 || where is null)
        {
            return PersonMenu(where, nicks is [var nick] ? nick : null);
        }

        var network = where.Network;
        void Run(string command, string rest) => _ = Commands.RunOwnAsync(_app, where, command, rest);
        var menu = new List<MenuEntry>
        {
            new($"_Mention {nicks.Count} nicks", () =>
            {
                _window.FocusBox();
                _window.Insert(string.Join(", ", nicks));
            }),
            new("_Copy nicks", () => _window.Copy(string.Join(", ", nicks), $"Copied {nicks.Count} nicks")),
        };
        if (ToInviteTo(network, nicks).Count > 0)
        {
            menu.Add(new("_Invite to channel…", () => _ = InviteAsync(network, nicks)));
        }

        menu.Add(new("I_gnore", () =>
        {
            foreach (var one in nicks)
            {
                network.SetIgnored(one, true);
            }

            _window.Say($"Ignoring {Wording.Names([.. nicks])}");
        }));
        if (where is not { Kind: ConversationKind.Channel, IsOperator: true })
        {
            return menu;
        }

        async Task AskAsync(string what, string command)
        {
            if (await _window.AskAsync($"{what} {nicks.Count} nicks", "_Reason (optional)") is { } reason)
            {
                Run(command, $"{string.Join(',', nicks)} {reason}".TrimEnd());
            }
        }

        var all = string.Join(' ', nicks);
        menu.Add(new("_Operator", Entries:
        [
            new("_Op", () => Run("op", all)),
            new("De_op", () => Run("deop", all)),
            new("_Voice", () => Run("voice", all)),
            new("De_voice", () => Run("devoice", all)),
            new("_Kick…", () => _ = AskAsync("Kick", "kick")),
            new("Kick and _ban…", () => _ = AskAsync("Kick and ban", "kickban")),
        ]));
        return menu;
    }

    public IReadOnlyList<MenuEntry> PersonMenu(Conversation? where, string? nick)
    {
        if (where is null || nick is null)
        {
            return [];
        }

        var network = where.Network;
        void Run(string command, string rest) => _ = Commands.RunOwnAsync(_app, where, command, rest);
        MenuEntry Switch(string title, bool isOn, Action<bool> set, string on, string off) => new(title, () => Told(() => set(!isOn), () => isOn ? off : on), isOn);
        var menu = new List<MenuEntry>
        {
            new("_Private chat", () => _window.Go(network.OpenChat(nick), focusesBox: true)),
            new("_Whois", () => _ = network.WhoisAsync(nick)),
            new("_Details", () => _window.ShowText(nick, string.Join('\n', NickCard.Of(where, nick)))),
            new("_Mention", () =>
            {
                _window.FocusBox();
                _window.Insert(nick);
            }),
            new("_Copy nick", () => _window.Copy(nick, "Copied")),
            new("DCC _send…", () => _ = FilePages.SendAsync(_window, network, nick)),
            new("DCC c_hat", () => _ = Commands.RunOwnAsync(_app, Shown?.Network == network ? Shown : network.Server, "dcc", "chat " + nick)),
            Switch("_Friend", network.Config.Friends.Contains(nick, network.Names), v => network.SetFriend(nick, v), $"{nick} is a friend", $"{nick} is no longer a friend"),
            Switch("I_gnore", network.HasIgnored(nick), v => network.SetIgnored(nick, v), $"Ignoring {nick}", $"No longer ignoring {nick}"),
            Switch("_Allow during Do not disturb", _app.Quiet.Lets(nick), v => _app.Quiet.Let(nick, v), $"{nick} allowed during Do not disturb", $"{nick} no longer allowed during Do not disturb"),
            Switch("Mark as relay _bot", network.IsBridge(nick), v => network.SetBridge(nick, v),
                $"{nick} is marked as a relay bot. Its messages show who wrote them", $"{nick} is no longer marked as a relay bot"),
            new("Sou_nd…", () => _ = ChoosePersonSoundAsync(where.Network, nick)),
            new("Nick co_lor…", () => _ = NickColorPages.AskAsync(_window, network, nick)),
            new("C_TCP", Entries: [new("_Ping", () => Run("ping", nick)), new("_Version", () => Run("version", nick)), new("_Time", () => Run("time", nick))]),
        };
        if (network.Blocks.IsAvailable && network.Blocks.WhyNotNick(nick) is null)
        {
            menu.Insert(menu.FindIndex(m => m.Title == "I_gnore") + 1, Switch("Bloc_k in all my programs", network.Blocks.Has(nick), v => network.Blocks.Set(nick, v),
                BouncerBlocks.Said(network, nick, true), BouncerBlocks.Said(network, nick, false, was: true)));
        }

        if (ToInviteTo(network, nick).Count > 0)
        {
            menu.Insert(5, new("In_vite to channel…", () => _ = InviteAsync(network, nick)));
        }

        if (where.Kind == ConversationKind.Channel && where.IsOperator)
        {
            var status = where.FindPerson(nick)?.Status ?? "";
            async Task AskAsync(string what, string command)
            {
                if (await _window.AskAsync($"{what} {nick}", "_Reason (optional)") is { } reason)
                {
                    Run(command, $"{nick} {reason}".TrimEnd());
                }
            }

            menu.Add(new("_Operator", Entries:
            [
                status.Contains('@', StringComparison.Ordinal) ? new("De_op", () => Run("deop", nick)) : new("_Op", () => Run("op", nick)),
                status.Contains('+', StringComparison.Ordinal) ? new("De_voice", () => Run("devoice", nick)) : new("_Voice", () => Run("voice", nick)),
                new("_Kick…", () => _ = AskAsync("Kick", "kick")),
                new("Kick and _ban…", () => _ = AskAsync("Kick and ban", "kickban")),
                new("_More…", () => ChannelPages.Open(_window, where, nick)),
            ]));
        }

        AddFromExtensions(menu, ActionPlace.Nick, new(where, nick));
        return menu;
    }

    /// <summary>A sound of their own for someone. The one for all places is changed when there is one.</summary>
    private async Task ChoosePersonSoundAsync(ChatNetwork network, string nick)
    {
        var (all, p, host) = (_app.Preferences.SoundsOfPeople, _app.Preferences, _window.Host);
        var old = all.Find(s => s is { Place: PersonPlace.Anywhere, Network: "" } && network.Names.Equals(s.Who, nick));
        var now = await SoundPages.AskAsync(_window, host, old, nick, sound => SoundPages.Hear(host, sound, SoundThemes.FilesOf(_app.DataFolder, p.SoundTheme, p.SoundFiles), p.SoundVolume),
            its => all.Exists(s => s != old && s.IsAbout(its)) ? $"{its.Who} has a sound for that already. The People tab of Sounds in Settings has it" : null);
        if (now is not null)
        {
            if (old is not null)
            {
                all.Remove(old);
            }

            PersonSounds.Set(all, now);
            _app.ApplyPreferences();
            _window.Say(now.ToString());
        }
    }

    public IReadOnlyList<MenuEntry> ConversationMenu(Conversation? c, ConversationTree? tree = null, Action<Conversation, bool>? show = null)
    {
        if (c is null)
        {
            return [];
        }

        // One Status window for all is about the server that is typed to there.
        var server = c.IsStatus ? c.Talk : null;
        var network = (server ?? c).Network;
        var menu = new List<MenuEntry> { new("_Open", () => _window.Go(c, focusesBox: true)) };
        if (server is not null)
        {
            if (tree?.PlaceOf(c).IsOpen is { } open && show is not null)
            {
                menu.Add(new(open ? "Coll_apse" : "E_xpand", () =>
                {
                    if (tree.PlaceOf(c).IsOpen == open && _app.Networks.Contains(network))
                    {
                        show(c, !open);
                    }
                }));
            }

            menu.AddRange(ServerEntries(network));
        }
        else if (c is { Kind: ConversationKind.Channel, IsIn: false } && network.IsConnected)
        {
            menu.Add(new("_Join", () => _ = _app.JoinAsync(network, c.Name)));
        }
        else if (c is { Kind: ConversationKind.Channel, IsIn: true })
        {
            menu.Add(new("Ch_annel tools…", () => ChannelPages.Open(_window, c)));
            menu.Add(new("Rejoin", () => _ = RejoinAsync(c)));
        }
        else if (c.IsPrivate)
        {
            menu.Add(new("W_hois", () => _ = network.WhoisAsync(c.Nick)));
        }

        if (c.IsTalk && !network.Server.IsListed)
        {
            // Its server has no place in the list to do this at.
            menu.Add(new("Se_rver", Entries:
            [
                .. ServerEntries(network),
                new("_Status window", () => _app.OpenStatus(network)),
                new("Ne_twork settings…", () => _ = NetworkPages.EditAsync(_window, _app, network)),
            ]));
        }

        // The same names, letters and order as in the Buffer menu.
        menu.Add(MenuEntry.Line);
        if (_window.CanOwnWindow)
        {
            menu.Add(new("Own _window", () => _window.ToggleOwnWindow(c), _app.HasOwnWindow(c)));
        }

        menu.Add(SplitEntries(c));
        menu.Add(new("_Speech here", () => SwitchSpeech(c), c.Speaks));
        menu.Add(new(MuteMenu, Entries:
        [
            new("Mute _sounds here", () => SwitchSounds(c), c.SoundsMutedUntil is not null),
            new("Mute _notifications here", () => SwitchNotifications(c), c.NotificationsMutedUntil is not null),
            new("Mute _everything here", () => SwitchMute(c), c.IsMuted),
            new("Mute everything _for…", () => _ = MuteForAsync(c)),
        ]));
        if (c.IsTalk)
        {
            menu.Add(new("Pi_nned", () => SwitchPin(c), c.IsPinned));
        }

        menu.Add(new("_Levels…", () => _ = ChangeLevelsAsync(c)));
        if (c.Window is { IsStatus: true })
        {
            menu.Add(TypeToEntries(c));
        }
        else if (c.Window is not null)
        {
            menu.Add(new("Chan_ge buffer…", () => _ = OwnBufferPages.ChangeAsync(_window, _app, c)));
            if (c.Parts.Count > 0)
            {
                menu.Add(TypeToEntries(c));
            }
        }
        else if (c.IsTalk)
        {
            menu.Add(PutInEntries(c));
        }

        var its = server ?? c;
        menu.Add(new(SettingsTitle(its.Kind), () => _ = ConversationPages.ShowAsync(_window, its)));
        if (server is not null)
        {
            menu.Add(new("Ne_twork settings…", () => _ = NetworkPages.EditAsync(_window, _app, network)));
        }

        menu.Add(MenuEntry.Line);
        if (server is null)
        {
            if (c is { Kind: ConversationKind.Channel, IsIn: true })
            {
                menu.Add(new("Lea_ve but keep open", () => _ = network.LeaveAsync(c, staysOpen: true)));
            }

            if (CanDetach(c))
            {
                menu.Add(new("Detac_h", () => _ = DetachAsync(c)));
            }
        }

        menu.Add(new("Protect _from closing", () => SwitchProtection(c), c.IsProtected));
        menu.Add(new(c is { Kind: ConversationKind.Channel, IsIn: true } && _app.Preferences.JoinedClosing == JoinedClosing.Leave
            ? "Leave and _close" : "_Close", () => _ = network.CloseByHandAsync(c)));
        AddFromExtensions(menu, ActionPlace.Conversation, new(c));

        return menu;
    }

    /// <summary>What can be done with the server of a network.</summary>
    private IEnumerable<MenuEntry> ServerEntries(ChatNetwork network)
    {
        if (network.State is ConnectionState.Disconnected or ConnectionState.WaitingToReconnect)
        {
            yield return new("Co_nnect", () => _ = network.ConnectAsync());
        }

        if (network.State != ConnectionState.Disconnected)
        {
            yield return new("_Disconnect", () => _ = network.DisconnectAsync());
        }

        yield return new("C_hannel list", () => _window.ShowChannels(network, ""));
    }
}
