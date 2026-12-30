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

namespace AppleCat.Tests;

/// <summary>That the AppKit event handlers pass on what the user chose.</summary>
public sealed class MessageActionTests
{
    private static string Read(string file)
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
    public void Only_releasing_the_mouse_on_the_same_mark_moves_there()
    {
        var pane = Read("MessagePane.cs");
        var strip = pane[pane.IndexOf("class MarkStrip", StringComparison.Ordinal)..pane.IndexOf("class ButtonStrip", StringComparison.Ordinal)];
        Assert.Contains("override void MouseUp(", strip, StringComparison.Ordinal);
        Assert.Contains("line == At(theEvent)", strip, StringComparison.Ordinal);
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
