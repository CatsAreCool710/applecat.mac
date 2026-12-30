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

namespace AppleCat.Mac;

/// <summary>
/// Where messages are written. Return sends and Shift+Return starts a new line, or Command+Return
/// sends and Return starts one. Up and Down go through what was sent before, from the first and last line.
/// </summary>
internal sealed class WriteBox : ITextBox
{
    // VoiceOver looks for this in what comes with a changed value. It then takes the new text without
    // reading what changed. Apple has it in VoiceOver, but in no header. One that doesn't know it ignores it.
    private static readonly NSDictionary Unread = NSDictionary.FromObjectAndKey(NSNumber.FromBoolean(true), new NSString("AXSuppressOutputForTextContentChanged"));

    private readonly Speaker _speaker;
    private readonly NSUndoManager _undo = new();
    private readonly NSLayoutConstraint _height;
    private readonly Action _move;
    private int _length;
    private int _least = 1;
    private int _most = 6;

    /// <param name="paste">Pastes files or a picture. False when there are none.</param>
    /// <param name="dropped">Files were dropped on it.</param>
    /// <param name="page">Scrolls the messages a page back or on.</param>
    public WriteBox(ChatApp app, IDialogs dialogs, Speaker speaker, Func<Task, Task> run, Func<bool> paste, FileDrop dropped, Action<int> page)
    {
        _speaker = speaker;
        (View, Scroll) = Views.TextBox("Message", "", isReadOnly: false, box: new MessageBox(paste, dropped));
        View.GetUndoManager = _ => _undo;
        Writing = new Writing(app, dialogs, this);
        View.DidCheckText = (_, _, _, _, results, _, _) =>
        {
            var check = Writing.SpellingFor(Text);
            return [.. results.Where(result => result.ResultType != NSTextCheckingType.Spelling
                || check.Includes((int)result.Range.Location, (int)result.Range.Length))];
        };
        View.TextDidChange += (_, _) =>
        {
            var before = _length;
            _length = Text.Length;
            Fit();
            if (_undo.IsUndoing || _undo.IsRedoing)
            {
                Writing.WasBroughtBack();
            }
            else if (((MessageBox)View).IsPasting)
            {
                Writing.WasPasted();
            }

            Writing.Changed(isTyped: _length == before + 1);
        };

        // One for all that a key changes.
        var isMoving = false;
        void Move()
        {
            if (!isMoving)
            {
                isMoving = true;
                Views.Later(() =>
                {
                    isMoving = false;
                    Writing.Moved();
                    Moved?.Invoke();
                });
            }
        }

        // Every change of the text moves the caret too, or is told as one.
        View.TextDidChange += (_, _) => Move();
        View.DidChangeSelection += (_, _) => Move();
        _move = Move;

        // What comes here is already past the input method, so keys that put a letter together aren't among it.
        View.DoCommandBySelector = (box, command) =>
        {
            switch (command.Name)
            {
                case "insertNewline:" when !NSEvent.CurrentModifierFlags.HasFlag(NSEventModifierMask.ShiftKeyMask) && Writing.EnterTakesSuggestion():
                case "insertTab:" when Writing.TakeSuggestion():
                case "moveUp:" when Writing.Suggestions.Move(-1):
                case "moveDown:" when Writing.Suggestions.Move(1):
                    return true;
                case "insertNewline:" when app.Preferences.SendsOnEnter && !NSEvent.CurrentModifierFlags.HasFlag(NSEventModifierMask.ShiftKeyMask):
                    Send();
                    return true;
                case "insertTab:" when Writing.Complete(1):
                case "insertBacktab:" when Writing.Complete(-1):
                    return true;
                case "moveUp:":
                    return IsAtEdge(isTop: true) && Writing.GoBack(1);
                case "moveDown:":
                    return IsAtEdge(isTop: false) && Writing.GoBack(-1);
                case "scrollPageUp:" or "pageUp:" when app.Preferences.PagesFromBox:
                    page(-1);
                    return true;
                case "scrollPageDown:" or "pageDown:" when app.Preferences.PagesFromBox:
                    page(1);
                    return true;
                case "yank:":
                    ((MessageBox)View).Yanks();
                    return false;
                default:
                    return FormView.LeavesWithTab(box, command);
            }
        };

        // This one never comes as a command, since it does nothing in a text.
        ((MessageBox)View).Pressed = e =>
        {
            if (app.Preferences.SendsOnEnter || View.HasMarkedText || KeyNames.From(e) != new KeyChord("Enter", KeyModifiers.Ctrl))
            {
                return false;
            }

            Send();
            return true;
        };
        View.MenuForEvent = (_, menu, _, _) => WithSend(menu, Send);
        ((MessageBox)View).Left = () => Writing.Suggestions.Hide();
        _ = new SuggestionList(Scroll, Writing.Suggestions, index => Writing.TakeSuggestion(index));
        _height = Scroll.HeightAnchor.ConstraintEqualTo(34);
        _height.Priority = Views.Bends;
        _height.Active = true;

        void Send() => _ = run(Writing.SendAsync());
    }

