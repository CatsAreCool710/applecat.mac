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

/// <summary>Where a row is in a tree.</summary>
/// <param name="Level">1 for those at the top.</param>
/// <param name="IsOpen">What belongs to it is shown below it, or isn't. Null when nothing does.</param>
public readonly record struct TreePlace(int Level, bool? IsOpen);

/// <summary>
/// The conversations as a tree: those of a network are below it, and can be put away. What is unread
/// in them is then counted at the network.
/// </summary>
public sealed class ConversationTree
{
    private readonly HashSet<ChatNetwork> _closed = [];

    /// <summary>What was last given as unread in the networks that are closed.</summary>
    private string _unread = "";

    /// <summary>Quiet ones that stay in the list, although the user only wants to see what has something new.</summary>
    private HashSet<Conversation> _staying = [];

    /// <summary>What the list shows.</summary>
    /// <param name="staying">What is in it now, while the user is there. Nothing goes from under them.</param>
    public IReadOnlyList<Conversation> Rows(IEnumerable<Conversation> all, IEnumerable<Conversation>? staying = null)
    {
        _staying = [.. staying ?? []];
        List<Conversation> rows = [.. all.Where(IsWanted)];
        _closed.IntersectWith(rows.Select(c => c.Network));
        return [.. rows.Where(c => PlaceOf(c).Level == 1 || !_closed.Contains(c.Network))];
    }

    public TreePlace PlaceOf(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return conversation.Kind switch
        {
            ConversationKind.Server => new(1, conversation.Network.Conversations.Count(IsInList) > 1 ? !_closed.Contains(conversation.Network) : null),
            ConversationKind.Window => new(1, null),
            _ => new(2, null),
        };
    }

    /// <summary>It has a place of its own. Bouncers seldom do, and what is in a buffer of the user's is only there.</summary>
    private bool IsInList(Conversation conversation) => conversation is { IsListed: true, IsPart: false } && IsWanted(conversation);

    private bool IsWanted(Conversation conversation) => conversation.IsInList || _staying.Contains(conversation);

    /// <summary>Shows the conversations of a network, or puts them away.</summary>
    public void Open(ChatNetwork network, bool isOpen)
    {
        if (isOpen)
        {
            _closed.Remove(network);
        }
        else
        {
            _closed.Add(network);
        }
    }

    /// <summary>The row that stands for a conversation: its own, or that of its network while it is put away.</summary>
    public Conversation RowOf(Conversation conversation) =>
        PlaceOf(conversation).Level > 1 && _closed.Contains(conversation.Network) ? conversation.Network.Server : conversation;

    /// <summary>What a screen reader says for a row.</summary>
    public string Spoken(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return Inside(conversation) is ( > 0 and var unread, var mentions)
            ? $"{conversation.Spoken}, inside {(mentions > 0 ? Wording.Count(mentions, "mention", "mentions") + ", " : "")}{unread} unread" : conversation.Spoken;
    }

    /// <summary>How many are unread, as it is shown before the name.</summary>
    public string UnreadOf(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return Inside(conversation) is ( > 0 and var unread, var mentions)
        ? $"{conversation.Unread + unread}{(conversation.Mentions + mentions > 0 ? " @" : "")}" : MorePages.UnreadOf(conversation);
    }

    /// <summary>What is new in what a row stands for, by what matters most of it.</summary>
    public ActivityKind ActivityOf(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return conversation.Kind == ConversationKind.Server && _closed.Contains(conversation.Network) ? conversation.Network.Conversations.Where(IsInList).Append(conversation).Max(c => c.Activity) : conversation.Activity;
    }

    /// <summary>What is unread in what is put away isn't what it was. For now and then.</summary>
    public bool IsOld()
    {
        var now = string.Join(' ', _closed.Select(n => Inside(n.Server)));
        (now, _unread) = (_unread, now);
        return now != _unread;
    }

    /// <summary>What is unread in the conversations that a row stands for besides itself.</summary>
    private (int Unread, int Mentions) Inside(Conversation row)
    {
        var inside = row.Kind == ConversationKind.Server && _closed.Contains(row.Network) ? row.Network.Conversations.Where(c => c != row && IsInList(c)) : [];
        return inside.Aggregate((Unread: 0, Mentions: 0), (sum, c) => (sum.Unread + c.Unread, sum.Mentions + c.Mentions));
    }
}
