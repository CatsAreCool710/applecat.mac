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
        pages.Add("Messages", Messages(dialogs, conversation));
        if (conversation.IsTalk)
        {
            pages.Add("History", History(conversation));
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

        Check(f, "_Mute everything, including mentions", c.IsMuted, v => c.IsMuted = v);
        if (c.Kind == ConversationKind.Channel)
        {
            f.Lines("Extra _highlight words, one per line (* is a wildcard)", c.MentionWords, v => c.MentionWords = v);
        }

        return f;
    }

    private static Form Messages(IDialogs dialogs, Conversation c)
    {
        var f = new Form();
        if (c.Kind == ConversationKind.Channel)
        {
            f.Lines("Message _filters, one per line (* is a wildcard, mentions still show)", c.Filters, v => c.Filters = v);
        }

        Levels(f, dialogs, "Hidden _levels", c.Hidden, v => c.Hidden = v);
        Levels(f, dialogs, "_Window levels (lines from elsewhere shown here)", c.Levels, v => c.Levels = v);
        return f;
    }

    private static Form History(Conversation c)
    {
        var f = new Form();
        Check(f, "_Save message history", c.IsKept, v => c.IsKept = v);
        Check(f, "_Log to a text file", c.IsLogged, v => c.IsLogged = v);
        return f;
    }
}
