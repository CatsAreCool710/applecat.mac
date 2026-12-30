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

using System.ComponentModel;
using AppleCat.Core;

namespace AppleCat.Forms;

/// <summary>
/// Tells when conversations come into the list or leave it without being opened or closed: a channel is
/// put in a buffer with others or taken out of it, a Status window is closed, a bouncer has something to
/// show, or the user only wants to see what has something new.
/// </summary>
public sealed class ListWatch
{
    private readonly ChatApp _app;
    private readonly Action _changed;

    /// <summary>All there are, and whether they were in the list when it was looked at last.</summary>
    private readonly Dictionary<Conversation, bool> _watched = [];

    public ListWatch(ChatApp app, Action changed)
    {
        ArgumentNullException.ThrowIfNull(app);
        (_app, _changed) = (app, changed);

        // What the user wants to see there is a setting. The open ones and those beside them are always there.
        app.PreferencesChanged += Compare;
        app.Splits.Changed += Compare;
        app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChatApp.Current))
            {
                Compare();
            }
        };
    }

    /// <summary>To be called when conversations or networks came or went.</summary>
    public void Look()
    {
        var all = _app.Networks.SelectMany(n => n.Conversations).Concat(_app.Windows).ToHashSet();
        foreach (var gone in _watched.Keys.Except(all).ToList())
        {
            _watched.Remove(gone);
            gone.PropertyChanged -= OnChanged;
        }

        foreach (var here in all)
        {
            if (!_watched.ContainsKey(here))
            {
                here.PropertyChanged += OnChanged;
            }

            _watched[here] = here.IsInList;
        }
    }

    private void Compare()
    {
        var others = _watched.Where(w => w.Key.IsInList != w.Value).Select(w => w.Key).ToList();
        others.ForEach(o => _watched[o] ^= true);
        if (others.Count > 0)
        {
            _changed();
        }
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        var isOther = sender is Conversation it && it.IsInList != _watched.GetValueOrDefault(it);
        if (isOther)
        {
            _watched[(Conversation)sender!] ^= true;
        }

        if (isOther || e.PropertyName is nameof(Conversation.IsListed) or nameof(Conversation.Buffer) or nameof(Conversation.Parts) or nameof(Conversation.IsPinned) or nameof(Conversation.ListedName))
        {
            _changed();
        }
    }
}
