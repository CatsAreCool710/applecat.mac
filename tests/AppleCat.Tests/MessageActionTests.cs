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

using AppleCat.Mac;

namespace AppleCat.Tests;

/// <summary>That the AppKit event handlers pass on what the user chose.</summary>
public sealed class MessageActionTests
{
    internal static string Read(string file)
    {
        var at = AppContext.BaseDirectory;
        while (at is not null && !Directory.Exists(Path.Combine(at, "applecat.core", "src")))
        {
            at = Path.GetDirectoryName(at);
        }

        Assert.SkipWhen(at is null, "The tests run without the files they were made from");
        return File.ReadAllText(Path.Combine(at!, "src", "AppleCat.Mac", file));
    }

    [Fact]
    public void Suggestions_have_rows_to_press_while_the_keyboard_stays_in_the_box()
    {
        var source = Read("SuggestionList.cs");
        Assert.DoesNotContain("AccessibilityHidden = true", source, StringComparison.Ordinal);
        Assert.Contains("NSAccessibilityRoles.ListRole", source, StringComparison.Ordinal);
        Assert.Contains("NSAccessibilityRoles.RowRole", source, StringComparison.Ordinal);
        Assert.Contains("override bool AccessibilityPerformPress()", source, StringComparison.Ordinal);
        Assert.Contains("AccessibilitySharedFocusElements = [_rows]", source, StringComparison.Ordinal);
        Assert.Contains("AccessibilitySharedFocusElements = null", source, StringComparison.Ordinal);
        Assert.Contains("SelectedChildrenChangedNotification", source, StringComparison.Ordinal);
    }

    /// <summary>VoiceOver goes by a list of what there was when it was made, and Show has it made again.</summary>
    /// <param name="others">What is hidden before there is a window, and the preview, which VoiceOver never comes across.</param>
    [Theory]
    [InlineData("MainWindow.cs", 2)]
    [InlineData("ChatPane.cs", 1)]
    [InlineData("SplitArea.cs", 0)]
    [InlineData("SideArea.cs", 1)]
    public void Parts_that_come_and_go_are_in_the_order_for_VoiceOver(string file, int others)
    {
        Assert.Equal(others, Read(file).Split('\n').Count(l => l.Contains(".Hidden = ", StringComparison.Ordinal)));
        Assert.Equal(2, Read("Views.cs").Split("as OrderedWindow)?.OrderSoon();").Length - 1);
    }

