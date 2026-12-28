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

/// <summary>Text to read, that can be gone through by letter and copied from.</summary>
internal static class TextWindow
{
    public static void Show(string title, string text, bool startsAtEnd)
    {
        var window = Views.Window(title, 640, 480);
        var (view, scroll) = Views.TextBox(title, text, isReadOnly: true, hasBorder: false);
        view.DoCommandBySelector = static (box, command) => FormView.LeavesWithTab(box, command);
        var close = Views.Button("_Close", window.Close);
        var content = window.ContentView!;
        content.AddSubview(scroll);
        content.AddSubview(close);
        close.TranslatesAutoresizingMaskIntoConstraints = false;
        NSLayoutConstraint.ActivateConstraints(
        [
            scroll.LeadingAnchor.ConstraintEqualTo(content.LeadingAnchor),
            scroll.TrailingAnchor.ConstraintEqualTo(content.TrailingAnchor),
            scroll.TopAnchor.ConstraintEqualTo(content.TopAnchor),
            close.TopAnchor.ConstraintEqualTo(scroll.BottomAnchor, 8),
            close.TrailingAnchor.ConstraintEqualTo(content.TrailingAnchor, -16),
            close.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -12),
        ]);
        IDisposable? keys = null;
        keys = Views.OnKey(window, e =>
        {
            if (KeyNames.From(e)?.ToString() is not ("Escape" or "Ctrl+W"))
            {
                return false;
            }

            window.Close();
            return true;
        });
        void Paint() => Painting.Paint(window);
        Theme.Changed += Paint;
        window.WillClose += (_, _) =>
        {
            Theme.Changed -= Paint;
            keys.Dispose();
        };
        Paint();
        Views.Keep(window);
        window.Center();
        window.MakeKeyAndOrderFront(null);
        window.MakeFirstResponder(view);
        var caret = new NSRange(startsAtEnd ? text.Length : 0, 0);
        view.SetSelectedRange(caret);
        view.ScrollRangeToVisible(caret);
    }
}
