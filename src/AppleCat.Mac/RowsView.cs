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
using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>
/// What is seen of a row. For VoiceOver it is one piece of text, whatever is in it, so that a row
/// is read once and as a whole.
/// </summary>
internal sealed class RowCell : NSTableCellView
{
    private readonly NSTextField _text = Views.Label("");
    private readonly NSLayoutConstraint? _top;
    private readonly NSLayoutConstraint? _bottom;
    private NSLayoutConstraint? _left;

    public RowCell()
    {
        _text.Selectable = false;
        _text.HideFromVoiceOver();
        this.Fill(_text, 3);
        _top = Constraints.FirstOrDefault(c => c.FirstAttribute == NSLayoutAttribute.Top);
        _bottom = Constraints.FirstOrDefault(c => c.FirstAttribute == NSLayoutAttribute.Bottom);
        TextField = _text;
        AccessibilityElement = true;
        AccessibilityRole = NSAccessibilityRoles.StaticTextRole;
    }

    /// <param name="scale">How large it is, beside the rest of the window.</param>
    public void Show(string text, string spoken, NFloat indent, bool isBold, NFloat scale)
    {
        var font = isBold ? Theme.Bold(Theme.Control) : Theme.Control;
        _text.Font = scale == 1 ? font : NSFontManager.SharedFontManager.ConvertFont(font, font.PointSize * scale) ?? font;
        _text.StringValue = text;
        ToolTip = text;

        // The system gives the tip to VoiceOver as help, and that would say it all again.
        AccessibilityHelp = "";
        _text.LineBreakMode = NSLineBreakMode.TruncatingTail;
        _text.MaximumNumberOfLines = 1;
        _left ??= Constraints.FirstOrDefault(c => c.FirstAttribute == NSLayoutAttribute.Leading);
        if (_left is not null)
        {
            _left.Constant = 3 + indent;
        }

        Say(spoken);
    }

    public void Show(string text, string spoken, NFloat indent = default, bool isBold = false) => Show(text, spoken, indent, isBold, 1);

    public void Show(NSAttributedString text, string spoken)
    {
        _text.AttributedStringValue = text;
        if (_top is not null && _bottom is not null)
        {
            (_top.Constant, _bottom.Constant) = (Theme.MessageSpace, -Theme.MessageSpace);
        }

        Say(spoken);
    }

    /// <summary>VoiceOver's way to press something: the same as Enter.</summary>
    public override bool AccessibilityPerformPress() => Do(static table => table.Choose());

    public override bool AccessibilityPerformShowMenu() => Do(static table => table.ShowMenu());

    private bool Do(Action<KeyTable> act)
    {
        var at = Superview;
        while (at is not null and not KeyTable)
        {
            at = at.Superview;
        }

        if (at is not KeyTable table || table.RowForView(this) is not (>= 0 and var row))
        {
            return false;
        }

        table.SelectRow(row, false);
        act(table);
        return true;
    }

    private void Say(string spoken)
    {
        using var value = new NSString(spoken);
        AccessibilityValue = value;
    }
}

/// <summary>A table that gives its keys and its menu to someone else.</summary>
internal sealed class KeyTable : NSTableView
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
        if (theEvent.ButtonNumber == 2 && MiddleClicked is { } clicked)
        {
            if (GetRow(ConvertPointFromView(theEvent.LocationInWindow, null)) is >= 0 and var row)
            {
                clicked((int)row);
            }
        }
        else
        {
            base.OtherMouseUp(theEvent);
        }
    }

    public override NSMenu? MenuForEvent(NSEvent theEvent)
    {
        var row = GetRow(ConvertPointFromView(theEvent.LocationInWindow, null));
        if (row >= 0)
        {
            SelectRow(row, false);
        }

        return MenuWanted?.Invoke();
    }
}

/// <summary>The part behind a row of messages, whose colors must stay readable when it is selected.</summary>
internal sealed class ShadedRow(Func<NSView, bool> isShaded) : NSTableRowView
{
    public override NSBackgroundStyle InteriorBackgroundStyle => NSBackgroundStyle.Normal;

