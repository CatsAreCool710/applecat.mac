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
/// put in a buffer of the user's or taken out of it, or a bouncer has something to show.
/// </summary>
public sealed class ListWatch(ChatApp app, Action changed)
{
    private readonly HashSet<Conversation> _watched = [];

    /// <summary>To be called when conversations or networks came or went.</summary>
    public void Look()
    {
        var all = app.Networks.SelectMany(n => n.Conversations).Concat(app.Windows).ToHashSet();
        foreach (var gone in _watched.Except(all).ToList())
        {
            _watched.Remove(gone);
            gone.PropertyChanged -= OnChanged;
        }

        foreach (var added in all.Where(_watched.Add))
        {
            added.PropertyChanged += OnChanged;
        }
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Conversation.IsListed) or nameof(Conversation.Buffer) or nameof(Conversation.Parts))
        {
            changed();
        }
    }
}
