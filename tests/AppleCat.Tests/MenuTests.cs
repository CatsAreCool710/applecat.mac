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

using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Mac;

namespace AppleCat.Tests;

public sealed class MenuTests
{
    [Theory]
    [InlineData("settings", true)]
    [InlineData("help", true)]
    [InlineData("networks", true)]
    [InlineData("do_not_disturb", true)]
    [InlineData("close", false)]
    [InlineData("reply", false)]
    public void App_actions_still_work_in_another_window(string action, bool elsewhere)
    {
        var (free, front) = (true, false);
        var menu = new MenuUse(() => free, () => front, () => front = true);
        Assert.Equal(elsewhere, menu.Allows(action));
        front = true;
        Assert.True(menu.Allows(action));
        free = false;
        Assert.False(menu.Allows(action));
        front = false;
        Assert.False(menu.Allows(action));
    }

    [Fact]
    public void Only_a_sheet_needs_the_chat_window_in_front()
    {
        var (free, front) = (true, false);
        var menu = new MenuUse(() => free, () => front, () => front = true);
        var ran = 0;
        menu.Run("help", () => ran++);
        Assert.False(front);
        menu.Run("networks", () =>
        {
            Assert.True(front);
            ran++;
        });
        free = false;
        menu.Run("networks", () => ran++);
        Assert.Equal(2, ran);
    }

    [Fact]
    public void Settings_stays_beside_the_chat_and_keeps_links_from_opening()
    {
        Assert.Contains("ShowSettingsAsync(this, Host, page, isApart: true)", Source("MainWindow.Actions"), StringComparison.Ordinal);
        Assert.Contains("!MorePages.HasSettingsOpen(_app)", Source("MainWindow"), StringComparison.Ordinal);
        Assert.Contains("NSWindowStyle.Miniaturizable", Source("DialogWindow"), StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_settings_pages_make_the_settings_window() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var pages = SettingsPages.Make(new(t.App, []), new Answers());
        Assert.True(MenuUse.IsSettings(pages));
        Assert.False(MenuUse.IsSettings(new Pages("Settings")));
        pages.OnClosed();
    });

    [Fact]
    public void The_settings_window_names_the_open_page()
    {
        Assert.Contains("_window.Title", Source("DialogWindow").Split("private void FindOpenForm()", StringSplitOptions.None)[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Returning_to_settings_keeps_the_chat_behind_it()
    {
        var presented = false;
        var menu = new MenuUse(() => true, () => false, () => presented = true);
        var ran = false;
        menu.Run("settings", () => ran = true);
        Assert.True(ran);
        Assert.False(presented);
    }

    private static string Source(string name)
    {
        var at = AppContext.BaseDirectory;
        while (at is not null && !Directory.Exists(Path.Combine(at, "applecat.core", "src")))
        {
            at = Path.GetDirectoryName(at);
        }

        Assert.SkipWhen(at is null, "The tests run without the files they were made from");
        return File.ReadAllText(Path.Combine(at!, "src", "AppleCat.Mac", name + ".cs"));
    }

    [Fact]
    public void The_network_menu_opens_the_list_or_puts_it_away()
    {
        Assert.Contains("ConversationMenu(_conversations.Selected, _tree, _conversations.Open)", Source("MainWindow"), StringComparison.Ordinal);
        var list = Source("ConversationList");
        Assert.Contains("Table.CollapseItem(node)", list, StringComparison.Ordinal);
        Assert.Contains("Table.ExpandItem(node)", list, StringComparison.Ordinal);
    }

    [Fact]
    public void The_window_menu_closes_what_is_in_front()
    {
        Assert.Contains("\"performClose:\"", Source("Menus"), StringComparison.Ordinal);
    }

    [Fact]
    public void Settings_comes_before_the_networks_on_a_mac()
    {
        var text = Source("Menus");
        Assert.Contains("\"settings\"", text[text.IndexOf("private static void AddProgram", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    [Fact]
    public void Reading_all_the_messages_keeps_their_formatting_when_the_colors_change()
    {
        Assert.Contains("TextWindow.Show(title, text, startsAtEnd, parts)", Source("MainWindow.Actions"), StringComparison.Ordinal);
        var paint = Source("TextWindow").Split("Painting.Paint(window);", StringSplitOptions.None);
        Assert.Contains("view.Format(text, parts)", paint[1], StringComparison.Ordinal);
        Assert.Contains("Theme.Changed += Paint", paint[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Long_text_has_its_own_find_bar()
    {
        var text = Source("TextWindow");
        Assert.Contains("UsesFindBar = true", text, StringComparison.Ordinal);
        Assert.Contains("IsIncrementalSearchingEnabled = true", text, StringComparison.Ordinal);
        Assert.Contains("\"performTextFinderAction:\"", text, StringComparison.Ordinal);
        Assert.Contains("HideFindInterface", text, StringComparison.Ordinal);
    }
}
