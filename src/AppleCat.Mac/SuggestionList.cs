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

using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>
/// Shows suggestions above the message box, which keeps the keyboard. The list can be explored
/// and pressed too, without leaving the box.
/// </summary>
internal sealed class SuggestionList
{
    private const int MostRows = 9;
    private readonly NSScrollView _box;
    private readonly RowsOf _rows;
    private readonly NSScrollView _scroll;
    private readonly NSTextField _keys = Views.Label("", wraps: false);
    private NSPanel? _panel;

    /// <param name="box">What they are shown above.</param>
    /// <param name="clicked">One was clicked.</param>
    public SuggestionList(NSScrollView box, Suggestions suggestions, Action<int> clicked)
    {
        _box = box;
        _rows = new RowsOf(clicked) { AccessibilityElement = true, AccessibilityRole = NSAccessibilityRoles.ListRole };
        _rows.Name("Suggestions");
        _scroll = Views.Scrolled(_rows);
        suggestions.Changed += Show;
    }

    private void Show(ShownSuggestions? all)
    {
        if (all is null || _box.Window is not { } window)
        {
            Hide();
            return;
        }

        var changed = _rows.Show(all.Rows, all.Chosen);
        _keys.Tell(all.Keys);
        _keys.TextColor = Theme.Colors.Dim.ToColor();
        _keys.Font = Theme.Control;
        const float Edge = 1, Beside = 8;
        var below = all.Keys.Length > 0 ? NFloat.Ceiling(_keys.FittingSize.Height) + 8 : 0;
        var place = window.ConvertRectToScreen(_box.ConvertRectToView(_box.Bounds, null));
        var room = (window.Screen ?? NSScreen.MainScreen).VisibleFrame;
        var width = NFloat.Min(NFloat.Max(NFloat.Max(260, _rows.Widest), _keys.FittingSize.Width + (2 * Beside)) + (2 * Edge), room.Width);
        var height = (Math.Min(MostRows, all.Rows.Count) * _rows.RowHeight) + below + (2 * Edge);
        var bottom = place.GetMaxY() + 2;
        var frame = new CGRect(NFloat.Clamp(place.X, room.X, NFloat.Max(room.X, room.GetMaxX() - width)), bottom + height <= room.GetMaxY() ? bottom : place.Y - height - 2, width, height);
        if (_panel is null)
        {
            var content = new Framed();
            foreach (var view in new NSView[] { _scroll, _keys })
            {
                view.TranslatesAutoresizingMaskIntoConstraints = true;
                content.AddSubview(view);
            }

            _panel = new NSPanel(frame, NSWindowStyle.Borderless | NSWindowStyle.NonactivatingPanel, NSBackingStore.Buffered, false)
            {
                ContentView = content,
                HasShadow = true,
                AccessibilityElement = false,
            };
            _panel.ReleaseWhenClosed(false);
        }

        _panel.SetFrame(frame, true);
        _scroll.Frame = new CGRect(Edge, Edge + below, width - (2 * Edge), height - below - (2 * Edge));
        _scroll.BackgroundColor = Theme.Colors.Back.ToColor();
        _keys.Frame = new CGRect(Beside, Edge + 4, width - (2 * Beside), NFloat.Max(0, below - 8));
        _keys.Hidden = below == 0;
        _rows.SetFrameSize(new CGSize(_scroll.ContentSize.Width, all.Rows.Count * _rows.RowHeight));
        _rows.ScrollToChosen();
        _panel.ContentView!.NeedsDisplay = true;
        if (_panel.ParentWindow is null)
        {
            window.AddChildWindow(_panel, NSWindowOrderingMode.Above);
            _box.DocumentView?.AccessibilitySharedFocusElements = [_rows];
        }

        if (changed)
        {
            NSAccessibility.PostNotification(_rows, NSAccessibilityElement.SelectedChildrenChangedNotification);
        }
    }

    private void Hide()
    {
        if (_panel is { } panel)
        {
            _box.DocumentView?.AccessibilitySharedFocusElements = null;
            panel.ParentWindow?.RemoveChildWindow(panel);
            panel.OrderOut(null);
        }
    }

    /// <summary>What the rows are on, with a line around it.</summary>
    private sealed class Framed : NSView
    {
        public override void DrawRect(CGRect dirtyRect)
        {
            Theme.Colors.Back.ToColor().SetFill();
            NSGraphics.RectFill(Bounds);
            Theme.Colors.Line.ToColor().SetFill();
            NSGraphics.FrameRect(Bounds);
        }
    }

