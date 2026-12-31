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

namespace AppleCat.Forms;

/// <summary>The settings of one conversation. What isn't touched goes on following its network and the settings.</summary>
public static class ConversationPages
{
    public static async Task ShowAsync(IDialogs dialogs, Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(conversation);
        if (await dialogs.ShowAsync(own => Make(own, conversation)))
        {
            conversation.Network.App.ApplyPreferences();
        }
    }

    public static Pages Make(IDialogs dialogs, Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        var pages = new Pages($"{conversation.Title} settings");
        pages.Add("Speech and alerts", Alerts(conversation));
        pages.Add(conversation.Kind == ConversationKind.Channel ? "Channel and messages" : "Messages", Messages(dialogs, conversation));
        if (conversation.Kind == ConversationKind.Channel)
        {
            pages.Add("Joins, quits and away", Traffic(conversation));
        }

        if (conversation.IsTalk)
        {
            pages.Add("History", History(dialogs, conversation));
        }

        foreach (var extension in conversation.Network.App.Extensions.Loaded)
        {
            if (extension.SettingsOf(conversation) is { Count: > 0 } settings)
            {
                var form = new Form();
                var letters = SettingsPages.LettersFor(settings);
                foreach (var setting in settings)
                {
                    SettingsPages.AddSetting(form, extension.App, setting, letters, extension.Read(setting, conversation), t => extension.WhyNot(setting, t), v => extension.Change(setting, conversation, v), extension.VariableSpace);
                }

                SettingsPages.AddVariables(form, dialogs, extension, settings);
                pages.Add(extension.Title, form);
            }
        }

        return pages;
    }

    private static void Check(Form f, string label, bool value, Action<bool> keep) => f.Check(label, value, v =>
    {
        if (v != value)
        {
            keep(v);
        }
    });

    private static void Levels(Form f, IDialogs dialogs, string label, Levels value, Action<Levels> keep) => f.Levels(dialogs, label, value, v =>
    {
        if (v != value)
        {
            keep(v);
        }
    });

    /// <summary>On or off. One that is off for a while says until when.</summary>
    private static void Muted(Form f, string label, DateTimeOffset? until, Action<DateTimeOffset?> keep) => Check(
        f, until is { } time && time != DoNotDisturb.Always ? $"{label} (off until {Wording.Until(time, DateTimeOffset.UtcNow)})" : label,
        until is null, isOn => keep(isOn ? null : DoNotDisturb.Always));

