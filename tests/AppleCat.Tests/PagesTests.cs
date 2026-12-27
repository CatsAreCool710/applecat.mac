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
using AppleCat.Core.Tests;
using AppleCat.Forms;

namespace AppleCat.Tests;

/// <summary>The windows that stay open beside the messages, made without showing them.</summary>
public sealed class PagesTests
{
    private static IEnumerable<Field> FieldsOf(Pages pages) => pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields);

    [Theory]
    [InlineData("files", "File transfers and direct chats")]
    [InlineData("scripts", "Scripts and plugins")]
    [InlineData("ignored", null)]
    [InlineData("timers", "Timers")]
    [InlineData("saved-history", "Saved history")]
    [InlineData("raw", "Raw log")]
    public void Each_tool_opens_a_window_with_a_list(string action, string? title) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        app.App.Current = app.Network.OpenChat("ann");
        actions.All.First(a => a.Id == action).Run();
        var pages = Assert.Single(window.Opened);
        Assert.Equal(title ?? pages.Title, pages.Title);
        Assert.NotEmpty(pages.Title);
        Assert.True(pages.IsReading, "It does everything at once, so there is nothing to agree to");
        Assert.NotEmpty(FieldsOf(pages).OfType<ListField>());
        pages.OnClosed();
        Assert.True(pages.IsClosed);
    });

    [Fact]
    public void A_conversation_can_have_a_window_where_there_can_be_one() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Current = app.Network.OpenChat("ann");
        var window = new TestWindow(app.App);
        new ChatActions(app.App, window).All.First(a => a.Id == "own-window").Run();
        Assert.Contains("own window ann", window.Did);
        var without = new TestWindow(app.App) { CanOwnWindow = false };
        Assert.DoesNotContain(new ChatActions(app.App, without).All, a => a.Id == "own-window");
    });

    [Fact]
    public void A_message_can_be_read_in_a_box() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        chat.Lines.Add(window.Selected = new ChatLine(app.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Level = Levels.Public, Sender = "ann", Text = "a long story" });
        actions.All.First(a => a.Id == "view-message").Run();
        var text = Assert.Single(FieldsOf(Assert.Single(window.Opened)).OfType<TextField>(), t => t.HasLines);
        Assert.True(text.IsReadOnly);
        Assert.Contains("a long story", text.Value, StringComparison.Ordinal);
    });

    [Fact]
    public void A_setting_is_found_by_any_of_its_words() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        CheckField joins = new("Show _joins", false), parts = new("Show _parts", false);
        var form = new Form("Messages");
        form.Add(joins);
        form.Add(parts);
        var pages = new Pages("Settings");
        pages.Add("Chat", form);
        var all = FoundField.In(pages);
        Assert.Equal(2, all.Count);
        Assert.Same(joins, Assert.Single(FoundField.Matching(all, "JOINS")).Field);
        Assert.Same(parts, Assert.Single(FoundField.Matching(all, "parts show")).Field);
        Assert.Empty(FoundField.Matching(all, "nothing like it"));
    });

    [Fact]
    public void What_is_new_comes_with_the_program()
    {
        Assert.Contains("### Added", MorePages.WhatIsNew, StringComparison.Ordinal);
        Assert.DoesNotContain("**", MorePages.WhatIsNew, StringComparison.Ordinal);
    }
}
