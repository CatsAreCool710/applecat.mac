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

public sealed class MarkdownPagesTests
{
    [Fact]
    public void Each_heading_is_an_entry_and_links_can_be_opened()
    {
        List<string> opened = [];
        var pages = MarkdownPages.Of("News", "Hello **you**.\n\n## 0.2.0\n\n### Added\n\n- Cats, see [the page](https://example.org/cats) or https://example.org/dogs\n- `More`\n\n### Fixed\n\nDogs. [Not this](file:///etc/passwd) <b>raw</b>\n\n## 0.1.0\n\nFirst", opened.Add);
        Assert.Equal(["Start", "0.2.0: Added", "0.2.0: Fixed", "0.1.0"], pages.All.Select(p => p.Title));
        static string Text((string, IReadOnlyList<Form> Tabs) page) => page.Tabs[0].Fields.OfType<TextField>().Single().Value;
        Assert.Equal("Hello you.", Text(pages.All[0]));
        Assert.Contains("More", Text(pages.All[1]), StringComparison.Ordinal);
        Assert.DoesNotContain("`", Text(pages.All[1]), StringComparison.Ordinal);
        Assert.Equal("First", Text(pages.All[3]));
        var links = pages.All[1].Tabs[0].Fields.OfType<ListField>().Single();
        Assert.Equal(["the page, https://example.org/cats", "https://example.org/dogs"], links.Rows);
        links.Selected = 1;
        links.Chosen!();
        Assert.Equal(["https://example.org/dogs"], opened);

        // Pages of scripts can say anything. Nothing but the web and IRC is opened from them.
        Assert.Empty(pages.All[2].Tabs[0].Fields.OfType<ListField>());
    }

    [Fact]
    public void A_text_without_headings_is_one_page()
    {
        var pages = MarkdownPages.Of("Page", "One\n\nTwo", _ => { });
        Assert.Single(pages.All);
        Assert.Equal("There is nothing here.", MarkdownPages.Of("Page", "", _ => { }).All[0].Tabs[0].Fields.OfType<TextField>().Single().Value);
    }

    [Fact]
    public void The_changelog_has_an_entry_for_each_kind_of_change() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        Assert.Contains(MarkdownPages.Of("New", MorePages.AllNews(app.App), _ => { }).All, p => p.Title.EndsWith(": Added", StringComparison.Ordinal) && !p.Title.StartsWith("Changelog", StringComparison.Ordinal));
    });
}

public sealed class ShortcutActionTests
{
    private static KeyChord Keys(string text) => KeyChord.Parse(text)!.Value;

    [Fact]
    public void A_shortcut_can_have_several_keys_and_says_where_it_is() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        app.App.Current = app.Network.Server;
        IClientActions its = new ChatActions(app.App, window);
        app.App.Client = its;
        var actions = (ChatActions)its;
        app.App.Preferences.CommandKeys["Ctrl+D, C, X"] = "/echo hello";
        app.App.ApplyPreferences();
        Assert.True(actions.Press(Keys("Ctrl+D")));
        Assert.Equal("Ctrl+D, next key", window.Said[^1]);
        Assert.True(actions.HasBegun);
        Assert.True(actions.Press(Keys("Ctrl+D"), isRepeat: true));
        Assert.True(actions.Press(Keys("C")));
        Assert.Equal("Ctrl+D, C, next key", window.Said[^1]);
        app.Listener.Take();
        Assert.True(actions.Press(Keys("X")));
        Assert.False(actions.HasBegun);
        Assert.Contains(app.Network.Server.Lines, l => l.PlainText.Contains("hello", StringComparison.Ordinal));

        actions.Press(Keys("Ctrl+D"));
        actions.Press(Keys("Escape"));
        Assert.Equal("Canceled", window.Said[^1]);
        actions.Press(Keys("Ctrl+D"));
        actions.Press(Keys("B"));
        Assert.Equal("Ctrl+D, B isn't a shortcut", window.Said[^1]);

        // In another program, the keys mean something else.
        actions.Press(Keys("Ctrl+D"));
        actions.ForgetKeys();
        Assert.False(actions.HasBegun);

        // An action can have several keys too, also when another version of AppleCat saved them so.
        Assert.Null(its.Bind("bold", "Ctrl+D, B"));
        actions.Press(Keys("Ctrl+D"));
        actions.Press(Keys("B"));
        Assert.Contains("format Bold", window.Did);
        app.App.Preferences.Keys["italic"] = "Ctrl+D, I";
        app.App.ApplyPreferences();
        actions.Press(Keys("Ctrl+D"));
        actions.Press(Keys("I"));
        Assert.Contains("format Italic", window.Did);
        Assert.Contains(new ShortcutEdits(actions.All, app.App.Preferences).All, s => s is { Keys: "Ctrl+D, I", Does: "/italic" });
    });

    [Fact]
    public void Keys_that_the_user_chose_go_before_new_usual_ones() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var actions = new ChatActions(app.App, new TestWindow(app.App));
        IClientActions its = actions;
        string? KeysOf(string id) => actions.KeysOf(actions.All.First(a => a.Id == id))?.ToString();
        Assert.Equal(("Ctrl+Q", "Ctrl+D"), (KeysOf("exit"), KeysOf("last_query")));

        // One key can't be a shortcut and the start of another, so whoever wants that frees it.
        Assert.Contains("Ctrl+D is a shortcut", its.BindCommand("Ctrl+D, A", "/join #cats"), StringComparison.Ordinal);

        // What was saved before stays as it was.
        app.App.Preferences.CommandKeys["Ctrl+Q"] = "/echo mine";
        app.App.Preferences.CommandKeys["Ctrl+D, A"] = "/join #cats";
        app.App.ApplyPreferences();
        Assert.Equal((null, null), (KeysOf("exit"), KeysOf("last_query")));
        Assert.Null(its.BindCommand("Ctrl+D, B", "/join #dogs"));
        Assert.Equal("/echo mine", new ShortcutEdits(actions.All, app.App.Preferences).OfCommands["Ctrl+Q"]);
        app.App.Preferences.CommandKeys.Clear();
        app.App.Preferences.Keys["bold"] = "Ctrl+Q";
        app.App.Preferences.Keys["italic"] = "Ctrl+D, I";
        app.App.ApplyPreferences();
        Assert.Equal(("Ctrl+Q", null, null), (KeysOf("bold"), KeysOf("exit"), KeysOf("last_query")));
    });

    [Fact]
    public void Links_that_may_be_fake_are_asked_about_wherever_they_go() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.GuardsLinks = true;
        app.App.Current = app.Network.Server;
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        const string Fake = "irc://irc.example.org@irc.example.net/#cats";
        Assert.NotNull(app.App.WarningAbout(Fake));
        await actions.OpenTargetAsync(Fake);
        Assert.Single(window.Asked);
    });

    [Fact]
    public void A_message_without_an_id_can_be_replied_to() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        var line = new ChatLine(app.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Level = Levels.Public, Sender = "ann", Text = "hi" };
        chat.Lines.Add(line);
        Assert.Contains(new ChatActions(app.App, new TestWindow(app.App)).MessageMenu(line), e => e.Title == "_Reply");
    });

    [Fact]
    public void What_the_system_remembers_can_have_keys() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var isOn = false;
        var window = new TestWindow(app.App)
        {
            Switches = [new("start_at_login", "_Start at login", () => isOn, v =>
            {
                isOn = v;
                return null;
            })],
        };
        var action = new ChatActions(app.App, window).All.Single(a => a.Id == "start_at_login");
        action.Run();
        Assert.True(isOn);
        Assert.Equal("Start at login: on", window.Said[^1]);
    });
}
