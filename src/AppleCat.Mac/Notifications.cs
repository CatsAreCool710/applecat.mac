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

    /// <summary>What each of them is about, by the name that the system has for it. That stays, whatever the conversation is called later.</summary>
    private readonly Dictionary<string, Alert> _alerts = [];
    private readonly Dictionary<Conversation, string> _shown = [];
    private readonly Queue<string> _old = [];
    private readonly UNUserNotificationCenter _center = UNUserNotificationCenter.Current;

    public Notifications()
    {
        _center.Delegate = this;
        var reply = UNTextInputNotificationAction.FromIdentifier("reply", "Reply", UNNotificationActionOptions.None, "Send", "Message");
        var read = UNNotificationAction.FromIdentifier("read", "Mark as read", UNNotificationActionOptions.None);
        var mute = UNNotificationAction.FromIdentifier("mute", "Mute for 1 hour", UNNotificationActionOptions.None);
        static UNNotificationCategory Kind(string name, params UNNotificationAction[] actions) =>
            UNNotificationCategory.FromIdentifier(name, actions, [], UNNotificationCategoryOptions.None);
        _center.SetNotificationCategories(new NSSet<UNNotificationCategory>(Kind(Talk, reply, read, mute), Kind(TalkOnly, read, mute), Kind(Other)));
    }

    /// <summary>One was opened, or one of its buttons pressed: what it was about, what to do ("open", "reply", "read" or "mute"), and what was typed.</summary>
    public event Action<Alert, string, string>? Chosen;

    /// <summary>
    /// Shows it. The system asks the user the first time whether it may, and after that answers by
    /// itself, with what is in System Settings by then.
    /// </summary>
    public async Task ShowAsync(Alert alert, bool hasSeveralNetworks)
    {
        try
        {
            if (!await AskAsync())
            {
                return;
            }

            var where = alert.Conversation;
            if (!_shown.TryGetValue(where, out var id))
            {
                _shown[where] = id = Guid.NewGuid().ToString();
            }

            _alerts[id] = alert;
            using var content = new UNMutableNotificationContent
            {
                Title = hasSeveralNetworks && where.Kind != ConversationKind.Server ? $"{alert.Title} ({where.Network.Title})" : alert.Title,
                Body = alert.Text,
                CategoryIdentifier = !where.IsTalk ? Other : alert.CanReply ? Talk : TalkOnly,
                ThreadIdentifier = id,
            };
            using var request = UNNotificationRequest.FromIdentifier(id, content, null);
            await _center.AddNotificationRequestAsync(request);
            if (_shown.GetValueOrDefault(where) != id)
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

    /// <summary>The system lets us show them. Null until it was asked.</summary>
    public bool? IsAllowed { get; private set; }

    /// <summary>Takes away those about what was read since.</summary>
    public void Clean(bool isActive)
    {
        foreach (var (where, id) in _shown.ToList())
        {
            var alert = _alerts[id];
            if (alert.Kind == AlertKind.Test)
            {
                continue;
            }

            if (where.IsTalk ? (where.Unread == 0 && alert.Kind != AlertKind.Reaction) || (isActive && where == where.Network.App.Current) : isActive)
            {
                _shown.Remove(where);
                _center.RemoveDeliveredNotifications([id]);
                _old.Enqueue(id);
            }
        }

        // Someone can be typing an answer in one of the last.
        while (_old.Count > 50)
        {
            _alerts.Remove(_old.Dequeue());
        }
    }

    public void RemoveAll()
    {
        _shown.Clear();
        _alerts.Clear();
        _old.Clear();
        _center.RemoveAllDeliveredNotifications();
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
            if (_alerts.Remove(id, out var alert))
            {
                if (_shown.GetValueOrDefault(alert.Conversation) == id)
                {
                    _shown.Remove(alert.Conversation);
                }

                if (what.Length > 0)
                {
                    Chosen?.Invoke(alert, what, text);
                }
            }
        });
        completionHandler();
    }

    private async Task<bool> AskAsync()
    {
        var (isAllowed, _) = await _center.RequestAuthorizationAsync(UNAuthorizationOptions.Alert);
        IsAllowed = isAllowed;
        return isAllowed;
    }
}
