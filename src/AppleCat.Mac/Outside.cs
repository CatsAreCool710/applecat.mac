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
    private readonly Action<string, string> _copy;
    private readonly Action _blocked;
    private readonly Notifications _notifications;
    private IReadOnlyDictionary<SoundEvent, string>? _files;
    private int _count;
    private bool _showed;

    /// <param name="open">Brings AppleCat to the front, with a conversation if one is given.</param>
    /// <param name="blocked">Tells that notifications are off in System Settings, and offers to go there.</param>
    /// <param name="copy">Copies an unsent reply and tells the user where it is.</param>
    public Outside(ChatApp app, Action<Conversation?> open, Action<string, string> copy, Action blocked)
    {
        (_app, _open, _copy, _blocked) = (app, open, copy, blocked);
        Player.Hearing = app.Hearing;
        _notifications = new Notifications(app.DataFolder);
        _notifications.Chosen += Chosen;
        _notifications.Forgotten += Forgotten;
        Look();
        app.Alerted += OnAlert;
        app.Sounded += OnSound;
        app.SoundTried += OnSoundTried;
        app.FileSounded += OnFileSound;
        app.PreferencesChanged += UsePreferences;
        _notifications.Refused += OnRefused;
        _showed = app.Preferences.ShowsNotifications;
        UsePreferences();
    }

    public SoundPlayer Player { get; } = new();

    /// <summary>Takes away the notifications about what was read since, and counts mentions and private messages at the icon.</summary>
    public void Update()
    {
        _notifications.Clean();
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
        _notifications.Chosen -= Chosen;
        _notifications.Forgotten -= Forgotten;
        _notifications.Refused -= OnRefused;
        _notifications.RemoveAll();
        _notifications.Dispose();
        Player.Dispose();
    }

    /// <summary>What is known here about notifications.</summary>
    public string Describe() => _notifications.Status + (_app.Preferences.ShowsWaitingOnTaskbar && _notifications.NumberProblem is { } problem ? ". " + problem : "");

    public void Look() => _ = _notifications.LookAsync();

    private void OnAlert(Alert alert)
    {
        var p = _app.Preferences;
        if (alert.Kind != AlertKind.Test && p.FlashesTaskbar && !_app.IsActive)
        {
            // It bounces once. The other way goes on until the user comes.
            NSApplication.SharedApplication.RequestUserAttention(NSRequestUserAttentionType.InformationalRequest);
        }

        if (NotificationHistory.ShouldShow(alert))
        {
            _ = _notifications.ShowAsync(alert, alert.Kind != AlertKind.Test && _app.Networks.Count(n => n.IsConnected) > 1);
        }
    }

    private void OnSound(SoundEvent sound) =>
        Player.Play(sound, _files ??= SoundThemes.FilesOf(_app.DataFolder, _app.Preferences.SoundTheme, _app.Preferences.SoundFiles), _app.Preferences.SoundVolume);

    /// <summary>One of a theme that isn't in use, to hear it before choosing.</summary>
    private void OnSoundTried(SoundEvent sound, IReadOnlyDictionary<SoundEvent, string> files) => Player.Play(sound, files, _app.Preferences.SoundVolume);

    /// <summary>One that a script or plugin plays.</summary>
    private void OnFileSound(string path, string about) => Player.Play(path, _app.Preferences.SoundVolume);

    private void UsePreferences()
    {
        (_files, Player.Device, Player.Most) = (null, _app.Preferences.SoundDevice, SoundChoice.MostOf(_app.Preferences));
        var shows = _app.Preferences.ShowsNotifications;
        if (shows && !_showed)
        {
            _ = AskAsync(isTurnedOn: true);
        }

        _showed = shows;
    }

    /// <summary>
    /// The user is asked once whether AppleCat may show notifications: when it starts, so that nobody
    /// has to wait for the first one, and otherwise when they are turned on.
    /// </summary>
    /// <param name="isTurnedOn">The user has turned them on just now, and wants to know when that isn't enough.</param>
    public async Task AskAsync(bool isTurnedOn = false)
    {
        if (!_app.Preferences.ShowsNotifications)
        {
            return;
        }

        try
        {
            var answer = await _notifications.AskAsync();
            if (isTurnedOn && answer == NotificationAnswer.Blocked)
            {
                _blocked();
            }
            else if (isTurnedOn && answer == NotificationAnswer.NotAsked)
            {
                _app.Announcer.Answer(_notifications.Status);
            }
        }
        catch (NSErrorException e)
        {
            ErrorLog.Write(e);
        }
    }

    /// <summary>What the user told the system goes for the setting too, so that the two say the same.</summary>
    private void OnRefused()
    {
        _app.Preferences.ShowsNotifications = false;
        _app.ApplyPreferences();
        _app.Announcer.Answer("Notifications are off now. You can turn them on in Settings, Notifications");
    }

    private void Forgotten(string text)
    {
        _open(null);
        if (text.Length > 0)
        {
            _copy(text, "AppleCat no longer knows what this notification was about, so your reply wasn't sent. It is on the clipboard");
        }
    }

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
