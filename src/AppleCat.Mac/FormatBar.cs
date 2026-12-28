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
using AppleCat.Forms;
using AppleCat.Irc.Text;

namespace AppleCat.Mac;

/// <summary>
/// Buttons below the message box: those for the look of the text, which stay on, and those that open
/// something. Tab stops once at each of the two, and the arrows go on within it. After each, the
/// keyboard is back in the message box, to go on typing.
/// </summary>
internal sealed class FormatBar
{
    private readonly WriteBox _box;
    private readonly Part _styles;
    private readonly Part _others;
    private readonly Action<Action> _use;

    /// <param name="use">Does something as if the user were at this message box. VoiceOver can press a button from anywhere.</param>
    public FormatBar(WriteBox box, ChatActions actions, Action<Action> use)
    {
        (_box, _use) = (box, use);
        _styles = new Part(NSSegmentSwitchTracking.SelectAny, actions, [.. actions.FormatBar.Where(b => b.Code != '\0')]);
        _others = new Part(NSSegmentSwitchTracking.Momentary, actions, [.. actions.FormatBar.Where(b => b.Code == '\0')]);
        _styles.View.Activated += (_, _) => ChangeStyle();
        _others.View.Activated += (_, _) =>
        {
            if (_others.View.SelectedSegment is >= 0 and var at && _others.Buttons[(int)at].Action is var action)
            {
                use(() => Run(action));
            }
        };
        Called = "";
        View = Views.Row(8, _styles.View, _others.View);
        Use();
        box.Moved += Update;
    }

    public NSView View { get; }

    /// <summary>What the conversation is called while there are others beside it, or empty.</summary>
    public string Called
    {
        set
        {
            _styles.View.Name(SplitLook.Name("Text styles", value));
            _others.View.Name(SplitLook.Name("Color and emoji", value));
        }
    }

    /// <summary>Takes the size, the colors and the keys that the user has now.</summary>
    public void Use()
    {
        _styles.Use();
        _others.Use();
    }

    /// <summary>Shows which styles there are at the caret, or in all of what is selected.</summary>
    public void Update()
    {
        if (View.Hidden)
        {
            return;
        }

        var style = _box.Writing.StyleNow;
        foreach (var (at, (_, _, code)) in _styles.Buttons.Index())
        {
            if (_styles.View.IsSelectedForSegment(at) != IsOn(style, code))
            {
                _styles.View.SetSelected(IsOn(style, code), at);
            }
        }
    }

    private static bool IsOn(TextStyle style, char code) => code switch
    {
        '\u0002' => style.Bold,
        '\u001d' => style.Italic,
        '\u001f' => style.Underline,
        '\u001e' => style.Strikethrough,
        _ => false,
    };

    private void ChangeStyle()
    {
        // The control doesn't say which part it was, but that one is other than the text is.
        var style = _box.Writing.StyleNow;
        var (action, _, _) = _styles.Buttons.Index().FirstOrDefault(b => _styles.View.IsSelectedForSegment(b.Index) != IsOn(style, b.Item.Code)).Item;
        if (action?.CanRun() == true)
        {
            var (start, length) = _box.Selection;
            _use(() => Run(action));
            if (length > 0 && _box.Selection is (var caret, 0) && caret > start)
            {
                // It stays selected, for one more style.
                _box.Select(start, caret - start);
            }
        }

        // What couldn't be done doesn't stay on.
        Update();
    }

    private static void Run(AppAction action)
    {
        if (action.CanRun())
        {
            action.Run();
        }
    }

    /// <summary>Some of the buttons, as one control.</summary>
    private sealed class Part
    {
        private readonly ChatActions _actions;

        public Part(NSSegmentSwitchTracking tracking, ChatActions actions, IReadOnlyList<(AppAction Action, string Sign, char Code)> buttons)
        {
            (_actions, Buttons) = (actions, buttons);
            View = new NSSegmentedControl { TrackingMode = tracking, SegmentCount = buttons.Count, TranslatesAutoresizingMaskIntoConstraints = false };
        }

        public NSSegmentedControl View { get; }

        public IReadOnlyList<(AppAction Action, string Sign, char Code)> Buttons { get; }

        public void Use()
        {
            View.ControlSize = Theme.ButtonSize;
            View.SelectedSegmentBezelColor = Theme.IsPainted ? Theme.Colors.Accent.ToColor() : null!;
            using var size = NSImageSymbolConfiguration.Create(Theme.Control.PointSize, NSFontWeight.Regular);
            foreach (var (at, (action, sign, _)) in Buttons.Index())
            {
                // The name of a picture is what VoiceOver says for its part.
                if (NSImage.GetSystemSymbol(SymbolOf(action.Id), action.Name)?.GetImage(size) is { } image)
                {
                    image.AccessibilityDescription = action.Name;
                    View.SetImage(image, at);
                }
                else
                {
                    View.SetLabel(sign, at);
                }

                // The keys that do the same are in the tips, and the user can change them.
                View.SetToolTip(_actions.KeysOf(action) is { } keys ? $"{action.Name} ({keys.Shown})" : action.Name, at);
            }
        }

        /// <summary>The system's own signs for these.</summary>
        private static string SymbolOf(string id) => id switch { "color" => "paintpalette", "emoji" => "face.smiling", _ => id };
    }
}
