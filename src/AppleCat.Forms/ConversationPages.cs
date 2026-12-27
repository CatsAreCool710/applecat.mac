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
            pages.Add("Joins, parts and quits", Traffic(conversation));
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
                foreach (var setting in settings)
                {
                    SettingsPages.AddSetting(form, extension.App, setting, extension.Read(setting, conversation), t => extension.WhyNot(setting, t), v => extension.Change(setting, conversation, v));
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
        Check(f, "_Speech", c.Speaks, v => c.Speaks = v);
        Check(f, "Don't speak in the _background", !c.SpeaksInBackground, v => c.SpeaksInBackground = !v);
        Check(f, "Speak while _another conversation is open", c.SpeaksWhenNotOpen, v => c.SpeaksWhenNotOpen = v);
        Muted(f, "S_ounds", c.SoundsMutedUntil, v => c.SoundsMutedUntil = v);
        Muted(f, "_Notifications", c.NotificationsMutedUntil, v => c.NotificationsMutedUntil = v);
        if (c.IsTalk)
        {
            Check(f, "Notifications for _every message", c.NotifiesAll, v => c.NotifiesAll = v);
        }

        if (c.IsTalk)
        {
            f.Choice("When someone _types", ["As in Settings", "Nothing", "Sound", "Speech", "Sound and speech"], (int)c.Typing, v => c.Typing = (TypingNews)v);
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

    /// <summary>The levels that people mean most, as plain check boxes.</summary>
    private static Form Traffic(Conversation c)
    {
        var f = new Form();
        (string Show, string Speak, string Name, Levels Level)[] all =
        [
            ("Show _joins", "Speak j_oins", "Joins", Core.Levels.Joins), ("Show _parts", "Speak p_arts", "Parts", Core.Levels.Parts),
            ("Show _quits", "Speak q_uits", "Quits", Core.Levels.Quits), ("Show _nick changes", "Speak nick _changes", "Nick changes", Core.Levels.Nicks),
        ];

        // What Settings or the network hide can't be shown from here.
        var elsewhere = c.Network.App.Preferences.HiddenLevels | c.Network.Config.Hidden;
        var hidden = all.Where(t => (elsewhere & t.Level) != Core.Levels.None).ToList();
        foreach (var (show, _, _, level) in all.Except(hidden))
        {
            Check(f, show, (c.Hidden & level) == Core.Levels.None, v => c.Hidden = v ? c.Hidden & ~level : c.Hidden | level);
        }

        foreach (var (_, speak, _, level) in all.Except(hidden))
        {
            Check(f, speak, (c.SpokenLevels & level) != Core.Levels.None, v => c.SpokenLevels = v ? c.SpokenLevels | level : c.SpokenLevels & ~level);
        }

        f.Note("What isn't shown isn't spoken either." + (hidden.Count == 0 ? ""
            : $" Hidden levels, in Settings or this network's settings, already hide these everywhere: {string.Join(", ", hidden.Select(t => Parts.Lower(t.Name)))}."));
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

        Levels(f, dialogs, "Hidden _levels", c.Hidden, v => c.Hidden = v);
        Levels(f, dialogs, "_Window levels (lines from elsewhere shown here)", c.Levels, v => c.Levels = v);
        return f;
    }

    private static Form History(IDialogs dialogs, Conversation c)
    {
        var f = new Form();
        Check(f, "_Save message history", c.IsKept, v => c.IsKept = v);
        Check(f, "_Log to a text file", c.IsLogged, v => c.IsLogged = v);
        var (network, key) = (c.Network, c.Network.HistoryKey(c.Name));
        f.Buttons(
            new ButtonAction("_Export history…", () => HistoryPages.ExportAsync(dialogs, network.App, network.Config.Id, key, network.Title, c.Title)),
            new ButtonAction("_Delete history…", () => HistoryPages.DeleteAsync(dialogs, network.App, network.Config.Id, key, c.Title)));
        return f;
    }
}