    /// <summary>The rows themselves, which a click chooses from.</summary>
    private sealed class RowsOf(Action<int> clicked) : NSView
    {
        private const float Beside = 8;
        private IReadOnlyList<string> _rows = [];
        private int _chosen = -1;

        public override bool IsFlipped => true;

        public NFloat RowHeight { get; private set; } = 20;

        public NFloat Widest { get; private set; }

        private readonly Dictionary<int, Choice> _visible = [];

        public bool Show(IReadOnlyList<string> rows, int chosen)
        {
            var changed = chosen != _chosen;
            if (!rows.SequenceEqual(_rows))
            {
                changed = true;
                _visible.Clear();
                _rows = rows;
                Widest = rows.Max(r => Write(r).Size.Width) + (2 * Beside);
            }

            (_chosen, RowHeight, NeedsDisplay) = (chosen, NFloat.Ceiling(Theme.RowHeight), true);
            return changed;
        }

        public override NSObject[]? AccessibilityChildren
        {
            get
            {
                if (Window is not { } window)
                {
                    return [];
                }

                var rect = VisibleRect();
                var first = Math.Max(0, (int)(rect.Y / RowHeight));
                var end = Math.Min(_rows.Count, (int)NFloat.Ceiling(rect.GetMaxY() / RowHeight));
                foreach (var old in _visible.Keys.Where(i => i < first || i >= end).ToList())
                {
                    _visible.Remove(old);
                }

                List<NSObject> children = [];
                for (var i = first; i < end; i++)
                {
                    if (!_visible.TryGetValue(i, out var choice))
                    {
                        _visible[i] = choice = new Choice(this, i)
                        {
                            AccessibilityElement = true,
                            AccessibilityRole = NSAccessibilityRoles.RowRole,
                            AccessibilityLabel = _rows[i],
                            AccessibilityParent = this,
                        };
                    }

                    var row = new CGRect(0, i * RowHeight, Bounds.Width, RowHeight);
                    choice.AccessibilityFrame = window.ConvertRectToScreen(ConvertRectToView(row, null));
                    choice.AccessibilitySelected = i == _chosen;
                    children.Add(choice);
                }

                return [.. children];
            }
            set => base.AccessibilityChildren = value;
        }

        public override NSObject[]? AccessibilitySelectedChildren
        {
            get => [.. (AccessibilityChildren ?? []).OfType<Choice>().Where(c => c.AccessibilitySelected)];
            set => base.AccessibilitySelectedChildren = value;
        }

        private sealed class Choice(RowsOf list, int row) : NSAccessibilityElement
        {
            public override bool AccessibilityPerformPress() =>
                list.Window?.IsVisible == true && list._visible.GetValueOrDefault(row) == this && list.Press(row);
        }

        private bool Press(int row)
        {
            if (row < 0 || row >= _rows.Count)
            {
                return false;
            }

            clicked(row);
            return true;
        }

        public void ScrollToChosen() => ScrollRectToVisible(new CGRect(0, Math.Max(0, _chosen) * RowHeight, 1, RowHeight));

        public override bool AcceptsFirstMouse(NSEvent? theEvent) => true;

        // Without this, the click would only be a start of dragging the window.
        public override void MouseDown(NSEvent theEvent)
        {
        }

        public override void MouseUp(NSEvent theEvent)
        {
            var row = (int)(ConvertPointFromView(theEvent.LocationInWindow, null).Y / RowHeight);
            Press(row);
        }

        public override void DrawRect(CGRect dirtyRect)
        {
            for (var i = Math.Max(0, (int)(dirtyRect.Y / RowHeight)); i < _rows.Count && i * RowHeight < dirtyRect.GetMaxY(); i++)
            {
                var place = new CGRect(0, i * RowHeight, Bounds.Width, RowHeight);
                if (i == _chosen)
                {
                    Theme.Colors.Selected.ToColor().SetFill();
                    NSGraphics.RectFill(place);
                    Theme.Colors.Accent.ToColor().SetFill();
                    NSGraphics.FrameRect(place, Theme.OutlineWidth);
                }

                using var text = Write(_rows[i]);
                var high = text.Size.Height;
                text.DrawInRect(new CGRect(Beside, place.Y + ((RowHeight - high) / 2), NFloat.Max(0, Bounds.Width - (2 * Beside)), high));
            }
        }

        private static NSAttributedString Write(string text)
        {
            using var paragraph = new NSMutableParagraphStyle { LineBreakMode = NSLineBreakMode.TruncatingTail };
            return new(text, new NSStringAttributes { Font = Theme.Control, ForegroundColor = Theme.Colors.Text.ToColor(), ParagraphStyle = paragraph });
        }
    }
}
