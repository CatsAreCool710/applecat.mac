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
using System.Net;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Irc.Net;

namespace AppleCat.Forms;

/// <summary>Something that the system remembers, and not our settings, such as starting when the user logs in.</summary>
/// <param name="Id">What it is called for commands and keys. That is saved, so it has to stay.</param>
/// <param name="Write">Gives what went wrong, or null.</param>
public sealed record SystemSwitch(string Id, string Label, Func<bool> Read, Func<bool, string?> Write)
{
    public Task<bool?>? Looking { get; init; }
}

/// <summary>A setting that only this system has.</summary>
/// <param name="Choices">What its choices are called here, in their order. Empty when it is a text.</param>
public sealed record SystemField(string Label, NamedSetting<Preferences> Setting, params IReadOnlyList<string> Choices);

/// <summary>What the settings need of the program that shows them.</summary>
public sealed record SettingsHost(ChatApp App, IReadOnlyList<AppAction> Actions)
{
    public Action<SoundEvent, IReadOnlyDictionary<SoundEvent, string>, int> Play { get; init; } = static (_, _, _) => { };

    /// <summary>The menu bar, by which the actions are listed.</summary>
    public IReadOnlyList<(string Title, IReadOnlyList<AppAction?> Actions)> Menus { get; init; } = [];

    /// <summary>What is wrong with a sound file, or null.</summary>
    public Func<string, string?> WhyNotSound { get; init; } = static _ => null;

    /// <summary>What to tell someone who chooses a file for a sound, or null. It has to be of a kind that plays on every system.</summary>
    internal string? WhyNot(string file) => OwnSounds.IsSound(file) ? WhyNotSound(file) : $"Sounds can be {Phrases.Join(OwnSounds.Kinds)} files, which play on every system";

    public IReadOnlyList<SystemSwitch> Switches { get; init; } = [];

    /// <summary>The fonts of the system. They are looked for when somebody wants to choose one, as that can take a while.</summary>
    public Func<IReadOnlyList<string>> Fonts { get; init; } = static () => [];

    /// <summary>Where the system shows that a program is running without a window. Null when it doesn't.</summary>
    public string? Tray { get; init; }

    /// <summary>What asks for the user's attention without a sound, such as "_Flash the taskbar button". Null for nothing.</summary>
    public string? Attention { get; init; }

    /// <summary>What shows how many messages wait, such as "Show how many wait _on the taskbar button". Null for nothing.</summary>
    public string? Waiting { get; init; }

    /// <summary>What the icon is called whose menu has recent buffers, such as "the icon in the Dock". Null for none.</summary>
    public string? IconMenu { get; init; }

    /// <summary>What this system's windows can do besides.</summary>
    public WindowTraits Traits { get; init; }

    /// <summary>The system is already showing everything with more contrast.</summary>
    public bool SystemHighContrast { get; init; }

    /// <summary>The system's own voice, for when no screen reader runs, or null when there is none.</summary>
    public VoiceChoice? Voice { get; init; }

    /// <summary>Finds what can play sounds, by name. Null when only the system decides that.</summary>
    public Func<IReadOnlyList<string>?>? Devices { get; init; }

    /// <summary>Asks for what can play sounds, which can take a while. Null when <see cref="Devices"/> has all of it.</summary>
    public Func<Task<IReadOnlyList<string>?>>? MoreDevices { get; init; }

    /// <summary>What only this system has for speech.</summary>
    public IReadOnlyList<SystemField> SpeechFields { get; init; } = [];

    /// <summary>What only this system has for sounds.</summary>
    public IReadOnlyList<SystemField> SoundFields { get; init; } = [];

    /// <summary>What only this system has for notifications.</summary>
    public IReadOnlyList<SystemField> NotifyFields { get; init; } = [];

    /// <summary>AppleCat gets newer versions of itself. Otherwise the system, or whoever installed it, does.</summary>
    public bool UpdatesItself { get; init; }

    /// <summary>Why emoji stay in color without that setting, or null when they don't.</summary>
    public string? EmojiProblem { get; init; }

    /// <summary>The spelling can be checked.</summary>
    public bool HasSpelling { get; init; }

    /// <summary>Why it isn't checked although it is turned on, such as without a dictionary. Null when it is.</summary>
    public string? SpellingProblem { get; init; }
}

[Flags]
public enum WindowTraits
{
    None = 0,

    /// <summary>The outline around what has the keyboard can be thicker.</summary>
    ThickFocus = 1,

    /// <summary>Buttons and rows of lists can be larger.</summary>
    LargeTargets = 2,

    /// <summary>A frame can show around the window.</summary>
    Frame = 4,

    /// <summary>The window can stay in front of other programs.</summary>
    OnTop = 8,

    /// <summary>It can be drawn without the graphics card.</summary>
    Card = 16,

    /// <summary>The title bar takes colors from a program.</summary>
    TitleBar = 32,

    /// <summary>What is behind a window can be seen through it.</summary>
    SeeThrough = 64,
}

/// <summary>Finds the voices to choose from, and what lets one of them speak with a speed, volume and pitch.</summary>
public sealed record VoiceChoice(Func<IReadOnlyList<string>> Names, Action<string, int, int, int> Try)
{
    public const string Example = "ann: hello, this is how messages sound";

    /// <summary>Asks for the voices when that can take a while.</summary>
    public Func<Task<IReadOnlyList<string>>>? More { get; init; }
}

/// <summary>Everything the user can choose. Nothing changes until it is accepted.</summary>
public sealed class SettingsPages
{
    internal static readonly string[] TypingChoices = ["Off", "Current buffer", "Current buffer and private chats", "All buffers"];

    internal static readonly string[] FormattingChoices = ["Off", "Struck out only", "All"];
    private static readonly string[] TimePlaces = ["None", "Before the message", "After the message"];

    private readonly SettingsHost _host;
    private readonly IDialogs _dialogs;
    private readonly ChatApp _app;
    private readonly Preferences _p;
    private readonly Pages _pages;

    /// <summary>What the preview shows at once.</summary>
    private readonly List<Action<Preferences>> _looks = [];
    private readonly PreviewField _preview;

    /// <summary>On the page of the colors: what they look like, and the same in words.</summary>
    private readonly ThemeField _example;
    private readonly TextField _exampleWords = new("What it _looks like", "") { HasLines = true, IsReadOnly = true, IsShort = true };

    /// <summary>Which sounds are on, and by which profile. The preferences have it after OK.</summary>
    private readonly SoundChoice _choice;
    private readonly Dictionary<SoundEvent, string> _files;
    private readonly ListField _sounds = new("Sound _events");
    private readonly ListField _people = new("_People with a sound of their own") { Empty = "Nobody has a sound yet" };

    /// <summary>Pages that others need. Each is filled when it is first opened, or when one that needs it is.</summary>
    private readonly Form _look;
    private readonly Form _messageList;
    private readonly Form _colors;
    private readonly Form _hearing;

    private ChoiceField? _volume;
    private ChoiceField? _zoom;
    private CheckField? _soundNames;
    private int[] _volumes = [];
    private readonly HistoryLimits _limits;
    private ChoiceField? _keeping;
    private ChoiceField? _closing;
    private int[] _days = [];
    private TextField? _eventDays;
    private TextField? _megabytes;
    private TextField? _logDays;
    private string _theme;
    private readonly List<string> _problems = [];

    /// <summary>Is told which section to put back once the window is accepted, and null when it isn't after all.</summary>
    private readonly Action<string?>? _reset;
    private string? _resetting;

    private SettingsPages(SettingsHost host, IDialogs dialogs, string start, Action<string?>? reset)
    {
        _reset = reset;
        (_host, _dialogs, _app, _p) = (host, dialogs, host.App, host.App.Preferences);
        (_choice, _files, _theme) = (new(_p), new(_p.SoundFiles), _p.SoundTheme);
        _limits = HistoryLimits.Of(_p);
        (_preview, _example) = (new(ChosenLook), new(ChosenLook));
        _pages = new("Settings") { Start = start, Problems = _problems };
        (_look, _messageList, _colors, _hearing) = (Look(), List(), ColorsPage(), Hearing());
        _pages.Add("General", [Program(), Scrolling(), .. _app.MayCheckForUpdates ? [Updates()] : Array.Empty<Form>(), Programs()]);
        _pages.Add("Writing", [Typing(), Pastes(), .. _host.HasSpelling ? [Spelling()] : Array.Empty<Form>()]);
        _pages.Add("Connection", Connecting(), Reconnecting(), Bouncers(), Sending(), Proxy());
        _pages.Add("Appearance", _look, Arrangement(), Effects(), _colors, _messageList, Times(), NickList());
        _pages.Add("Accessibility", [Vision(), _hearing, .. _host.Voice is { } voice ? [Voice(voice)] : Array.Empty<Form>()]);
        _pages.Add("Messages", Filters(), Chats(), Routes(), Reading(), Copies());
        _pages.Add("Channels", Joining(), Places(), Ops());
        _pages.Add("Speech", Speech(), Spoken(), InBackground(), Summaries(), ReadLists());
        _pages.Add("Sounds", SoundsPage(), Floods(), Profiles(), SoundEvents(), SoundsOfPeople(), Themes());
        _pages.Add("Notifications", Notifications(), Quiet());
        _pages.Add("Default messages", Defaults(), Away(), AwayLimits(), Replies());
        _pages.Add("History and logs", History(), Logs());
        _pages.Add("Privacy and security", LinkGuarding(), Spam(), AutoIgnoring(), Encryption(), Private());
        _pages.Add("File transfers", [Files(), UploadPage()]);
        _pages.Add("Keyboard shortcuts", KeysPage(), NumbersPage());
        _pages.Add("Aliases", Aliases());
        foreach (var form in _pages.All.SelectMany(group => group.Tabs))
        {
            form.KeepsOnlyChanges = true;
        }

        foreach (var extension in _app.Extensions.Loaded.Where(e => e.OwnSettings.Count > 0))
        {
            AddPage(extension);
        }

        // Not with its keys in the label, which are the same in every window.
        _pages.Extras.Add(new ButtonAction("Find a setting…", FindAsync));
        if (reset is not null)
        {
            // Every letter of this button is already used on one page or another.
            _pages.Extras.Add(new ButtonAction(KeyStyle.OnMac ? "Reset settings…" : "Reset settings… (Alt+_1)", () => ResetSectionAsync(reset)));
        }

        _pages.Pressed = keys =>
        {
            if (keys != new KeyChord("F", KeyModifiers.Ctrl))
            {
                return false;
            }

            _ = FindAsync();
            return true;
        };
        _pages.MayAccept = MayKeepLessAsync;
    }

    /// <summary>What becomes too old by the new settings is deleted at once, so the user has to know before.</summary>
    private async Task<bool> MayKeepLessAsync()
    {
        // What wasn't opened, or wasn't changed here, stays as it is now.
        static int Read(TextField? field, int before, int now) =>
            field is null || int.Parse(field.Trimmed, NumberStyles.Integer, CultureInfo.CurrentCulture) is var typed && typed == before ? now : typed;

        // A reset puts that section back to keeping everything, whatever the fields still say.
        HistoryLimits Limits() => new(
            _resetting == "history" ? 0 : _keeping is null || _days[_keeping.Value] == _limits.Days ? _p.HistoryDays : _days[_keeping.Value],
            _resetting == "history" ? 0 : Read(_eventDays, _limits.EventDays, _p.EventDays),
            _resetting == "history" ? 0 : Read(_megabytes, _limits.Megabytes, _p.HistoryMegabytes),
            _resetting == "logs" ? 0 : Read(_logDays, _limits.LogDays, _p.LogDays));

        var limits = Limits();
        bool StillWanted() => !_pages.IsClosed && _pages.Check() is null && Limits() == limits;

        bool Stay()
        {
            _resetting = null;
            _reset?.Invoke(null);
            return false;
        }

        var change = await _app.WouldForgetAsync(limits);
        if (!StillWanted())
        {
            return Stay();
        }

        if (change.Question is { } question && (!await _dialogs.AgreesAsync(question + " Go on?", isRisky: true, yes: "Delete") || !StillWanted()))
        {
            return Stay();
        }

        if ((change.Problem ?? await _app.KeepLessAsync(change)) is { } problem)
        {
            await _dialogs.TellAsync(problem);
            return Stay();
        }

        return true;
    }

    private async Task FindAsync()
    {
        if (await FoundField.AskAsync(_dialogs, _pages) is { } found)
        {
            _pages.GoTo(found.Field);
        }
    }

