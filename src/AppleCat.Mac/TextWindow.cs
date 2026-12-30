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
using AppleCat.Irc.Text;

namespace AppleCat.Mac;

/// <summary>Text to read, that can be gone through by letter and copied from.</summary>
internal static class TextWindow
{
    /// <summary>Find must see that it can't replace text. The reader still needs a caret when focus returns.</summary>
    internal sealed class Reader() : NSTextView(new CGRect(0, 0, 300, 80))
    {
        private bool _finding;

        public override bool Editable
        {
            get => base.Editable && !_finding && (EnclosingScrollView?.FindBarVisible != true || Window?.FirstResponder == this);
            set => base.Editable = value;
        }

        public void Format(string text, IReadOnlyList<TextSpan>? parts)
        {
            if (parts is { Count: > 0 } && TextStorage is { } storage && Value == text)
            {
                MessageText.ForReading(storage, parts);
            }
        }

        public void Find(NSTextFinderAction action)
        {
            using var item = new NSMenuItem { Tag = (nint)action };
            _finding = true;
            try
            {
                var app = NSApplication.SharedApplication;
                if (!app.SendAction(new Selector("performTextFinderAction:"), this, item))
                {
                    app.SendAction(new Selector("performFindPanelAction:"), this, item);
                }
            }
            finally
            {
                _finding = false;
            }
        }
    }

    internal static (Reader Text, NSScrollView Scroll) ForReading(string title, string text)
    {
        var view = new Reader();
        Views.Prepare(view, title, text, isReadOnly: true);
        var scroll = Views.Scrolled(view);
        view.UsesFindBar = true;
        view.IsIncrementalSearchingEnabled = true;
        view.DoCommandBySelector = static (box, command) => FormView.LeavesWithTab(box, command);
        return (view, scroll);
    }

    public static void Show(string title, string text, bool startsAtEnd, IReadOnlyList<TextSpan>? parts = null)
    {
        var window = Views.Window(title, 640, 480);
        var (view, scroll) = ForReading(title, text);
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
            switch (KeyNames.From(e)?.ToString())
            {
                case "Ctrl+F":
                    view.Find(NSTextFinderAction.ShowFindInterface);
                    break;
                case "Ctrl+G":
                    view.Find(NSTextFinderAction.NextMatch);
                    break;
                case "Ctrl+Shift+G":
                    view.Find(NSTextFinderAction.PreviousMatch);
                    break;
                case "Escape" when scroll.FindBarVisible:
                    view.Find(NSTextFinderAction.HideFindInterface);
                    window.MakeFirstResponder(view);
                    break;
                case "Escape":
                case "Ctrl+W":
                    window.Close();
                    break;
                default:
                    return false;
            }

            return true;
        });
        void Paint()
        {
            Painting.Paint(window);
            view.Format(text, parts);
        }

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