    [Fact]
    public void The_nick_button_opens_a_menu_without_taking_tab()
    {
        var source = Read("ChatPane.cs");
        Assert.Contains("NSAccessibilityRoles.MenuButtonRole", source, StringComparison.Ordinal);
        Assert.Contains("override bool AccessibilityPerformShowMenu()", source, StringComparison.Ordinal);
        Assert.Contains("Nick.RefusesFirstResponder", source, StringComparison.Ordinal);
        Assert.Contains("Closer.RefusesFirstResponder", source, StringComparison.Ordinal);
        Assert.Contains("accessibilityChildrenInNavigationOrder", Read("Views.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void Each_split_names_its_close_button()
    {
        Assert.Contains("Closer.Name(SplitLook.Name(\"Close split\", called))", Read("ChatPane.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_split_ends_with_its_close_button_even_without_a_nick()
    {
        Assert.Contains("MoveAfter(pane.Closer, pane.View)", Read("Views.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void An_answer_waits_for_both_typing_and_ten_seconds()
    {
        var answer = new AnswerCaption();
        answer.Show(15);
        Assert.False(answer.MayHide(60000));
        answer.Typed();
        Assert.True(answer.MayHide(60000));

        answer.Show(60001);
        answer.Typed();
        Assert.False(answer.MayHide(70000));
        Assert.True(answer.MayHide(70001));
    }

    [Fact]
    public void The_next_answer_starts_its_own_wait()
    {
        var answer = new AnswerCaption();
        answer.Show(10);
        answer.Typed();
        answer.Show(300);
        Assert.False(answer.MayHide(20000));
        answer.Typed();
        Assert.True(answer.MayHide(20000));
    }

    [Fact]
    public void Answers_are_shown_even_without_a_status_bar()
    {
        var window = Read("MainWindow.cs");
        Assert.Contains("_caption.ToolTip = text;", window, StringComparison.Ordinal);
        Assert.DoesNotContain("|| _box.Writing.WasCommanded", window, StringComparison.Ordinal);
        Assert.Contains("_box.View.TextDidChange +=", window, StringComparison.Ordinal);
        // An asynchronous command may have answered before its Sent event.
        Assert.Contains("_box.Writing.Sending += _answer.Typed;", window, StringComparison.Ordinal);
        Assert.DoesNotContain("_box.Writing.Sent += _answer.Typed;", window, StringComparison.Ordinal);
    }

    [Fact]
    public void A_dialog_shows_its_own_answers_without_having_them_said_twice()
    {
        var dialog = Read("DialogWindow.cs");
        Assert.Contains("new WindowDialogs(() => _window, say, ShowAnswer)", dialog, StringComparison.Ordinal);
        Assert.Contains("_caption.HideFromVoiceOver();", dialog, StringComparison.Ordinal);
        Assert.Contains("_caption.StringValue = text;", dialog, StringComparison.Ordinal);
        Assert.Contains("show?.Invoke(text);", Read("WindowDialogs.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_late_search_checks_the_text_in_the_front_message_box()
    {
        Assert.Contains("_app.Written = () => Front._box.Text;", Read("MainWindow.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_message_keeps_its_attributes_after_the_window_is_painted()
    {
        var dialog = Read("DialogWindow.cs");
        Assert.Contains("form?.ShowFormatting();", dialog, StringComparison.Ordinal);
        Assert.Contains("MessageText.ForReading", Read("FormView.cs"), StringComparison.Ordinal);
        var code = Read("MessageText.cs");
        Assert.Contains("Theme.Written.ForReading(part.Style)", code, StringComparison.Ordinal);
        Assert.Contains("storage.SetAttributes", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_main_window_gives_the_voice_its_preferences()
    {
        var source = Read("MainWindow.cs");
        var start = source.IndexOf("if (main is null)", StringComparison.Ordinal);
        var before = source[start..source.IndexOf("_conversations = new", start, StringComparison.Ordinal)];
        Assert.Contains("static Func<Preferences?> From(ChatApp app) => () => app.Preferences;", before, StringComparison.Ordinal);
        Assert.Contains("speaker.Preferences = From(_app);", before[..before.IndexOf('}')], StringComparison.Ordinal);
    }

    [Fact]
    public void Leaving_a_conversation_above_the_end_does_not_keep_it_alive()
    {
        var source = Read("MessageList.cs");
        Assert.Contains("ConditionalWeakTable<Conversation,", source, StringComparison.Ordinal);
        Assert.Contains("_above.Remove(conversation, out var", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Closed_windows_and_splits_release_their_views_after_the_close_event()
    {
        var views = Read("Views.cs");
        Assert.Contains("Later(() => LetGo(window))", views, StringComparison.Ordinal);
        Assert.Contains("window.ContentView = new NSView()", views, StringComparison.Ordinal);
        Assert.Contains("window.WeakDelegate = null;", views, StringComparison.Ordinal);
        Assert.Contains("Views.Later(() => Views.LetGo(pane.View))", Read("MainWindow.Splits.cs"), StringComparison.Ordinal);
        var rows = Read("RowsView.cs");
        Assert.Contains("Listen(item, isOn: false);", rows, StringComparison.Ordinal);
        Assert.Contains("_items.Clear();", rows, StringComparison.Ordinal);
        Assert.Contains("Table.DoubleClick -= ", rows, StringComparison.Ordinal);
        Assert.Contains("Table.Source = null;", rows, StringComparison.Ordinal);
    }

    [Fact]
    public void A_press_in_a_split_uses_that_pane_and_the_line_that_was_pressed()
    {
        var window = Read("MainWindow.cs");
        var chosen = window[window.IndexOf("_messages.Chosen +=", StringComparison.Ordinal)..window.IndexOf("_messages.LinkOpened +=", StringComparison.Ordinal)];
        Assert.Contains("Enter(pane);", chosen, StringComparison.Ordinal);
        Assert.Contains("_actions.ChooseMessage(line)", chosen, StringComparison.Ordinal);
        Assert.Contains("ChatApp.HomeOf(shown, line)", window, StringComparison.Ordinal);
        Assert.Contains("_actions.OpenTargetAsync(target, line, home)", window, StringComparison.Ordinal);
    }

    [Fact]
    public void An_open_sheet_holds_the_buffer_in_place() =>
        Assert.Contains("_app.MayOpen = () => !_app.HasDialog &&", Read("MainWindow.cs"), StringComparison.Ordinal);

    [Fact]
    public void The_buttons_are_actions_of_the_message()
    {
        Assert.Contains("AccessibilityCustomActions", Read("RowsView.cs"), StringComparison.Ordinal);
        var pane = Read("MessagePane.cs");
        Assert.Contains("new NSAccessibilityCustomAction(MessageButtons.NameOf(button)", pane, StringComparison.Ordinal);
        Assert.Contains("Press(button, line", pane, StringComparison.Ordinal);
    }

    [Fact]
    public void Logging_out_and_restarting_ask_about_what_would_be_cut_off()
    {
        var actions = Read("MainWindow.Actions.cs");
        Assert.Contains("_app.WhatClosingCutsOff() is not null", actions, StringComparison.Ordinal);
        Assert.Contains("Closing.Asks(logout, _window.HasToAsk, _window.LosesChanges)", Read("Program.cs"), StringComparison.Ordinal);
        Assert.Contains("ScriptEditor.MayCloseAllAsync(this, Present, _app)", actions, StringComparison.Ordinal);
        Assert.Contains("ScriptEditor.MayCloseAllAsync(this, static () => { }, _app)", actions, StringComparison.Ordinal);
        Assert.Contains("UpdatePages.Show(front, _updates, found, front._actions.OpenFromPage, _app)", Read("MainWindow.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void Only_releasing_the_mouse_on_the_same_mark_moves_there()
    {
        var pane = Read("MessagePane.cs");
        var strip = pane[pane.IndexOf("class MarkStrip", StringComparison.Ordinal)..pane.IndexOf("class ButtonStrip", StringComparison.Ordinal)];
        Assert.Contains("override void MouseUp(", strip, StringComparison.Ordinal);
        Assert.Contains("line == At(theEvent)", strip, StringComparison.Ordinal);
    }

    [Fact]
    public void The_system_spell_check_leaves_other_results_in_place()
    {
        var source = Read("WriteBox.cs");
        Assert.Contains("View.DidCheckText =", source, StringComparison.Ordinal);
        Assert.Contains("Writing.SpellingFor(Text)", source, StringComparison.Ordinal);
        Assert.Contains("result.ResultType != NSTextCheckingType.Spelling", source, StringComparison.Ordinal);
        Assert.Contains("check.Includes((int)result.Range.Location, (int)result.Range.Length)", source, StringComparison.Ordinal);
        Assert.Contains("View.DoCommandBySelector =", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Files_are_for_the_pane_chosen_before_reading_the_clipboard_or_finishing_the_drop()
    {
        var actions = Read("MainWindow.Actions.cs");
        Assert.Contains("_actions.OfferPictureAsync(where, picture)", actions, StringComparison.Ordinal);
        Assert.Contains("_actions.OfferAsync(where, files)", actions, StringComparison.Ordinal);
        Assert.Contains("_actions.OfferAsync(where, files)", Read("MainWindow.Splits.cs"), StringComparison.Ordinal);
        Assert.Contains("NSDragOperation.None", Read("Dropping.cs"), StringComparison.Ordinal);
    }
}