    /// <summary>What a section is called here, and what it is about.</summary>
    internal static string NameOf(string section)
    {
        var name = section.Replace('_', ' ');
        return char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..] + (SettingSections.AboutOf(section) is { Length: > 0 } about ? $": {about}" : "");
    }

    /// <summary>Has the user choose a section to put back. The window is closed for it, as its fields have what was there before.</summary>
    private async Task ResetSectionAsync(Action<string?> reset)
    {
        var changed = SettingSections.Changed(_app);
        if (changed.Count == 0)
        {
            await _dialogs.TellAsync("All settings are as AppleCat came.");
        }
        else if (await _dialogs.PickAsync("Reset settings", "_Sections with changes", [.. changed.Select(NameOf)]) is { } picked
            && await _dialogs.AgreesAsync($"Put back everything in \"{NameOf(changed[picked])}\"? What you changed in other sections is saved.", isRisky: true, yes: "Reset"))
        {
            if (_pages.Check() is null)
            {
                _resetting = changed[picked];
                reset(_resetting);
            }

            _pages.Agree();
        }
    }

    /// <param name="start">The category to open at.</param>
    /// <param name="reset">Is told which section to put back, once the window has been accepted for it, and null when it stays open after all.</param>
    public static Pages Make(SettingsHost host, IDialogs dialogs, string start = "", Action<string?>? reset = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(dialogs);
        return new SettingsPages(host, dialogs, start, reset)._pages;
    }

    // ---- Those of scripts and plugins, which look like all the others.

    private void AddPage(Extension extension) => _pages.Add(extension.Title, [.. extension.OwnSettings.GroupBy(s => s.Tab).Select(tab => new Form(tab.Key.Length > 0 ? tab.Key : "Settings", f =>
    {
        var letters = LettersFor(tab);
        foreach (var setting in tab)
        {
            AddSetting(f, extension.App, setting, letters, extension.Read(setting), t => extension.WhyNot(setting, t), v => extension.Change(setting, v), extension.VariableSpace);
        }

        AddVariables(f, _dialogs, extension, tab);
        if (extension.Keys.Where(k => tab.Contains(k.Setting)).ToList() is { Count: > 0 } keys)
        {
            // What it asks for is kept at once, whatever happens to the rest of the window.
            f.Buttons([.. keys.Select(k => new ButtonAction(Field.Escape($"Sign in to {k.About.Service}…"), () => k.SignInAsync()))]);
        }
    }))]);

    /// <summary>Its own variables are what its texts are about. Those of AppleCat work too, and are listed when it has none.</summary>
    internal static void AddVariables(Form f, IDialogs dialogs, Extension extension, IEnumerable<ExtensionSetting> settings)
    {
        if (settings.Any(s => s.HasVariables))
        {
            f.Variables(dialogs, extension.Variables is { Count: > 0 } own ? own : extension.App.AllVariables, hasPlace: true);
        }
    }

    /// <summary>The access letters that are taken before any of the settings has one: that of the button with the variables.</summary>
    internal static HashSet<char> LettersFor(IEnumerable<ExtensionSetting> settings) => settings.Any(s => s.HasVariables) ? ['V'] : [];

    /// <summary>The field of one setting, for the page of its extension, for those of a conversation, or in a question.</summary>
    /// <param name="letters">The access letters that others on the page have.</param>
    /// <param name="space">Where the extension's own variables are, which its texts have by their short names.</param>
    internal static void AddSetting(Form f, ChatApp app, ExtensionSetting setting, HashSet<char> letters, string value, Func<string, string?> whyNot, Action<string> change,
        string? space = null)
    {
        var presets = setting.Presets.IsEmpty ? null : f.Choice(Parts.WithLetter(setting.Label + ": preset", letters), [.. setting.Presets.Select(p => p.Name), "Custom"], 0);
        var label = Parts.WithLetter(setting.Label, letters);

        // One that wasn't touched here stays as it is, also when a command changed it meanwhile.
        void Keep(string now)
        {
            if (now != value)
            {
                change(now);
            }
        }

        switch (setting.Kind)
        {
            case ExtensionSettingKind.Switch:
                f.Check(label, value == "on", v => Keep(v ? "on" : "off"));
                break;
            case ExtensionSettingKind.Choice:
                var names = setting.ChoiceLabels.Length == setting.Choices.Length ? setting.ChoiceLabels : setting.Choices;
                f.NamedChoice(label, names, setting.Choices, setting.Choices.IndexOf(value), value, Keep);
                break;
            case ExtensionSettingKind.Secret:
                var secret = f.Secret(label, value);
                f.Keep(() => Keep(secret.Value));
                break;
            default:
                var text = f.Add(new TextField(label, value) { HasLines = setting.Kind == ExtensionSettingKind.Lines, WhyNot = whyNot });
                f.Keep(() => Keep(text.Trimmed));
                if (setting.HasVariables)
                {
                    AddExample(f, app, text, space);
                }

                if (presets is not null)
                {
                    LinkPresets(presets, setting, text);
                }

                break;
        }
    }

    /// <summary>
    /// Choosing a preset puts its text in the field, and the choice follows what is typed there. Custom
    /// brings back the user's own text, so that looking through the presets doesn't lose it.
    /// </summary>
    private static void LinkPresets(ChoiceField presets, ExtensionSetting setting, TextField text)
    {
        int Now() => setting.Presets.Select(p => p.Value).ToList().IndexOf(text.Trimmed) is >= 0 and var at ? at : setting.Presets.Length;
        presets.Value = Now();
        var own = presets.Value == setting.Presets.Length ? text.Value : null;
        presets.Changed += () =>
        {
            if (presets.Value != Now() && (presets.Value < setting.Presets.Length ? setting.Presets[presets.Value].Value : own) is { } chosen)
            {
                text.Value = chosen;
            }
        };
        text.Changed += () =>
        {
            var now = Now();
            if (now == setting.Presets.Length)
            {
                own = text.Value;
            }

            presets.Value = now;
        };
    }

    /// <summary>Shows what a text with variables comes to in the conversation that is open.</summary>
    private static void AddExample(Form f, ChatApp app, TextField text, string? space)
    {
        var example = f.Add(new TextField("Example", "") { IsReadOnly = true });
        void Fill()
        {
            if ((app.Current ?? app.Networks.FirstOrDefault()?.Server) is { } here)
            {
                var (composed, isAction) = Variables.Compose(text.Value, here.Network, here, space);
                example.Value = isAction ? $"{here.Network.Nick} {composed}" : composed;
            }
        }

        // Not at each letter, because some variables take a moment to find out.
        var pause = new Pause(TimeSpan.FromMilliseconds(400));
        text.Changed += () => pause.Start(Fill);
        Fill();
    }

    // ---- What the preview shows.

    /// <summary>What was chosen up to now about how things look. It isn't in use before OK.</summary>
    private Preferences ChosenLook()
    {
        var preferences = new Settings { Preferences = _p }.Copy().Preferences;
        _looks.ForEach(l => l(preferences));
        return preferences;
    }

    private void ShowLook()
    {
        _preview.Refresh();
        _example.Refresh();
        if (_colors.IsMade)
        {
            _exampleWords.Value = ColorThemeExample.Words(ChosenLook(), _app.IsSystemDark);
        }
    }

    private void Keep(Form f, Action<Preferences> look)
    {
        _looks.Add(look);
        f.Keep(() => look(_p));
    }

    private ChoiceField Pick(Form f, string label, IReadOnlyList<string> choices, int value, Action<Preferences, int> keep)
    {
        var field = f.Choice(label, choices, value);
        Keep(f, p =>
        {
            if (field.Value != value)
            {
                keep(p, field.Value);
            }
        });
        field.Changed += ShowLook;
        return field;
    }

    private CheckField Tick(Form f, string label, bool value, Action<Preferences, bool> keep)
    {
        var field = f.Check(label, value);
        Keep(f, p =>
        {
            if (field.Value != value)
            {
                keep(p, field.Value);
            }
        });
        field.Changed += ShowLook;
        return field;
    }

    /// <summary>One that was set with a command and lies between these stays, unless another is chosen.</summary>
    private ChoiceField Percent(Form f, string label, int[] choices, int value, Action<Preferences, int> keep)
    {
        choices = WithValue(choices, value);
        var at = Array.IndexOf(choices, value);
        return Pick(f, label, [.. choices.Select(Percentage)], at, (p, v) => keep(p, choices[v]));
    }

    private static int[] WithValue(int[] choices, int value) => choices.Contains(value) ? choices
        : choices[0] < choices[^1] ? [.. choices.Append(value).Order()] : [.. choices.Append(value).OrderDescending()];

    private static string Percentage(int value) => (value / 100.0).ToString("P0", CultureInfo.CurrentCulture);

    /// <summary>A number to pick. One that was set with a command and isn't in the list is put in it.</summary>
    private static ChoiceField Amount(Form f, string label, int[] values, Func<int, string> name, int value, Action<int> keep, out int[] all)
    {
        int[] listed = values.Contains(value) ? values : [.. values.Append(value).Order()];
        all = listed;
        return f.Choice(label, [.. listed.Select(name)], Array.IndexOf(listed, value), v => keep(listed[v]));
    }

    /// <summary>Keep any entries that were added or changed by a command while these settings were open.</summary>
    private static bool ApplyChanges<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> before, IReadOnlyDictionary<TKey, TValue> edited,
        Dictionary<TKey, TValue> current, Func<TValue, TValue, bool>? same = null)
        where TKey : notnull
    {
        var changed = false;
        foreach (var name in before.Keys)
        {
            if (!edited.ContainsKey(name))
            {
                changed |= current.Remove(name);
            }
        }

        same ??= EqualityComparer<TValue>.Default.Equals;
        foreach (var (name, value) in edited)
        {
            if (!before.TryGetValue(name, out var was) || !same(was, value))
            {
                current[name] = value;
                changed = true;
            }
        }

        return changed;
    }

    // ---- General.

    private Form Program() => new("Program", f =>
    {
        if (_host.Tray is { } tray)
        {
            f.Check($"_Keep running in the {tray} when closed", _p.KeepsRunning, v => _p.KeepsRunning = v);
        }

        f.Check("Show _what's new after an update", _p.ShowsWhatIsNew, v => _p.ShowsWhatIsNew = v);
        f.Text("Your _usual nick, for new networks", _p.UsualNick, v => _p.UsualNick = v, static t => t.Any(char.IsWhiteSpace) ? "Type one word, without spaces" : null).Purpose = TextPurpose.UserName;
        f.Text("Al_ternate nicks, for networks without their own", _p.AlternateNicks, v => _p.AlternateNicks = string.Join(' ', v.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)));
        f.Check("_Ask before quitting while connected", _p.AsksBeforeExit, v => _p.AsksBeforeExit = v);
        f.Check("Keep the co_mputer awake while connected", _p.KeepsAwake, v => _p.KeepsAwake = v);
        System(f, _host, _problems, () => _pages.IsClosed);
    });

    // ---- Connection.

    private Form Connecting() => new("Connecting", f =>
    {
        f.Note("These are for all networks. A network can have its own, under Connection in its settings.");
        f.Check("_Connect when AppleCat starts, to the networks that are set to", _p.ConnectsAtStart, v => _p.ConnectsAtStart = v);
        f.Choice("_IP version", Parts.AddressKinds, (int)_p.AddressKind, v => _p.AddressKind = (AddressKind)v);
        f.Check("_Go over to IPv4 when a connection over IPv6 broke, until AppleCat is closed", _p.FallsBackToIPv4, v => _p.FallsBackToIPv4 = v);
        f.Note("Some routers make a computer lose its IPv6 address every few minutes, and the connection with it. AppleCat then connects over IPv4 where the server has that.");
        f.Text("_Local address to connect from (blank for any)", _p.LocalAddress, v => _p.LocalAddress = v,
            static t => t.Trim().Length > 0 && !IPAddress.TryParse(t.Trim(), out _) ? "Type one of this computer's IP addresses, or nothing for any" : null);
        f.Number("_Seconds that a server has to take the connection", _p.ConnectTimeout, 5, 300, v => _p.ConnectTimeout = v);
    });

    private Form Bouncers() => new("Bouncers", f =>
    {
        f.Check("_Show bouncers themselves in the buffer list, also when all is well", _p.ShowsBouncers, v => _p.ShowsBouncers = v);
        f.Note($"Otherwise soju or ZNC itself is only in the list while you are at it, or while it can't connect. {KeyStyle.In("Ctrl+Shift+B")} opens its window from anywhere.");
        f.Check("_Add networks that were added to my bouncer elsewhere, without asking", _p.AddsBouncerNetworks, v => _p.AddsBouncerNetworks = v);
    });

    private Form Reconnecting() => new("Reconnecting", f =>
    {
        f.Number("_Seconds before connecting again (each try after waits twice as long)", _p.ReconnectSeconds, 5, 600, v => _p.ReconnectSeconds = v);
        f.Number("_Most seconds between two tries", _p.LongestReconnectSeconds, 5, 3600, v => _p.LongestReconnectSeconds = v);
        f.Number("_Give up after this many tries that failed (0 to go on for ever)", _p.ReconnectTries, 0, 1000, v => _p.ReconnectTries = v);
        f.Choice("_Channels to join again", Parts.RejoinKinds, (int)_p.Rejoins, v => _p.Rejoins = (RejoinKind)v);
        f.Number("Seconds _between two checks that the server is still there", _p.PingSeconds, 10, 600, v => _p.PingSeconds = v);
        f.Number("Seconds that the server has to _answer such a check", _p.PingTimeout, 5, 600, v => _p.PingTimeout = v);
    });

    private Form Proxy() => new("Proxy", f =>
    {
        f.Note("For all networks that have none of their own, and for what AppleCat gets from the web.");
        var uses = f.Check("_Use a proxy", _p.UsesProxy, v => _p.UsesProxy = v);
        var before = _app.Secrets.Find(Secrets.UsualProxy) ?? "";
        var password = new TextField("Proxy pa_ssword", before) { IsSecret = true };
        Field[] fields =
        [
            f.Choice("Proxy _type", ["SOCKS5", "HTTP"], (int)_p.ProxyKind, v => _p.ProxyKind = (ProxyKind)v),
            f.Text("Proxy a_ddress", _p.ProxyHost, v => _p.ProxyHost = v, t => uses.Value && (t.Trim().Length == 0 || t.Trim().Any(char.IsWhiteSpace)) ? "Type the proxy's address" : null),
            f.Number("Proxy po_rt", _p.ProxyPort, 1, 65535, v => _p.ProxyPort = v),
            f.Text("Proxy user_name", _p.ProxyUser, v => _p.ProxyUser = v),
            f.Add(password),
        ];
        f.Keep(() =>
        {
            if (password.Value != before)
            {
                _app.KeepProxyPassword(password.Value);
            }
        });
        void Show() => Array.ForEach(fields, field => field.IsShown = uses.Value);
        uses.Changed += Show;
        Show();
    });

    private static readonly string[] _often = ["Never", "When AppleCat starts", "Every day", "Every week"];

    private Form Updates() => new("Updates", f =>
    {
        if (_host.UpdatesItself)
        {
            f.Choice("Check for AppleCat _updates", _often, (int)_p.UpdateCheck, v => _p.UpdateCheck = (UpdateCheck)v);
            f.Choice("Update AppleCat _to", ["Stable releases", "Development builds, which may have bugs"], _p.TakesDevBuilds ? 1 : 0, v => _p.TakesDevBuilds = v == 1);
        }

        f.Choice("Check for script and _plugin updates", _often, (int)_p.ExtensionCheck, v => _p.ExtensionCheck = (UpdateCheck)v);
        if (_host.UpdatesItself)
        {
            f.Check("_Open the update window when there is a new AppleCat", _p.OpensUpdates, v => _p.OpensUpdates = v);
        }

        f.Note("Nothing is downloaded or installed before you say so. "
            + (_host.UpdatesItself ? "Check for updates in the Help menu looks at any time." : "AppleCat itself is updated the way you installed it."));
    });

    private Form Programs() => new("Running programs", f =>
    {
        f.Folder(_dialogs, "_Folder to run them in (blank for your own)", _p.ExecFolder, v => _p.ExecFolder = v);
        f.Choice("_Say that a program ended", ["Always", "Only when its code isn't 0", "Never"], (int)_p.ExecEnding, v => _p.ExecEnding = (ExecEnding)v);
        f.Number("_Lines to show of one program at most (0 for all)", _p.ExecShown, 0, 100_000, v => _p.ExecShown = v);
        f.Number("Lines to s_end of one program at most (0 for all)", _p.ExecSent, 0, 100_000, v => _p.ExecSent = v);
        f.Note("Type /exec and a command in the message box to run it, such as /exec uptime. It runs without a question.");
    });

    /// <summary>What the system remembers. It is only touched when it was changed.</summary>
    private static void System(Form f, SettingsHost host, List<string> problems, Func<bool> closed)
    {
        foreach (var one in host.Switches)
        {
            var value = one.Read();
            var field = f.Check(one.Label, value);
            f.Keep(() =>
            {
                if (field.Value != value && one.Write(field.Value) is { } problem)
                {
                    problems.Add(problem);
                }
            });
            if (one.Looking is { } asking)
            {
                field.IsEnabled = false;
                _ = FillAsync(asking);
            }

            async Task FillAsync(Task<bool?> pending)
            {
                var answer = await pending;
                if (!closed())
                {
                    if (answer.HasValue && field.Value == value)
                    {
                        field.Value = value = answer.Value;
                    }

                    field.IsEnabled = true;
                }
            }
        }
    }

    private Form Typing() => new("Typing", f =>
    {
        var enter = KeyStyle.In("Enter");
        f.Choice("Send _messages with", [enter, $"{KeyStyle.In("Ctrl+Enter")}, and {enter} starts a new line"], _p.SendsOnEnter ? 0 : 1, v => _p.SendsOnEnter = v == 0);
        f.Text("Commands begin with (the / al_ways works)", _p.CommandMarks, v => _p.CommandMarks = v.Length == 0 ? "/" : v, static t => Options.Find(Options.Program, "cmdchars")[0].Write(new Preferences(), t));
        f.Check("_Tab completion", _p.TabCompletes, v => _p.TabCompletes = v);
        f.Text("After a completed _nick, such as : or ,", _p.NickSuffix, v => _p.NickSuffix = v, static t => t.Length > 5 ? "Type up to 5 characters" : null);
        f.Check("S_uggestions as you type (commands, @nicks, #channels and :emoji)", _p.ShowsSuggestions, v => _p.ShowsSuggestions = v);
        f.Check("Say and show which ke_ys choose a suggestion", _p.TellsSuggestionKeys, v => _p.TellsSuggestionKeys = v);
        f.Check($"{enter} uses the _first suggestion", _p.EnterTakesSuggestion, v => _p.EnterTakesSuggestion = v);
        f.Check("/help and a name op_ens a window", _p.HelpOpensWindow, v => _p.HelpOpensWindow = v);
        f.Check("Turn names such as :_heart: into emoji", _p.WritesEmoji, v => _p.WritesEmoji = v);
        f.Choice("Emoji s_kin tone", [.. Enum.GetValues<SkinTone>().Select(t => t == SkinTone.None ? "None" : $"{SkinTones.NameOf(t)} {SkinTones.Apply("\U0001F44B", t)}")], (int)_p.SkinTone, v => _p.SkinTone = (SkinTone)v);
        f.Check("Start _replies with the nick they are for", _p.NamesInReplies, v => _p.NamesInReplies = v);
        f.Check("_Quote the message in replies (for older clients)", _p.QuotesReplies, v => _p.QuotesReplies = v);
        f.Check("_Separate input history for each buffer", _p.KeepsSentApart, v => _p.KeepsSentApart = v);
        f.Check("Show how formatted text looks, abo_ve the message box", _p.ShowsFormatPreview, v => _p.ShowsFormatPreview = v);
        f.Check("Show buttons for formattin_g, color and emoji", _p.ShowsFormatBar, v => _p.ShowsFormatBar = v);
        f.Check("Sh_ow who is typing", _p.ShowsTyping, v => _p.ShowsTyping = v);
        Amount(f, "How many _people who are typing are named", [1, 2, 3, 4, 5, 10, 0], static n => n == 0 ? "Everyone" : $"Up to {n}, and with more only their number", _p.MostTypingNames, v => _p.MostTypingNames = v, out _);
        f.Check("Ask about _Caps Lock after a message in capitals", _p.ChecksCapsLock, v => _p.ChecksCapsLock = v);
    });

    private Form Pastes() => new("Long pastes", f =>
    {
        f.Number("A text is _long from this many messages on (0 for never)", _p.PasteAsksFrom, 0, 1000, v => _p.PasteAsksFrom = v);
        f.Choice("_What to do with a long text", ["Ask", "Upload it to the server or your upload site", "Join it into one line", "Send it as it is", "Put it on the paste site"], (int)_p.LongPaste, v => _p.LongPaste = (LongPaste)v);
        string[] sites = [.. PasteSite.Known, "Another that runs PrivateBin", "Another", "None"];
        var (privateBin, another, none) = (sites.Length - 3, sites.Length - 2, sites.Length - 1);
        var at = _p.PasteSite is "" or PasteSite.None ? none : Array.FindIndex(sites, s => s.Equals(_p.PasteSite, StringComparison.OrdinalIgnoreCase)) is >= 0 and var known ? known
            : PasteSite.OwnPrivateBin(_p.PasteSite) is not null ? privateBin : another;
        var site = f.Choice("_Paste site", sites, at);
        bool IsOwn() => site.Value == privateBin || site.Value == another;
        string Typed(string address) => site.Value == privateBin ? $"{PasteSite.PrivateBinWord} {address.Trim()}" : address.Trim();
        var own = f.Text("_Address of another site, which starts with https://", PasteSite.OwnPrivateBin(_p.PasteSite) ?? (at == another ? _p.PasteSite : ""), null,
            t => !IsOwn() ? null : t.Trim().Length == 0 ? "Type an address that starts with https://" : PasteSite.WhyNot(Typed(t)));
        own.Purpose = TextPurpose.Url;
        f.KeepChanged(() => IsOwn() ? Typed(own.Value) : site.Value == none ? PasteSite.None : sites[site.Value], v => _p.PasteSite = v);
        var field = f.Text("What that site calls the text in its _form (blank when it takes the text as it is)", _p.PasteField, v => _p.PasteField = v);
        var before = _app.Secrets.Find(Secrets.PasteKey) ?? "";
        var key = f.Secret($"Your API _key from {PasteSite.WithKey}", before);
        f.Keep(() =>
        {
            if (key.Value.Trim() != before)
            {
                _app.Secrets.Keep(Secrets.PasteKey, key.Value.Trim());
            }
        });
        void Show()
        {
            own.IsShown = IsOwn();
            field.IsShown = site.Value == another;
            key.IsShown = PasteSite.NeedsKey(sites[site.Value]);
        }

        site.Changed += Show;
        Show();
        f.Number("Have the site _delete it after this many days", _p.PasteDays, 1, 365, v => _p.PasteDays = v);
        f.Text("_End of a message that goes on in the next one, such as ...", _p.SplitLineEnd, v => _p.SplitLineEnd = v, Options.WhyNotMark);
        f.Text("Sta_rt of that next one", _p.SplitLineStart, v => _p.SplitLineStart = v, Options.WhyNotMark);
        f.Check("Ask before a pasted _command runs", _p.AsksAboutPastedCommands, v => _p.AsksAboutPastedCommands = v);
        f.Note("Anyone who has the link can read what is on a paste site. The site sees your address, or that of your proxy. Sites that run PrivateBin get the text encrypted, and the key is only in the link. Sites that have only certain times take the next longer one, and paste.rs decides itself.");
    });

    private Form Sending() => new("Sending speed", f =>
    {
        f.Number("_Milliseconds between lines when many are sent (0 for no wait)", _p.SendDelay, 0, 60_000, v => _p.SendDelay = v);
        f.Number("_Lines that go out before that wait begins", _p.SendAtOnce, 1, 50, v => _p.SendAtOnce = v);
        f.Note("Servers disconnect who sends too fast. A bouncer paces lines itself, so nothing waits here with one. A network can have its own numbers in its settings.");
    });

    /// <summary>How the messages move, by keys and with the mouse.</summary>
    private Form Scrolling() => new("Scrolling and mouse", f =>
    {
        f.Check("_Page up and Page down in the message box scroll the messages", _p.PagesFromBox, v => _p.PagesFromBox = v);
        f.Check("They go _half a page, so that some lines stay in sight", _p.ScrollsHalfPages, v => _p.ScrollsHalfPages = v);
        f.Number("Show Jump to _latest from so many newer messages (0 for never)", _p.JumpsToLatestAfter, 0, 10000, v => _p.JumpsToLatestAfter = v);
        f.Check("Show _Jump to first unread while that message is out of sight", _p.JumpsToUnread, v => _p.JumpsToUnread = v);
        f.Check(KeyStyle.In("Ctrl with the mouse _wheel changes the zoom"), _p.ZoomsWithWheel, v => _p.ZoomsWithWheel = v);
        f.Choice($"A _double click or {KeyStyle.In("Enter")} on a nick", ["Opens a private chat", "Looks them up (WHOIS)", "Writes the nick in the message box"], (int)_p.NickClick, v => _p.NickClick = (NickAction)v);
        f.Choice("The _middle button on a buffer", ["Does nothing", "Closes it", "Opens it in a window of its own, or puts it back"], (int)_p.MiddleClick, v => _p.MiddleClick = (MiddleClick)v);
    });

    private Form Spelling() => new("Spelling", f =>
    {
        f.Check("_Check spelling", _p.ChecksSpelling, v => _p.ChecksSpelling = v);
        if (_host.SpellingProblem is { } problem)
        {
            f.Note(Field.Escape(problem));
        }

        f.Text("_Language, such as en-US (blank for the system's language)", _p.SpellingLanguage, v => _p.SpellingLanguage = v);
        f.Lines("_Dictionary, one word per line", _p.SpellingWords, v => _p.SpellingWords = v);
    });

    // ---- Appearance.

    private Form Look() => new("Window", f =>
    {
        _zoom = Amount(f, "_Zoom", [80, 90, 100, 110, 125, 150, 175, 200, 250, 300, 400], Percentage, (int)Math.Round(_p.TextScale * 100), v => _p.TextScale = v / 100d, out _);
        Percent(f, "Text size of _messages", _partSizes, _p.MessageSize, (p, v) => p.MessageSize = v);
        Percent(f, "Text size of the message _box", _partSizes, _p.BoxSize, (p, v) => p.BoxSize = v);
        Percent(f, "Text size of the buffer l_ist", _partSizes, _p.TreeSize, (p, v) => p.TreeSize = v);
        AddDensity(f);
        var fonts = FontsWith(_p.WindowFont);
        Pick(f, "Window _font", fonts, Math.Max(0, Array.FindIndex(fonts, 1, n => n.Equals(_p.WindowFont, StringComparison.OrdinalIgnoreCase))), (p, v) => p.WindowFont = v <= 0 ? "" : fonts[v]);
        f.Note("For lists, dialogs, the message box and the status bar. Messages have a font of their own, on the tab Message list.");
        if (Has(WindowTraits.TitleBar))
        {
            f.Check("Title bar in the colors of the th_eme", _p.ColorsTitleBar, v => _p.ColorsTitleBar = v);
        }

        f.Number("Lag in the _status bar only above, in hundredths of a second (0 for always)", _p.LeastLag, 0, 6000, v => _p.LeastLag = v);
        if (Has(WindowTraits.OnTop))
        {
            f.Check("_Always on top of other programs", _p.StaysOnTop, v => _p.StaysOnTop = v);
        }

        if (Has(WindowTraits.Card))
        {
            f.Check("Draw with the _graphics card (from the next start)", _p.UsesGraphicsCard, v => _p.UsesGraphicsCard = v);
            f.Note("Turn it off when the window flickers or stays black.");
        }

        f.Check("Show pictures of _networks (the sites they are on see your IP address)", _p.ShowsNetworkIcons, v => _p.ShowsNetworkIcons = v);
    });

    private static readonly string[] _sides = ["Left of the messages", "Right of the messages"];

    /// <summary>What there is in the window, where it is, and how much room it takes.</summary>
    private Form Arrangement() => new("Arrangement", f =>
    {
        f.Check("Sho_w topic bar", _p.ShowsTopic, v => _p.ShowsTopic = v);
        f.Number("Lines of the _topic (all of it shows while you are in it)", _p.TopicLines, 1, 10, v => _p.TopicLines = v);
        f.Check("Show stat_us bar", _p.ShowsStatusBar, v => _p.ShowsStatusBar = v);
        f.Choice("Buffer t_abs", ["None", "Above the messages", "Below the messages"], (int)_p.ConversationTabs, v => _p.ConversationTabs = (TabPlace)v);
        f.Check("Show buffe_r list", _p.ShowsConversations, v => _p.ShowsConversations = v);
        f.Choice("Buffer _list is", _sides, (int)_p.TreeSide, v => _p.TreeSide = (Side)v);
        f.Number("W_idth of the buffer list", _p.TreeWidth, 80, 1000, v => _p.TreeWidth = v);
        f.Choice("_Buffers in the list", ["All", "Only unread, open and pinned ones"], (int)_p.TreeFilter, v => _p.TreeFilter = (TreeFilter)v);
        f.Choice("_Nick list is", _sides, (int)_p.NickListSide, v => _p.NickListSide = (Side)v);
        f.Number("Width _of the nick list", _p.NickListWidth, 60, 1000, v => _p.NickListWidth = v);
        f.Check("_Hide lists while the window is too narrow for them", _p.HidesListsWhenNarrow, v => _p.HidesListsWhenNarrow = v);
        f.Number("Lines of the message bo_x while it is empty", _p.BoxLinesAtLeast, 1, 30, v => _p.BoxLinesAtLeast = v);
        f.Number("Lines that it _grows to", _p.BoxLines, 1, 30, v => _p.BoxLines = v);
        f.Check("Button with _your nick beside the message box, for the mouse", _p.ShowsNickButton, v => _p.ShowsNickButton = v);
        if (_host.IconMenu is { } icon)
        {
            f.Number($"Re_cent buffers in the menu of {icon} (0 for none)", _p.IconMenuBuffers, 0, 20, v => _p.IconMenuBuffers = v);
        }

        f.Check("_Dialogs keep the size you give them", _p.KeepsDialogSizes, v => _p.KeepsDialogSizes = v);
    });

    // ---- Accessibility.

    private bool Has(WindowTraits trait) => (_host.Traits & trait) != 0;

    private Form Vision() => new("Vision", f =>
    {
        // The same setting as under Appearance, where others look for it. One follows the other.
        _look.Make();
        var zoom = f.Choice("_Zoom", _zoom!.Choices, _zoom.Value);
        zoom.Changed += () => _zoom.Value = zoom.Value;
        _zoom.Changed += () => zoom.Value = _zoom.Value;
        Tick(f, "_High contrast", _p.HasHighContrast, (p, v) => p.HasHighContrast = v);
        if (_host.SystemHighContrast)
        {
            f.Note("The desktop has turned on high contrast for all programs.");
        }

        Tick(f, "Same _contrast for times and details as for messages", _p.HasFullContrast, (p, v) => p.HasFullContrast = v);
        Tick(f, "_Bold text for all messages", _p.HasBoldText, (p, v) => p.HasBoldText = v);
        Tick(f, "Sha_pes before nicks", _p.ShowsNickShapes, (p, v) => p.ShowsNickShapes = v);
        if (Has(WindowTraits.ThickFocus))
        {
            f.Check("Thic_k focus outline", _p.HasThickFocus, v => _p.HasThickFocus = v);
        }

        if (Has(WindowTraits.LargeTargets))
        {
            f.Check("_Larger buttons and list rows", _p.HasLargeTargets, v => _p.HasLargeTargets = v);
        }

    });

    private Form Hearing() => new("Hearing", f =>
    {
        _soundNames = f.Check("Sho_w sound names in the status bar", _p.ShowsSounds, v => _p.ShowsSounds = v);
        if (Has(WindowTraits.Frame))
        {
            f.Check("Show a _frame around the window for mentions and private messages", _p.FlashesWindow, v => _p.FlashesWindow = v);
        }

    });

    private Form Voice(VoiceChoice voice) => new("Fallback voice", f =>
    {
        f.Check("_Use the fallback voice when no screen reader is running", _p.UsesWindowsVoice, v => _p.UsesWindowsVoice = v);

        // One that isn't here stays as it is: the settings can come from another computer.
        string[] names = ["Default", .. voice.Names().Append(_p.Voice).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
        string Named(int at) => at <= 0 ? "" : names[at];
        var which = f.Choice("_Voice", names, Math.Max(0, Array.FindIndex(names, 1, n => n.Equals(_p.Voice, StringComparison.OrdinalIgnoreCase))));
        f.KeepChanged(() => Named(which.Value), v => _p.Voice = v);
        if (voice.More is { } more)
        {
            _ = FillAsync(more());
        }

        async Task FillAsync(Task<IReadOnlyList<string>> pending)
        {
            var found = await pending;
            if (!_pages.IsClosed && found.Count > 0)
            {
                var picked = Named(which.Value);
                names = ["Default", .. found.Append(_p.Voice).Append(picked).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
                which.Fill(names, Math.Max(0, Array.FindIndex(names, 1, n => n.Equals(picked, StringComparison.OrdinalIgnoreCase))));
            }
        }

        int[] steps = [0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100];
        var speed = Amount(f, "_Speed", steps, Percentage, _p.VoiceSpeed, v => _p.VoiceSpeed = v, out var speeds);
        var volume = Amount(f, "V_olume", steps, Percentage, _p.VoiceVolume, v => _p.VoiceVolume = v, out var volumes);
        var pitch = Amount(f, "_Pitch", steps, Percentage, _p.VoicePitch, v => _p.VoicePitch = v, out var pitches);
        f.Buttons(new ButtonAction("_Try the voice", () => voice.Try(Named(which.Value), speeds[speed.Value], volumes[volume.Value], pitches[pitch.Value])));
    });

    /// <summary>The fonts there are, after the usual one. One that is set stays, also when it isn't here.</summary>
    private string[] FontsWith(string now) =>
        ["Default", .. _host.Fonts().Concat(OwnFonts.All).Append(now).Where(n => n.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>What only some people want, and what can make text harder to read.</summary>
    private Form Effects() => new("Effects", f =>
    {
        f.Background(_dialogs, "Back_ground picture behind the messages (a file, blank for none)", _p.BackgroundPicture, v => _p.BackgroundPicture = v, "_Browse…");
        Percent(f, "_Strength of the picture", _strengths, _p.BackgroundStrength, (p, v) => p.BackgroundStrength = v);
        f.Note("A picture makes messages harder to read. It is made as faint as text needs, so a strong one can look the same as a weaker one.");
        if (Has(WindowTraits.SeeThrough))
        {
            Percent(f, "Window opacit_y", _opacities, _p.WindowOpacity, (p, v) => p.WindowOpacity = v);
            f.Note("Less than 100% shows what is behind the window, and makes all text harder to read. Dialogs stay solid. With high contrast, there is neither this nor a picture.");
        }
        else
        {
            f.Note("With high contrast, there is no picture.");
        }

        Pick(f, "Mo_ving pictures", ["Never", "While pointed at or selected", "Always, for a few seconds"], (int)_p.Animations, (p, v) => p.Animations = (Motion)v);
        f.Note("For GIF files in messages, pictures of people and the picture window. Movement can distract or make people dizzy. When the system is set to reduce motion, nothing moves.");
    });

    private Form List() => new("Message list", f =>
    {
        f.Add(_preview);
        var layout = Pick(f, "_Layout", ["Nick and message in one line", "Nicks in a column", "Nick above the messages", "Custom"], (int)_p.Layout, (p, v) => p.Layout = (MessageLayout)v);
        var original = _p.ListFormats;
        var formats = original;
        Keep(f, p =>
        {
            if (formats != original)
            {
                p.ListFormats = formats.Copy();
            }
        });
        f.Formats(_dialogs, "Custom layo_ut…", SpeechFormats.List, () => formats, v =>
        {
            formats = v;
            ShowLook();
        });
        var custom = f.Fields[^1];
        var nicks = Pick(f, "Nick st_yle", ["Colon, ann: hello", "Angle brackets, <ann> hello", "Square brackets, [ann] hello", "None, ann hello"], (int)_p.NickMarks, (p, v) => p.NickMarks = (NickMarks)v);
        int[] widths = [80, 100, 130, 160, 200, 250, 300, 400];
        widths = widths.Contains(_p.NickColumnWidth) ? widths : [.. widths.Append(_p.NickColumnWidth).Order()];
        var width = Pick(f, "Nick column _width", [.. widths.Select(w => w.ToString(CultureInfo.CurrentCulture))], Array.IndexOf(widths, _p.NickColumnWidth), (p, v) => p.NickColumnWidth = widths[v]);
        void ShowLayout()
        {
            var chosen = (MessageLayout)layout.Value;
            custom.IsShown = chosen == MessageLayout.Custom;
            nicks.IsShown = chosen != MessageLayout.Custom;
            width.IsShown = chosen == MessageLayout.Columns;
        }

        layout.Changed += ShowLayout;
        ShowLayout();
        Pick(f, "Roles (op, bot _and so on)", ["None", "Signs, @ann", "Words, op ann", "Icons"], (int)_p.MessageRoles, (p, v) => p.MessageRoles = (RoleStyle)v);
        Tick(f, "Spa_ce before nicks without a status in the channel, when others have a sign", _p.ShowsEmptyMode, (p, v) => p.ShowsEmptyMode = v);
        var fonts = FontsWith(_p.Font);
        Pick(f, "_Font", fonts, Math.Max(0, Array.FindIndex(fonts, 1, n => n.Equals(_p.Font, StringComparison.OrdinalIgnoreCase))), (p, v) => p.Font = v == 0 ? "" : fonts[v]);
        f.Note($"{OwnFonts.LowVision}, made for people with low vision, and {OwnFonts.Dyslexia}, for people with dyslexia, come with AppleCat.");
        _spacing = Pick(f, "_Spacing", ["Tight", "Normal", "Relaxed"], (int)_p.Spacing, (p, v) => p.Spacing = (MessageSpacing)v);
        _lineHeights = WithValue([100, 115, 125, 150, 175, 200, 250], _p.LineHeight);
        _lineHeight = Percent(f, "Line _height", _lineHeights, _p.LineHeight, (p, v) => p.LineHeight = v);
        f.Number("Longest line of a message, in characters (_0 for the width of the list)", _p.MessageWidth, 0, 500, v => _p.MessageWidth = v is > 0 and < 20 ? 20 : v);
        Tick(f, "_Dividers between messages", _p.HasDividers, (p, v) => p.HasDividers = v);
        Tick(f, "Shade e_very other message", _p.ShadesRows, (p, v) => p.ShadesRows = v);
        Tick(f, "_Emoji in color", _p.ColorsEmoji, (p, v) => p.ColorsEmoji = v);
        if (_host.EmojiProblem is { } problem)
        {
            f.Note(problem);
        }

        Tick(f, "Larger emo_ji in messages of only emoji", _p.EnlargesEmoji, (p, v) => p.EnlargesEmoji = v);
        f.Check("_Mark the words that you search for", _p.MarksFound, v => _p.MarksFound = v);
        f.Check("Mar_ks beside the scroll bar", _p.ShowsScrollMarks, v => _p.ShowsScrollMarks = v);
        f.Note("They show where mentions, bookmarks, found messages and the first unread one are. A click goes there.");
        f.Check("Butto_ns on the message under the mouse", _p.HasMessageButtons, v => _p.HasMessageButtons = v);
        Tick(f, "Ic_ons for events, encrypted messages and buffers", _p.ShowsIcons, (p, v) => p.ShowsIcons = v);
        Tick(f, "Keep te_xt art whole, and make it smaller when it doesn't fit", _p.FitsArt, (p, v) => p.FitsArt = v);
        Tick(f, "Show forma_tting (bold, italics, underline)", _p.ShowsFormatting, (p, v) => p.ShowsFormatting = v);
        var emphasis = Tick(f, "Show typed *_bold* and underscores as bold and underlined", _p.ShowsEmphasis, (p, v) => p.ShowsEmphasis = v);
        CheckField[] more =
        [
            Tick(f, "Also slashes as _italics, as in /cat/", _p.HasEmphasisItalics, (p, v) => p.HasEmphasisItalics = v),
            Tick(f, "Also for several words to_gether", _p.HasEmphasisOfWords, (p, v) => p.HasEmphasisOfWords = v),
            Tick(f, "Leave out the signs, also when messages are _read", _p.ReplacesEmphasis, (p, v) => p.ReplacesEmphasis = v),
        ];
        void ShowMore() => Array.ForEach(more, m => m.IsShown = emphasis.Value);
        emphasis.Changed += ShowMore;
        ShowMore();
        f.Check("Show _pictures of people (the sites they are on see your IP address)", _p.ShowsAvatars, v => _p.ShowsAvatars = v);
        _spacing.Changed += FollowSpace;
        _lineHeight.Changed += FollowSpace;
    });

    /// <summary>Which message is open, and how much of it.</summary>
    private Form Reading() => new("Reading", f =>
    {
        f.Check("Open buffers at the first _unread message", _p.OpensAtUnread, v => _p.OpensAtUnread = v);
        f.Check("Close a buffer of your own with the last channel in it", _p.ClosesEmptyWindows, v => _p.ClosesEmptyWindows = v);
        f.Check("In a buffer with several channels, also name the one you type to", _p.NamesActiveChannel, v => _p.NamesActiveChannel = v);
        f.Choice("Closing a channel that you are _in", ["Leaves and closes it", "Asks first", "Leaves it but keeps it open, and closes it the next time"], (int)_p.JoinedClosing, v => _p.JoinedClosing = (JoinedClosing)v);
        _closing = f.Choice(KeyStyle.OnMac ? "Command+_W in the main window closes" : "Ctrl+_W closes", ["The buffer", "The window"], (int)_p.CloseKey);
        var closed = _closing.Value;
        f.Keep(() =>
        {
            if (_closing.Value != closed)
            {
                _p.CloseKey = (CloseKey)_closing.Value;
            }
        });
        f.Choice("_Closing a buffer goes to", ["The one you used last", "The next in the list"], (int)_p.AfterClosing, v => _p.AfterClosing = (AfterClosing)v);
        f.Choice("_Return to the list at", ["Last position", "Newest message"], _p.ListStartsAtNewest ? 1 : 0, v => _p.ListStartsAtNewest = v == 1);
        f.Number("Show only the start of messages _longer than (characters, 0 for never)", _p.FoldsMessagesAt, 0, 100000, v => _p.FoldsMessagesAt = v is > 0 and < 100 ? 100 : v);
        f.Note($"{KeyStyle.In("Enter")} on such a message shows all of it. When it arrives, it is spoken whole.");
    });

    private static readonly int[] _strengths = [5, 10, 15, 20, 25, 30, 40, 50, 60, 80, 100];
    private static readonly int[] _opacities = [100, 95, 90, 85, 80, 70, 60, 50, WindowOpacity.Least];
    private int[] _lineHeights = [];
    private ChoiceField? _spacing;
    private ChoiceField? _lineHeight;
    private ChoiceField? _density;
    private CheckField? _compact;
    private bool _isApplyingDensity;

    /// <summary>One choice for how much room everything has. It changes the settings behind it, and shows Custom when those are others.</summary>
    private void AddDensity(Form f)
    {
        _density = f.Choice("S_pace", ["Compact", "Normal", "Relaxed", "Custom"], (int)Densities.Of(_p));
        _compact = f.Check("Compact _lists and bars", _p.IsCompact, v => _p.IsCompact = v);
        _density.Changed += ApplyDensity;
        _compact.Changed += FollowSpace;
    }

    /// <summary>Has what is behind the choice follow it. Half of that is on the page of the message list.</summary>
    private void ApplyDensity()
    {
        if (_isApplyingDensity || _density!.Value == (int)Density.Custom)
        {
            return;
        }

        _messageList.Make();
        var wanted = new Preferences();
        Densities.Apply(wanted, (Density)_density.Value);
        _isApplyingDensity = true;
        _spacing!.Value = (int)wanted.Spacing;
        _lineHeight!.Value = Array.IndexOf(_lineHeights, wanted.LineHeight);
        _compact!.Value = wanted.IsCompact;
        _isApplyingDensity = false;
    }

    /// <summary>Has the choice follow what is behind it.</summary>
    private void FollowSpace()
    {
        if (_isApplyingDensity)
        {
            return;
        }

        _look.Make();
        _messageList.Make();
        _isApplyingDensity = true;
        _density!.Value = (int)Densities.Of(new Preferences { Spacing = (MessageSpacing)_spacing!.Value, LineHeight = _lineHeights[_lineHeight!.Value], IsCompact = _compact!.Value });
        _isApplyingDensity = false;
    }

    /// <summary>
    /// The colors of everything, with an example that follows at once. What is done with color themes in
    /// their own window is done at once, and choosing one with OK.
    /// </summary>
    private Form ColorsPage() => new("Colors", f =>
    {
        f.Add(_example);
        f.Add(_exampleWords);
        Pick(f, "_Theme", ["Same as the system", "Light", "Dark"], (int)_p.Theme, (p, v) => p.Theme = (ThemeChoice)v);
        var isDark = _app.IsSystemDark;
        var (theme, day, night) = (_p.ColorTheme, _p.DayColorTheme, _p.NightColorTheme);
        var (was, wasDay, wasNight) = (theme, day, night);
        var originalColors = new Dictionary<string, string>(_p.Colors);
        var followed = _p.FollowsSystemAccent;
        var (colors, followsSystem) = (new Dictionary<string, string>(originalColors), followed);
        List<ColorTheme> themes = [];
        var isFilling = false;
        var which = f.Choice("Color t_heme", [], 0);
        var both = f.Check("One color theme for _day and one for night, as the system switches between light and dark", ColorThemes.HasDayAndNight(_p));
        var ofDay = f.Choice("Color theme for da_y", [], 0);
        var ofNight = f.Choice("Color theme for ni_ght", [], 0);
        string NameIn(ChoiceField box) => box.Value == 0 ? ColorThemes.Usual : box.Value <= themes.Count ? themes[box.Value - 1].Name
            : box.Value == themes.Count + 1 ? "" : box == ofDay ? wasDay : wasNight;
        ColorTheme? In(ChoiceField box) => box.Value == 0 ? null : box.Value <= themes.Count ? themes[box.Value - 1] : theme;
        ColorTheme? Chosen() => !both.Value ? In(which) : In(isDark ? ofNight : ofDay);
        Keep(f, p =>
        {
            var wantedDay = both.Value ? day : "";
            var wantedNight = both.Value ? night : "";
            if (wantedDay != wasDay)
            {
                p.DayColorTheme = wantedDay;
            }

            if (wantedNight != wasNight)
            {
                p.NightColorTheme = wantedNight;
            }

            if (theme != was)
            {
                p.ColorTheme = theme;
            }

            ApplyChanges(originalColors, colors, p.Colors);
            if (followsSystem != followed)
            {
                p.FollowsSystemAccent = followsSystem;
            }
        });

        // Whatever is changed here meanwhile isn't the user's doing.
        void Fill(Action fill)
        {
            isFilling = true;
            fill();
            isFilling = false;
        }

        void FillThemes() => Fill(() =>
        {
            // One that is in use stays when its file is gone, or it came from another computer.
            themes = [.. ColorThemes.List(_app.DataFolder)];
            if (theme is not null && !themes.Exists(t => t.Name.Equals(theme.Name, StringComparison.OrdinalIgnoreCase)))
            {
                themes.Add(theme);
            }

            foreach (var (box, name) in new[] { (which, theme?.Name ?? ColorThemes.Usual), (ofDay, day), (ofNight, night) })
            {
                List<string> labels = ["None (the usual colors)", .. themes.Select(t => t.Name)];
                var at = 1 + themes.FindIndex(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (box != which)
                {
                    labels.Add("Stay with the one in use");
                    if (name.Length == 0)
                    {
                        at = labels.Count - 1;
                    }
                    else if (at == 0 && !name.Equals(ColorThemes.Usual, StringComparison.OrdinalIgnoreCase))
                    {
                        at = labels.Count;
                        labels.Add($"{name} (not there)");
                    }
                }

                box.Fill(labels, at);
            }
        });

        void ShowBoth() => Fill(() => (which.IsShown, ofDay.IsShown, ofNight.IsShown) = (!both.Value, both.Value, both.Value));
        FillThemes();
        ShowBoth();
        both.Changed += () =>
        {
            if (both.Value)
            {
                // Both begin with the theme in use.
                var now = theme?.Name ?? ColorThemes.Usual;
                (day, night) = (day.Length > 0 ? day : now, night.Length > 0 ? night : now);
            }

            FillThemes();
            ShowBoth();
            theme = Chosen();
            ShowLook();
        };
        foreach (var box in new[] { which, ofDay, ofNight })
        {
            box.Changed += () =>
            {
                if (!isFilling)
                {
                    _ = box == ofDay ? day = NameIn(box) : box == ofNight ? night = NameIn(box) : "";
                    theme = Chosen();
                    ShowLook();
                }
            };
        }

        // Not every desktop has an accent color to follow.
        List<(string Label, string Value)> accents =
        [
            ("That of the color theme", Accents.OfTheme),
            .. Accents.System is not null || followsSystem ? [("Same as the system", Accents.OfSystem)] : Array.Empty<(string, string)>(),
            .. Accents.All.Select(a => ($"{char.ToUpperInvariant(a.Name[0])}{a.Name[1..]}", a.Name)),
        ];
        var accent = f.Choice("_Accent color", [.. accents.Select(a => a.Label), "Another color"], 0);
        var typed = f.Add(new TextField("Accent color name _or number, such as orange or #FF8800", "")
        {
            WhyNot = t => t.Length == 0 ? "Type a color, or choose another accent color" : ChatColors.Set(new Preferences(), "accent", t),
        });
        void ShowAccent() => Fill(() =>
        {
            var now = Accents.Read(new Preferences { Colors = colors, FollowsSystemAccent = followsSystem });
            var at = accents.FindIndex(a => a.Value == now);
            accent.Value = at < 0 ? accents.Count : at;
            typed.Value = at < 0 ? now : "";
            typed.IsShown = at < 0;
        });
        void TakeAccent(string text)
        {
            var changed = new Preferences { Colors = new(colors) };
            if (Accents.Set(changed, text) is null)
            {
                (colors, followsSystem) = (changed.Colors, changed.FollowsSystemAccent);
                ShowLook();
            }
        }

        ShowAccent();
        accent.Changed += () =>
        {
            if (isFilling)
            {
                return;
            }

            var isOther = accent.Value == accents.Count;
            Fill(() =>
            {
                // Another color begins with the one there was.
                typed.Value = isOther && typed.Trimmed.Length == 0 ? ChatColors.Write(WindowColors.Of(ChosenLook(), isDark).Accent) : typed.Value;
                typed.IsShown = isOther;
            });
            TakeAccent(isOther ? typed.Trimmed : accents[accent.Value].Value);
        };
        typed.Changed += () =>
        {
            if (!isFilling && typed.Trimmed.Length > 0)
            {
                TakeAccent(typed.Trimmed);
            }
        };

        var author = _app.Networks.FirstOrDefault()?.Nick ?? "";
        f.Buttons(
            new ButtonAction("_Manage color themes…", async () =>
            {
                theme = await ColorThemePages.ManageAsync(_dialogs, _app.DataFolder, ChosenLook(), author, isDark);
                _ = !both.Value ? "" : isDark ? night = theme?.Name ?? ColorThemes.Usual : day = theme?.Name ?? ColorThemes.Usual;
                FillThemes();
                ShowLook();
            }),
            new ButtonAction("_Color manager…", async () =>
            {
                var look = await ColorPages.ChangeAsync(_dialogs, ChosenLook(), isDark, save: async (own, its) =>
                {
                    if (await ColorThemePages.SaveAsAsync(own, _app.DataFolder, its, author, isDark) is { } saved)
                    {
                        // One that is in use is used as it is now.
                        theme = saved.Name.Equals(theme?.Name, StringComparison.OrdinalIgnoreCase) ? saved : theme;
                        FillThemes();
                    }
                });
                if (look is not null)
                {
                    (colors, followsSystem) = (look.Colors, look.FollowsSystemAccent);
                    ShowAccent();
                }

                ShowLook();
            }));
        f.Note("A color theme is light or dark by itself, and goes before the theme above it. Colors that you change yourself go before both.");
        Tick(f, "Color _nicks", _p.ColorsNicks, (p, v) => p.ColorsNicks = v);
        Tick(f, "Color rol_es", _p.ColorsRoles, (p, v) => p.ColorsRoles = v);
        Tick(f, "Color _joins, parts and quits", _p.ColorsEvents, (p, v) => p.ColorsEvents = v);
        Tick(f, "Show colors that others _put in messages", _p.ShowsColors, (p, v) => p.ShowsColors = v);
        Tick(f, "Color buffers with _unread messages", _p.ColorsActivity, (p, v) => p.ColorsActivity = v);
        f.Note("Unread messages, private messages and mentions each have a color, which the color manager has too. A nick that you gave a color yourself, with Nick color in its menu, has it even when nicks aren't colored. The color of a network is in its settings.");
        ShowLook();
    });

    private Form Times() => new("Timestamps", f =>
    {
        Pick(f, "Show _on screen", TimePlaces, (int)_p.ShownTime, (p, v) => p.ShownTime = (TimePlace)v);
        var now = DateTimeOffset.Now;
        string Sample(TimeFormat format) => Wording.Time(now, format, false, "");
        var format = f.Choice("_Format", ["System default, " + Sample(TimeFormat.System), "24-hour, " + Sample(TimeFormat.Hours24), "12-hour, " + Sample(TimeFormat.Hours12), "Custom"],
            (int)_p.TimeFormat, v => _p.TimeFormat = (TimeFormat)v);
        var pattern = f.Text("Custom _pattern, such as HH:mm:ss", _p.TimePattern, v => _p.TimePattern = v, static t => t.Length > 0 ? Wording.WhyNotTimePattern(t) : null);
        void ShowPattern() => pattern.IsShown = format.Value == (int)TimeFormat.Custom;
        format.Changed += ShowPattern;
        ShowPattern();
        f.Check("Show s_econds", _p.TimeHasSeconds, v => _p.TimeHasSeconds = v);
        f.Check("_Use this computer's clock for new messages (if the server's is wrong)", _p.UsesOwnClock, v => _p.UsesOwnClock = v);
        Pick(f, "_Brackets", ["None", "Square brackets", "Parentheses", "Angle brackets"], (int)_p.TimeBrackets, (p, v) => p.TimeBrackets = (Brackets)v);
        Tick(f, "Show on screen only when the time c_hanges", _p.ShowsTimeOnce, (p, v) => p.ShowsTimeOnce = v);
        Tick(f, "_Indent command output without a time", _p.IndentsAnswers, (p, v) => p.IndentsAnswers = v);
        f.Check("Show _day changes", _p.ShowsDays, v => _p.ShowsDays = v);
        f.Levels(_dialogs, "_Timestamp levels", _p.TimeLevels, v => _p.TimeLevels = v);
    });

    /// <summary>In percent of the zoom.</summary>
    private static readonly int[] _partSizes = [50, 75, 90, 100, 110, 125, 150, 175, 200, 250, 300];

    private Form NickList() => new("Nick list", f =>
    {
        f.Check("Show _nick list", _p.ShowsPeople, v => _p.ShowsPeople = v);
        Percent(f, "Text _size", _partSizes, _p.NickListSize, (p, v) => p.NickListSize = v);
        f.Choice("Ro_les (op, bot and so on)", ["None", "Signs, @ann", "Words, ann (op)", "Icons"], (int)_p.NickListRoles, v => _p.NickListRoles = (RoleStyle)v);
        var order = f.Choice("_Order", ["By role, then by name", "By name", "Who spoke last first"], (int)_p.PeopleOrder, v => _p.PeopleOrder = (PeopleOrder)v);
        var headings = f.Check("Name of each role _above its people", _p.HasRoleHeadings, v => _p.HasRoleHeadings = v);
        void ShowHeadings() => headings.IsShown = order.Value == (int)PeopleOrder.Role;
        order.Changed += ShowHeadings;
        ShowHeadings();
        f.Check("Show how many _people there are above the list", _p.CountsPeople, v => _p.CountsPeople = v);
        f.Check("_Dim people who are away", _p.DimsAway, v => _p.DimsAway = v);
        f.Check("D_etails when the mouse points at a nick", _p.ShowsNickCards, v => _p.ShowsNickCards = v);
    });

    // ---- Messages.

    private Form Filters() => new("Highlights and filters", f =>
    {
        f.Lines("_Highlight words, one per line (* is a wildcard)", _p.MentionWords, v => _p.MentionWords = v);
        f.Check("My ni_ck is a highlight word", _p.HighlightsNick, v => _p.HighlightsNick = v);
        f.Check("My _nick counts only at the start of a message", _p.IsNickAtStartOnly, v => _p.IsNickAtStartOnly = v);
        f.Note("For a nick that is also a common word. Otherwise it counts anywhere, as a whole word.");
        f.Lines("Message _filters, one per line (* is a wildcard)", _p.Filters, v => _p.Filters = v);
        f.Levels(_dialogs, "Hidden le_vels", _p.HiddenLevels, v => _p.HiddenLevels = v);
        f.Levels(_dialogs, "_Unread levels", _p.ActivityLevels, v => _p.ActivityLevels = v);
        f.Check("Hide _joins, parts, quits and nick changes from inactive nicks", _p.HidesIdleTraffic, v => _p.HidesIdleTraffic = v);
        f.Check("_Group joins, parts and quits in a row into one line", _p.GroupsTraffic, v => _p.GroupsTraffic = v);
        f.Check("Show a _quit in only one channel, with the names of all of them", _p.ShowsQuitOnce, v => _p.ShowsQuitOnce = v);
        f.Check("In a buffer with several channels, tell once who joins or leaves more than one of them", _p.ShowsJoinsOnce, v => _p.ShowsJoinsOnce = v);
        f.Number("Name at mo_st so many who quit in a netsplit (0 for all)", _p.MostSplitNicks, 0, 1000, v => _p.MostSplitNicks = v);
        f.Number("And so many who are bac_k (0 for all)", _p.MostNetjoinNicks, 0, 1000, v => _p.MostNetjoinNicks = v);
        f.Check("Combine netspli_ts into one line", _p.FoldsNetsplits, v => _p.FoldsNetsplits = v);
        f.Number("Inactive after (_minutes)", _p.IdleMinutes, 1, 1440, v => _p.IdleMinutes = v);
    });

    private Form Joining() => new("Joining", f =>
    {
        f.Check("_Go to a channel when you join it", _p.GoesToJoined, v => _p.GoesToJoined = v);
        f.Check("Show the _topic when you join a channel", _p.ShowsTopicOnJoin, v => _p.ShowsTopicOnJoin = v);
        f.Check("_List nicks when you join a channel", _p.ListsNicksOnJoin, v => _p.ListsNicksOnJoin = v);
        f.Number("Only in channels with at most so many _people (0 for any number)", _p.MostNicksOnJoin, 0, 100_000, v => _p.MostNicksOnJoin = v);
        f.Check("S_how /names in columns", _p.ListsNicksInColumns, v => _p.ListsNicksInColumns = v);
        f.Number("Most colum_ns (0 for as many as fit)", _p.NamesColumns, 0, 100, v => _p.NamesColumns = v);
        f.Number("_Widest line of them, in characters (0 for the width of the list)", _p.NamesWidth, 0, 1000, v => _p.NamesWidth = v);
        f.Check("Ask the server for addresses, accounts and more of the people in a channel you _join", _p.SyncsChannels, v => _p.SyncsChannels = v);
        f.Number("In channels with at _most so many people", _p.MostToAskAbout, 1, 100_000, v => _p.MostToAskAbout = v);
        f.Number("Look up the accounts of at most so many who join at once, where the server doesn't say them (_0 for none)", _p.MostAccountsToAsk, 0, 1000, v => _p.MostAccountsToAsk = v);
        f.Check("On connecting, go back to every channel that I was in, not only to those I a_dded", _p.KeepsJoined, v => _p.KeepsJoined = v);
        f.Check("Join any channel when _invited", _p.JoinsOnInvite, v => _p.JoinsOnInvite = v);
        f.Check("Join a channel when invited if it is one that is joined on _connecting", _p.JoinsKnownOnInvite, v => _p.JoinsKnownOnInvite = v);
        f.Check("_Ask whether to join channels when invited", _p.AsksOnInvite, v => _p.AsksOnInvite = v);
        f.Check("_Rejoin a channel after being kicked", _p.RejoinsAfterKick, v => _p.RejoinsAfterKick = v);
        f.Check("Try again every five minutes when a channel is _unavailable for now, as after a netsplit", _p.RejoinsUnavailable, v => _p.RejoinsUnavailable = v);
        f.Check("K_eep channels open after leaving them", _p.KeepsLeftChannels, v => _p.KeepsLeftChannels = v);
    });

    private Form Places() => new("What channels show", f =>
    {
        f.Check("Show hosts in joins, parts and _quits", _p.ShowsHosts, v => _p.ShowsHosts = v);
        f.Check("Show in channels when people go away and come bac_k", _p.ShowsAway, v => _p.ShowsAway = v);
        f.Check("_Tell the away message too, also my own", _p.ShowsAwayMessage, v => _p.ShowsAwayMessage = v);
        f.Check("Only in the open _channel, and not in all that you share", _p.ShowsAwayOnce, v => _p.ShowsAwayOnce = v);
        f.Check("Tell changes of mo_des in words", _p.ShowsModesInWords, v => _p.ShowsModesInWords = v);
        f.Check("Show the account and _real name of who joins", _p.ShowsExtendedJoins, v => _p.ShowsExtendedJoins = v);
        f.Check("Show who _logs in to an account or out of it", _p.ShowsAccounts, v => _p.ShowsAccounts = v);
        f.Check("Show _your own new nick only once", _p.ShowsOwnNickOnce, v => _p.ShowsOwnNickOnce = v);
        f.Check("Tell once that I'm away or back on several networks, and not for each", _p.ShowsOwnAwayOnce, v => _p.ShowsOwnAwayOnce = v);
        f.Check("Show a _notice to you about a channel, such as [#cats], in that channel", _p.PutsNoticesInChannels, v => _p.PutsNoticesInChannels = v);
        f.Check("Say when I write to someone who has le_ft the channel", _p.WarnsOfAbsent, v => _p.WarnsOfAbsent = v);
        f.Check("Look for who left when /_whois finds nobody", _p.AsksWhowas, v => _p.AsksWhowas = v);
        f.Check("/whoi_s shows the short names of channels such as !12345cats", _p.HidesChannelIds, v => _p.HidesChannelIds = v);
        f.Check("Show m_odes in the channel list, where the server tells them", _p.ListsChannelModes, v => _p.ListsChannelModes = v);
    });

    private Form Ops() => new("For ops", f =>
    {
        var by = f.Choice("_Ban by default", Parts.BanKinds, (int)_p.BanType, v => _p.BanType = (Irc.Protocol.BanKind)v);
        List<(CheckField Field, Irc.Protocol.BanParts Part)> parts =
        [
            .. new[]
            {
                ("By _nick", Irc.Protocol.BanParts.Nick), ("By _user name", Irc.Protocol.BanParts.User), ("By _host", Irc.Protocol.BanParts.Host), ("By _domain", Irc.Protocol.BanParts.Domain),
            }.Select(p => (f.Check(p.Item1, _p.BanParts.HasFlag(p.Item2)), p.Item2)),
        ];
        f.KeepChanged(() => parts.Where(p => p.Field.Value).Aggregate(Irc.Protocol.BanParts.None, static (all, p) => all | p.Part), v => _p.BanParts = v);
        void ShowParts() => parts.ForEach(p => p.Field.IsShown = by.Value == (int)Irc.Protocol.BanKind.Custom);
        by.Changed += ShowParts;
        ShowParts();
        f.Check("With /kickban, _kick before the ban", _p.KicksBeforeBan, v => _p.KicksBeforeBan = v);
        f.Number("/kn_ockout lets someone in again after (minutes)", _p.KnockoutMinutes, 1, 10_080, v => _p.KnockoutMinutes = v);
        f.Number("Most people that a _wildcard may stand for, as in /kick ann* (0 for any number)", _p.MostByWildcard, 0, 1000, v => _p.MostByWildcard = v);
        f.Text("/wall writes to other ops _as ($0 is the channel and $1- the message)", _p.WallFormat, v => _p.WallFormat = v);
        f.Text("Your own _modes after connecting, such as +i", _p.UserModes, v => _p.UserModes = v);
        f.Text("Your own modes after becoming a _server operator, such as +s", _p.OperModes, v => _p.OperModes = v);
    });

    private Form Chats() => new("Private chats", f =>
    {
        f.Check("_Open a private chat when you use /msg", _p.OpensOwnChats, v => _p.OpensOwnChats = v);
        f.Check("_Go to a private chat when it opens", _p.GoesToNewChats, v => _p.GoesToNewChats = v);
        f.Levels(_dialogs, "Levels that open a _private chat", _p.ChatLevels, v => _p.ChatLevels = v);
        f.Check("_Keep the chat when someone writes from another nick, but the same address", _p.FollowsChats, v => _p.FollowsChats = v);
        f.Number("_Close inactive private chats after (minutes, 0 for never)", _p.ChatsCloseAfter, 0, 525600, v => _p.ChatsCloseAfter = v);
        f.Check("_Hold private messages from strangers until I accept them (message requests)", _p.HoldsStrangers, v => _p.HoldsStrangers = v);
        f.Check("People who share a chan_nel with me aren't strangers", _p.KnowsChannels, v => _p.KnowsChannels = v);
        f.Check("Show someone's _away message only once", _p.ShowsAwayReplyOnce, v => _p.ShowsAwayReplyOnce = v);
    });

    private Form Routes() => new("Routing", f =>
    {
        f.Check("One St_atus window for all networks", _p.UsesStatusWindow, v => _p.UsesStatusWindow = v);
        f.Choice("Show _errors in", Parts.Routes, (int)_p.ErrorsGo, v => _p.ErrorsGo = (RoutePlace)v);
        f.Choice("Also show _channel errors in", Parts.ErrorRoutes, (int)_p.ChannelErrorsGo, v => _p.ChannelErrorsGo = (RoutePlace)v);
        f.Choice("Show _invites in", Parts.Routes, (int)_p.InvitesGo, v => _p.InvitesGo = (RoutePlace)v);
        f.Choice("Show _wallops in", Parts.Routes, (int)_p.WallopsGo, v => _p.WallopsGo = (RoutePlace)v);
        f.Check("Show message of the _day (MOTD)", _p.ShowsMessageOfTheDay, v => _p.ShowsMessageOfTheDay = v);
        f.Check("Show the server's _greeting, such as its version and how many people are there", _p.ShowsGreeting, v => _p.ShowsGreeting = v);
        f.Check("Show what the server s_upports when connecting (005)", _p.ShowsServerSupport, v => _p.ShowsServerSupport = v);
        f.Check("Show what the server _offers and what is used of it (IRCv3 capabilities)", _p.ShowsCapabilities, v => _p.ShowsCapabilities = v);
        f.Check("Put messages in a window that collects their _level, not in their own channel or chat", _p.ChecksLevelFirst, v => _p.ChecksLevelFirst = v);
        f.Levels(_dialogs, "Default window level_s", _p.DefaultLevels, v => _p.DefaultLevels = v);
    });

    private Form Copies() => new("Copying", f =>
    {
        var ways = Wording.CopyFormats;
        void Way(string label, string ownLabel, string format, int usual, Action<string> keep)
        {
            var now = format.Length == 0 ? ways[usual].Format : format;
            var at = ways.ToList().FindIndex(w => w.Format == now);
            var way = f.Choice(label, [.. ways.Select(w => $"{w.Name}, {w.Example}"), "Custom"], at < 0 ? ways.Length : at);
            var own = f.Text(ownLabel, now, null, SpeechFormats.WhyNot);
            void ShowOwn() => own.IsShown = way.Value == ways.Length;
            way.Changed += ShowOwn;
            ShowOwn();
            f.KeepChanged(() => own.IsShown ? own.Trimmed : way.Value == usual ? "" : ways[way.Value].Format, keep);
        }

        Way("Copy _messages as", "C_ustom copy format, such as {nick}: {message}", _p.CopyFormat, 0, v => _p.CopyFormat = v);
        Way("The _other format", "Custom other _format, such as {message}", _p.OtherCopyFormat, 1, v => _p.OtherCopyFormat = v);
        f.Note(KeyStyle.In("Ctrl+C in the message list copies the first way, and Ctrl+Shift+C copies a link. The Number keys tab of Keyboard shortcuts has which keys use which format. "
            + "Other shortcuts can copy only what was said, with the time, or the nick."));
    });

    private Form LinkGuarding() => new("Links", f =>
    {
        f.Check("_Ask before opening links that may be fake", _p.GuardsLinks, v => _p.GuardsLinks = v);
        f.Lines("Sites to _trust, one per line, such as example.org", _p.TrustedSites, v => _p.TrustedSites = v);
        f.Lines("Sites to a_lways ask about, one per line", _p.UnwantedSites, v => _p.UnwantedSites = v);
        f.Check("Make _e-mail addresses links", _p.LinksMail, v => _p.LinksMail = v);
        f.Check("Look up the titles of lin_ks in new messages", _p.ShowsLinkTitles, v => _p.ShowsLinkTitles = v);
        f.Check("Show the _pictures of links in new messages, too", _p.ShowsLinkPictures, v => _p.ShowsLinkPictures = v);
        f.Number("_Most width of these pictures, in pixels", _p.LinkPictureWidth, 80, 1200, v => _p.LinkPictureWidth = v);
        f.Check("Show the title and picture of a page while the mouse p_oints at its link", _p.ShowsLinkCards, v => _p.ShowsLinkCards = v);
        f.Note("For titles and pictures, AppleCat asks the sites of the links as soon as a message comes, and they see your address, or that of your proxy. Without this, the menu of a message can still look up its link or show its picture.");
    });

    private Form Spam() => new("Spam protection", f =>
    {
        f.Check("Warn _about people who pass for NickServ or a friend, or want you to type a dangerous command", _p.WarnsOfScams, v => _p.WarnsOfScams = v);
        var guards = f.Check("_Spam protection: show spam without speech, sounds or notifications", _p.GuardsSpam, v => _p.GuardsSpam = v);
        f.Check("_Don't show it at all", _p.HidesSpam, v => _p.HidesSpam = v);
        f.Number("It is spam when the same text comes this many _times", _p.SpamRepeats, 2, 50, v => _p.SpamRepeats = v);
        f.Number("In this _many seconds", _p.SpamSeconds, 5, 3600, v => _p.SpamSeconds = v);
        f.Number("And when a message _names this many people in the channel (0 for no limit)", _p.SpamNames, 0, 100, v => _p.SpamNames = v);
        f.Number("_Ignore who sent spam for this many minutes (0 for not at all)", _p.SpamIgnoreMinutes, 0, 10080, v => _p.SpamIgnoreMinutes = v);
        f.Rest(guards);
        f.Note("Messages from friends, people with a status in the channel and people you have written to are never spam. Caught spam in the Tools menu, or /spam, lists what was caught.");
    });

    private Form AutoIgnoring() => new("Floods", f =>
    {
        f.Levels(_dialogs, "Ignore whoever _floods you with these", _p.AutoIgnoreLevels, v => _p.AutoIgnoreLevels = v);
        f.Number("For this many _minutes", _p.AutoIgnoreMinutes, 1, 10_080, v => _p.AutoIgnoreMinutes = v);
        f.Number("More _than this many of a kind are a flood", _p.AutoIgnoreLines, 1, 100, v => _p.AutoIgnoreLines = v);
        f.Number("When they come within this many _seconds", _p.AutoIgnoreSeconds, 1, 600, v => _p.AutoIgnoreSeconds = v);
        f.Note("Nothing in the first field turns it off. Good ones are MSGS, NOTICES, CTCPS and INVITES, and PUBLIC for messages in channels. Friends, people with a status in the channel and people you have written to are never ignored for it. AppleCat tells you when it ignores someone.");
    });

    // ---- Speech.

    private Form Speech() => new("What is spoken", f =>
    {
        f.Check("_Speech", _p.Speaks, v => _p.Speaks = v);
        f.Check("Messages in the _current buffer", _p.SpeaksOpenConversation, v => _p.SpeaksOpenConversation = v);
        var places = (int)_p.SpokenPlaces;
        f.Choice("Also _read messages from", ["Nowhere else", "Status windows", "All other buffers", "All other buffers except Status windows"], places, v =>
        {
            if (v != places)
            {
                _p.SpokenPlaces = (SpokenPlaces)v;
            }
        });
        f.Check("_Mentions", _p.SpeaksMentions, v => _p.SpeaksMentions = v);
        f.Check("_Private messages", _p.SpeaksPrivateMessages, v => _p.SpeaksPrivateMessages = v);
        f.Check("Y_our own messages", _p.SpeaksOwnMessages, v => _p.SpeaksOwnMessages = v);
        f.Check("Reactio_ns", _p.SpeaksReactions, v => _p.SpeaksReactions = v);
        f.Check("Connec_tion status", _p.SpeaksConnection, v => _p.SpeaksConnection = v);
        f.Check("_Friends going online and offline", _p.SpeaksFriends, v => _p.SpeaksFriends = v);
        f.Check("Topic when you _join a channel", _p.SpeaksTopicOnJoin, v => _p.SpeaksTopicOnJoin = v);
        f.Choice("T_yping in", TypingChoices, (int)_p.TypingSpeech, v => _p.TypingSpeech = (TypingFrom)v);
        f.Check("Who goes _away and comes back, where that is shown", _p.SpeaksAway, v => _p.SpeaksAway = v);
        f.Check("The first suggestion _when you pause while typing", _p.SpeaksSuggestions, v => _p.SpeaksSuggestions = v);
        f.Check("Scripts and plu_gins", _p.SpeaksScripts, v => _p.SpeaksScripts = v);
        f.Number("At most this many things from t_hem in 10 seconds (0 for no limit)", _p.ScriptSpeechLimit, 0, 1000, v => _p.ScriptSpeechLimit = v);
        f.Levels(_dialogs, "Spoken _levels", _p.SpokenLevels, v => _p.SpokenLevels = v);
        f.Lines("_Don't speak messages containing (one per line, * is a wildcard)", _p.SpeechFilters, v => _p.SpeechFilters = v);
    });

    /// <summary>What is different while another program is in front.</summary>
    private Form InBackground() => new("In the background", f =>
    {
        f.Check("Speak incoming messages when AppleCat is in the _background", _p.SpeaksInBackground, v => _p.SpeaksInBackground = v);
        f.Check("_Only mentions, private messages and notices to me", _p.SpeaksOnlyPersonalInBackground, v => _p.SpeaksOnlyPersonalInBackground = v);
        f.Check("Who is _typing", _p.SpeaksTypingInBackground, v => _p.SpeaksTypingInBackground = v);
        f.Check("Who goes _away and comes back, where that is shown", _p.SpeaksAwayInBackground, v => _p.SpeaksAwayInBackground = v);
        f.Check("Speak while the computer is _locked", _p.SpeaksWhenLocked, v => _p.SpeaksWhenLocked = v);
        f.Note("Typing and going away have their own choice here. Otherwise it is the same as under What is spoken, also for the buffers that are read.");
    });

    /// <summary>What is told in a few words instead of read message by message.</summary>
    private Form Summaries() => new("Summaries", f =>
    {
        f.Check("_Summarize busy channels", _p.SumsUpBusyChannels, v => _p.SumsUpBusyChannels = v);
        f.Number("Read this man_y messages of a busy channel before summarizing", _p.BusyCount, 1, 100, v => _p.BusyCount = v);
        f.Number("Counted in this many secon_ds", _p.BusySeconds, 1, 120, v => _p.BusySeconds = v);
        f.Number("When I come back, say what I _missed after this many minutes in other programs (0 for never)", _p.CatchUpMinutes, 0, 1440, v => _p.CatchUpMinutes = v);
        f.Check("What I missed: _who wrote", _p.MissedPeople, v => _p.MissedPeople = v);
        f.Check("What I missed: who wrote m_ost", _p.MissedMost, v => _p.MissedMost = v);
        f.Check("What I missed: _how many messages mention me", _p.MissedMentions, v => _p.MissedMentions = v);
        f.Check("What I missed: how many lin_ks there are", _p.MissedLinks, v => _p.MissedLinks = v);
        f.Check("What I missed: _from when until when", _p.MissedTimes, v => _p.MissedTimes = v);
        f.Note("/missed tells what you missed at any time.");
    });

    private void AddOfSystem(Form f, IReadOnlyList<SystemField> fields)
    {
        foreach (var (label, setting, choices) in fields)
        {
            if (choices.Count == 0)
            {
                f.Text(label, setting.Read(_p), v => setting.Write(_p, v), t => setting.Write(new Preferences(), t));
            }
            else
            {
                // Another version may have choices that aren't offered here.
                var shown = Math.Max(0, setting.Choices.IndexOf(setting.Read(_p)));
                f.Choice(label, choices, shown, v =>
                {
                    if (v != shown)
                    {
                        setting.Write(_p, setting.Choices[v]);
                    }
                });
            }
        }
    }

    private Form Spoken() => new("How it is spoken", f =>
    {
        var formats = _p.SpeechFormats;
        f.Presets(_dialogs, "_Messages are read as", "Speech _formats…", SpeechFormats.Speech, () => formats, v => formats = v);
        f.KeepChanged(() => formats, v => _p.SpeechFormats = v);
        AddOfSystem(f, _host.SpeechFields);
        f.Choice("_Timestamps", TimePlaces, (int)_p.SpokenTime, v => _p.SpokenTime = (TimePlace)v);
        f.Choice("Speak timestamps _when AppleCat is", ["In the foreground or background", "Only in the foreground", "Only in the background"], (int)_p.SpokenTimeWhen, v => _p.SpokenTimeWhen = (TimeWhen)v);
        f.Check("Skip timestamps when reading command o_utput", _p.SkipsAnswerTimes, v => _p.SkipsAnswerTimes = v);
        f.Choice("When a command _lists lines, say", ["How many there are, then the lines", "Only the lines", "Only how many there are", "Nothing"], (int)_p.SpokenList, v => _p.SpokenList = (SpokenList)v);
        f.Number("_Don't read out lists with more lines than", _p.SpokenListLines, 1, 1000, v => _p.SpokenListLines = v);
        f.Choice("Say fo_rmatting", FormattingChoices, (int)_p.SpokenFormatting, v => _p.SpokenFormatting = (SpeechFormatting)v);
        f.Choice("_Emoji", ["Read all", "Count repeats", "Skip"], (int)_p.SpokenEmoji, v => _p.SpokenEmoji = (SpokenEmoji)v);
        f.Choice("Lin_ks", ["Whole address", "Site only", "Only \"link\""], (int)_p.SpokenLinks, v => _p.SpokenLinks = (SpokenLinks)v);
        f.Check("_Quoted message in replies", _p.SpeaksReplies, v => _p.SpeaksReplies = v);
        f.Check("Roles _before nicks in new messages, such as op ann", _p.SpeaksRoles, v => _p.SpeaksRoles = v);
        f.Choice("_Include network name", ["Always", "Never", "Only with multiple networks"], (int)_p.SpokenNetwork, v => _p.SpokenNetwork = (SpokenNetwork)v);
        f.Check("Say a nick only _once when the same person writes several in a row", _p.SpeaksNickOnce, v => _p.SpeaksNickOnce = v);
        f.Check("Say when a message is encr_ypted", _p.SpeaksEncrypted, v => _p.SpeaksEncrypted = v);
        f.Check("Leave out symbols in channel n_ames", _p.SpeaksPlainNames, v => _p.SpeaksPlainNames = v);
    });

    private Form ReadLists() => new("Lists", f =>
    {
        var formats = _p.ReadFormats;
        f.Presets(_dialogs, "Messages in the list are read _as", "Message list _formats…", SpeechFormats.Reading, () => formats, v => formats = v);
        f.KeepChanged(() => formats, v => _p.ReadFormats = v);
        f.Choice("_Timestamps in the message list", TimePlaces, (int)_p.ListTime, v => _p.ListTime = (TimePlace)v);
        f.Check("_Read roles first in the nick list, such as op, ann", _p.ReadsRolesFirst, v => _p.ReadsRolesFirst = v);
    });

    // ---- Sounds.

    private Form SoundsPage() => new("When playing", f =>
    {
        f.Check("_Sounds", _p.PlaysSounds, v => _p.PlaysSounds = v);
        _volume = Amount(f, "_Volume", [10, 20, 30, 40, 50, 60, 70, 80, 90, 100], Percentage, _p.SoundVolume, v => _p.SoundVolume = v, out _volumes);
        f.Choice("_Play message and event sounds for", ["Current buffer", "All buffers"], (int)_p.SoundPlace, v => _p.SoundPlace = (SoundPlace)v);
        f.Check("Play sounds when AppleCat is in the bac_kground", _p.PlaysSoundsInBackground, v => _p.PlaysSoundsInBackground = v);

        // The same setting as under Hearing. Only one of them keeps it, and each follows the other.
        _hearing.Make();
        var names = f.Check("Sho_w sound names in the status bar", _soundNames!.Value);
        names.Changed += () => _soundNames.Value = names.Value;
        _soundNames.Changed += () => names.Value = _soundNames.Value;
        f.Choice("Pla_y the typing sound for", TypingChoices, (int)_p.TypingSound, v => _p.TypingSound = (TypingFrom)v);
        f.Check("Play the typin_g sound when AppleCat is in the background", _p.PlaysTypingInBackground, v => _p.PlaysTypingInBackground = v);
        f.Check("Play sounds of mentions and private messages in the buffer I'm _reading", _p.PlaysWhenReading, v => _p.PlaysWhenReading = v);
        f.Check("Play sounds of _joins, parts and quits that aren't shown", _p.SoundsHiddenEvents, v => _p.SoundsHiddenEvents = v);
        if (_host.Devices?.Invoke() is { } devices)
        {
            // Keep the actual names separately. "Not connected" isn't part of a saved name.
            static string[] With(IReadOnlyList<string> devices, string saved, string chosen) =>
                ["", .. devices.Append(saved).Append(chosen).Where(d => d.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

            var all = With(devices, _p.SoundDevice, "");
            static string[] Labels(string[] names, int available) =>
                ["The system's usual one", .. names.Skip(1).Select((n, at) => at < available ? n : $"{n} (not connected)")];
            var field = f.Choice("Play sounds _on", Labels(all, all.Length), Array.FindIndex(all, d => d.Equals(_p.SoundDevice, StringComparison.OrdinalIgnoreCase)));
            f.KeepChanged(() => all[field.Value], v => _p.SoundDevice = v);
            if (_host.MoreDevices is { } more)
            {
                field.IsEnabled = false;
                var looking = f.Note("Looking for devices");
                _ = FillAsync(more(), looking);
            }

            async Task FillAsync(Task<IReadOnlyList<string>?> pending, NoteField looking)
            {
                var connected = await pending ?? [];
                if (!_pages.IsClosed)
                {
                    var picked = all[field.Value];
                    all = With(connected, _p.SoundDevice, picked);
                    field.Fill(Labels(all, connected.Count), Array.FindIndex(all, d => d.Equals(picked, StringComparison.OrdinalIgnoreCase)));
                    field.IsEnabled = true;
                    looking.IsShown = false;
                }
            }
        }

        AddOfSystem(f, _host.SoundFields);
        var missed = _p.PlaysEveryMissed ? 2 : _p.PlaysMissedSound ? 1 : 0;
        f.Choice("_For missed mentions and private messages, play", ["No sound", "One sound", "Every sound"], missed, v =>
        {
            if (v != missed)
            {
                (_p.PlaysMissedSound, _p.PlaysEveryMissed) = (v > 0, v == 2);
            }
        });
        f.Number("They are missed when older _than (minutes)", _p.MissedMinutes, 0, 1440, v => _p.MissedMinutes = v);
    });

    private Form Floods() => new("Flood protection", f =>
    {
        var limits = f.Check("_Flood protection", _p.LimitsSounds, v => _p.LimitsSounds = v);
        f.Number("Shortest time _between two of the same sound (milliseconds)", _p.SoundGap, 0, 5000, v => _p.SoundGap = v);
        f.Number("Different sounds that may play _together", _p.SoundsTogether, 1, 20, v => _p.SoundsTogether = v);
        f.Number("Shortest time between sounds of _mentions and private messages (milliseconds)", _p.AlertGap, 0, 5000, v => _p.AlertGap = v);
        f.Check("_Always play important sounds", _p.AlwaysPlaysImportant, v => _p.AlwaysPlaysImportant = v);
        f.Check("Mute mentions and private messages _during a flood of them", _p.QuietsFloods, v => _p.QuietsFloods = v);
        f.Number("It is a flood aft_er this many", _p.FloodCount, 1, 100, v => _p.FloodCount = v);
        f.Number("In this many _seconds", _p.FloodSeconds, 1, 600, v => _p.FloodSeconds = v);
        f.Number("It is over after this many _quiet seconds", _p.FloodLull, 1, 600, v => _p.FloodLull = v);
        f.Rest(limits);
    });

    private bool IsOn(SoundInfo info) => SoundProfiles.IsOn(_choice, info.Event);

    /// <summary>Which sounds are on. The one that is selected is in use after OK.</summary>
    private Form Profiles() => new("Profiles", f =>
    {
        var list = f.Add(new ListField("Sound _profile"));
        List<SoundProfile> all = [];
        var isFilling = false;
        void Fill(bool focuses = false)
        {
            isFilling = true;
            all = [.. SoundProfiles.List(_choice)];
            var now = SoundProfiles.Current(_choice).Name;
            list.Fill(all.Select(p => p.ToString()), Math.Max(0, all.FindIndex(p => p.Name == now)), focuses);
            isFilling = false;
        }

        void Show(string done)
        {
            Fill();
            FillSounds();
            _dialogs.Say(done);
        }

        Fill();
        _sounds.Filled += _ => Fill();
        list.Changed += () =>
        {
            if (!isFilling && list.Selected >= 0 && all[list.Selected].Name != SoundProfiles.Current(_choice).Name)
            {
                SoundProfiles.Use(_choice, all[list.Selected].Name);
                FillSounds();
            }
        };
        async Task WithOwnAsync(string what, Func<string, Task> act)
        {
            if (list.Selected >= 0 && all[list.Selected] is { IsOwn: true } own)
            {
                await act(own.Name);
            }
            else
            {
                _dialogs.Say($"Only your own profiles can be {what}");
            }
        }

        f.Buttons(
            new ButtonAction("_Save as…", async () =>
            {
                if (await _dialogs.AskAsync("Save sound profile", "_Name", "", t => SoundProfiles.WhyNot(_choice, t, now: "")) is { } name)
                {
                    SoundProfiles.Save(_choice, name);
                    Show($"{name} saved");
                }
            }),
            new ButtonAction("Re_name…", () => WithOwnAsync("renamed", async old =>
            {
                if (await _dialogs.AskAsync("Rename sound profile", "_Name", old, t => SoundProfiles.WhyNot(_choice, t, old)) is { } name && name != old)
                {
                    SoundProfiles.Rename(_choice, old, name);
                    Show($"Renamed to {name}");
                }
            })),
            new ButtonAction("_Remove", () => WithOwnAsync("removed", async old =>
            {
                if (await _dialogs.AgreesAsync($"Remove sound profile {old}?", isRisky: true, yes: "Remove"))
                {
                    SoundProfiles.Rename(_choice, old, null);
                    Show($"{old} removed. {SoundProfiles.Current(_choice).Name} is selected");
                }
            })));
        f.Note("The Events tab has every sound of this profile. Changing one of AppleCat's profiles there makes it Custom, and changing your own changes that.");
        f.Keep(() => _choice.ApplyTo(_p));
    });

    private int Volume => _volume is null ? _p.SoundVolume : _volumes[_volume.Value];

    private void FillSounds(bool focuses = false) => _sounds.Fill(
        Sounds.All.Select(i => $"{i.Name}, {(IsOn(i) ? "on" : "off")}{(_files.TryGetValue(i.Event, out var file) ? ", " + Path.GetFileName(file) : "")}. {i.Group}"),
        Math.Max(0, _sounds.Selected), focuses);

    private void WithSound(Action<SoundInfo> act)
    {
        if (_sounds.Selected >= 0)
        {
            act(Sounds.All[_sounds.Selected]);
        }
    }

    private Form SoundEvents() => new("Events", f =>
    {
        f.Add(_sounds);
        string Profile() => "Profile: " + SoundProfiles.Current(_choice).Name;
        var profile = f.Note(Field.Escape(Profile()));
        _sounds.Filled += _ => profile.Text = Profile();
        FillSounds();

        // Changing one of AppleCat's profiles makes it Custom, which nothing in the list tells.
        void Fill(string done, bool isInList = false)
        {
            var before = profile.Text;
            FillSounds(isInList);
            var changed = profile.Text == before ? "" : profile.Text;
            if (!isInList)
            {
                _dialogs.Say(changed.Length > 0 ? $"{done}. {changed}" : done);
            }
            else if (changed.Length > 0)
            {
                _dialogs.Say(changed);
            }
        }

        // From the list its new row is read. A button needs words.
        void Turn(bool isInList) => WithSound(info =>
        {
            SoundProfiles.Turn(_choice, info.Event, !IsOn(info));
            Fill($"{info.Name} {(IsOn(info) ? "on" : "off")}", isInList);
        });
        void TurnAll(bool isOn)
        {
            SoundProfiles.TurnAll(_choice, isOn);
            Fill("All sounds " + (isOn ? "on" : "off"));
        }

        _sounds.Toggled = () => Turn(isInList: true);
        _sounds.Chosen = () =>
        {
            Turn(isInList: true);
            return Task.CompletedTask;
        };
        f.Buttons(
            new ButtonAction("_Turn on or off", () => Turn(isInList: false)),
            new ButtonAction("_Hear", () => WithSound(s => _host.Play(s.Event, SoundThemes.FilesOf(_app.DataFolder, _theme, _files), Volume))),
            new ButtonAction("_Choose file…", ChooseSoundAsync),
            new ButtonAction("Reset to _default", () => WithSound(s =>
            {
                _files.Remove(s.Event);
                Fill("Default sound for " + s.Name);
            })),
            new ButtonAction("_All on", () => TurnAll(true)),
            new ButtonAction("All _off", () => TurnAll(false)));
        var original = new SoundChoice(_p);
        var files = new Dictionary<SoundEvent, string>(_files);
        f.Keep(() =>
        {
            if (_choice.SoundProfile != original.SoundProfile)
            {
                _p.SoundProfile = _choice.SoundProfile;
            }

            ApplyChanges(original.SoundSwitches, _choice.SoundSwitches, _p.SoundSwitches);
            ApplyChanges(original.OwnSoundProfiles, _choice.OwnSoundProfiles, _p.OwnSoundProfiles, static (a, b) => a.SequenceEqual(b));
            ApplyChanges(files, _files, _p.SoundFiles);
        });
    });

    private async Task ChooseSoundAsync()
    {
        if (_sounds.Selected < 0)
        {
            return;
        }

        var info = Sounds.All[_sounds.Selected];
        if (await _dialogs.OpenFileAsync("Sound for " + info.Name, [.. OwnSounds.Kinds]) is not { } file)
        {
            return;
        }

        if (_host.WhyNot(file) is { } problem)
        {
            await _dialogs.TellAsync("That file can't be played: " + problem);
            return;
        }

        _files[info.Event] = file;
        FillSounds();
        _dialogs.Say($"{Path.GetFileName(file)} for {info.Name}");
    }

    /// <summary>The people with a sound of their own.</summary>
    private Form SoundsOfPeople() => new("People", f =>
    {
        List<PersonSound> people = [.. _p.SoundsOfPeople];
        var list = f.Add(_people);
        void Fill(int at, bool focuses = false) => list.Fill(people.Select(p => p.ToString()), at, focuses);
        IReadOnlyList<string> WhoHas(string name) =>
            [.. people.Concat(_p.SoundsOfPeople).Where(p => p.Sound.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(p => p.Who).Distinct(StringComparer.OrdinalIgnoreCase)];
        void Rename(OwnSound sound, string name)
        {
            // The file has its new name even when Settings is cancelled, so what is saved gets it at once.
            OwnSounds.Rename(_app.DataFolder, _p, sound, name);
            people = [.. people.Select(p => p.Sound.Equals(sound.Name, StringComparison.OrdinalIgnoreCase) ? p with { Sound = name } : p)];
            Fill(list.Selected);
            _app.SaveSoon();
        }

        async Task ChangeAsync(PersonSound? old)
        {
            var now = await SoundPages.AskAsync(_dialogs, _host, old, "", HearSound,
                its => people.Exists(p => p != old && p.IsAbout(its)) ? $"{its.Who} has a sound for that already. Change that one, or choose other places" : null);
            if (now is null)
            {
                return;
            }

            if (old is null)
            {
                people.Add(now);
            }
            else
            {
                people[people.IndexOf(old)] = now;
            }

            Fill(people.IndexOf(now), focuses: true);
        }

        Task ChangeSelectedAsync() => people.ElementAtOrDefault(list.Selected) is { } its ? ChangeAsync(its) : Task.CompletedTask;
        void With(Action<PersonSound> act)
        {
            if (people.ElementAtOrDefault(list.Selected) is { } its)
            {
                act(its);
            }
        }

        void Remove() => With(gone =>
        {
            people.RemoveAt(list.Selected);
            Fill(list.Selected, focuses: true);
            _dialogs.Say($"{gone.Who} removed");
        });

        // From the list its new row is read. A button needs words.
        void Turn(bool isInList) => With(its =>
        {
            people[list.Selected] = its with { IsPaused = !its.IsPaused };
            Fill(list.Selected, isInList);
            if (!isInList)
            {
                _dialogs.Say(people[list.Selected].ToString());
            }
        });

        list.Chosen = ChangeSelectedAsync;
        list.Toggled = () => Turn(isInList: true);
        list.Removed = Remove;
        Func<bool> isAny = () => people.Count > 0;
        var buttons = f.Buttons(
            new ButtonAction("A_dd…", () => ChangeAsync(null)),
            new ButtonAction("_Change…", ChangeSelectedAsync) { CanRun = isAny },
            new ButtonAction("_Remove", Remove) { CanRun = isAny },
            new ButtonAction("Turn on or o_ff", () => Turn(isInList: false)) { CanRun = isAny },
            new ButtonAction("_Hear", () => With(p => HearSound(p.Sound))) { CanRun = isAny },
            new ButtonAction("Mana_ge people sounds…", () => _dialogs.ShowAsync(dialogs => SoundPages.Manage(dialogs, _host, HearSound, WhoHas, Rename))));
        list.Filled += _ => buttons.Refresh();
        Fill(0);
        var before = people.ToList();
        f.Keep(() =>
        {
            if (!people.SequenceEqual(before))
            {
                _p.SoundsOfPeople = people;
            }
        });
        f.Check("Hear them from _every buffer, also when other sounds only play for the current one", _p.PersonSoundsEverywhere, v => _p.PersonSoundsEverywhere = v);
        f.Check("Hear them where I _turned sounds off too", _p.PersonSoundsWhereMuted, v => _p.PersonSoundsWhereMuted = v);
        f.Choice("When one of them _mentions me, play", ["The mention sound", "Their sound", "Both"], (int)_p.PersonSoundsOnMention, v => _p.PersonSoundsOnMention = (MentionSound)v);
    });

    private void HearSound(string sound)
    {
        if (!SoundPages.Hear(_host, sound, SoundThemes.FilesOf(_app.DataFolder, _theme, _files), Volume))
        {
            _dialogs.Say($"{sound} is gone");
        }
    }

    /// <summary>The themes. Adding and removing one is done at once, choosing one with OK.</summary>
    private Form Themes() => new("Themes", f =>
    {
        var list = f.Add(new ListField("Sound _theme"));
        var all = new List<SoundTheme?>();
        void Fill(bool focuses)
        {
            all = [null, .. SoundThemes.List(_app.DataFolder)];
            list.Fill(all.Select(t => t is null ? "AppleCat" : $"{t.Title}, {t.Files.Count} sounds{(t.Description.Length > 0 ? ". " + t.Description : "")}"),
                Math.Max(0, all.FindIndex(t => (t?.Id ?? "") == _theme)), focuses);
        }

        Fill(focuses: false);
        list.Changed += () => _theme = list.Selected < 0 ? "" : all[list.Selected]?.Id ?? "";
        async Task TryAsync(Action act)
        {
            try
            {
                act();
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
            {
                await _dialogs.TellAsync(e.Message.TrimEnd('.') + ".");
            }
        }

        f.Buttons(
            new ButtonAction("_Add…", async () =>
            {
                if (await _dialogs.OpenFileAsync("Add a sound theme", "zip") is { } file)
                {
                    await TryAsync(() =>
                    {
                        _theme = SoundThemes.Add(_app.DataFolder, file).Id;
                        Fill(focuses: true);
                    });
                }
            }),
            new ButtonAction("_Hear", () =>
            {
                // A sound that the theme has, and most of them have a mention.
                var files = list.Selected < 0 ? null : all[list.Selected]?.Files;
                var sound = files is null || files.ContainsKey(SoundEvent.Mention) ? SoundEvent.Mention : files.Keys.Min();
                _host.Play(sound, files ?? ImmutableDictionary<SoundEvent, string>.Empty, Volume);
            }),
            new ButtonAction("_Remove", async () =>
            {
                if (list.Selected < 0 || all[list.Selected] is not { } theme)
                {
                    _dialogs.Say("AppleCat's own sounds can't be removed");
                }
                else if (await _dialogs.AgreesAsync($"Remove {theme.Title}?", isRisky: true, yes: "Remove"))
                {
                    await TryAsync(() =>
                    {
                        SoundThemes.Remove(_app.DataFolder, theme);
                        _theme = "";
                        Fill(focuses: true);
                    });
                }
            }),
            new ButtonAction("_Save your sounds as a theme…", SaveThemeAsync),
            new ButtonAction("Chec_k…", async () =>
            {
                // For whoever makes one: what is missing, misnamed or too loud.
                if (list.Selected < 0 || all[list.Selected] is not { } theme)
                {
                    await _dialogs.TellAsync("These are AppleCat's own sounds. Choose a theme that you added.");
                    return;
                }

                await TryAsync(() => _dialogs.ShowText($"Check of {theme.Title}", string.Join('\n', SoundThemeCheck.Of(SoundThemes.FolderOf(_app.DataFolder, theme)).Select(l => l + "."))));
            }));
        f.KeepChanged(() => _theme, v => _p.SoundTheme = v);

        async Task SaveThemeAsync()
        {
            var files = SoundThemes.FilesOf(_app.DataFolder, _theme, _files);
            if (files.Count == 0)
            {
                await _dialogs.TellAsync("Choose your own files on the Events tab first.");
            }
            else if (await _dialogs.AskAsync("Save sound theme", "_Name", "", "_Author", static n => n.Length is 0 || n.Length > SoundThemes.LongestName ? $"Type a name of up to {SoundThemes.LongestName} characters" : null) is var (name, author)
                && await _dialogs.SaveFileAsync("Save sound theme", string.Concat(name.Split(Path.GetInvalidFileNameChars())) + ".zip") is { } path)
            {
                await TryAsync(() =>
                {
                    SoundThemes.Make(path, name, author, "", files);
                    _dialogs.Say($"Theme saved with {files.Count} sounds");
                });
            }
        }
    });

    // ---- Notifications.

    private Form Notifications() => new("System notifications", f =>
    {
        var shows = f.Check("Show system _notifications", _p.ShowsNotifications, v => _p.ShowsNotifications = v);
        f.Check("_Mentions and highlight words", _p.NotifiesMentions, v => _p.NotifiesMentions = v);
        f.Check("_Private messages", _p.NotifiesPrivateMessages, v => _p.NotifiesPrivateMessages = v);
        f.Check("When you are _kicked", _p.NotifiesKicks, v => _p.NotifiesKicks = v);
        f.Check("When a _connection is lost", _p.NotifiesConnection, v => _p.NotifiesConnection = v);
        f.Check("When a network is connected _again", _p.NotifiesReconnects, v => _p.NotifiesReconnects = v);
        f.Check("Errors _from servers and connections", _p.NotifiesErrors, v => _p.NotifiesErrors = v);
        f.Check("When a _login fails", _p.NotifiesFailedLogins, v => _p.NotifiesFailedLogins = v);
        f.Check("When a file _transfer is over", _p.NotifiesFiles, v => _p.NotifiesFiles = v);
        f.Check("When fri_ends come online", _p.NotifiesFriends, v => _p.NotifiesFriends = v);
        f.Check("When friends _go offline", _p.NotifiesFriendsGone, v => _p.NotifiesFriendsGone = v);
        f.Check("_Reactions to your messages", _p.NotifiesReactions, v => _p.NotifiesReactions = v);
        f.Check("Pop up even if a _screen reader has read the message", _p.PopsUpSpoken, v => _p.PopsUpSpoken = v);
        f.Check("While AppleCat is in front too, for _buffers that aren't open", _p.NotifiesInFront, v => _p.NotifiesInFront = v);
        AddOfSystem(f, _host.NotifyFields);
        f.Buttons(new ButtonAction("Send a test not_ification", () => _dialogs.Say((_app.Current?.Network ?? _app.Networks.FirstOrDefault()) is not { } network ? "Add a network first"
            : _app.TryNotification(network) ? "A test notification comes in 5 seconds, with the settings as they were saved last. You can go to another program first"
            : "Notifications are off in the settings as they were saved last")));
        f.Rest(shows);
        f.Number("On servers that don't tell, ask who is online every (minutes)", _p.FriendCheckMinutes, 1, 60, v => _p.FriendCheckMinutes = v);
        f.Number("And ask whether friends are a_way every (minutes, 0 for never)", _p.FriendWhoisMinutes, 0, 1440, v => _p.FriendWhoisMinutes = v);
        if (_host.Attention is { } attention)
        {
            f.Check(attention, _p.FlashesTaskbar, v => _p.FlashesTaskbar = v);
        }

        if (_host.Waiting is { } waiting)
        {
            f.Check(waiting, _p.ShowsWaitingOnTaskbar, v => _p.ShowsWaitingOnTaskbar = v);
        }

        f.Number("Repeat the so_und until read, every (minutes, 0 for never)", _p.RemindMinutes, 0, 1440, v => _p.RemindMinutes = v);
        f.Number("Repeat it at most this many times (_0 for until read)", _p.RemindTimes, 0, 100, v => _p.RemindTimes = v);
    });

    private Form Quiet() => new("Do not disturb", f =>
    {
        f.Check("Set me _away", _p.QuietIsAway, v => _p.QuietIsAway = v);
        f.Check("_Block system notifications", _p.QuietStopsNotifications, v => _p.QuietStopsNotifications = v);
        f.Check("Allow _private messages", _p.QuietAllowsPrivate, v => _p.QuietAllowsPrivate = v);
        f.Lines("Allowed _nicks, one per line", _p.QuietAllowed, v => _p.QuietAllowed = v);
        f.Text("Turn it on every day in these hou_rs, such as 22:00-07:00 (blank for never)", _p.QuietHours, v => _p.QuietHours = v, static t => t.Length > 0 ? DoNotDisturb.WhyNotHours(t) : null);
    });

    // ---- What others get to see.

    private Form Defaults() => new("Quit, part and kick", f =>
    {
        f.Text("_Quit message", _p.QuitMessage, v => _p.QuitMessage = v);
        f.Text("_Part message", _p.PartMessage, v => _p.PartMessage = v);
        f.Text("_Kick message", _p.KickMessage, v => _p.KickMessage = v);
        f.Variables(_dialogs, _app.AllVariables, hasPlace: true);
    });

    private Form Away() => new("Away", f =>
    {
        f.Text("_Away message", _p.AwayMessage, v => _p.AwayMessage = v);
        f.Text("Away m_essage when AppleCat marks me away (blank for the same)", _p.AutoAwayMessage, v => _p.AutoAwayMessage = v);
        f.Text("_Nick while I'm away, such as $N|away (blank to keep mine)", _p.AwayNick, v => _p.AwayNick = string.Concat(v.Where(x => !char.IsWhiteSpace(x))));
        f.Number("Mark me away after (_minutes without keyboard or mouse, 0 for never)", _p.AutoAwayMinutes, 0, 1440, v => _p.AutoAwayMinutes = v);
        f.Check("Mark me away while the computer is _locked", _p.IsAwayWhenLocked, v => _p.IsAwayWhenLocked = v);
        f.Check("Do _both on bouncers too", _p.AutoAwayOnBouncers, v => _p.AutoAwayOnBouncers = v);
        f.Check("Mark me back when I _send a message", _p.ReturnsOnWriting, v => _p.ReturnsOnWriting = v);
        f.Check("Answer _private messages while I'm away, once for each person", _p.AnswersWhenAway, v => _p.AnswersWhenAway = v);
        f.Text("Ans_wer", _p.AwayAnswer, v => _p.AwayAnswer = v);
        f.Text("What chosen channels are told when I _go away", _p.AwayNews, v => _p.AwayNews = v);
        f.Text("What chosen channels are told when I come bac_k", _p.BackNews, v => _p.BackNews = v);
        f.Note("No channel is told until you choose it: in its settings, or with /awaytell there.");
        f.Variables(_dialogs, _app.AllVariables, hasPlace: true);
    });

    private Form AwayLimits() => new("Away limits", f =>
    {
        f.Number("Answer the same person _again after (minutes, 0 for once until I'm back)", _p.AwayAnswerAgainMinutes, 0, 1440, v => _p.AwayAnswerAgainMinutes = v);
        f.Number("Answer at _most (people in a short time)", _p.AwayAnswersAtMost, 1, 100, v => _p.AwayAnswersAtMost = v);
        f.Number("That short time (_seconds)", _p.AwayAnswerSpanSeconds, 1, 3600, v => _p.AwayAnswerSpanSeconds = v);
        f.Number("Answer only messages _newer than (minutes)", _p.AwayAnswerNewerThanMinutes, 1, 1440, v => _p.AwayAnswerNewerThanMinutes = v);
        f.Number("Tell a _channel again that I'm away after (minutes, 0 for every time)", _p.AwayNewsGapMinutes, 0, 1440, v => _p.AwayNewsGapMinutes = v);
        f.Note("Someone who isn't answered because of these limits is when they write again.");
    });

    private Form Private() => new("Privacy", f =>
    {
        f.Check("Sen_d typing notifications", _p.SendsTyping, v => _p.SendsTyping = v);
        f.Check("Send and show _read receipts in private chats", _p.SendsReadReceipts, v => _p.SendsReadReceipts = v);
        f.Check("Have the server hold back private messages from people you _ignore, if it can", _p.IgnoresOnServer, v => _p.IgnoresOnServer = v);
        f.Check("_Offer to log in when NickServ asks who you are", _p.OffersLogin, v => _p.OffersLogin = v);
    });

    private Form Encryption() => new("Encryption", f =>
    {
        f.Choice("_OTR requests", ["Accept from verified nicks, ask about others", "Accept all", "Ignore all"], (int)_p.OtrAnswer, v => _p.OtrAnswer = (OtrAnswer)v);
        f.Check("_Save encrypted messages, as text that anyone with your files can read", _p.KeepsEncrypted, v => _p.KeepsEncrypted = v);
        f.Check("Show the text of encrypted messages in _notifications", _p.NotifiesEncrypted, v => _p.NotifiesEncrypted = v);
        f.Check("Let scripts and _plugins read encrypted buffers", _p.ScriptsReadEncrypted, v => _p.ScriptsReadEncrypted = v);
        f.Check("Read FiSH messages in the older, weaker _ECB form", _p.ReadsFishEcb, v => _p.ReadsFishEcb = v);
        List<string> keys = [.. _app.Networks.Where(n => n.Otr.Fingerprint.Length > 0).Select(n => $"{n.Title}: {n.Otr.Fingerprint}")];
        f.Reading("Your OTR _fingerprints", keys.Count > 0 ? string.Join('\n', keys) : "None yet. A key is made with your first OTR chat");
        if (_app.PasswordChoice is { } secrets)
        {
            // This isn't among the settings, and a new password for it is asked for when this window has closed.
            f.Choice("Secret _storage", [.. secrets.Choices.Select(c => c.Label)], (int)secrets.Storage, v => _ = _app.ChoosePasswordsAsync(v));
        }
    });

    private Form Replies() => new("CTCP replies", f =>
    {
        string[] shown = ["VERSION", "TIME", "USERINFO", "FINGER"];
        foreach (var (name, label) in shown.Zip(["V_ERSION reply (blank for none)", "_TIME reply, such as $Z (blank for none)", "_USERINFO reply (blank for none)", "_FINGER reply (blank for none)"]))
        {
            var value = _p.CtcpReplies.GetValueOrDefault(name) ?? "";
            f.Text(label, value, v =>
            {
                if (v != value)
                {
                    _p.CtcpReplies = _p.CtcpReplies.SetItem(name, v);
                }
            });
        }

        var others = f.Add(new TextField("_Other CTCP replies, one per line, such as SOURCE example.org", CtcpText.Write(_p.CtcpReplies.RemoveRange(shown))) { HasLines = true });
        f.KeepChanged(() => others.Value, v => _p.CtcpReplies = CtcpText.Read(v).SetItems(_p.CtcpReplies.Where(r => shown.Contains(r.Key))));
        f.Variables(_dialogs, _app.AllVariables, hasPlace: false);
    });

    // ---- History and logs.

    private Form History() => new("History", f =>
    {
        f.Check("_Save message history", _p.KeepsHistory, v => _p.KeepsHistory = v);
        _keeping = Amount(f, "Keep _history for", [0, 7, 14, 30, 90, 365, 730], static d => d switch
        {
            0 => "Forever",
            7 => "1 week",
            14 => "2 weeks",
            30 => "1 month",
            90 => "3 months",
            365 => "1 year",
            730 => "2 years",
            _ => $"{d} days",
        }, _p.HistoryDays, v => _p.HistoryDays = v, out _days);
        f.Check("Save _joins, parts, quits and other events", _p.KeepsEvents, v => _p.KeepsEvents = v);
        _eventDays = f.Number("Keep those _events for (days, 0 for as long as messages)", _p.EventDays, 0, 36500, v => _p.EventDays = v);
        _megabytes = f.Number("Largest history (_megabytes, 0 for no limit)", _p.HistoryMegabytes, 0, 1000000, v => _p.HistoryMegabytes = v);
        f.Choice("When a _buffer is closed", ["Keep its history", "Delete its history", "Ask"], (int)_p.ClosedHistory, v => _p.ClosedHistory = (ClosedHistory)v);
        f.Check("Load only messages when going bac_k, without joins, parts and quits", _p.LoadsOnlyMessages, v => _p.LoadsOnlyMessages = v);
        f.Number("Messages to _get from the server after being away (for each buffer, 0 for none)", _p.HistoryFetch, 0, 10000, v => _p.HistoryFetch = v);
        f.Number("_Lines to keep in each open buffer", _p.ScrollbackLines, 200, 100000, v => _p.ScrollbackLines = v);
    });

    private Form Logs() => new("Text logs", f =>
    {
        f.Check("_Log to text files", _p.WritesLogs, v => _p.WritesLogs = v);
        f.Folder(_dialogs, $"Log _folder (blank for {Field.Escape(_app.UsualLogFolder)})", _p.LogFolder, v => _p.LogFolder = v);
        LogNames(f);
        f.Number("Start a new file after (M_B, 0 for no limit)", _p.LogMegabytes, 0, 10000, v => _p.LogMegabytes = v);
        _logDays = f.Number("Delete log files not written to for (d_ays, 0 for never)", _p.LogDays, 0, 36500, v => _p.LogDays = v);
        f.Text("_Timestamp format (blank for none)", _p.LogTime, v => _p.LogTime = v, LogStyle.WhyNotTime);
        f.Levels(_dialogs, "Logged le_vels", _p.LogLevels, v => _p.LogLevels = v);
        f.Check("Log se_rver messages", _p.LogsNetworks, v => _p.LogsNetworks = v);
        f.Check("Log _color and formatting codes", _p.LogsFormatting, v => _p.LogsFormatting = v);
        f.Check("Log _markers for open, close and day changes", _p.LogsMarks, v => _p.LogsMarks = v);
        f.Lines("More logs, _one per line, such as mentions.log HILIGHT", _p.ExtraLogs, v => _p.ExtraLogs = v,
            static t => t.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(l => ExtraLog.Read(l, out var problem) is null ? $"{l}: {problem}" : null).FirstOrDefault(p => p is not null));
    });

    /// <summary>How the text logs are split up. The common ways are lists, and any other is a name with words in braces.</summary>
    private void LogNames(Form f)
    {
        var way = LogStyle.WayOf(_p.LogName);
        var last = way?.Split ?? LogSplit.Conversation;
        var split = f.Choice("Separate log f_iles for each", ["Buffer", "Network", "None (everything in one file)", "Custom"], way is null ? 3 : (int)way.Value.Split);
        var period = f.Choice("Start a _new file", ["Never", "Yearly", "Monthly", "Weekly", "Daily", "Hourly"], (int)(way?.Period ?? LogPeriod.Never));
        var folders = f.Choice("Fol_ders", ["One per network", "One per network and buffer", "None"], (int)(way?.Folders ?? LogFolders.Network));
        var name = f.Text($"File name _pattern, with {LogStyle.AllWords}", _p.LogName, null, LogStyle.WhyNotName);
        var example = f.Add(new TextField("E_xample", "") { IsReadOnly = true });
        bool IsOwn() => split.Value == 3;
        string Name() => IsOwn() ? name.Trimmed : LogStyle.NameFor((LogSplit)split.Value, (LogPeriod)period.Value, (LogFolders)folders.Value);
        void Changed()
        {
            period.IsShown = !IsOwn();
            folders.IsShown = !IsOwn() && split.Value != (int)LogSplit.None;
            name.IsShown = IsOwn();
            example.Value = LogStyle.WhyNotName(Name()) ?? new LogStyle("", Name()).PathOf("Libera", "#cats", DateTimeOffset.Now);
        }

        split.Changed += () =>
        {
            // One's own starts from what was chosen before it.
            if (!IsOwn())
            {
                last = (LogSplit)split.Value;
            }
            else if (LogStyle.WayOf(name.Trimmed) is not null)
            {
                name.Value = LogStyle.NameFor(last, (LogPeriod)period.Value, (LogFolders)folders.Value);
            }

            Changed();
        };
        period.Changed += Changed;
        folders.Changed += Changed;
        name.Changed += Changed;
        Changed();
        f.KeepChanged(() => Name(), v => _p.LogName = v);
    }

    private Form Files() => new("DCC", f =>
    {
        f.Folder(_dialogs, "Download _folder (blank for Downloads)", _p.FileFolder, v => _p.FileFolder = v);
        f.Check("_Let others offer me files", _p.TakesFileOffers, v => _p.TakesFileOffers = v);
        f.Check("_Encrypt DCC files and chats you start", _p.EncryptsDcc, v => _p.EncryptsDcc = v);
        f.Choice("DCC _send mode", ["Automatic", "Active (they connect to you)", "Passive (you connect to them)"], (int)_p.FileWay, v => _p.FileWay = (FileWay)v);
        f.Text("DCC _ports, such as 5000-5010 (blank for any)", _p.FilePorts, v => _p.FilePorts = v,
            static t => t.Length > 0 && FileTransfers.Ports(t) is null ? "Type ports from 1024 to 65535, such as 5000-5010" : null);
        f.Text("DCC IP _address (blank for automatic)", _p.FileAddress, v => _p.FileAddress = v,
            static t => t.Length > 0 && !IPAddress.TryParse(t, out _) ? "Type an address in numbers, such as 203.0.113.5" : null);
    });

    private Form UploadPage() => new("Uploads", f =>
    {
        string[] words = [.. UploadSite.Known, .. UploadSite.Programs, "", UploadSite.None];
        var (another, none) = (words.Length - 2, words.Length - 1);
        var (program, address) = UploadSite.Split(_p.UploadSite);
        var at = address is "" or UploadSite.None ? none : Array.FindIndex(words, w => w.Equals(program ?? address, StringComparison.OrdinalIgnoreCase)) is >= 0 and var known ? known : another;
        var site = f.Choice("_Upload site, for networks that take no files", [.. UploadSite.Choices], at);
        bool IsOwn() => site.Value >= UploadSite.Known.Count && site.Value <= another;
        string Typed(string typed) => !IsOwn() ? words[site.Value] : $"{words[site.Value]} {typed.Trim()}".Trim();
        var own = f.Text("_Address of the site, which starts with https://", IsOwn() ? address : "", null,
            t => !IsOwn() ? null : t.Trim().Length == 0 ? "Type an address that starts with https://" : UploadSite.WhyNot(Typed(t)));
        own.Purpose = TextPurpose.Url;
        f.KeepChanged(() => Typed(own.Value) is var typed && typed == UploadSite.None ? "" : typed, v => _p.UploadSite = v);
        var kept = _app.Secrets.Find(Secrets.UploadKey);
        var shown = UploadSite.KeyFor(_p.UploadSite, kept) ?? "";
        var key = f.Secret("Your _key for the site (blank for none)", shown);
        f.Keep(() =>
        {
            if (key.Value.Trim() != shown)
            {
                _app.Secrets.Keep(Secrets.UploadKey, UploadSite.ToKeep(Typed(own.Value), key.Value));
            }
        });
        var field = f.Text("What the site calls the _file in its form", _p.UploadField, v => _p.UploadField = v);
        var headers = f.Text("_Headers, such as Authorization: Bearer {key}", _p.UploadHeaders, v => _p.UploadHeaders = v, t => site.Value == another ? UploadSite.WhyNotHeaders(t) : null);
        var fields = f.Text("More f_ields of the form, such as expires=24", _p.UploadFields, v => _p.UploadFields = v, t => site.Value == another ? UploadSite.WhyNotFields(t) : null);
        var link = f.Text("Where the _link is in the answer, such as data.url (blank for the first link in it)", _p.UploadLink, v => _p.UploadLink = v, t => site.Value == another ? UploadSite.WhyNotLink(t) : null);
        void Show()
        {
            own.IsShown = IsOwn();
            key.IsShown = site.Value != none && words[site.Value] != "0x0";
            field.IsShown = headers.IsShown = fields.IsShown = link.IsShown = site.Value == another;

            // A key is for one site, so another one starts without it.
            if (key.Value.Trim() == shown)
            {
                key.Value = shown = UploadSite.KeyFor(Typed(own.Value), kept) ?? "";
            }
        }

        site.Changed += Show;
        Show();
        f.Check("U_se the site also where the server takes files", _p.UploadsToSiteFirst, v => _p.UploadsToSiteFirst = v);
        f.Check("_Remove hidden data from JPEG, PNG and GIF pictures you upload, and ask about others that have it", _p.CleansPictures, v => _p.CleansPictures = v);
        f.Buttons(new ButtonAction("I_mport a ShareX file…", async () =>
        {
            if (await _dialogs.OpenFileAsync("Import a ShareX file", ShareXSite.Ending.TrimStart('.')) is not { } path)
            {
                return;
            }

            try
            {
                var its = ShareXSite.Open(path);
                site.Value = another;
                Show();
                (own.Value, field.Value, headers.Value, fields.Value, link.Value) = (its.Address, its.Field, its.Headers, its.Fields, its.Link);

                // Saved also when it is the same key as before, since it is for this site now.
                (shown, key.Value) = ("\0", its.Key);
                await _dialogs.TellAsync($"{its.Says}.\n\nSave the settings to use it.");
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                await _dialogs.TellAsync(e.Message + ".");
            }
        }));
        f.Note("The site gets each file you upload there, and sees your address, or that of your proxy. The key goes to that site only, and is kept with your passwords. What you send to catbox.moe without a key can't be deleted later. Many sites give you a ShareX file with all of this in it.");
    });

    // ---- Keys and aliases.

    private Form NumbersPage() => new("Number keys", f =>
    {
        string[] held = [.. new[] { NumberKeys.Alt, NumberKeys.Ctrl, NumberKeys.AltShift, NumberKeys.CtrlShift }.Select(k => KeyStyle.In(k switch
        {
            NumberKeys.Alt => "Alt",
            NumberKeys.Ctrl => "Ctrl",
            NumberKeys.AltShift => "Alt+Shift",
            _ => "Ctrl+Shift",
        })), "Nothing: the numbers do nothing", .. KeyStyle.OnMac ? (string[])["Command+Option"] : []];
        void Does(string label, MessageAction now, Action<MessageAction> keep) => f.Choice(label, MessageActions.Names, (int)now < MessageActions.Names.Count ? (int)now : 0, v =>
        {
            if (v != (int)now && ((int)now < MessageActions.Names.Count || v > 0))
            {
                keep((MessageAction)v);
            }
        });
        var conversations = f.Choice("_Go to buffers 1 to 10 with a number and", held, (int)_p.ConversationKeys, v => _p.ConversationKeys = (NumberKeys)v);
        var next = NumberKeyUses.Taken(_p, _p.MoreConversationKeys, 3) is null ? _p.MoreConversationKeys : NumberKeys.None;
        var extra = f.Choice("B_uffers 11 to 20 with a number and", held, (int)next, v => _p.MoreConversationKeys = (NumberKeys)v);
        var messages = f.Choice("The newest _messages with a number and", held, (int)_p.MessageKeys, v => _p.MessageKeys = (NumberKeys)v);
        f.Check("/3 goes to buffer 3, an_d so on", _p.HasNumberCommands, v => _p.HasNumberCommands = v);
        Does("Pressed _once", _p.MessageOnce, v => _p.MessageOnce = v);
        Does("Pressed _twice", _p.MessageTwice, v => _p.MessageTwice = v);
        Does("Pressed t_hree times", _p.MessageThrice, v => _p.MessageThrice = v);
        var more = f.Choice("More with the s_ame messages, a number and", held, (int)_p.OtherMessageKeys, v => _p.OtherMessageKeys = (NumberKeys)v);
        Does("Those p_ressed once", _p.OtherMessageOnce, v => _p.OtherMessageOnce = v);
        Does("Those pr_essed twice", _p.OtherMessageTwice, v => _p.OtherMessageTwice = v);
        Does("Tho_se pressed three times", _p.OtherMessageThrice, v => _p.OtherMessageThrice = v);
        KeepApart((conversations, "Buffers 1 to 10"), (extra, "Buffers 11 to 20"), (messages, "The newest messages"), (more, "More with the same messages"));
        f.Keep(() => NumberKeyUses.CheckMore(_p));
        f.Note("If you already use one of the keys for buffers 11 to 20 for a shortcut, you keep the shortcut and these buffers have no number keys.");
        f.Note("Two of them can't have the same keys. When you choose what another one has, they change places. Each press does its own thing at once, so pressing three times does all three.");
    });

    /// <summary>Choosing the keys that another one has makes the two change places, so that no two are ever the same.</summary>
    private void KeepApart(params (ChoiceField Field, string Name)[] all)
    {
        var before = all.ToDictionary(a => a.Field, a => a.Field.Value);
        var isSwapping = false;
        foreach (var (field, _) in all)
        {
            field.Changed += () =>
            {
                if (isSwapping)
                {
                    return;
                }

                var had = before[field];
                if (field.Value != (int)NumberKeys.None && all.FirstOrDefault(a => a.Field != field && a.Field.Value == field.Value) is { Field: { } other } its)
                {
                    isSwapping = true;
                    other.Value = had;
                    isSwapping = false;
                    before[other] = had;
                    _dialogs.Say($"{field.Choices[field.Value]}. {its.Name}: {other.Choices[other.Value]} now");
                }

                before[field] = field.Value;
            };
        }
    }

    /// <summary>Only what has keys. Everything else that could have some is in the list to choose from when adding.</summary>
    private Form KeysPage() => new("Shortcuts", f =>
    {
        var edits = new ShortcutEdits(_host.Actions, _p);
        var all = edits.All;
        var list = f.Add(new ListField("_Keyboard shortcuts") { Empty = "No shortcuts match" });
        Shortcut? Selected() => all.ElementAtOrDefault(list.Selected);
        void Fill(string? at, bool focuses = false)
        {
            var before = list.Selected;
            all = edits.All;
            var wanted = all.ToList().FindIndex(s => s.Keys == at);
            list.Fill(all.Select(s => s.ToString()), wanted < 0 ? before : wanted, focuses);
        }

        async Task ChangeAsync(Shortcut? old)
        {
            if (await ShortcutPages.AskAsync(_dialogs, _host, edits, old) is { } keys)
            {
                Fill(keys, focuses: true);
            }
        }

        Task ChangeSelectedAsync() => Selected() is { } its ? ChangeAsync(its) : Task.CompletedTask;
        void Remove()
        {
            if (Selected() is { } its)
            {
                edits.Remove(its);
                Fill(null, focuses: true);
                _dialogs.Say($"{its} removed");
            }
        }

        async Task ResetAsync()
        {
            if (Selected() is { CanReset: true, Usual: { } usual } its && await ShortcutPages.MayTakeAsync(_dialogs, edits, usual, its.Name, its))
            {
                edits.Bind(its.Does, usual, its);
                Fill(usual, focuses: true);
            }
        }

        async Task ResetAllAsync()
        {
            if (await _dialogs.AgreesAsync("Give every action its usual shortcut again, or none if it has none? Shortcuts for commands stay as they are.", isRisky: true, yes: "Reset"))
            {
                edits.ResetAll();
                Fill(edits.All is [var first, ..] ? first.Keys : null, focuses: true);
            }
        }

        list.Chosen = ChangeSelectedAsync;
        list.Removed = Remove;
        var buttons = f.Buttons(
            new ButtonAction("_Add…", () => ChangeAsync(null)),
            new ButtonAction("_Change…", ChangeSelectedAsync) { CanRun = () => all.Count > 0 },
            new ButtonAction("_Remove", Remove) { CanRun = () => all.Count > 0 },
            new ButtonAction("Reset to _default", ResetAsync) { CanRun = () => Selected()?.CanReset == true },
            new ButtonAction("Reset a_ll…", ResetAllAsync));
        list.Filled += _ => buttons.Refresh();
        list.Changed += buttons.Refresh;
        Fill(null);
        var closed = (int)_p.CloseKey;
        var original = new ShortcutEdits(_host.Actions, _p);
        f.Keep(() =>
        {
            var latest = new ShortcutEdits(_host.Actions, _p);
            var changed = ApplyChanges(original.OfActions, edits.OfActions, latest.OfActions);
            changed |= ApplyChanges(original.OfCommands, edits.OfCommands, latest.OfCommands);
            if (changed)
            {
                _p.Keys = latest.OfActions;
                Shortcuts.SetCommands(_p, ClientKind.Gui, latest.OfCommands);
            }

            // It is another way to change two of them, so it comes after what was done in the list.
            if (_closing is not null && _closing.Value != closed)
            {
                _p.CloseKey = (CloseKey)_closing.Value;
            }
        });
    });

    private Form Aliases() => new("", f =>
    {
        // Keep the spelling of the original name so that changing only its case counts too.
        var original = new Dictionary<string, string>(_app.Settings.Aliases, StringComparer.Ordinal);
        var aliases = new SortedDictionary<string, string>(original, StringComparer.OrdinalIgnoreCase);
        var list = f.Add(new ListField("_Aliases, names of your own for commands") { Empty = "No aliases" });
        void Fill(string? at, bool focuses) => list.Fill(
            aliases.Select(a => $"/{a.Key}: {(Commands.HasSecret(a.Value) ? "has a password in it" : a.Value)}"),
            at is null ? Math.Max(0, list.Selected) : aliases.Keys.ToList().FindIndex(k => k.Equals(at, StringComparison.OrdinalIgnoreCase)), focuses);
        async Task ChangeAsync(string? old)
        {
            var (name, text) = ("", "");
            if (!await _dialogs.ShowAsync(_ => Pages.Of(old is null ? "Add alias" : "Change alias", form =>
            {
                form.Note("$* is all that you type after the name, $0 the first word of it, and $1- all from the second on. A ; goes between commands. /variables lists what else can be in it.");
                form.Text("_Name, such as hi", old ?? "", v => name = v.TrimStart('/'), t => WhyNotAlias(t.TrimStart('/'), aliases.Keys, old));
                form.Text("_Command, such as /me waves at $*", old is null ? "" : aliases[old], v => text = v, Parts.Needed);
            })))
            {
                return;
            }

            if (old is not null)
            {
                aliases.Remove(old);
            }

            aliases[name] = text;
            Fill(name, focuses: true);
        }

        string? Selected() => list.Selected < 0 ? null : aliases.Keys.ElementAtOrDefault(list.Selected);
        Task ChangeSelectedAsync()
        {
            if (Selected() is { } alias)
            {
                return ChangeAsync(alias);
            }

            _dialogs.Say("No alias selected");
            return Task.CompletedTask;
        }

        void Remove()
        {
            if (Selected() is { } gone)
            {
                aliases.Remove(gone);
                Fill(null, focuses: true);
                _dialogs.Say($"Removed {gone}");
            }
        }

        Fill(null, focuses: false);
        list.Chosen = ChangeSelectedAsync;
        list.Removed = Remove;
        f.Buttons(
            new ButtonAction("A_dd…", () => ChangeAsync(null)),
            new ButtonAction("_Change…", ChangeSelectedAsync),
            new ButtonAction("_Remove", Remove),
            new ButtonAction("Restore de_faults", () =>
            {
                var count = DefaultAliases.Restore(aliases);
                Fill(null, focuses: false);
                _dialogs.Say(count == 0 ? "None of the default aliases is gone" : $"{Wording.Count(count, "alias", "aliases")} back");
            }));
        f.Keep(() =>
        {
            var latest = new Dictionary<string, string>(_app.Settings.Aliases, StringComparer.OrdinalIgnoreCase);
            if (ApplyChanges(original, new Dictionary<string, string>(aliases, StringComparer.Ordinal), latest))
            {
                _app.Settings.Aliases = new Dictionary<string, string>(latest);
                _app.SaveSoon();
            }
        });
    });

    /// <summary>What is wrong with the name of an alias, or null. The one of another alias is taken.</summary>
    internal static string? WhyNotAlias(string name, IEnumerable<string> taken, string? now) => Commands.AliasProblem(name)
        ?? (taken.FirstOrDefault(t => t.Equals(name, StringComparison.OrdinalIgnoreCase) && !t.Equals(now, StringComparison.OrdinalIgnoreCase)) is { } other
            ? $"There is an alias {other} already. Type another name, or change that one" : null);

    /// <summary>What matters most at the start. The rest is in the settings.</summary>
    public static Pages FirstSteps(SettingsHost host, IDialogs dialogs)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(dialogs);
        var (app, p) = (host.App, host.App.Preferences);
        var problems = new List<string>();
        Pages? pages = null;
        var old = app.UsualNick;
        TextField nick = null!;
        pages = Pages.Of("Set up AppleCat", f =>
        {
            nick = f.Text("_Nick", old, v =>
            {
                if (v.Length > 0)
                {
                    if (old.Length > 0)
                    {
                        app.ChangeUsualNick(old, v);
                    }

                    app.UseNick(v);
                }
            }, static n => n.Length > 0 ? Nicks.WhyDoubtful(n).Problem : null);
            nick.Purpose = TextPurpose.UserName;
            f.Choice("_Theme", ["Same as the system", "Light", "Dark"], (int)p.Theme, v => p.Theme = (ThemeChoice)v);
            Amount(f, "Text si_ze", [100, 125, 150, 200, 250, 300], Percentage, (int)Math.Round(p.TextScale * 100), v => p.TextScale = v / 100d, out _);
            f.Choice("_Message layout", ["Nick and message in one line", "Nicks in a column", "Nick above the messages", "Custom"], (int)p.Layout, v => p.Layout = (MessageLayout)v);
            f.Check("_Speech (with a screen reader)", p.Speaks, v => p.Speaks = v);
            f.Check("Speak incoming messages when AppleCat is in the _background", p.SpeaksInBackground, v => p.SpeaksInBackground = v);
            List<SoundProfile> profiles = [.. SoundProfiles.List(p)];
            var now = p.PlaysSounds ? 1 + profiles.FindIndex(s => s.Name == SoundProfiles.Current(p).Name) : 0;
            f.Choice("S_ounds", ["None", .. profiles.Select(s => s.ToString())], now, v =>
            {
                if (v != now)
                {
                    p.PlaysSounds = v > 0;
                    if (v > 0)
                    {
                        SoundProfiles.Use(p, profiles[v - 1].Name);
                    }
                }
            });
            f.Check("Save message _history on this computer", p.KeepsHistory, v => p.KeepsHistory = v);
            if (app.MayCheckForUpdates)
            {
                // Settings has a schedule for each. Others than these two are told, and stay until this is changed.
                List<string> checks = ["Never", "Once a day"];
                var isSame = !host.UpdatesItself || p.UpdateCheck == p.ExtensionCheck;
                var at = isSame ? p.ExtensionCheck switch { UpdateCheck.Never => 0, UpdateCheck.Daily => 1, _ => 2 } : 2;
                if (at == 2)
                {
                    checks.Add(isSame ? _often[(int)p.ExtensionCheck] : $"AppleCat: {_often[(int)p.UpdateCheck].ToLowerInvariant()}, scripts and plugins: {_often[(int)p.ExtensionCheck].ToLowerInvariant()}".Replace("applecat starts", "AppleCat starts", StringComparison.Ordinal));
                }

                f.Choice(host.UpdatesItself ? "Check for _updates of AppleCat, scripts and plugins" : "Check for _updates of scripts and plugins", checks, at, v =>
                {
                    if (v != at)
                    {
                        p.ExtensionCheck = v == 0 ? UpdateCheck.Never : UpdateCheck.Daily;
                        p.UpdateCheck = host.UpdatesItself ? p.ExtensionCheck : p.UpdateCheck;
                    }
                });
            }

            if (host.Tray is { } tray)
            {
                f.Check($"_Keep running in the {tray} when closed", p.KeepsRunning, v => p.KeepsRunning = v);
            }

            System(f, host, problems, () => pages?.IsClosed == true);
        }, problems: problems);
        pages.MayAccept = async () =>
        {
            var asked = nick.Trimmed;
            return asked == old || Nicks.WhyDoubtful(asked).Question is not { } question
                || (await dialogs.AgreesAsync(question, yes: "Use nick") && !pages.IsClosed && nick.Trimmed == asked);
        };
        return pages;
    }
}
