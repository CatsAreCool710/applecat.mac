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
using UserNotifications;

namespace AppleCat.Mac;

/// <summary>
/// The notifications of the system: one for each conversation, with buttons and a box to reply in.
/// They go away once the conversation is read, and all of them when AppleCat ends.
/// </summary>
internal sealed class Notifications : UNUserNotificationCenterDelegate
{
    private const string Talk = "talk";
    private const string TalkOnly = "talk-only";
    private const string Other = "other";

    private readonly NotificationHistory _history = new();
    private readonly UNUserNotificationCenter _center = UNUserNotificationCenter.Current;
    private readonly Task<NotificationIds> _ids;
    private bool _ended;

    public Notifications(string folder)
    {
        _center.Delegate = this;
        _ids = RemoveEarlierAsync(folder);
        var reply = UNTextInputNotificationAction.FromIdentifier("reply", "Reply", UNNotificationActionOptions.None, "Send", "Message");
        var read = UNNotificationAction.FromIdentifier("read", "Mark as read", UNNotificationActionOptions.None);
        var mute = UNNotificationAction.FromIdentifier("mute", "Mute for 1 hour", UNNotificationActionOptions.None);
        static UNNotificationCategory Kind(string name, params UNNotificationAction[] actions) =>
            UNNotificationCategory.FromIdentifier(name, actions, [], UNNotificationCategoryOptions.None);
        _center.SetNotificationCategories(new NSSet<UNNotificationCategory>(Kind(Talk, reply, read, mute), Kind(TalkOnly, read, mute), Kind(Other)));
    }

    /// <summary>One was opened, or one of its buttons pressed: what it was about, what to do ("open", "reply", "read" or "mute"), and what was typed.</summary>
    public event Action<Alert, string, string>? Chosen;

    /// <summary>A notification that has no conversation any more, with whatever was typed in it.</summary>
    public event Action<string>? Forgotten;

    private async Task<NotificationIds> RemoveEarlierAsync(string folder)
    {
        // A reply may be what started us. Let it come in before taking old notifications away.
        await Task.Yield();
        var ids = await NotificationIds.OpenAsync(folder);
        try
        {
            var delivered = await _center.GetDeliveredNotificationsAsync();
            var old = ids.Earlier(delivered.Select(n => n.Request.Identifier));
            if (old.Length > 0)
            {
                _center.RemoveDeliveredNotifications(old);
            }
        }
        catch (NSErrorException e)
        {
            ErrorLog.Write(e);
        }

        return ids;
    }

    /// <summary>The user has just said no to the question of the system.</summary>
    public event Action? Refused;

    /// <summary>
    /// Shows it. If the system has never asked the user whether it may, it does so now. After that it
    /// answers by itself, with what is in System Settings by then.
    /// </summary>
    public async Task ShowAsync(Alert alert, bool hasSeveralNetworks)
    {
        try
        {
            var ids = await _ids;
            if (_ended || await AskAsync() != NotificationAnswer.Allowed)
            {
                return;
            }

            if (_ended || alert.IsOver)
            {
                return;
            }

            var where = alert.Conversation;
            var id = _history.Show(alert, ids.Next);
            using var content = new UNMutableNotificationContent
            {
                Title = hasSeveralNetworks && where.Kind != ConversationKind.Server ? $"{alert.Title} ({where.Network.Title})" : alert.Title,
                Body = alert.Text,
                CategoryIdentifier = !where.IsTalk ? Other : alert.CanReply ? Talk : TalkOnly,
                ThreadIdentifier = id,
            };
            using var request = UNNotificationRequest.FromIdentifier(id, content, null);
            await _center.AddNotificationRequestAsync(request);
            if (!_history.IsShown(where, id))
            {
                // Read in the meantime.
                _center.RemovePendingNotificationRequests([id]);
                _center.RemoveDeliveredNotifications([id]);
            }
        }
        catch (NSErrorException e)
        {
            ErrorLog.Write(e);
        }
    }

    private int _look;

    public string Status { get; private set; } = NotificationStatus.Describe(null, false, false);

    /// <summary>What keeps the number from the icon in the Dock, or null.</summary>
    public string? NumberProblem { get; private set; } = NotificationStatus.OfNumber(null, false);

