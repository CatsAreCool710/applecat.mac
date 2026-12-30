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
using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>The part of AppKit that shows a tree. It gives its keys and its menu to the list.</summary>
internal sealed class KeyOutline : NSOutlineView, IRowTable
{
    public Func<KeyChord, bool>? Pressed { get; set; }

    public Func<NSMenu?>? MenuWanted { get; set; }

    public Action Choose { get; set; } = static () => { };

    /// <summary>The middle button of the mouse was clicked on a row.</summary>
    public Action<int>? MiddleClicked { get; set; }

    /// <summary>It got the keyboard, or lost it.</summary>
    public Action<bool>? Focused { get; set; }

    /// <summary>Shows the menu of the selected row, below it.</summary>
    public void ShowMenu()
    {
        if (MenuWanted?.Invoke() is { } menu)
        {
            var row = SelectedRow >= 0 ? RectForRow(SelectedRow) : new CGRect(0, VisibleRect().Y, 0, 0);
            menu.PopUpMenu(null, new CGPoint(20, row.GetMaxY()), this);
        }
    }

    public override bool BecomeFirstResponder()
    {
        var isDone = base.BecomeFirstResponder();
        Focused?.Invoke(true);
        return isDone;
    }

    public override bool ResignFirstResponder()
    {
        var isDone = base.ResignFirstResponder();
        Focused?.Invoke(false);
        return isDone;
    }

    public override void KeyDown(NSEvent theEvent)
    {
        if (KeyNames.From(theEvent) is not { } keys || Pressed?.Invoke(keys) != true)
        {
            base.KeyDown(theEvent);
        }
    }

    public override void OtherMouseUp(NSEvent theEvent)
    {
        if (theEvent.ButtonNumber != 2)
        {
            base.OtherMouseUp(theEvent);
        }
        else if (GetRow(ConvertPointFromView(theEvent.LocationInWindow, null)) is >= 0 and var row)
        {
            MiddleClicked?.Invoke((int)row);
        }
    }

    public override NSMenu? MenuForEvent(NSEvent theEvent)
    {
        if (GetRow(ConvertPointFromView(theEvent.LocationInWindow, null)) is >= 0 and var row && !IsRowSelected(row))
        {
            SelectRow(row, false);
        }

        return MenuWanted?.Invoke();
    }
}

/// <summary>
/// The conversations. Those of a network are below it, and Left and Right put them away and show them,
/// which AppKit does and VoiceOver tells.
/// </summary>
internal sealed partial class ConversationList
{
    private readonly ConversationTree _tree;
    private readonly Action<RowCell, Conversation> _show;
    private readonly Dictionary<Conversation, Node> _nodes = [];
    private readonly List<Node> _roots = [];
    private readonly Source _source;
    private readonly Looks _looks;
    private bool _isChanging;

    /// <param name="tree">Which networks are put away.</param>
    public ConversationList(ConversationTree tree, Action<RowCell, Conversation> show)
    {
        (_tree, _show, _source, _looks) = (tree, show, new(this, _roots), new(this));
        Table = new KeyOutline
        {
            HeaderView = null,
            AllowsEmptySelection = true,
            RowHeight = Theme.RowHeight,
            Style = NSTableViewStyle.FullWidth,
            IntercellSpacing = new CGSize(0, 0),
            IndentationPerLevel = 14,
            AutoresizesOutlineColumn = false,
            ColumnAutoresizingStyle = NSTableViewColumnAutoresizingStyle.Uniform,
        };
        Table.Name("Buffers");
        var column = new NSTableColumn("row") { ResizingMask = NSTableColumnResizing.Autoresizing };
        Table.AddColumn(column);
        Table.OutlineTableColumn = column;
        (Table.DataSource, Table.Delegate) = (_source, _looks);
        Table.Choose = () => Choose();
        Table.DoubleClick += (_, _) =>
        {
            if (Table.ClickedRow >= 0)
            {
                Choose();
            }
        };
        Table.Activated += (_, _) =>
        {
            if (Table.ClickedRow >= 0 && Selected is { } clicked)
            {
                Clicked?.Invoke(clicked);
            }
        };
        Table.MiddleClicked = at =>
        {
            if (ItemAt(at) is { } item)
            {
                MiddleClicked?.Invoke(item);
            }
        };
        Table.Pressed = keys => keys.ToString() is "Enter" or "Space" && Choose();
        Scroll = Views.Scrolled(Table);
    }

    public KeyOutline Table { get; }

    public NSScrollView Scroll { get; }

    /// <summary>Enter, Space or a double click.</summary>
    public event Action<Conversation>? Chosen;

    public event Action<Conversation>? Clicked;

