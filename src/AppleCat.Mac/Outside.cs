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
using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>What the user gets outside of the window: notifications, sounds, and the number at the icon in the Dock.</summary>
internal sealed class Outside : IDisposable
{
    private readonly ChatApp _app;
    private readonly Action<Conversation?> _open;
    private readonly Notifications _notifications = new();
    private IReadOnlyDictionary<SoundEvent, string>? _files;
    private int _count;

    /// <param name="open">Brings AppleCat to the front, with a conversation if one is given.</param>
    public Outside(ChatApp app, Action<Conversation?> open)
    {
        (_app, _open) = (app, open);
        _notifications.Chosen += Chosen;
        app.Alerted += OnAlert;
        app.Sounded += OnSound;
        app.SoundTried += OnSoundTried;
        app.FileSounded += OnFileSound;
        app.PreferencesChanged += UsePreferences;
        UsePreferences();
    }

    public SoundPlayer Player { get; } = new();

    /// <summary>Takes away the notifications about what was read since, and counts mentions and private messages at the icon.</summary>
    public void Update()
    {
        _notifications.Clean(_app.IsActive);
        var count = _app.Preferences.ShowsWaitingOnTaskbar ? MorePages.WaitingIn(_app.AllConversations) : 0;
        if (count != _count)
        {
            _count = count;
            NSApplication.SharedApplication.DockTile.BadgeLabel = count == 0 ? "" : $"{count}";
        }
    }

    public void Dispose()
    {
        _app.Alerted -= OnAlert;
        _app.Sounded -= OnSound;
        _app.SoundTried -= OnSoundTried;
        _app.FileSounded -= OnFileSound;
        _app.PreferencesChanged -= UsePreferences;
        _notifications.RemoveAll();
        _notifications.Dispose();
        Player.Dispose();
    }

    /// <summary>What is known here about notifications.</summary>
    public string Describe() => _notifications.IsAllowed switch
    {
        true => "macOS lets AppleCat show notifications",
        false => "macOS doesn't let AppleCat show notifications. System Settings, Notifications, AppleCat changes that",
        _ => "macOS hasn't been asked yet whether AppleCat may show notifications. It asks with the first one",
    };

    private void OnAlert(Alert alert)
    {
        var p = _app.Preferences;
        if (alert.Kind == AlertKind.Test)
        {
            // The user waits for it, wherever they are.
            _ = _notifications.ShowAsync(alert, hasSeveralNetworks: false);
            return;
        }

        if (p.FlashesTaskbar && !_app.IsActive)
        {
            // It bounces once. The other way goes on until the user comes.
            NSApplication.SharedApplication.RequestUserAttention(NSRequestUserAttentionType.InformationalRequest);
        }

        if (!alert.IsSeen && (!_app.IsActive || (p.NotifiesInFront && !_app.IsAt(alert.Conversation))) && p.ShowsNotifications && (p.PopsUpSpoken || !alert.IsSpoken))
        {
            _ = _notifications.ShowAsync(alert, _app.Networks.Count(n => n.IsConnected) > 1);
        }
    }

    private void OnSound(SoundEvent sound) =>
        Player.Play(sound, _files ??= SoundThemes.FilesOf(_app.DataFolder, _app.Preferences.SoundTheme, _app.Preferences.SoundFiles), _app.Preferences.SoundVolume);

    /// <summary>One of a theme that isn't in use, to hear it before choosing.</summary>
    private void OnSoundTried(SoundEvent sound, IReadOnlyDictionary<SoundEvent, string> files) => Player.Play(sound, files, _app.Preferences.SoundVolume);

    /// <summary>One that a script or plugin plays.</summary>
    private void OnFileSound(string path, string about) => Player.Play(path, _app.Preferences.SoundVolume);

    private void UsePreferences() => (_files, Player.Device) = (null, _app.Preferences.SoundDevice);

    private void Chosen(Alert alert, string what, string text)
    {
        var where = alert.Conversation;
        switch (what)
        {
            case "reply":
                if (text.Trim().Length > 0)
                {
                    _ = alert.ReplyAsync(text);
                }

                break;
            case "read":
                where.MarkAllRead();
                _app.Announcer.Answer($"{where.SpokenTitle} marked as read");
                break;
            case "mute":
                where.NotificationsMutedUntil = _app.Clock.GetUtcNow().AddHours(1);
                _app.Announcer.Answer($"{where.SpokenTitle}: notifications off for 1 hour");
                break;
            default:
                _open(alert.Kind != AlertKind.Test && _app.Conversations.Contains(where.Buffer) ? where : null);
                break;
        }
    }
}
