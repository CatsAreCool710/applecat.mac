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

    /// <summary>
    /// Shows it. The system asks the user the first time whether it may, and after that answers by
    /// itself, with what is in System Settings by then.
    /// </summary>
    public async Task ShowAsync(Alert alert, bool hasSeveralNetworks)
    {
        try
        {
            var ids = await _ids;
            if (_ended || !await AskAsync())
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

            bool? allowed = settings.AuthorizationStatus switch
            {
                UNAuthorizationStatus.NotDetermined => null,
                UNAuthorizationStatus.Denied => false,
                _ => true,
            };
            Status = NotificationStatus.Describe(allowed, settings.AlertSetting == UNNotificationSetting.Enabled,
                settings.NotificationCenterSetting == UNNotificationSetting.Enabled);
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

    private async Task<bool> AskAsync()
    {
        var (isAllowed, _) = await _center.RequestAuthorizationAsync(UNAuthorizationOptions.Alert);
        if (!_ended)
        {
            _ = LookAsync();
        }

        return isAllowed;
    }
}