    /// <summary>The middle button of the mouse, on a row.</summary>
    public event Action<Conversation>? MiddleClicked;

    public Conversation? Selected => ItemAt((int)Table.SelectedRow);

    public bool HasFocus => Table.Window is { } window && window.FirstResponder == Table;

    /// <summary>Has these conversations from now on, or those of them that the user wants to see. What stays keeps its place, and the selection too.</summary>
    /// <param name="stays">What is in it now stays, also when the user only wants to see what has something new.</param>
    public void Fill(IEnumerable<Conversation> conversations, bool stays = false)
    {
        HashSet<Conversation> staying = stays ? [.. _nodes.Keys] : [];
        List<Conversation> all = [.. conversations.Where(c => c.IsInList || staying.Contains(c))];

        // The tree counts those that are in the list. Which rows are put away is for AppKit here.
        _ = _tree.Rows(all, staying);
        foreach (var gone in _nodes.Keys.Except(all).ToList())
        {
            gone.PropertyChanged -= OnChanged;
        }

        foreach (var added in all.Where(c => !_nodes.ContainsKey(c)))
        {
            _nodes[added] = new Node(added);
            added.PropertyChanged += OnChanged;
        }

        var (from, selected) = (Table.SelectedRow, Selected);
        _isChanging = true;
        Table.BeginUpdates();
        Change(null, _roots, [.. all.Where(IsRoot).Select(c => _nodes[c])]);
        Table.EndUpdates();
        foreach (var root in _roots)
        {
            var had = root.Inside.Count;
            Table.BeginUpdates();
            Change(root, root.Inside, [.. all.Where(c => c.Above == root.Item).Select(c => _nodes[c])]);
            Table.EndUpdates();
            if (had > 0 != root.Inside.Count > 0)
            {
                // Whether it can be opened is only asked then.
                Table.ReloadItem(root, false);
            }

            if (_tree.PlaceOf(root.Item).IsOpen == true && !Table.IsItemExpanded(root))
            {
                Table.ExpandItem(root);
            }
        }

        foreach (var gone in _nodes.Keys.Except(all).ToList())
        {
            _nodes.Remove(gone);
        }

        if (selected is not null && Selected != selected && _nodes.TryGetValue(selected, out var moved) && Table.RowForItem(moved) is >= 0 and var at)
        {
            // It is below its network now, or no longer, and AppKit takes that for another one.
            Table.SelectRow(at, false);
        }

        if (from >= 0 && Table.SelectedRow < 0 && Table.RowCount > 0)
        {
            // The one that was selected is gone, so the row that is there now takes its place.
            Table.SelectRow(Math.Min((int)from, (int)Table.RowCount - 1), false);
        }

        _isChanging = false;
    }

    /// <summary>Use the same path as the disclosure arrow, including where the selection goes.</summary>
    public void Open(Conversation server, bool isOpen)
    {
        if (_nodes.TryGetValue(server, out var node) && node.Inside.Count > 0)
        {
            if (isOpen)
            {
                Table.ExpandItem(node);
            }
            else
            {
                Table.CollapseItem(node);
            }
        }
    }

    public void Select(Conversation? item)
    {
        var row = item is not null && _nodes.TryGetValue(item, out var node) ? Table.RowForItem(node) : -1;
        if (row < 0)
        {
            Table.DeselectAll(null);
            return;
        }

        Table.SelectRow(row, false);
        Table.ScrollRowToVisible(row);
    }

    /// <summary>Gives the list the keyboard, at the selected row or else the first.</summary>
    public void Focus()
    {
        if (Table.SelectedRow < 0 && Table.RowCount > 0)
        {
            Table.SelectRow(0, false);
        }

        Table.Window?.MakeFirstResponder(Table);
    }

    /// <summary>Shows every row again, when how it looks or what is said about it changed.</summary>
    public void Refresh()
    {
        foreach (var node in _nodes.Values)
        {
            Show(node);
        }

        Table.EnumerateAvailableRowViews(static (row, _) => row.NeedsDisplay = true);
    }

    /// <summary>How wide the list has to be for the longest name in it.</summary>
    public double Widest()
    {
        using var cell = new RowCell();
        NFloat widest = 0;
        for (var row = 0; row < Table.RowCount; row++)
        {
            if (ItemAt(row) is { } item)
            {
                _show(cell, item);
                var place = Table.GetCellFrame(0, row);
                widest = NFloat.Max(widest, place.X + cell.Wanted + NFloat.Max(0, Table.Bounds.Width - place.GetMaxX()));
            }
        }

        return NFloat.Ceiling(widest + Views.BarOf(Scroll));
    }

