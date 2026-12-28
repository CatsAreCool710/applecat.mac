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

/// <summary>Conversations that are dragged to another place in the list. Where they can go is up to the window.</summary>
internal sealed partial class ConversationList
{
    private Conversation? _dragged;

    /// <summary>Where a conversation lands that is held over another, on its lower half or not: beside which one the line goes. Null where it can't.</summary>
    public Func<Conversation, Conversation, bool, (Conversation Beside, bool IsAfter)?>? PlaceOf { get; private set; }

    /// <summary>The same, once the button is let go.</summary>
    private Action<Conversation, Conversation, bool>? _drop;

    /// <summary>The mouse let go of a conversation, wherever that was.</summary>
    public event Action? DragEnded;

    /// <summary>Has the conversations dragged by the mouse.</summary>
    public void LetDrag(Func<Conversation, Conversation, bool, (Conversation Beside, bool IsAfter)?> place, Action<Conversation, Conversation, bool> drop)
    {
        (PlaceOf, _drop) = (place, drop);
        Table.RegisterForDraggedTypes([Dropping.Row]);
        Table.SetDraggingSourceOperationMask(NSDragOperation.Move, isLocal: true);
        Table.SetDraggingSourceOperationMask(NSDragOperation.None, isLocal: false);
        Table.VerticalMotionCanBeginDrag = true;
    }

    /// <summary>What a place in the list means: over which one, and beside which one it lands.</summary>
    internal ((Conversation Beside, bool IsAfter) Place, Conversation Over, bool IsAfter)? Landing(CGPoint point)
    {
        if (_dragged is not { } dragged || Table.RowCount == 0)
        {
            return null;
        }

        // Below the last one, that is meant.
        var row = Table.GetRow(point) is >= 0 and var at ? at : point.Y < 0 ? 0 : Table.RowCount - 1;
        var isAfter = point.Y > Table.RectForRow(row).GetMidY();
        return ItemAt((int)row) is { } over && PlaceOf?.Invoke(dragged, over, isAfter) is { } place ? (place, over, isAfter) : null;
    }

    private sealed partial class Source
    {
        public override INSPasteboardWriting PasteboardWriterForItem(NSOutlineView outlineView, NSObject item)
        {
            list._dragged = (item as Node)?.Item;
            return Dropping.NewRow();
        }

        public override NSDragOperation ValidateDrop(NSOutlineView outlineView, INSDraggingInfo info, NSObject? item, nint index)
        {
            if (list.Landing(outlineView.ConvertPointFromView(info.DraggingLocation, null)) is not var ((beside, isAfter), _, _) || !list._nodes.TryGetValue(beside, out var node))
            {
                return NSDragOperation.None;
            }

            // AppKit draws the line there.
            var above = roots.Contains(node) ? null : roots.Find(r => r.Inside.Contains(node));
            outlineView.SetDropItem(above, InsideOf(above).IndexOf(node) + (isAfter ? 1 : 0));
            return NSDragOperation.Move;
        }

        public override bool AcceptDrop(NSOutlineView outlineView, INSDraggingInfo info, NSObject? item, nint index)
        {
            if (list is not { _dragged: { } dragged, _drop: { } drop } || list.Landing(outlineView.ConvertPointFromView(info.DraggingLocation, null)) is not var (_, over, isAfter))
            {
                return false;
            }

            // The rows change, and AppKit isn't done with these.
            Views.Later(() => drop(dragged, over, isAfter));
            return true;
        }

        public override void DraggingSessionEnded(NSOutlineView outlineView, NSDraggingSession session, CGPoint screenPoint, NSDragOperation operation)
        {
            list._dragged = null;
            list.DragEnded?.Invoke();
        }
    }
}
