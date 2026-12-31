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
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;
using AppleCat.Forms;

namespace AppleCat.Tests;

public sealed class WebPagesTests
{
    private static WebField PageOf(Pages pages) => (WebField)pages.All.Single().Tabs.Single().Fields.Single();

    [Fact]
    public void Markdown_of_anyone_can_only_link_to_the_web_and_IRC()
    {
        var page = WebPages.HtmlOf("""
            ## Cats & [dogs](https://example.org/dogs)

            <script>alert(1)</script> <b onclick="x">raw</b>

            [Chat](irc://irc.example.org/cats), [no](javascript:alert(1)), [file](file:///etc/passwd), [beside](other), <javascript:alert(2)>, <a@example.org>

            ![A picture of a cat](https://example.org/cat.png) https://example.org/plain [down](#cats)
            """);
        Assert.Contains("<h2 id=\"cats--dogs\">", page, StringComparison.Ordinal);
        Assert.Equal(["https://example.org/dogs", "irc://irc.example.org/cats", "https://example.org/plain", "#cats"], page.Split("href=\"")[1..].Select(p => p[..p.IndexOf('"', StringComparison.Ordinal)]));
        Assert.DoesNotContain("<script", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<b", page.Replace("<br", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("<img", page, StringComparison.Ordinal);
        Assert.Contains("A picture of a cat", page, StringComparison.Ordinal);
        Assert.Contains("no, file, beside, javascript:alert(2), a@example.org", page, StringComparison.Ordinal);
    }

    [Fact]
    public void Links_in_the_help_ask_for_other_help() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var text = new HelpText("Help for join", ["Joins a channel", "See also /help part, set timestamps"], name => new("Help for " + name, ["Leaves"], _ => null));
        List<string> asked = [];
        var field = new WebField(text.Title, text.Body, _ => { }, asked.Add);
        var links = field.Html(new(WindowColors.Dark, "", 1)).Split("href=\"")[1..].Select(l => l[..l.IndexOf('"', StringComparison.Ordinal)]).ToList();
        links.ForEach(field.Follow);
        Assert.Equal(["part", "set timestamps"], asked);
        Assert.Equal("", field.Place);
        field.Follow("place:down");
        Assert.Equal("down", field.Place);
    });

    [Fact]
    public void A_page_has_its_title_and_the_look_of_the_program_and_gets_nothing_from_elsewhere()
    {
        var field = new WebField("Cats & <dogs>_", "<p>Hi</p>", _ => { });
        Assert.Equal("Cats & <dogs>_", field.Name);
        var page = field.Html(new(WindowColors.Dark, "My \"font</style>", 1.5));
        Assert.Contains("<title>Cats &amp; &lt;dogs&gt;_</title>", page, StringComparison.Ordinal);
        Assert.Contains("<h1>Cats &amp; &lt;dogs&gt;_</h1>", page, StringComparison.Ordinal);
        Assert.Contains("default-src 'none'", page, StringComparison.Ordinal);
        Assert.Contains("background:#1E1E1E;color:#F2F2F2;font:24px/1.5 \"My font/style\",", page, StringComparison.Ordinal);
        Assert.Single(page.Split("</style>")[1..]);
    }

    [Fact]
    public void Links_go_to_the_program_and_places_are_in_the_page()
    {
        List<string> opened = [];
        var going = 0;
        var field = new WebField("Page", "<a href=\"#down\">Down</a>", opened.Add);
        Assert.Contains("<a href=\"place:down\">", field.Html(new(WindowColors.Light, "", 1)), StringComparison.Ordinal);
        field.Going += () => going++;
        field.Follow("place:caf%C3%A9-'x");
        Assert.Equal("caf\u00e9-'x", field.Place);
        Assert.DoesNotContain("-'x", field.GoingScript, StringComparison.Ordinal);
        field.Follow("about:blank");
        field.Follow(null);
        Assert.Equal(1, going);
        Assert.Empty(opened);
        field.Follow("https://example.org/");
        Assert.Equal(["https://example.org/"], opened);
    }

    /// <summary>For where a page can't be shown after all.</summary>
    [Fact]
    public void A_page_is_text_too() =>
        Assert.Equal("Food\n- Fish &\n- Mice\n  - Gray\n\nSleep\n\nMuch.", new WebField("Cats", WebPages.HtmlOf("## Food\n\n- Fish &amp;\n- Mice\n  - Gray\n\n## Sleep\n\nMuch."), _ => { }).Text.ReplaceLineEndings("\n"));

    /// <summary>What the menu opens, once, in the way that this system has.</summary>
    [Theory]
    [InlineData("help", "AppleCat help", "")]
    [InlineData("commands", "Commands", "<h3 id=\"join\">/join")]
    [InlineData("shortcuts", "Keyboard shortcuts", "Message list</h2>")]
    [InlineData("whats_new", "What's new", "<h3 id=\"added\">Added</h3>")]
    public void Help_is_a_web_page_or_text_and_there_is_one_window_of_each(string action, string title, string part) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        foreach (var hasWeb in new[] { true, false })
        {
            var window = new TestWindow(app.App) { HasWebPages = hasWeb };
            using var actions = new ChatActions(app.App, window);
            var its = actions.All.Single(a => a.Id == action);
            its.Run();
            var pages = window.Opened.Single();
            Assert.Equal(title, pages.Title);
            Assert.Equal(hasWeb, pages.All.All(p => p.Tabs[0].Fields.All(f => f is WebField)));
            Assert.True(pages.All.Count == 1 == (hasWeb && part.Length > 0));
            if (hasWeb && part.Length > 0)
            {
                Assert.Contains(part, PageOf(pages).Body, StringComparison.Ordinal);
            }

            var up = 0;
            pages.Rising += () => up++;
            its.Run();
            Assert.Equal((1, 1), (up, window.Opened.Count));
            pages.OnClosed();
            its.Run();
            Assert.Equal(2, window.Opened.Count);
        }
    });

    [Fact]
    public void Closed_pages_of_a_script_leave_the_list_of_open_pages() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App) { HasWebPages = true };
        using var actions = new ChatActions(app.App, window);
        IClientActions its = actions;
        for (var n = 0; n < 20; n++)
        {
            its.ShowPage($"Round {n}", "one");
            window.Opened[^1].OnClosed();
        }

        its.ShowPage("Score", "one");
        var first = window.Opened[^1];
        its.ShowPage("Score", "two");
        first.OnClosed();
        var second = window.Opened[^1];
        its.ShowPage("Score", "two");
        Assert.Same(second, window.Opened[^1]);
        second.OnClosed();
        var help = typeof(ChatActions).GetField("_help", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Assert.Empty(Assert.IsAssignableFrom<System.Collections.IDictionary>(help.GetValue(actions)));
    });

    [Fact]
    public void A_script_shows_a_page_and_another_one_takes_its_place() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App) { HasWebPages = true };
        using var actions = new ChatActions(app.App, window);
        IClientActions its = actions;
        Assert.True(its.ShowPage("Scores", "## Ann\n\n1 < 2"));
        var first = window.Opened.Single();
        Assert.Contains("<p>1 &lt; 2</p>", PageOf(first).Body, StringComparison.Ordinal);
        first.Closing += first.OnClosed;
        its.ShowPage("Scores", "## Ben");
        Assert.True(first.IsClosed);
        Assert.Contains("Ben", PageOf(window.Opened[1]).Body, StringComparison.Ordinal);
        its.ShowPage("Empty", "");
        Assert.Contains("There is nothing here.", PageOf(window.Opened[2]).Body, StringComparison.Ordinal);
    });

    [Fact]
    public void How_a_script_is_used_is_a_page_or_text() => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-help-").FullName;
        await using var app = new TestApp(folder: folder);
        Directory.CreateDirectory(app.App.Extensions.ScriptFolder);
        await File.WriteAllTextAsync(app.App.Extensions.ScriptPath("purr"), """
            // Says purr.
            // @version 1.0.0
            applecat.command("purr", { usage: "NICK", about: "Purrs at someone", run() {} });
            applecat.help(`
            Cats like this.

            ## /purr
            - \`/purr ann\`: purrs at ann
            `);
            """, TestContext.Current.CancellationToken);
        Assert.Null(app.App.Extensions.Load("purr", isPlugin: false));
        foreach (var hasWeb in new[] { true, false })
        {
            var dialogs = new Answers { HasWebPages = hasWeb };
            var followed = new List<string>();
            ExtensionPages.Open(dialogs, app.App, openLink: followed.Add);
            var scripts = dialogs.Opened[0].All[0].Tabs[1];
            var how = scripts.Fields.OfType<ButtonsField>().SelectMany(f => f.Buttons).Single(b => b.Label == "_How to use it…");
            Assert.True(how.CanRun!());
            await how.Run();
            var page = dialogs.Opened[1];
            Assert.Equal("How to use purr", page.Title);
            var field = page.All.Single().Tabs.Single().Fields.Single();
            var text = field is WebField web ? web.Text : ((TextField)field).Value;
            Assert.Equal(hasWeb, field is WebField);
            Assert.Contains("Cats like this.", text, StringComparison.Ordinal);
            Assert.Contains("/purr ann: purrs at ann", text, StringComparison.Ordinal);

            // A link in it goes where all others go, so what there is to ask about it is asked.
            (field as WebField)?.Follow("ftp://cats.test/a");
            Assert.Equal(hasWeb ? ["ftp://cats.test/a"] : [], followed);
            Assert.Empty(dialogs.Asked);

            // The menu has it too, and only while the script is loaded.
            var list = scripts.Fields.OfType<ListField>().Single();
            Assert.Contains(list.Menu!(), m => m.Title == "_How to use it…");
            app.App.Extensions.TurnOff("purr");
            Assert.False(how.CanRun!());
            Assert.DoesNotContain(list.Menu!(), m => m.Title == "_How to use it…");
            Assert.Null(app.App.Extensions.Load("purr", isPlugin: false));
            dialogs.Opened.ForEach(p => p.OnClosed());
        }

        Directory.Delete(folder, recursive: true);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task News_of_a_script_say_which_version_changed_what(bool hasWeb)
    {
        var window = new Answers { HasWebPages = hasWeb };
        Pages? shown = null;
        window.Next.Enqueue(p =>
        {
            shown = p;
            return true;
        });
        Assert.True(await ExtensionPages.ShowNewsAsync(window, "Cats", "You have 1.0.", [new("1.1", ["Purrs <loudly>"])], canUpdate: true));
        Assert.Equal("What's new in Cats", shown!.Title);
        if (hasWeb)
        {
            Assert.Equal("<p>You have 1.0.</p>\n<h2>Cats 1.1</h2>\n<ul>\n<li>Purrs &lt;loudly&gt;</li>\n</ul>\n", PageOf(shown).Body);
        }
        else
        {
            Assert.Contains("- Purrs <loudly>", shown.All[0].Tabs[0].Fields.OfType<TextField>().Single().Value, StringComparison.Ordinal);
        }
    }
}