    public override void DrawBackground(CGRect dirtyRect)
    {
        (isShaded(this) ? Theme.Shade : Theme.Background).ToColor().SetFill();
        NSGraphics.RectFill(Bounds);
    }

    public override void DrawSelection(CGRect dirtyRect)
    {
        Theme.Selection.ToColor().SetFill();
        NSGraphics.RectFill(Bounds);
    }
}

/// <summary>
/// A list in which each thing is one row, with one text for VoiceOver. The keyboard stays where it
/// is when rows are added.
/// </summary>
internal sealed class RowsView<T>
    where T : class
{
    private readonly List<T> _items = [];
    private readonly TableSource _source;
    private readonly Action<RowCell, T> _show;
    private bool _isChanging;

    /// <param name="name">What the list is called.</param>
    /// <param name="isShaded">For messages: whether a row has a shade behind it.</param>
    public RowsView(string name, Action<RowCell, T> show, Func<T, bool>? isShaded = null)
    {
        _show = show;
        _source = new TableSource(() => _items.Count, (cell, at) => _show(cell, _items[at]), () =>
        {
            if (!_isChanging)
            {
                SelectionChanged?.Invoke();
            }
        }, isShaded is null ? null : at => at < _items.Count && isShaded(_items[at]));
        Table = new KeyTable
        {
            HeaderView = null,
            AllowsEmptySelection = true,
            AllowsMultipleSelection = false,
            AllowsTypeSelect = isShaded is null,
            UsesAutomaticRowHeights = isShaded is not null,
            RowHeight = isShaded is null ? Theme.RowHeight : 22,
            Style = NSTableViewStyle.FullWidth,
            IntercellSpacing = new CGSize(0, 0),
            ColumnAutoresizingStyle = NSTableViewColumnAutoresizingStyle.Uniform,
        };
        Table.Name(name);
        Table.AddColumn(new NSTableColumn("row") { ResizingMask = NSTableColumnResizing.Autoresizing });
        Table.Source = _source;
        Table.Choose = () => Choose();
        Table.DoubleClick += (_, _) => Choose();
        Table.MiddleClicked = at =>
        {
            if (at < _items.Count)
            {
                MiddleClicked?.Invoke(_items[at]);
            }
        };
        Table.Pressed = keys => keys.ToString() switch
        {
            "Enter" => Choose(),
            _ => Pressed?.Invoke(keys) == true,
        };
        Scroll = Views.Scrolled(Table);
    }

    public KeyTable Table { get; }

    public NSScrollView Scroll { get; }

    public IReadOnlyList<T> Items => _items;

    /// <summary>Enter, or a double click.</summary>
    public event Action<T>? Chosen;

    public event Action? SelectionChanged;

    /// <summary>The middle button of the mouse, on a row.</summary>
    public event Action<T>? MiddleClicked;

    public Func<KeyChord, bool>? Pressed { get; set; }

    /// <summary>The selected row, or -1.</summary>
    public int Index => (int)Table.SelectedRow;

    public T? Selected => Index is >= 0 and var at && at < _items.Count ? _items[at] : null;

    public bool HasFocus => Table.Window is { } window && window.FirstResponder == Table;

    /// <summary>Takes out some rows and puts others in their place. What is on the screen stays where it is.</summary>
    public void Replace(int at, int count, IReadOnlyList<T> added)
    {
        var top = Table.RowsInRect(Table.VisibleRect());
        var isAbove = top.Length > 0 && at + count <= (int)top.Location && _items.Count > 0;
        var gap = isAbove ? Table.VisibleRect().Y - Table.RectForRow(top.Location).Y : 0;

        _isChanging = true;
        var selected = Selected;
        for (var i = at; i < at + count; i++)
        {
            Listen(_items[i], isOn: false);
        }

        _items.RemoveRange(at, count);
        _items.InsertRange(at, added);
        foreach (var item in added)
        {
            Listen(item, isOn: true);
        }

        Table.BeginUpdates();
        if (count > 0)
        {
            Table.RemoveRows(NSIndexSet.FromNSRange(new NSRange(at, count)), NSTableViewAnimation.None);
        }

        if (added.Count > 0)
        {
            Table.InsertRows(NSIndexSet.FromNSRange(new NSRange(at, added.Count)), NSTableViewAnimation.None);
        }

        Table.EndUpdates();
        if (selected is not null && Selected != selected && _items.IndexOf(selected) is >= 0 and var now)
        {
            // It was replaced by itself.
            Table.SelectRow(now, false);
        }

        _isChanging = false;
        if (isAbove)
        {
            Table.ScrollPoint(new CGPoint(0, Table.RectForRow(top.Location + added.Count - count).Y + gap));
        }
    }

    /// <summary>Has these rows from now on. What stays the same keeps its row, and the selection its place.</summary>
    public void Fill(IReadOnlyList<T> items)
    {
        var start = 0;
        while (start < items.Count && start < _items.Count && Equals(items[start], _items[start]))
        {
            start++;
        }

        var end = 0;
        while (end < items.Count - start && end < _items.Count - start && Equals(items[^(end + 1)], _items[^(end + 1)]))
        {
            end++;
        }

        if (_items.Count - start - end > 0 || items.Count - start - end > 0)
        {
            Replace(start, _items.Count - start - end, [.. items.Skip(start).Take(items.Count - start - end)]);
        }
    }

    public void Select(int at, bool scrolls = true)
    {
        if (at < 0 || at >= _items.Count)
        {
            Table.DeselectAll(null);
            return;
        }

        Table.SelectRow(at, false);
        if (scrolls)
        {
            Table.ScrollRowToVisible(at);
        }
    }

    public void Select(T? item) => Select(item is null ? -1 : _items.IndexOf(item));

    public void ScrollTo(int at)
    {
        if (at >= 0 && at < _items.Count)
        {
            Table.ScrollRowToVisible(at);
        }
    }

    /// <summary>Gives the list the keyboard, at the selected row or else the one that is given.</summary>
    public void Focus(int otherwise = 0)
    {
        if (Index < 0)
        {
            Select(Math.Min(otherwise, _items.Count - 1));
        }

        Table.Window?.MakeFirstResponder(Table);
    }

    /// <summary>Shows every row again, when how it looks or what is said about it changed.</summary>
    public void Refresh()
    {
        if (_items.Count > 0)
        {
            Table.ReloadData(NSIndexSet.FromNSRange(new NSRange(0, _items.Count)), NSIndexSet.FromIndex(0));
            Table.NoteHeightOfRowsWithIndexesChanged(NSIndexSet.FromNSRange(new NSRange(0, _items.Count)));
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

    private void Listen(T item, bool isOn)
    {
        if (item is INotifyPropertyChanged about)
        {
            if (isOn)
            {
                about.PropertyChanged += OnChanged;
            }
            else
            {
                about.PropertyChanged -= OnChanged;
            }
        }
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Only what is on the screen has a cell. The others are made when they come into view.
        if (sender is T item && _items.IndexOf(item) is >= 0 and var at && Table.GetView(0, at, false) is RowCell cell)
        {
            _show(cell, item);
            Table.NoteHeightOfRowsWithIndexesChanged(NSIndexSet.FromIndex(at));
        }
    }
}

/// <summary>What AppKit asks about a table. It can't call a generic class, so this one stands between.</summary>
internal sealed class TableSource(Func<int> count, Action<RowCell, int> show, Action selected, Func<int, bool>? isShaded) : NSTableViewSource
{
    public override nint GetRowCount(NSTableView tableView) => count();

    public override NSView GetViewForItem(NSTableView tableView, NSTableColumn tableColumn, nint row)
    {
        var cell = tableView.MakeView("row", this) as RowCell ?? new RowCell { Identifier = "row" };
        if (row >= 0 && row < count())
        {
            show(cell, (int)row);
        }

        return cell;
    }

    public override NSTableRowView GetRowView(NSTableView tableView, nint row) =>
        isShaded is null ? new NSTableRowView() : new ShadedRow(view => tableView.RowForView(view) is >= 0 and var at && isShaded((int)at));

    public override void SelectionDidChange(NSNotification notification) => selected();
}
