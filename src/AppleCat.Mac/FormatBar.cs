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
/// Buttons for how the text in the message box looks, as one control with several parts. Tab stops
/// once at all of them, and the arrows go from one to the next. After each, the keyboard is back in
/// the message box, to go on typing.
/// </summary>
internal sealed class FormatBar
{
    private readonly WriteBox _box;
    private readonly ChatActions _actions;
    private readonly NSSegmentedControl _parts;

    public FormatBar(WriteBox box, ChatActions actions)
    {
        (_box, _actions) = (box, actions);
        _parts = new NSSegmentedControl { TrackingMode = NSSegmentSwitchTracking.SelectAny, SegmentCount = actions.FormatBar.Count, TranslatesAutoresizingMaskIntoConstraints = false };
        _parts.Name("Formatting");
        _parts.Activated += (_, _) => Press();
        View = Views.Row(0, _parts);
        Use();
        box.Moved += Update;
    }

    public NSView View { get; }

    /// <summary>Takes the size, the colors and the keys that the user has now.</summary>
    public void Use()
    {
        _parts.ControlSize = Theme.ButtonSize;
        _parts.SelectedSegmentBezelColor = Theme.IsPainted ? Theme.Colors.Accent.ToColor() : null!;
        using var size = NSImageSymbolConfiguration.Create(Theme.Control.PointSize, NSFontWeight.Regular);
        foreach (var (at, (action, sign, _)) in _actions.FormatBar.Index())
        {
            // The name of a picture is what VoiceOver says for its part.
            if (NSImage.GetSystemSymbol(SymbolOf(action.Id), action.Name)?.GetImage(size) is { } image)
            {
                image.AccessibilityDescription = action.Name;
                _parts.SetImage(image, at);
            }
            else
            {
                _parts.SetLabel(sign, at);
            }

            // The keys that do the same are in the tips, and the user can change them.
            _parts.SetToolTip(_actions.KeysOf(action) is { } keys ? $"{action.Name} ({keys.Shown})" : action.Name, at);
        }
    }

    /// <summary>Shows which styles there are at the caret, or in all of what is selected.</summary>
    public void Update()
    {
        if (View.Hidden)
        {
            return;
        }

        var style = _box.Writing.StyleNow;
        foreach (var (at, (_, _, code)) in _actions.FormatBar.Index())
        {
            if (_parts.IsSelectedForSegment(at) != IsOn(style, code))
            {
                _parts.SetSelected(IsOn(style, code), at);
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

    /// <summary>The system's own signs for these.</summary>
    private static string SymbolOf(string id) => id switch { "color" => "paintpalette", "emoji" => "face.smiling", _ => id };

    private void Press()
    {
        // The control doesn't say which part it was, but that one is other than the text is.
        var style = _box.Writing.StyleNow;
        var at = _actions.FormatBar.Index().Where(b => _parts.IsSelectedForSegment(b.Index) != IsOn(style, b.Item.Code)).Select(b => b.Index).DefaultIfEmpty(-1).First();
        if (at >= 0 && _actions.FormatBar[at].Action is var action && action.CanRun())
        {
            var (start, length) = _box.Selection;
            action.Run();
            if (length > 0 && _box.Selection is (var caret, 0) && caret > start)
            {
                // It stays selected, for one more style.
                _box.Select(start, caret - start);
            }
        }

        // Color and emoji don't stay on, and neither does what couldn't be done.
        Update();
    }
}