    /// <summary>Reads System Settings without asking for permission. The user can change it while we are away.</summary>
    public async Task LookAsync()
    {
        var turn = ++_look;
        try
        {
            var settings = await _center.GetNotificationSettingsAsync();
            if (turn != _look || _ended)
            {
                return;
            }

            Status = NotificationStatus.Describe(IsAllowed(settings), settings.AlertSetting == UNNotificationSetting.Enabled,
                settings.NotificationCenterSetting == UNNotificationSetting.Enabled, _wasAsked);
            NumberProblem = NotificationStatus.OfNumber(IsAllowed(settings), settings.BadgeSetting == UNNotificationSetting.Enabled);
        }
        catch (NSErrorException e)
        {
            ErrorLog.Write(e);
        }
    }

    /// <summary>Takes away those about what was read or closed since.</summary>
    public void Clean()
    {
        var gone = _history.Clean();
        if (gone.Length > 0)
        {
            _center.RemoveDeliveredNotifications(gone);
        }
    }

    public void RemoveAll()
    {
        _ended = true;
        var ids = _history.Clear();
        if (ids.Length > 0)
        {
            _center.RemovePendingNotificationRequests(ids);
            _center.RemoveDeliveredNotifications(ids);
        }
    }

    public override void WillPresentNotification(UNUserNotificationCenter center, UNNotification notification, Action<UNNotificationPresentationOptions> completionHandler) =>
        completionHandler(UNNotificationPresentationOptions.Banner | UNNotificationPresentationOptions.List);

    public override void DidReceiveNotificationResponse(UNUserNotificationCenter center, UNNotificationResponse response, Action completionHandler)
    {
        var id = response.Notification.Request.Identifier;
        var what = response.IsDefaultAction ? "open" : response.IsDismissAction ? "" : response.ActionIdentifier.ToString();
        var text = (response as UNTextInputNotificationResponse)?.UserText ?? "";

        // Which thread this comes on isn't promised.
        BeginInvokeOnMainThread(() =>
        {
            var alert = _history.Take(id);
            switch (NotificationChoice.OnResponse(alert is not null, what, text))
            {
                case NotificationReply.Known:
                    Chosen?.Invoke(alert!, what, text);
                    break;
                case NotificationReply.Copy:
                    Forgotten?.Invoke(text);
                    break;
                case NotificationReply.Show:
                    Forgotten?.Invoke("");
                    break;
            }
        });
        completionHandler();
    }

    private static bool? IsAllowed(UNNotificationSettings settings) => settings.AuthorizationStatus switch
    {
        UNAuthorizationStatus.NotDetermined => null,
        UNAuthorizationStatus.Denied => false,
        _ => true,
    };

    private Task<NotificationAnswer>? _asking;
    private bool _wasAsked;

    /// <summary>
    /// Has the system ask the user whether AppleCat may show notifications, which it does only once.
    /// The question can stay open for long, so everybody who asks meanwhile waits for the same answer.
    /// </summary>
    public async Task<NotificationAnswer> AskAsync()
    {
        var mine = _asking ??= AskSystemAsync();
        try
        {
            return await mine;
        }
        finally
        {
            if (_asking == mine)
            {
                _asking = null;
            }
        }
    }

    private async Task<NotificationAnswer> AskSystemAsync()
    {
        var before = IsAllowed(await _center.GetNotificationSettingsAsync());
        var start = TimeProvider.System.GetTimestamp();

        // Without badges among them, the system doesn't show the number on the icon in the Dock.
        var (isAllowed, problem) = await _center.RequestAuthorizationAsync(UNAuthorizationOptions.Alert | UNAuthorizationOptions.Badge);
        var answer = NotificationAnswers.Of(before, isAllowed, TimeProvider.System.GetElapsedTime(start));
        _wasAsked = answer == NotificationAnswer.NotAsked;
        if (_wasAsked && problem is not null)
        {
            ErrorLog.Write("macOS didn't ask about notifications: " + problem.LocalizedDescription);
        }

        if (!_ended)
        {
            await LookAsync();
            if (answer == NotificationAnswer.Refused)
            {
                Refused?.Invoke();
            }
        }

        return answer;
    }
}
