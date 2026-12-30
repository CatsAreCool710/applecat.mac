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

namespace AppleCat.Mac;

/// <summary>What a notification is about. Someone can still be typing in one that just went away.</summary>
internal sealed class NotificationHistory
{
    private readonly Dictionary<string, Alert> _alerts = [];
    private readonly Dictionary<Conversation, string> _shown = [];
    private readonly Queue<string> _old = [];

    /// <summary>Whether a message deserves a notification as well. Test notifications always get through.</summary>
    public static bool ShouldShow(Alert alert)
    {
        var app = alert.Conversation.Network.App;
        var p = app.Preferences;
        return alert.Kind == AlertKind.Test || (!alert.IsSeen && (!app.IsActive || (p.NotifiesInFront && !app.Sees(alert.Conversation)))
            && p.ShowsNotifications && (p.PopsUpSpoken || !alert.IsSpoken));
    }

    public string Show(Alert alert, Func<string> next)
    {
        if (!_shown.TryGetValue(alert.Conversation, out var id))
        {
            _shown[alert.Conversation] = id = next();
        }

        _alerts[id] = alert;
        return id;
    }

    public bool IsShown(Conversation where, string id) => _shown.GetValueOrDefault(where) == id;

    public Alert? Take(string id)
    {
        if (!_alerts.Remove(id, out var alert))
        {
            return null;
        }

        if (IsShown(alert.Conversation, id))
        {
            _shown.Remove(alert.Conversation);
        }

        return alert;
    }

    public string[] Clean()
    {
        List<string> gone = [];
        foreach (var (where, id) in _shown.ToList())
        {
            if (_alerts[id].IsOver)
            {
                _shown.Remove(where);
                gone.Add(id);
                _old.Enqueue(id);
            }
        }

        while (_old.Count > 50)
        {
            _alerts.Remove(_old.Dequeue());
        }

        return [.. gone];
    }

    public string[] Clear()
    {
        var all = _alerts.Keys.ToArray();
        _shown.Clear();
        _alerts.Clear();
        _old.Clear();
        return all;
    }
}