    private static Form Alerts(Conversation c)
    {
        var f = new Form();
        var speech = (int)c.Speech;
        f.Choice("_Speech", ["As in Settings and for its network", "All messages", "Only mentions", "Nothing"], speech, v =>
        {
            if (v != speech)
            {
                c.Speech = (SpokenHere)v;
            }
        });
        var formatting = (int)c.SpokenFormatting;
        f.Choice("Say _formatting", SettingsPages.FormattingChoices, formatting, v =>
        {
            if (v != formatting)
            {
                c.SpokenFormatting = (SpeechFormatting)v;
            }
        });
        Check(f, "Speak my o_wn messages", c.SpeaksOwn, v => c.SpeaksOwn = v);
        Check(f, "S_ummarize when many messages come at once", c.SumsUp, v => c.SumsUp = v);
        Check(f, "Don't speak in the _background", !c.SpeaksInBackground, v => c.SpeaksInBackground = !v);
        Check(f, "Speak while _another buffer is open", c.SpeaksWhenNotOpen, v => c.SpeaksWhenNotOpen = v);
        Muted(f, "S_ounds", c.SoundsMutedUntil, v => c.SoundsMutedUntil = v);
        Muted(f, "_Notifications", c.NotificationsMutedUntil, v => c.NotificationsMutedUntil = v);
        if (c.IsTalk)
        {
            Check(f, "Notifications for _every message", c.NotifiesAll, v => c.NotifiesAll = v);
        }

        if (c.IsTalk)
        {
            f.Choice("_Typing sound", ["As in Settings", "Off", "Only while this buffer is open", "Always"], OfTyping(c.TypingSound), v => c.TypingSound = TypingOf(v));
            Check(f, "Play it when AppleCat is in the bac_kground", c.PlaysTypingInBackground, v => c.PlaysTypingInBackground = v);
            f.Choice("Speak t_yping", ["As in Settings", "Off", "Only while this buffer is open", "Always"], OfTyping(c.TypingSpeech), v => c.TypingSpeech = TypingOf(v));
            Check(f, "Speak it when AppleCat is in the back_ground", c.SpeaksTypingInBackground, v => c.SpeaksTypingInBackground = v);
        }

        Check(f, "_Mute everything, including mentions" + (c.MutedUntil is { } until && until != DoNotDisturb.Always ? $" (until {Wording.Until(until, DateTimeOffset.UtcNow)})" : ""), c.IsMuted, v => c.IsMuted = v);
        if (c.IsTalk)
        {
            f.Lines("_Don't speak messages containing (one per line, * is a wildcard, mentions are still spoken)", c.SpeechFilters, v => c.SpeechFilters = v);
        }

        if (c.Kind == ConversationKind.Channel)
        {
            f.Lines("Extra _highlight words, one per line (* is a wildcard)", c.MentionWords, v => c.MentionWords = v);
        }

        return f;
    }

    /// <summary>One conversation has no choice about private chats. One that says so counts as always.</summary>
    private static int OfTyping(TypingFrom? from) => from switch { null => 0, TypingFrom.Off => 1, TypingFrom.Current => 2, _ => 3 };

    private static TypingFrom? TypingOf(int index) => index switch { 1 => TypingFrom.Off, 2 => TypingFrom.Current, 3 => TypingFrom.All, _ => null };

    /// <summary>The levels that people mean most, as plain check boxes.</summary>
    private static Form Traffic(Conversation c)
    {
        var f = new Form();
        (string Show, string Speak, Levels Level)[] all =
        [
            ("Show _joins", "Speak j_oins", Core.Levels.Joins), ("Show _parts", "Speak p_arts", Core.Levels.Parts),
            ("Show _quits", "Speak q_uits", Core.Levels.Quits), ("Show _nick changes", "Speak nick _changes", Core.Levels.Nicks),
        ];

        foreach (var (show, _, level) in all)
        {
            Check(f, show, (c.AllHidden & level) == Core.Levels.None, v => c.AllHidden = v ? c.AllHidden & ~level : c.AllHidden | level);
        }

        foreach (var (_, speak, level) in all)
        {
            Check(f, speak, (c.SpokenLevels & level) != Core.Levels.None, v => c.SpokenLevels = v ? c.SpokenLevels | level : c.SpokenLevels & ~level);
        }

        Check(f, "Sho_w who goes away and comes back", c.ShowsAway, v => c.ShowsAway = v);
        Check(f, "_Speak who goes away and comes back", c.SpeaksAway, v => c.SpeaksAway = v);
        Check(f, "Speak it when AppleCat is in the _background", c.SpeaksAwayInBackground, v => c.SpeaksAwayInBackground = v);

        Check(f, "Hide all of these from _inactive nicks", c.HidesIdleTraffic, v => c.HidesIdleTraffic = v);
        f.Note("What isn't shown isn't spoken either. What you don't change here goes on following Settings and the network.");
        return f;
    }

