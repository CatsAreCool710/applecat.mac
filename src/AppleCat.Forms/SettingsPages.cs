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

namespace AppleCat.Forms;

/// <summary>Something that the system remembers, and not our settings, such as starting when the user logs in.</summary>
/// <param name="Write">Gives what went wrong, or null.</param>
public sealed record SystemSwitch(string Label, Func<bool> Read, Func<bool, string?> Write);

/// <summary>What the settings need of the program that shows them.</summary>
public sealed record SettingsHost(ChatApp App, IReadOnlyList<AppAction> Actions)
{
    public Action<SoundEvent, IReadOnlyDictionary<SoundEvent, string>, int> Play { get; init; } = static (_, _, _) => { };

    /// <summary>What is wrong with a sound file, or null.</summary>
    public Func<string, string?> WhyNotSound { get; init; } = static _ => null;

    public IReadOnlyList<SystemSwitch> Switches { get; init; } = [];

    public IReadOnlyList<string> Fonts { get; init; } = [];

    /// <summary>Where the system shows that a program is running without a window. Null when it doesn't.</summary>
    public string? Tray { get; init; }

    /// <summary>What asks for the user's attention without a sound, such as "_Flash the taskbar button". Null for nothing.</summary>
    public string? Attention { get; init; }

    /// <summary>What shows how many messages wait, such as "Show how many wait _on the taskbar button". Null for nothing.</summary>
    public string? Waiting { get; init; }

    /// <summary>What this system's windows can do besides.</summary>
    public WindowTraits Traits { get; init; }

    /// <summary>The system's own voice, or null when there is none.</summary>
    public VoiceChoice? Voice { get; init; }

    /// <summary>The spelling can be checked.</summary>
    public bool HasSpelling { get; init; }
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
}

/// <summary>The voices to choose from, and what lets one of them speak with a speed and volume.</summary>
public sealed record VoiceChoice(IReadOnlyList<string> Names, Action<string, int, int> Try)
{
    public const string Example = "ann: hello, this is how messages sound";
}

/// <summary>Everything the user can choose. Nothing changes until it is accepted.</summary>
public sealed class SettingsPages
{
    private static readonly string[] TimePlaces = ["None", "Before the message", "After the message"];

    /// <summary>All but none, which is what the switch above is for.</summary>
    private static readonly SoundPreset[] Presets = [.. Enum.GetValues<SoundPreset>().Skip(1)];

    private readonly SettingsHost _host;
    private readonly IDialogs _dialogs;
    private readonly ChatApp _app;
    private readonly Preferences _p;
    private readonly Pages _pages;

    /// <summary>What the preview shows at once.</summary>
    private readonly List<Action<Preferences>> _looks = [];
    private readonly PreviewField _preview;

    private readonly Dictionary<SoundEvent, bool> _switches;
    private readonly Dictionary<SoundEvent, string> _files;
    private readonly ListField _sounds = new("Sound _events");
    private ChoiceField? _volume;
    private ChoiceField? _zoom;
    private int[] _volumes = [];
    private string _theme;

    private SettingsPages(SettingsHost host, IDialogs dialogs, string start)
    {
        (_host, _dialogs, _app, _p) = (host, dialogs, host.App, host.App.Preferences);
        (_switches, _files, _theme) = (new(_p.SoundSwitches), new(_p.SoundFiles), _p.SoundTheme);
        _preview = new(() =>
        {
            var preferences = new Settings { Preferences = _p }.Copy().Preferences;
            _looks.ForEach(l => l(preferences));
            return preferences;
        });
        _pages = new("Settings") { Start = start };
        Form[] typing = _host.HasSpelling ? [Typing(), Spelling()] : [Typing()];
        _pages.Add("General", [Program(), .. typing]);
        _pages.Add("Appearance", Look(), List(), Times(), NickList());
        _pages.Add("Accessibility", [Vision(), Hearing(), .. _host.Voice is { } voice ? [Voice(voice)] : Array.Empty<Form>()]);
        _pages.Add("Messages", Filters(), Places(), Routes(), Copies());
        _pages.Add("Speech", Speech(), Spoken(), ReadLists());
        _pages.Add("Sounds", SoundsPage(), SoundEvents(), Themes());
        _pages.Add("Notifications", Notifications(), Quiet());
        _pages.Add("Default messages", Defaults(), Replies());
        _pages.Add("History and logs", History(), Logs());
        _pages.Add("File transfers", Files());
        _pages.Add("Keyboard shortcuts", KeysPage());
        _pages.Add("Aliases", Aliases());
        foreach (var extension in _app.Extensions.Loaded.Where(e => e.OwnSettings.Count > 0))
        {
            AddPage(extension);
        }
    }

