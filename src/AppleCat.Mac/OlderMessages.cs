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

/// <summary>One pane can be fetching older messages when the user asks for them as well.</summary>
internal sealed class OlderMessages
{
    private readonly Dictionary<Conversation, bool> _loading = [];

    public async Task LoadAsync(Conversation where, bool asked, Func<Task<int>> load, Action<string> say)
    {
        if (!_loading.TryAdd(where, asked))
        {
            if (asked)
            {
                _loading[where] = true;
                say("Still loading older messages");
            }

            return;
        }

        try
        {
            // The command already answers a request made by hand. A scroll would have been silent.
            var count = await load();
            if (!asked && _loading[where])
            {
                say(count switch
                {
                    < 0 => "Older messages can't be read",
                    0 => "No older messages",
                    _ => Wording.Count(count, "older message", "older messages"),
                });
            }
        }
        finally
        {
            _loading.Remove(where);
        }
    }
}