    /// <summary>A network, a buffer of the user's, or a channel whose network has no row.</summary>
    private static bool IsRoot(Conversation c) => c.Above is null;

    private Conversation? ItemAt(int row) => row >= 0 && Table.ItemAtRow(row) is Node node ? node.Item : null;

    /// <summary>Makes one list into the other with as few steps as it takes, so that nothing else is read again.</summary>
    private void Change(Node? above, List<Node> now, List<Node> next)
    {
        for (var i = now.Count - 1; i >= 0; i--)
        {
            if (!next.Contains(now[i]))
            {
                now.RemoveAt(i);
                using var at = NSIndexSet.FromIndex(i);
                Table.RemoveItems(at, above, NSTableViewAnimation.None);
            }
        }

        for (var i = 0; i < next.Count; i++)
        {
            if (i < now.Count && now[i] == next[i])
            {
                continue;
            }

            var was = now.IndexOf(next[i]);
            if (was >= 0)
            {
                now.RemoveAt(was);
                now.Insert(i, next[i]);
                Table.MoveItem(was, above, i, above);
            }
            else
            {
                now.Insert(i, next[i]);
                using var at = NSIndexSet.FromIndex(i);
                Table.InsertItems(at, above, NSTableViewAnimation.None);
            }
        }
    }

    private bool Choose()
    {
        if (Selected is { } item)
        {
            Chosen?.Invoke(item);
        }

        return true;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is Conversation item && _nodes.TryGetValue(item, out var node))
        {
            Show(node);
        }
    }

    /// <summary>Only what is on the screen has a cell. The others are made when they come into view.</summary>
    private void Show(Node node)
    {
        if (Table.RowForItem(node) is >= 0 and var row && Table.GetView(0, row, false) is RowCell cell)
        {
            _show(cell, node.Item);
        }
    }

    /// <summary>The user showed what is below a network, or put it away.</summary>
    private void OnOpened(NSNotification about, bool isOpen)
    {
        if (_isChanging || about.UserInfo?["NSObject"] is not Node node)
        {
            return;
        }

        _tree.Open(node.Item.Network, isOpen);
        Show(node);
        if (!isOpen && Table.SelectedRow < 0)
        {
            // The one that was selected went, and its network stands for it.
            Select(node.Item);
        }
    }

    /// <summary>AppKit only takes objects of its own.</summary>
    private sealed class Node(Conversation item) : NSObject
    {
        public Conversation Item => item;

        public List<Node> Inside { get; } = [];
    }

    private sealed partial class Source(ConversationList list, List<Node> roots) : NSOutlineViewDataSource
    {
        private List<Node> InsideOf(NSObject? item) => item is Node node ? node.Inside : roots;

        public override nint GetChildrenCount(NSOutlineView outlineView, NSObject? item) => InsideOf(item).Count;

        public override NSObject GetChild(NSOutlineView outlineView, nint childIndex, NSObject? item) => InsideOf(item)[(int)childIndex];

        public override bool ItemExpandable(NSOutlineView outlineView, NSObject item) => InsideOf(item).Count > 0;
    }

    private sealed class Looks(ConversationList list) : NSOutlineViewDelegate
    {
        public override NSView GetView(NSOutlineView outlineView, NSTableColumn? tableColumn, NSObject item)
        {
            var cell = outlineView.MakeView("row", this) as RowCell ?? new RowCell { Identifier = "row" };
            if (item is Node node)
            {
                list._show(cell, node.Item);
            }

            return cell;
        }

        public override NSTableRowView RowViewForItem(NSOutlineView outlineView, NSObject item) => new ListRow(null);

        /// <summary>What typing the first letters looks for.</summary>
        public override string GetSelectString(NSOutlineView outlineView, NSTableColumn? tableColumn, NSObject item) => item is Node node ? MorePages.NameOf(node.Item) : "";

        /// <summary>The system's own search wants the # before the name of a channel, and the tabs don't.</summary>
        public override NSObject GetNextTypeSelectMatch(NSOutlineView outlineView, NSObject startItem, NSObject endItem, string searchString)
        {
            List<NSObject> rows = [.. Enumerable.Range(0, (int)outlineView.RowCount).Select(i => outlineView.ItemAtRow(i))];
            var found = Views.FindTyped(searchString, [.. rows.Select(i => GetSelectString(outlineView, null, i))], outlineView.RowForItem(startItem));
            return found >= 0 ? rows[found] : null!;
        }

        public override void ItemDidExpand(NSNotification notification) => list.OnOpened(notification, isOpen: true);

        public override void ItemDidCollapse(NSNotification notification) => list.OnOpened(notification, isOpen: false);
    }
}