    /// <param name="start">The category to open at.</param>
    public static Pages Make(SettingsHost host, IDialogs dialogs, string start = "")
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(dialogs);
        return new SettingsPages(host, dialogs, start)._pages;
    }

    // ---- Those of scripts and plugins, which look like all the others.

    private void AddPage(Extension extension) => _pages.Add(extension.Title, [.. extension.OwnSettings.GroupBy(s => s.Tab).Select(tab =>
    {
        var f = new Form(tab.Key.Length > 0 ? tab.Key : "Settings");
        foreach (var setting in tab)
        {
            AddSetting(f, extension, setting);
        }

        return f;
    })]);

    private void AddSetting(Form f, Extension extension, ExtensionSetting setting)
    {
        var value = extension.Read(setting);
        var label = Field.Escape(setting.Label);

        // One that wasn't touched here stays as it is, also when a command changed it meanwhile.
        void Keep(string now)
        {
            if (now != value)
            {
                extension.Change(setting, now);
            }
        }

        switch (setting.Kind)
        {
            case ExtensionSettingKind.Switch:
                f.Check(label, value == "on", v => Keep(v ? "on" : "off"));
                break;
            case ExtensionSettingKind.Choice:
                var names = setting.ChoiceLabels.Length == setting.Choices.Length ? setting.ChoiceLabels : setting.Choices;
                f.Choice(label, names, setting.Choices.IndexOf(value), v => Keep(setting.Choices[v]));
                break;
            case ExtensionSettingKind.Secret:
                var secret = f.Secret(label, value);
                f.Keep(() => Keep(secret.Value));
                break;
            default:
                var text = f.Add(new TextField(label, value) { HasLines = setting.Kind == ExtensionSettingKind.Lines, WhyNot = t => extension.WhyNot(setting, t) });
                f.Keep(() => Keep(text.Trimmed));
                if (setting.HasVariables)
                {
                    f.Variables(_dialogs, _app.AllVariables, hasPlace: true);
                }

                break;
        }
    }

    // ---- What the preview shows.

    private void Keep(Form f, Action<Preferences> look)
    {
        _looks.Add(look);
        f.Keep(() => look(_p));
    }

    private ChoiceField Pick(Form f, string label, IReadOnlyList<string> choices, int value, Action<Preferences, int> keep)
    {
        var field = f.Choice(label, choices, value);
        Keep(f, p => keep(p, field.Value));
        field.Changed += _preview.Refresh;
        return field;
    }

    private void Tick(Form f, string label, bool value, Action<Preferences, bool> keep)
    {
        var field = f.Check(label, value);
        Keep(f, p => keep(p, field.Value));
        field.Changed += _preview.Refresh;
    }

    /// <summary>One that was set with a command and lies between these stays, unless another is chosen.</summary>
    private void Percent(Form f, string label, int[] choices, int value, Action<Preferences, int> keep)
    {
        var at = Array.IndexOf(choices, choices.MinBy(c => Math.Abs(c - value)));
        Pick(f, label, [.. choices.Select(Percentage)], at, (p, v) =>
        {
            if (v != at)
            {
                keep(p, choices[v]);
            }
        });
    }

    private static string Percentage(int value) => (value / 100.0).ToString("P0", CultureInfo.CurrentCulture);

    /// <summary>A number to pick. One that was set with a command and isn't in the list is put in it.</summary>
    private static ChoiceField Amount(Form f, string label, int[] values, Func<int, string> name, int value, Action<int> keep, out int[] all)
    {
        int[] listed = values.Contains(value) ? values : [.. values.Append(value).Order()];
        all = listed;
        return f.Choice(label, [.. listed.Select(name)], Array.IndexOf(listed, value), v => keep(listed[v]));
    }

    // ---- General.

    private Form Program()
    {
        var f = new Form("Program");
        if (_host.Tray is { } tray)
        {
            f.Check($"_Keep running in the {tray} when closed", _p.KeepsRunning, v => _p.KeepsRunning = v);
        }

        f.Check("_Ask before exiting while connected", _p.AsksBeforeExit, v => _p.AsksBeforeExit = v);
        System(f, _host, _dialogs);
        if (_app.MayCheckForUpdates)
        {
            f.Choice("Check for _updates", ["Never", "At start", "Once a day", "Once a week"], (int)_p.UpdateCheck, v => _p.UpdateCheck = (UpdateCheck)v);
            f.Check("Check for updates of scri_pts and plugins too", _p.ChecksExtensions, v => _p.ChecksExtensions = v);
        }

        f.Choice("_OTR requests", ["Accept from verified nicks, ask about others", "Accept all", "Ignore all"], (int)_p.OtrAnswer, v => _p.OtrAnswer = (OtrAnswer)v);
        return f;
    }

    /// <summary>What the system remembers. It is only touched when it was changed.</summary>
    private static void System(Form f, SettingsHost host, IDialogs dialogs)
    {
        foreach (var one in host.Switches)
        {
            var value = one.Read();
            f.Check(one.Label, value, v =>
            {
                if (v != value && one.Write(v) is { } problem)
                {
                    _ = dialogs.TellAsync(problem);
                }
            });
        }
    }

    private Form Typing()
    {
        var f = new Form("Typing");
        f.Check("_Tab completion", _p.TabCompletes, v => _p.TabCompletes = v);
        f.Text("After a completed _nick, such as : or ,", _p.NickSuffix, v => _p.NickSuffix = v, static t => t.Length > 5 ? "Type up to 5 characters" : null);
        f.Check("Turn names such as :_heart: into emoji", _p.WritesEmoji, v => _p.WritesEmoji = v);
        f.Choice("Emoji s_kin tone", [.. Enum.GetValues<SkinTone>().Select(t => t == SkinTone.None ? "None" : $"{SkinTones.NameOf(t)} {SkinTones.Apply("\U0001F44B", t)}")], (int)_p.SkinTone, v => _p.SkinTone = (SkinTone)v);
        f.Check("Start _replies with the nick they are for", _p.NamesInReplies, v => _p.NamesInReplies = v);
        f.Check("_Quote the message in replies (for older clients)", _p.QuotesReplies, v => _p.QuotesReplies = v);
        f.Check("_Separate input history for each conversation", _p.KeepsSentApart, v => _p.KeepsSentApart = v);
        f.Number("Ask before sending this many _lines or more (0 for never)", _p.PasteAsksFrom, 0, 1000, v => _p.PasteAsksFrom = v);
        f.Check("Sen_d typing notifications", _p.SendsTyping, v => _p.SendsTyping = v);
        f.Check("Ask about _Caps Lock after a message in capitals", _p.ChecksCapsLock, v => _p.ChecksCapsLock = v);
        f.Check("End _away when you send a message", _p.ReturnsOnWriting, v => _p.ReturnsOnWriting = v);
        return f;
    }

    private Form Spelling()
    {
        var f = new Form("Spelling");
        f.Check("_Check spelling", _p.ChecksSpelling, v => _p.ChecksSpelling = v);
        f.Text("_Language, such as en-US (blank for the system's language)", _p.SpellingLanguage, v => _p.SpellingLanguage = v);
        f.Lines("_Dictionary, one word per line", _p.SpellingWords, v => _p.SpellingWords = v);
        return f;
    }

    // ---- Appearance.

    private Form Look()
    {
        var f = new Form("Window");
        f.Choice("_Theme", ["Same as the system", "Light", "Dark"], (int)_p.Theme, v => _p.Theme = (ThemeChoice)v);
        _zoom = Amount(f, "_Zoom", [80, 90, 100, 110, 125, 150, 175, 200, 250, 300, 400], Percentage, (int)Math.Round(_p.TextScale * 100), v => _p.TextScale = v / 100d, out _);
        f.Check("Sho_w topic bar", _p.ShowsTopic, v => _p.ShowsTopic = v);
        f.Check("Show stat_us bar", _p.ShowsStatusBar, v => _p.ShowsStatusBar = v);
        if (Has(WindowTraits.OnTop))
        {
            f.Check("_Always on top of other programs", _p.StaysOnTop, v => _p.StaysOnTop = v);
        }

        return f;
    }

    // ---- Accessibility.

    private bool Has(WindowTraits trait) => (_host.Traits & trait) != 0;

    private Form Vision()
    {
        var f = new Form("Vision");

        // The same setting as under Appearance, where others look for it. One follows the other.
        var zoom = f.Choice("_Zoom", _zoom!.Choices, _zoom.Value);
        zoom.Changed += () => _zoom.Value = zoom.Value;
        _zoom.Changed += () => zoom.Value = _zoom.Value;
        Tick(f, "_High contrast", _p.HasHighContrast, (p, v) => p.HasHighContrast = v);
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

        return f;
    }

    private Form Hearing()
    {
        var f = new Form("Hearing");
        f.Check("Sho_w sound names in the status bar", _p.ShowsSounds, v => _p.ShowsSounds = v);
        if (Has(WindowTraits.Frame))
        {
            f.Check("Show a _frame around the window for mentions and private messages", _p.FlashesWindow, v => _p.FlashesWindow = v);
        }

        return f;
    }

    private Form Voice(VoiceChoice voice)
    {
        var f = new Form("System voice");
        f.Check("_Use the system's voice when no screen reader is running", _p.UsesWindowsVoice, v => _p.UsesWindowsVoice = v);

        // One that isn't here stays as it is: the settings can come from another computer.
        string[] names = ["Default", .. voice.Names.Append(_p.Voice).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
        string Named(int at) => at <= 0 ? "" : names[at];
        var which = f.Choice("_Voice", names, Array.FindIndex(names, n => n.Equals(_p.Voice, StringComparison.OrdinalIgnoreCase)), v => _p.Voice = Named(v));
        int[] steps = [0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100];
        var speed = Amount(f, "_Speed", steps, Percentage, _p.VoiceSpeed, v => _p.VoiceSpeed = v, out var speeds);
        var volume = Amount(f, "V_olume", steps, Percentage, _p.VoiceVolume, v => _p.VoiceVolume = v, out var volumes);
        f.Buttons(new ButtonAction("_Try the voice", () => voice.Try(Named(which.Value), speeds[speed.Value], volumes[volume.Value])));
        return f;
    }

    private Form List()
    {
        var f = new Form("Message list");
        f.Add(_preview);
        var layout = Pick(f, "_Layout", ["Nick and message in one line", "Nicks in a column", "Nick above the messages", "Custom"], (int)_p.Layout, (p, v) => p.Layout = (MessageLayout)v);
        var formats = _p.ListFormats;
        Keep(f, p => p.ListFormats = formats.Copy());
        f.Formats(_dialogs, "Custom layo_ut…", SpeechFormats.List, () => formats, v =>
        {
            formats = v;
            _preview.Refresh();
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
        string[] fonts = ["Default", .. _host.Fonts.Append(_p.Font).Where(n => n.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)];
        Pick(f, "_Font", fonts, Array.FindIndex(fonts, n => n.Equals(_p.Font, StringComparison.OrdinalIgnoreCase)), (p, v) => p.Font = v == 0 ? "" : fonts[v]);
        Pick(f, "_Spacing", ["Tight", "Normal", "Relaxed"], (int)_p.Spacing, (p, v) => p.Spacing = (MessageSpacing)v);
        Percent(f, "Line _height", [100, 115, 125, 150, 175, 200, 250], _p.LineHeight, (p, v) => p.LineHeight = v);
        Tick(f, "_Dividers between messages", _p.HasDividers, (p, v) => p.HasDividers = v);
        Tick(f, "Shade e_very other message", _p.ShadesRows, (p, v) => p.ShadesRows = v);
        AddColors(f);
        Tick(f, "Color _nicks", _p.ColorsNicks, (p, v) => p.ColorsNicks = v);
        Tick(f, "Color rol_es", _p.ColorsRoles, (p, v) => p.ColorsRoles = v);
        Tick(f, "Color _joins, parts and quits", _p.ColorsEvents, (p, v) => p.ColorsEvents = v);
        Tick(f, "Show colors that others _put in messages", _p.ShowsColors, (p, v) => p.ShowsColors = v);
        Tick(f, "Show forma_tting (bold, italics, underline)", _p.ShowsFormatting, (p, v) => p.ShowsFormatting = v);
        f.Choice("_Return to the list at", ["Last position", "Newest message"], _p.ListStartsAtNewest ? 1 : 0, v => _p.ListStartsAtNewest = v == 1);
        return f;
    }

    private void AddColors(Form f)
    {
        var colors = new Dictionary<string, string>(_p.Colors);
        Keep(f, p => p.Colors = new(colors));
        f.Buttons(new ButtonAction("Message _colors…", async () =>
        {
            var changed = new Preferences { Colors = new(colors) };
            if (await _dialogs.ShowAsync(_ => Pages.Of("Message colors", form =>
            {
                form.Note("Type a color as a name, such as orange, or a number, such as #FF8800. One that is hard to read on the background is made lighter or darker.");
                foreach (var color in ChatColors.All)
                {
                    form.Text($"{Field.Escape(color.Label)} (blank for default)", colors.GetValueOrDefault(color.Name, ""), v => ChatColors.Set(changed, color.Name, v),
                        t => ChatColors.Set(new Preferences(), color.Name, t));
                }
            })))
            {
                colors = changed.Colors;
                _preview.Refresh();
            }
        }));
    }

    private Form Times()
    {
        var f = new Form("Timestamps");
        f.Choice("_Read in the message list", TimePlaces, (int)_p.ListTime, v => _p.ListTime = (TimePlace)v);
        Pick(f, "Show _on screen", TimePlaces, (int)_p.ShownTime, (p, v) => p.ShownTime = (TimePlace)v);
        var now = DateTimeOffset.Now;
        string Sample(TimeFormat format) => Wording.Time(now, format, false, "");
        var format = f.Choice("_Format", ["System default, " + Sample(TimeFormat.System), "24-hour, " + Sample(TimeFormat.Hours24), "12-hour, " + Sample(TimeFormat.Hours12), "Custom"],
            (int)_p.TimeFormat, v => _p.TimeFormat = (TimeFormat)v);
        var pattern = f.Text("Custom _pattern, such as HH:mm:ss", _p.TimePattern, v => _p.TimePattern = v, static t => t.Length > 0 ? LogStyle.WhyNotTime(t) : null);
        void ShowPattern() => pattern.IsShown = format.Value == (int)TimeFormat.Custom;
        format.Changed += ShowPattern;
        ShowPattern();
        f.Check("Show s_econds", _p.TimeHasSeconds, v => _p.TimeHasSeconds = v);
        f.Check("_Use this computer's clock for new messages (if the server's is wrong)", _p.UsesOwnClock, v => _p.UsesOwnClock = v);
        Pick(f, "_Brackets", ["None", "Square brackets", "Parentheses", "Angle brackets"], (int)_p.TimeBrackets, (p, v) => p.TimeBrackets = (Brackets)v);
        Tick(f, "Show on screen only when the time c_hanges", _p.ShowsTimeOnce, (p, v) => p.ShowsTimeOnce = v);
        f.Check("Show _day changes", _p.ShowsDays, v => _p.ShowsDays = v);
        f.Levels(_dialogs, "_Timestamp levels", _p.TimeLevels, v => _p.TimeLevels = v);
        return f;
    }

    private Form NickList()
    {
        var f = new Form("Nick list");
        f.Check("Show _nick list", _p.ShowsPeople, v => _p.ShowsPeople = v);
        Percent(f, "Text _size", [50, 75, 90, 100, 110, 125, 150, 175, 200], _p.NickListSize, (p, v) => p.NickListSize = v);
        f.Choice("Ro_les (op, bot and so on)", ["None", "Signs, @ann", "Words, ann (op)", "Icons"], (int)_p.NickListRoles, v => _p.NickListRoles = (RoleStyle)v);
        return f;
    }

    // ---- Messages.

    private Form Filters()
    {
        var f = new Form("Highlights and filters");
        f.Lines("_Highlight words, one per line (* is a wildcard)", _p.MentionWords, v => _p.MentionWords = v);
        f.Check("My _nick counts only at the start of a message", _p.IsNickAtStartOnly, v => _p.IsNickAtStartOnly = v);
        f.Note("For a nick that is also a common word. Otherwise it counts anywhere, as a whole word.");
        f.Lines("Message _filters, one per line (* is a wildcard)", _p.Filters, v => _p.Filters = v);
        f.Levels(_dialogs, "Hidden le_vels", _p.HiddenLevels, v => _p.HiddenLevels = v);
        f.Levels(_dialogs, "_Unread levels", _p.ActivityLevels, v => _p.ActivityLevels = v);
        f.Check("Hide _joins, parts, quits and nick changes from inactive nicks", _p.HidesIdleTraffic, v => _p.HidesIdleTraffic = v);
        f.Number("Inactive after (_minutes)", _p.IdleMinutes, 1, 1440, v => _p.IdleMinutes = v);
        return f;
    }

    private Form Places()
    {
        var f = new Form("Channels and private chats");
        f.Heading("Channels");
        f.Check("_Go to a channel when you join it", _p.GoesToJoined, v => _p.GoesToJoined = v);
        f.Check("_List nicks when you join a channel", _p.ListsNicksOnJoin, v => _p.ListsNicksOnJoin = v);
        f.Check("S_how /names in columns", _p.ListsNicksInColumns, v => _p.ListsNicksInColumns = v);
        f.Check("Join channels when _invited", _p.JoinsOnInvite, v => _p.JoinsOnInvite = v);
        f.Check("_Rejoin a channel after being kicked", _p.RejoinsAfterKick, v => _p.RejoinsAfterKick = v);
        f.Check("Show hosts in joins, parts and _quits", _p.ShowsHosts, v => _p.ShowsHosts = v);
        f.Check("Show in channels when people go away and come bac_k", _p.ShowsAway, v => _p.ShowsAway = v);
        f.Choice("_Ban by default", Parts.BanKinds, (int)_p.BanType, v => _p.BanType = (Irc.Protocol.BanKind)v);
        f.Heading("Private chats");
        f.Check("_Open a private chat when you use /msg", _p.OpensOwnChats, v => _p.OpensOwnChats = v);
        f.Levels(_dialogs, "Levels that open a _private chat", _p.ChatLevels, v => _p.ChatLevels = v);
        f.Number("_Close inactive private chats after (minutes, 0 for never)", _p.ChatsCloseAfter, 0, 525600, v => _p.ChatsCloseAfter = v);
        return f;
    }

    private Form Routes()
    {
        var f = new Form("Routing");
        f.Choice("Show _errors in", Parts.Routes, (int)_p.ErrorsGo, v => _p.ErrorsGo = (RoutePlace)v);
        f.Choice("Also show _channel errors in", Parts.ErrorRoutes, (int)_p.ChannelErrorsGo, v => _p.ChannelErrorsGo = (RoutePlace)v);
        f.Choice("Show _invites in", Parts.Routes, (int)_p.InvitesGo, v => _p.InvitesGo = (RoutePlace)v);
        f.Choice("Show _wallops in", Parts.Routes, (int)_p.WallopsGo, v => _p.WallopsGo = (RoutePlace)v);
        f.Check("Show message of the _day (MOTD)", _p.ShowsMessageOfTheDay, v => _p.ShowsMessageOfTheDay = v);
        f.Check("Prefer windows by _level over the channel or private chat", _p.ChecksLevelFirst, v => _p.ChecksLevelFirst = v);
        f.Levels(_dialogs, "Default window level_s", _p.DefaultLevels, v => _p.DefaultLevels = v);
        return f;
    }

    private Form Copies()
    {
        var f = new Form("Copying");
        var ways = Wording.CopyFormats;
        var now = _p.CopyFormat.Length == 0 ? ways[0].Format : _p.CopyFormat;
        var at = ways.ToList().FindIndex(w => w.Format == now);
        var way = f.Choice("Copy _messages as", [.. ways.Select(w => w.Name), "Custom"], at < 0 ? ways.Length : at);
        var own = f.Text("C_ustom copy format, such as {nick}: {message}", now, null, SpeechFormats.WhyNot);
        void ShowOwn() => own.IsShown = way.Value == ways.Length;
        way.Changed += ShowOwn;
        ShowOwn();
        f.Keep(() => _p.CopyFormat = own.IsShown ? own.Trimmed : way.Value == 0 ? "" : ways[way.Value].Format);
        return f;
    }

    // ---- Speech.

    private Form Speech()
    {
        var f = new Form("What is spoken");
        f.Check("_Speech", _p.Speaks, v => _p.Speaks = v);
        f.Check("Speak incoming messages when AppleCat is in the _background", _p.SpeaksInBackground, v => _p.SpeaksInBackground = v);
        f.Check("Messages in the _current conversation", _p.SpeaksOpenConversation, v => _p.SpeaksOpenConversation = v);
        f.Check("Messages in _other channels", _p.SpeaksOtherChannels, v => _p.SpeaksOtherChannels = v);
        f.Check("_Mentions", _p.SpeaksMentions, v => _p.SpeaksMentions = v);
        f.Check("_Private messages", _p.SpeaksPrivateMessages, v => _p.SpeaksPrivateMessages = v);
        f.Check("Your o_wn messages", _p.SpeaksOwnMessages, v => _p.SpeaksOwnMessages = v);
        f.Check("Reactio_ns", _p.SpeaksReactions, v => _p.SpeaksReactions = v);
        f.Check("Connec_tion status", _p.SpeaksConnection, v => _p.SpeaksConnection = v);
        f.Check("_Friends going online and offline", _p.SpeaksFriends, v => _p.SpeaksFriends = v);
        f.Check("Topic when you _join a channel", _p.SpeaksTopicOnJoin, v => _p.SpeaksTopicOnJoin = v);
        f.Check("T_yping notifications", _p.SpeaksTyping, v => _p.SpeaksTyping = v);
        f.Check("S_ummarize busy channels", _p.SumsUpBusyChannels, v => _p.SumsUpBusyChannels = v);
        f.Levels(_dialogs, "Spoken _levels", _p.SpokenLevels, v => _p.SpokenLevels = v);
        return f;
    }

    private Form Spoken()
    {
        var f = new Form("How it is spoken");
        var formats = _p.SpeechFormats;
        f.Formats(_dialogs, "Speech _formats…", SpeechFormats.Speech, () => formats, v => formats = v);
        f.Keep(() => _p.SpeechFormats = formats);
        f.Choice("_Timestamps", TimePlaces, (int)_p.SpokenTime, v => _p.SpokenTime = (TimePlace)v);
        f.Choice("_Emoji", ["Read all", "Count repeats", "Skip"], (int)_p.SpokenEmoji, v => _p.SpokenEmoji = (SpokenEmoji)v);
        f.Choice("Lin_ks", ["Whole address", "Site only", "Only \"link\""], (int)_p.SpokenLinks, v => _p.SpokenLinks = (SpokenLinks)v);
        f.Check("_Quoted message in replies", _p.SpeaksReplies, v => _p.SpeaksReplies = v);
        f.Check("Roles _before nicks, such as op or bot", _p.SpeaksRoles, v => _p.SpeaksRoles = v);
        f.Choice("_Include the network name", ["Always", "Never", "While several are connected"], (int)_p.SpokenNetwork, v => _p.SpokenNetwork = (SpokenNetwork)v);
        f.Check("Leave out symbols in channel n_ames", _p.SpeaksPlainNames, v => _p.SpeaksPlainNames = v);
        return f;
    }

    private Form ReadLists()
    {
        var f = new Form("Lists");
        var formats = _p.ReadFormats;
        f.Formats(_dialogs, "Message list _formats…", SpeechFormats.Reading, () => formats, v => formats = v);
        f.Keep(() => _p.ReadFormats = formats);
        f.Check("_Read roles first in the nick list, such as op, ann", _p.ReadsRolesFirst, v => _p.ReadsRolesFirst = v);
        return f;
    }

    // ---- Sounds.

    private Form SoundsPage()
    {
        var f = new Form("When sounds play");
        f.Check("_Sounds", _p.PlaysSounds, v => _p.PlaysSounds = v);
        int Now() => Array.FindIndex(Presets, p => p == SoundPresets.Now(true, s => IsOn(Sounds.Of(s)))) is >= 0 and var at ? at : Presets.Length;
        var preset = f.Choice("Which so_unds play", [.. Presets.Select(p => SoundPresets.NameOf(p)), SoundPresets.NameOf(null)], Now());
        preset.Changed += () =>
        {
            if (preset.Value < Presets.Length && preset.Value != Now())
            {
                var wanted = SoundPresets.Of(Presets[preset.Value]);
                foreach (var info in Sounds.All)
                {
                    Sounds.Switch(_switches, info.Event, wanted.Contains(info.Event));
                }

                FillSounds();
            }
        };
        _sounds.Filled += _ => preset.Value = Now();
        _volume = Amount(f, "_Volume", [10, 20, 30, 40, 50, 60, 70, 80, 90, 100], Percentage, _p.SoundVolume, v => _p.SoundVolume = v, out _volumes);
        f.Choice("_Play message and event sounds for", ["Current conversation", "All conversations"], (int)_p.SoundPlace, v => _p.SoundPlace = (SoundPlace)v);
        f.Check("Play sounds when AppleCat is in the bac_kground", _p.PlaysSoundsInBackground, v => _p.PlaysSoundsInBackground = v);
        f.Check("Sho_w sound names in the status bar", _p.ShowsSounds, v => _p.ShowsSounds = v);
        f.Check("Flood p_rotection", _p.LimitsSounds, v => _p.LimitsSounds = v);
        f.Check("Mute mentions and private messages durin_g a flood", _p.QuietsFloods, v => _p.QuietsFloods = v);
        f.Check("Play one sound for _missed mentions and private messages", _p.PlaysMissedSound, v => _p.PlaysMissedSound = v);
        return f;
    }

    private bool IsOn(SoundInfo info) => _switches.TryGetValue(info.Event, out var isOn) ? isOn : info.IsUsuallyOn;

    private int Volume => _volumes[_volume!.Value];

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

    private Form SoundEvents()
    {
        var f = new Form("Events");
        f.Add(_sounds);
        FillSounds();

        // From the list its new row is read. A button needs words.
        void Turn(bool isInList) => WithSound(info =>
        {
            Sounds.Switch(_switches, info.Event, !IsOn(info));
            FillSounds(isInList);
            if (!isInList)
            {
                _dialogs.Say($"{info.Name} {(IsOn(info) ? "on" : "off")}");
            }
        });
        void TurnAll(bool isOn)
        {
            foreach (var info in Sounds.All)
            {
                Sounds.Switch(_switches, info.Event, isOn);
            }

            FillSounds();
            _dialogs.Say("All sounds " + (isOn ? "on" : "off"));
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
                FillSounds();
                _dialogs.Say("Default sound for " + s.Name);
            })),
            new ButtonAction("_All on", () => TurnAll(true)),
            new ButtonAction("All _off", () => TurnAll(false)));
        f.Keep(() => (_p.SoundSwitches, _p.SoundFiles) = (_switches, _files));
        return f;
    }

    private async Task ChooseSoundAsync()
    {
        if (_sounds.Selected < 0)
        {
            return;
        }

        var info = Sounds.All[_sounds.Selected];
        if (await _dialogs.OpenFileAsync("Sound for " + info.Name, "wav", "mp3", "m4a", "flac", "ogg", "opus") is not { } file)
        {
            return;
        }

        if (_host.WhyNotSound(file) is { } problem)
        {
            await _dialogs.TellAsync("That file can't be played: " + problem);
            return;
        }

        _files[info.Event] = file;
        FillSounds();
        _dialogs.Say($"{Path.GetFileName(file)} for {info.Name}");
    }

    /// <summary>The themes. Adding and removing one is done at once, choosing one with OK.</summary>
    private Form Themes()
    {
        var f = new Form("Theme");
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
                else if (await _dialogs.AgreesAsync($"Remove {theme.Title}?", isRisky: true))
                {
                    await TryAsync(() => SoundThemes.Remove(_app.DataFolder, theme));
                    _theme = "";
                    Fill(focuses: true);
                }
            }),
            new ButtonAction("_Save your sounds as a theme…", SaveThemeAsync));
        f.Keep(() => _p.SoundTheme = _theme);
        return f;

        async Task SaveThemeAsync()
        {
            var files = SoundThemes.FilesOf(_app.DataFolder, _theme, _files);
            if (files.Count == 0)
            {
                await _dialogs.TellAsync("Choose your own files on the Events tab first.");
            }
            else if (await _dialogs.AskAsync("Save sound theme", "_Name", "", "_Author", static n => n.Length is 0 or > 80 ? "Type a name of up to 80 characters" : null) is var (name, author)
                && await _dialogs.SaveFileAsync("Save sound theme", string.Concat(name.Split(Path.GetInvalidFileNameChars())) + ".zip") is { } path)
            {
                await TryAsync(() =>
                {
                    SoundThemes.Make(path, name, author, "", files);
                    _dialogs.Say($"Theme saved with {files.Count} sounds");
                });
            }
        }
    }

    // ---- Notifications.

    private Form Notifications()
    {
        var f = new Form("System notifications");
        var shows = f.Check("Show system _notifications", _p.ShowsNotifications, v => _p.ShowsNotifications = v);
        f.Check("When you are _kicked", _p.NotifiesKicks, v => _p.NotifiesKicks = v);
        f.Check("When a _connection is lost", _p.NotifiesConnection, v => _p.NotifiesConnection = v);
        f.Check("When fri_ends come online", _p.NotifiesFriends, v => _p.NotifiesFriends = v);
        f.Check("_Reactions to your messages", _p.NotifiesReactions, v => _p.NotifiesReactions = v);
        f.Check("Pop up even if a _screen reader has read the message", _p.PopsUpSpoken, v => _p.PopsUpSpoken = v);
        f.Check("Sho_w encrypted message text in notifications", _p.NotifiesEncrypted, v => _p.NotifiesEncrypted = v);
        f.Rest(shows);
        if (_host.Attention is { } attention)
        {
            f.Check(attention, _p.FlashesTaskbar, v => _p.FlashesTaskbar = v);
        }

        if (_host.Waiting is { } waiting)
        {
            f.Check(waiting, _p.ShowsWaitingOnTaskbar, v => _p.ShowsWaitingOnTaskbar = v);
        }

        f.Number("Repeat the sound until read, every (_minutes, 0 for never)", _p.RemindMinutes, 0, 1440, v => _p.RemindMinutes = v);
        return f;
    }

    private Form Quiet()
    {
        var f = new Form("Do not disturb");
        f.Check("Set me _away", _p.QuietIsAway, v => _p.QuietIsAway = v);
        f.Check("_Block system notifications", _p.QuietStopsNotifications, v => _p.QuietStopsNotifications = v);
        f.Check("Allow _private messages", _p.QuietAllowsPrivate, v => _p.QuietAllowsPrivate = v);
        f.Lines("Allowed _nicks, one per line", _p.QuietAllowed, v => _p.QuietAllowed = v);
        return f;
    }

    // ---- What others get to see.

    private Form Defaults()
    {
        var f = new Form("Quit, part, kick and away");
        f.Text("_Quit message", _p.QuitMessage, v => _p.QuitMessage = v);
        f.Text("_Part message", _p.PartMessage, v => _p.PartMessage = v);
        f.Text("_Kick message", _p.KickMessage, v => _p.KickMessage = v);
        f.Text("_Away message", _p.AwayMessage, v => _p.AwayMessage = v);
        f.Number("Mark me away after (_minutes without keyboard or mouse, 0 for never)", _p.AutoAwayMinutes, 0, 1440, v => _p.AutoAwayMinutes = v);
        f.Check("Also on _bouncers", _p.AutoAwayOnBouncers, v => _p.AutoAwayOnBouncers = v);
        f.Variables(_dialogs, _app.AllVariables, hasPlace: true);
        return f;
    }

    private Form Replies()
    {
        var f = new Form("CTCP replies");
        string[] shown = ["VERSION", "TIME", "USERINFO", "FINGER"];
        foreach (var (name, label) in shown.Zip(["VER_SION reply (blank for none)", "_TIME reply, such as $Z (blank for none)", "_USERINFO reply (blank for none)", "_FINGER reply (blank for none)"]))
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
        f.Keep(() => _p.CtcpReplies = CtcpText.Read(others.Value).SetItems(_p.CtcpReplies.Where(r => shown.Contains(r.Key))));
        f.Variables(_dialogs, _app.AllVariables, hasPlace: false);
        return f;
    }

    // ---- History and logs.

    private Form History()
    {
        var f = new Form("History");
        f.Check("_Save message history", _p.KeepsHistory, v => _p.KeepsHistory = v);
        Amount(f, "Keep _history for", [0, 7, 30, 90, 365], static d => d switch
        {
            0 => "Forever",
            7 => "1 week",
            30 => "1 month",
            90 => "3 months",
            365 => "1 year",
            _ => $"{d} days",
        }, _p.HistoryDays, v => _p.HistoryDays = v, out _);
        f.Check("Save _encrypted messages", _p.KeepsEncrypted, v => _p.KeepsEncrypted = v);
        f.Check("Save _joins, parts, quits and other events", _p.KeepsEvents, v => _p.KeepsEvents = v);
        return f;
    }

    private Form Logs()
    {
        var f = new Form("Text logs");
        f.Check("_Log to text files", _p.WritesLogs, v => _p.WritesLogs = v);
        f.Folder(_dialogs, $"Log _folder (blank for {Field.Escape(_app.UsualLogFolder)})", _p.LogFolder, v => _p.LogFolder = v);
        LogNames(f);
        f.Number("Start a new file after (M_B, 0 for no limit)", _p.LogMegabytes, 0, 10000, v => _p.LogMegabytes = v);
        f.Text("_Timestamp format (blank for none)", _p.LogTime, v => _p.LogTime = v, LogStyle.WhyNotTime);
        f.Levels(_dialogs, "Logged le_vels", _p.LogLevels, v => _p.LogLevels = v);
        f.Check("Log se_rver messages", _p.LogsNetworks, v => _p.LogsNetworks = v);
        f.Check("Log _color and formatting codes", _p.LogsFormatting, v => _p.LogsFormatting = v);
        f.Check("Log _markers for open, close and day changes", _p.LogsMarks, v => _p.LogsMarks = v);
        f.Lines("More logs, _one per line, such as mentions.log HILIGHT", _p.ExtraLogs, v => _p.ExtraLogs = v,
            static t => t.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(l => ExtraLog.Read(l, out var problem) is null ? $"{l}: {problem}" : null).FirstOrDefault(p => p is not null));
        return f;
    }

    /// <summary>How the text logs are split up. The common ways are lists, and any other is a name with words in braces.</summary>
    private void LogNames(Form f)
    {
        var way = LogStyle.WayOf(_p.LogName);
        var split = f.Choice("Separate log f_iles for each", ["Conversation", "Network", "None (everything in one file)", "Custom"], way is null ? 3 : (int)way.Value.Split);
        var period = f.Choice("Start a _new file", ["Never", "Yearly", "Monthly", "Weekly", "Daily", "Hourly"], (int)(way?.Period ?? LogPeriod.Never));
        var folders = f.Choice("Fol_ders", ["One per network", "One per network and conversation", "None"], (int)(way?.Folders ?? LogFolders.Network));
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
            if (IsOwn() && LogStyle.WayOf(name.Trimmed) is not null && period.Value > 0)
            {
                name.Value = LogStyle.NameFor(LogSplit.Conversation, (LogPeriod)period.Value, (LogFolders)folders.Value);
            }

            Changed();
        };
        period.Changed += Changed;
        folders.Changed += Changed;
        name.Changed += Changed;
        Changed();
        f.Keep(() => _p.LogName = Name());
    }

    private Form Files()
    {
        var f = new Form();
        f.Folder(_dialogs, "Download _folder (blank for Downloads)", _p.FileFolder, v => _p.FileFolder = v);
        f.Choice("DCC _send mode", ["Automatic", "Active (they connect to you)", "Passive (you connect to them)"], (int)_p.FileWay, v => _p.FileWay = (FileWay)v);
        f.Text("DCC _ports, such as 5000-5010 (blank for any)", _p.FilePorts, v => _p.FilePorts = v,
            static t => t.Length > 0 && FileTransfers.Ports(t) is null ? "Type ports from 1024 to 65535, such as 5000-5010" : null);
        f.Text("DCC IP _address (blank for automatic)", _p.FileAddress, v => _p.FileAddress = v,
            static t => t.Length > 0 && !global::System.Net.IPAddress.TryParse(t, out _) ? "Type an address in numbers, such as 203.0.113.5" : null);
        return f;
    }

    // ---- Keys and aliases.

    private Form KeysPage()
    {
        var f = new Form();
        var keys = new Dictionary<string, string>(_p.Keys);
        var commands = new Dictionary<string, string>(_p.CommandKeys);
        var actions = _host.Actions;
        var list = f.Add(new ListField("_Keyboard shortcuts"));
        void Fill(bool focuses)
        {
            var map = new KeyMap(actions, keys);
            list.Fill(actions.Select(a => $"{a.Name}: {map.KeysOf(a)?.Shown ?? "no shortcut"}"), Math.Max(0, list.Selected), focuses);
        }

        void Set(string? text, bool isInList)
        {
            var id = actions[list.Selected].Id;
            if (text is null)
            {
                keys.Remove(id);
            }
            else
            {
                keys[id] = text;
            }

            Fill(isInList);
            if (!isInList)
            {
                _dialogs.Say(list.Rows[list.Selected]);
            }
        }

        async Task ChangeAsync(bool isInList)
        {
            var action = actions[list.Selected];
            if (await _dialogs.AskKeysAsync("Shortcut for " + action.Name) is not { } chosen)
            {
                return;
            }

            if (new KeyMap(actions, keys).Find(chosen) is { } other && other != action)
            {
                if (!await _dialogs.AgreesAsync($"{chosen.Shown} is the shortcut for {other.Name}. Use it for {action.Name} instead?"))
                {
                    return;
                }

                keys[other.Id] = "";
            }

            if (commands.TryGetValue(chosen.ToString(), out var command))
            {
                if (!await _dialogs.AgreesAsync($"{chosen.Shown} is the shortcut for {command}. Use it for {action.Name} instead?"))
                {
                    return;
                }

                commands.Remove(chosen.ToString());
            }

            Set(chosen.ToString(), isInList);
        }

        Fill(focuses: false);
        list.Chosen = () => ChangeAsync(isInList: true);
        f.Buttons(
            new ButtonAction("_Change shortcut…", () => ChangeAsync(isInList: false)),
            new ButtonAction("_Remove shortcut", () => Set("", isInList: false)),
            new ButtonAction("Reset to _default", () => Set(null, isInList: false)));
        f.Keep(() => (_p.Keys, _p.CommandKeys) = (keys, commands));
        return f;
    }

    private Form Aliases()
    {
        var f = new Form();
        var aliases = new SortedDictionary<string, string>(_app.Settings.Aliases, StringComparer.OrdinalIgnoreCase);
        var list = f.Add(new ListField("_Aliases, names of your own for commands"));
        void Fill(string? at, bool focuses) => list.Fill(
            aliases.Select(a => $"/{a.Key}: {(Commands.HasSecret(a.Value) ? "has a password in it" : a.Value)}"),
            at is null ? Math.Max(0, list.Selected) : aliases.Keys.ToList().FindIndex(k => k.Equals(at, StringComparison.OrdinalIgnoreCase)), focuses);
        async Task ChangeAsync(string? old)
        {
            var (name, text) = ("", "");
            if (!await _dialogs.ShowAsync(_ => Pages.Of(old is null ? "Add alias" : "Change alias", form =>
            {
                form.Note("$* is all that you type after the name, $0 the first word of it, and $1- all from the second on. A ; goes between commands. /variables lists what else can be in it.");
                form.Text("_Name, such as hi", old ?? "", v => name = v.TrimStart('/'), static t => Commands.AliasProblem(t.TrimStart('/')));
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

        string? Selected() => list.Selected < 0 ? null : aliases.Keys.ElementAt(list.Selected);
        void Remove()
        {
            if (Selected() is { } gone)
            {
                aliases.Remove(gone);
                Fill(null, focuses: true);
            }
        }

        Fill(null, focuses: false);
        list.Chosen = () => ChangeAsync(Selected());
        list.Removed = Remove;
        f.Buttons(
            new ButtonAction("A_dd…", () => ChangeAsync(null)),
            new ButtonAction("_Change…", () => ChangeAsync(Selected())),
            new ButtonAction("_Remove", Remove),
            new ButtonAction("Restore de_faults", () =>
            {
                var count = DefaultAliases.Restore(aliases);
                Fill(null, focuses: false);
                _dialogs.Say(count == 0 ? "None of the default aliases is gone" : $"{Wording.Count(count, "alias", "aliases")} back");
            }));
        f.Keep(() =>
        {
            if (!aliases.SequenceEqual(new SortedDictionary<string, string>(_app.Settings.Aliases, StringComparer.OrdinalIgnoreCase)))
            {
                _app.Settings.Aliases = new Dictionary<string, string>(aliases);
                _app.SaveSoon();
            }
        });
        return f;
    }

    /// <summary>What matters most at the start. The rest is in the settings.</summary>
    public static Pages FirstSteps(SettingsHost host, IDialogs dialogs)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(dialogs);
        var (app, p) = (host.App, host.App.Preferences);
        return Pages.Of("Set up AppleCat", f =>
        {
            f.Text("_Nick", app.UsualNick, v =>
            {
                if (v.Length > 0)
                {
                    app.UseNick(v);
                }
            }, static n => n.Length > 0 && (n.Any(char.IsWhiteSpace) || char.IsAsciiDigit(n[0]) || n[0] is '#' or '&' or ':' or '@' or '+')
                ? "A nick is one word that starts with a letter, such as ann or ann_away" : null);
            f.Choice("_Theme", ["Same as the system", "Light", "Dark"], (int)p.Theme, v => p.Theme = (ThemeChoice)v);
            Amount(f, "Text si_ze", [100, 125, 150, 200, 250, 300], Percentage, (int)Math.Round(p.TextScale * 100), v => p.TextScale = v / 100d, out _);
            f.Choice("_Message layout", ["Nick and message in one line", "Nicks in a column", "Nick above the messages", "Custom"], (int)p.Layout, v => p.Layout = (MessageLayout)v);
            f.Check("_Speech (with a screen reader)", p.Speaks, v => p.Speaks = v);
            f.Check("Speak incoming messages when AppleCat is in the _background", p.SpeaksInBackground, v => p.SpeaksInBackground = v);
            var presets = Enum.GetValues<SoundPreset>();
            var now = Array.FindIndex(presets, s => s == SoundPresets.Now(p));
            string[] names = [.. presets.Select(s => SoundPresets.NameOf(s))];
            f.Choice("S_ounds", now < 0 ? [.. names, SoundPresets.NameOf(null)] : names, now < 0 ? names.Length : now, v =>
            {
                if (v < presets.Length && v != now)
                {
                    SoundPresets.Use(p, presets[v]);
                }
            });
            f.Check("Save message _history on this computer", p.KeepsHistory, v => p.KeepsHistory = v);
            if (host.Tray is { } tray)
            {
                f.Check($"_Keep running in the {tray} when closed", p.KeepsRunning, v => p.KeepsRunning = v);
            }

            System(f, host, dialogs);
        });
    }
}