    /// <summary>Keep the text view's own commands, also when AppKit offers the same menu again.</summary>
    private NSMenu WithSend(NSMenu menu, Action send)
    {
        if (menu.ItemWithTitle("Send") is null)
        {
            if (menu.Count > 0 && !menu.ItemAt(menu.Count - 1)!.IsSeparatorItem)
            {
                menu.AddItem(NSMenuItem.SeparatorItem);
            }

            menu.AddItem(new NSMenuItem("Send", "", (_, _) => Views.Later(send), _ => !string.IsNullOrEmpty(View.Value)));
        }

        return menu;
    }

    /// <summary>The text, the caret or what is selected is new.</summary>
    public event Action? Moved;

    public NSTextView View { get; }

    public NSScrollView Scroll { get; }

    public Writing Writing { get; }

    public string Text => View.Value ?? "";

    public int Caret => (int)(View.SelectedRange.Location + View.SelectedRange.Length);

    public (int Start, int Length) Selection => ((int)View.SelectedRange.Location, (int)View.SelectedRange.Length);

    public void Put(string text, int caret)
    {
        if (text != Text)
        {
            // AppKit only tells VoiceOver that the caret moved, and it reads the old text between there and
            // here, over whatever is being said. This has to come before that. What VoiceOver then asks for
            // is answered when this is done, so it finds the new text.
            NSAccessibility.PostNotification(View, NSView.ValueChangedNotification, Unread);
            View.Value = text;
            _length = text.Length;
            Fit();
        }

        // Undo would put back pieces of what was there before, also of what was written to someone else
        // when both texts are the same now.
        _undo.RemoveAllActions();

        View.SetSelectedRange(new NSRange(caret, 0));
        View.ScrollRangeToVisible(new NSRange(caret, 0));
        _move();
    }

    /// <summary>Selects a part of the text.</summary>
    public void Select(int start, int length) => View.SetSelectedRange(new NSRange(start, length));

    /// <summary>VoiceOver says nothing by itself of what <see cref="Put"/> does.</summary>
    public void Read(string text, bool waits = false)
    {
        if (_speaker.IsHeard && View.Window is { IsKeyWindow: true } window && window.FirstResponder == View)
        {
            _speaker.Say(text.Length == 0 ? "Blank" : text, interrupts: !waits);
        }
    }

    /// <summary>Marks words that are spelled wrong, or doesn't.</summary>
    public void CheckSpelling(Preferences preferences)
    {
        View.ContinuousSpellCheckingEnabled = preferences.ChecksSpelling;
        var checker = NSSpellChecker.SharedSpellChecker;
        var language = preferences.SpellingLanguage.Trim();
        checker.AutomaticallyIdentifiesLanguages = language.Length == 0;
        if (language.Length > 0)
        {
            // The system writes en_US where others write en-US. One that it doesn't have changes nothing.
            checker.Language = language.Replace('-', '_');
        }

        checker.SetIgnoredWords([.. preferences.SpellingWords], View.SpellCheckerDocumentTag());
    }

    /// <summary>How many lines it has while it is empty, and how many it grows to.</summary>
    public void UseLines(int least, int most)
    {
        (_least, _most) = (least, Math.Max(least, most));
        Fit();
    }

    /// <summary>How many lines fit into a height.</summary>
    public int LinesIn(double height) => Math.Clamp((int)Math.Round((height - Views.HeightOf(View, 0)) / Views.LineOf(View)), 1, 30);

    /// <summary>The box grows with what is in it, up to so many lines.</summary>
    public void Fit()
    {
        var least = NFloat.Max(34, Views.HeightOf(View, _least));
        Views.Fit(View, _height, least, NFloat.Max(least, Views.HeightOf(View, _most)));
    }

    /// <summary>The caret is in the first or last line, as the text is shown.</summary>
    private bool IsAtEdge(bool isTop)
    {
        var length = Text.Length;
        if (length == 0 || View.LayoutManager is not { } layout)
        {
            return true;
        }

        if (Caret == length)
        {
            // After the last letter, which can also be on a new line of its own.
            return !isTop || (!Text.EndsWith('\n') && LineOf(length - 1).Location == 0);
        }

        var line = LineOf(Caret);
        return isTop ? line.Location == 0 : line.Location + line.Length >= length && !Text.EndsWith('\n');

        NSRange LineOf(int letter)
        {
            layout.GetLineFragmentRect(layout.GetGlyphIndex((nuint)letter), out var range);
            return range;
        }
    }
}