    private static Form Messages(IDialogs dialogs, Conversation c)
    {
        var f = new Form();
        if (c.Kind == ConversationKind.Channel)
        {
            Check(f, "_Join on connect", c.JoinsOnConnect, v => c.JoinsOnConnect = v);
            Check(f, "_Tell this channel when I go away with /away, and when I'm back", c.TellsAway, v => c.TellsAway = v);
            f.Lines("Message _filters, one per line (* is a wildcard, mentions still show)", c.Filters, v => c.Filters = v);
        }

        Check(f, "Show the pictu_res of links", c.ShowsPictures, v => c.ShowsPictures = v);
        if (c.IsTalk)
        {
            AddBackground(f, dialogs, c);
            Check(f, "_Pin above other buffers", c.IsPinned, v => c.IsPinned = v);
        }

        Check(f, "Prote_ct from closing", c.IsProtected, v => c.IsProtected = v);
        f.Text("Buffer n_umber (0 for the next free one)", c.Number.ToString(CultureInfo.CurrentCulture), v =>
        {
            if (Number(v) is { } chosen && chosen != c.Number)
            {
                c.Network.App.SetNumber(c, chosen);
            }
        }, static t => Number(t) is null ? "Type a number from 0 to 999" : null);
        var first = KeyStyle.Range(KeyStyle.Numbers.Conversations) is { } digits ? $"{digits} go to 1 to 10. " : "";
        var next = KeyStyle.Range(KeyStyle.Numbers.More) is { } more ? $"{more} go to 11 to 20. " : "";
        f.Note(first + next + "Use Go to buffer for any number." + (c.Network.App.Preferences.HasNumberCommands ? " You can also type /21 for buffer 21." : ""));
        Levels(f, dialogs, "Hidden _levels", c.AllHidden, v => c.AllHidden = v);
        Levels(f, dialogs, "_Spoken levels", c.SpokenLevels, v => c.SpokenLevels = v);
        Levels(f, dialogs, "_Window levels (lines from elsewhere shown here)", c.Levels, v => c.Levels = v);
        return f;
    }

    /// <summary>The picture behind the messages here, which can be another than that of the settings.</summary>
    private static void AddBackground(Form f, IDialogs dialogs, Conversation c)
    {
        const int Own = 2;
        var before = !c.HasOwnBackground ? 0 : c.BackgroundPicture.Length == 0 ? 1 : Own;
        var kind = f.Choice("_Background picture", ["As in Settings", "None", "Its own"], before, v =>
        {
            if (v != Own && v != before)
            {
                c.BackgroundPicture = v == 0 ? null : "";
            }
        });
        var old = before == Own ? c.BackgroundPicture : "";
        var (file, browse) = f.Background(dialogs, "Picture fil_e", old, v =>
        {
            if (kind.Value == Own && v != old)
            {
                c.BackgroundPicture = v;
            }
        }, "Br_owse…", t => kind.Value == Own && t.Length == 0 ? "Choose a picture, or none" : null);
        void Show() => file.IsShown = browse.IsShown = kind.Value == Own;
        kind.Changed += Show;
        Show();
    }

    private static int? Number(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.CurrentCulture, out var number) && number <= 999 ? number : null;

    private static Form History(IDialogs dialogs, Conversation c)
    {
        var f = new Form();
        Check(f, "_Save message history", c.IsKept, v => c.IsKept = v);
        Check(f, "_Log to a text file", c.IsLogged, v => c.IsLogged = v);
        f.Text("Log file _name pattern (blank for the same as others)", c.LogName ?? "", v =>
        {
            // Left alone, it goes on following the one of the network.
            if (v != (c.LogName ?? ""))
            {
                c.LogName = v.Length > 0 ? v : null;
            }
        }, static t => t.Length == 0 ? null : LogStyle.WhyNotName(t));
        var (network, key) = (c.Network, c.Network.HistoryKey(c.Name));
        f.Buttons(
            new ButtonAction("_Export history…", () => ExportPages.ShowAsync(dialogs, network.App, [new(network.Config.Id, key, 0, default, default)], c.Title)),
            new ButtonAction("_Delete history…", () => HistoryPages.DeleteAsync(dialogs, network.App, network.Config.Id, key, c.Title)));
        return f;
    }
}
