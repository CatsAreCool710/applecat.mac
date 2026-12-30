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

using System.Text.RegularExpressions;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Forms;

namespace AppleCat.Tests;

public sealed partial class GuideTests
{
    private static readonly GuideChapter Cats = GuidePages.Read("cats", "# All about cats\n\nThey *sleep*.\n\n## Food\n\n1. Fish, see [Dogs](dogs)\n2. `Mice`\n   - Gray\n\nSo:\n\n    /feed 🐟\n\n## Sleep\n\nMuch &amp; [long](https://example.org/sleep).");
    private static readonly GuideChapter Dogs = GuidePages.Read("dogs", "# Dogs\n\nThey bark.\n\n## Sleep\n\nLess.");

    [Fact]
    public void Fn_is_explained_before_the_first_function_key()
    {
        var first = GuidePages.Chapters.First(c => FunctionKey().IsMatch(c.Text)).Text;
        Assert.Contains("Fn", first[..FunctionKey().Match(first).Index], StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\bF(?:[1-9]|1[0-2])\b")]
    private static partial Regex FunctionKey();

    [Fact]
    public void The_guide_names_the_tab_that_has_the_buffer_tabs() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var dialogs = new Answers();
        var settings = SettingsPages.Make(new(app.App, []) { HasSpelling = true, Voice = new(static () => [], static (_, _, _, _) => { }) }, dialogs);
        var tabs = settings.All.SelectMany(group => group.Tabs.Select(tab => (Path: group.Title + ", " + tab.Title, Tab: tab))).ToList();
        var where = Assert.Single(tabs, pair => pair.Tab.Fields.Any(f => f.Name == "Buffer tabs"));
        var paragraph = Assert.Single(GuidePages.Chapters.Single(c => c.Name == "look").Text.Split('\n'), l => l.Contains("/set conversation_tabs top", StringComparison.Ordinal));
        Assert.Contains("under " + where.Path, paragraph, StringComparison.Ordinal);

        dialogs.Next.Enqueue(network =>
        {
            tabs.AddRange(network.All.SelectMany(group => group.Tabs.Select(tab => (group.Title + ", " + tab.Title, tab))));
            return false;
        });
        await NetworkPages.EditAsync(dialogs, app.App, app.Network);
        foreach (var chapter in GuidePages.Chapters)
        {
            foreach (Match m in UnderPage().Matches(chapter.Text))
            {
                var words = chapter.Text[(m.Index + "under ".Length)..];
                Assert.Contains(tabs, tab => words.StartsWith(tab.Path, StringComparison.Ordinal)
                    && (words.Length == tab.Path.Length || !char.IsLetter(words[tab.Path.Length])));
            }
        }
    });

    [GeneratedRegex(@"\bunder [A-Z][a-zA-Z ]+, [A-Z]")]
    private static partial Regex UnderPage();

    [Fact]
    public void A_chapter_is_one_text_with_its_parts_and_links()
    {
        Assert.Equal("All about cats", Cats.Title);
        Assert.Equal("They sleep.\n\nFood\n\n1. Fish, see Dogs\n2. Mice\n  - Gray\n\nSo:\n\n    /feed 🐟\n\nSleep\n\nMuch & long.", Cats.Text.Replace("\r", "", StringComparison.Ordinal));
        Assert.Equal(["", "Food", "Sleep"], Cats.Places.Select(p => p.Title));
        Assert.All(Cats.Places, p => Assert.StartsWith(p.Title, Cats.Text[p.At..], StringComparison.Ordinal));
        Assert.Equal([("Dogs", "dogs"), ("long", "https://example.org/sleep")], Cats.Links);
    }

    [Fact]
    public void Finding_goes_by_titles_first() =>
        Assert.Equal(["Dogs: Sleep", "All about cats: Sleep", "All about cats: "], GuidePages.Find([Cats, Dogs], "sleep").Select(f => $"{f.Chapter.Title}: {f.Place.Title}").OrderByDescending(t => t, StringComparer.Ordinal));

    [Fact]
    public void Links_go_to_other_chapters_and_to_the_web() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        List<string> opened = [];
        var window = new TestWindow(app.App);
        var pages = GuidePages.Of(window, [Cats, Dogs], opened.Add);
        List<Form> shown = [];
        pages.Opening += shown.Add;
        var links = pages.All[0].Tabs[0].Fields.OfType<ListField>().Single();
        Assert.Equal(["Dogs", "long, https://example.org/sleep"], links.Rows);
        await links.Chosen!();
        Assert.Same(pages.All[1].Tabs[0], shown.Single());
        links.Selected = 1;
        await links.Chosen!();
        Assert.Equal(["https://example.org/sleep"], opened);

        // What was found is where the caret goes.
        var at = -1;
        pages.All[0].Tabs[0].Fields.OfType<TextField>().Single().Going += place => at = place;
        window.Next.Enqueue(p =>
        {
            p.All[0].Tabs[0].Fields.OfType<TextField>().Single().Value = "food fish";
            return true;
        });
        Assert.True(pages.Pressed!(KeyChord.Parse("Ctrl+F")!.Value));
        await Task.Yield();
        Assert.Equal(Cats.Places[1].At, at);
    });

    [Fact]
    public void Each_chapter_is_a_web_page_where_there_are_any() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        List<string> opened = [];
        var window = new TestWindow(app.App) { HasWebPages = true };
        var pages = GuidePages.Of(window, [Cats, Dogs], opened.Add);
        List<Form> shown = [];
        pages.Opening += shown.Add;
        var (cats, dogs) = (PageOf(0), PageOf(1));
        Assert.Equal("All about cats", cats.Name);
        Assert.DoesNotContain("<h1", cats.Body, StringComparison.Ordinal);
        Assert.Contains("<h2 id=\"food\">Food</h2>", cats.Body, StringComparison.Ordinal);
        Assert.Contains("<a href=\"guide:dogs\">Dogs</a>", cats.Body, StringComparison.Ordinal);
        cats.Follow("guide:dogs");
        Assert.Same(pages.All[1].Tabs[0], shown.Single());
        cats.Follow("https://example.org/sleep");
        Assert.Equal(["https://example.org/sleep"], opened);

        // What was found is where the reading goes on.
        window.Next.Enqueue(p =>
        {
            p.All[0].Tabs[0].Fields.OfType<TextField>().Single().Value = "food fish";
            return true;
        });
        Assert.True(pages.Pressed!(KeyChord.Parse("Ctrl+F")!.Value));
        await Task.Yield();
        Assert.Equal("food", cats.Place);
        Assert.Equal("", dogs.Place);

        WebField PageOf(int chapter) => (WebField)pages.All[chapter].Tabs[0].Fields.Single();
    });

    private const string Channel = "ircs://irc.stormux.org:6697/applecat";

    private static bool IsExternal(string target) => target == Channel || target.StartsWith("https://", StringComparison.Ordinal);

    [Fact]
    public void The_help_channel_is_a_link_in_the_guide()
    {
        var chapter = Assert.Single(GuidePages.Chapters, c => c.Name == "troubleshooting");
        Assert.Contains(chapter.Links, link => link.Target == Channel);
        Assert.Contains($"href=\"{Channel}\"", chapter.Body, StringComparison.Ordinal);
        Assert.False(IsExternal(Channel + "s"));
        Assert.False(IsExternal("missing"));
    }

    [Fact]
    public void Every_heading_of_the_guide_is_in_its_page()
    {
        var names = GuidePages.Chapters.Select(c => "guide:" + c.Name).ToHashSet();
        foreach (var chapter in GuidePages.Chapters)
        {
            Assert.All(chapter.Places.Where(p => p.Title.Length > 0), p => Assert.Contains($" id=\"{p.Anchor}\">", chapter.Body, StringComparison.Ordinal));
            Assert.Distinct(chapter.Places.Select(p => p.Anchor));
            Assert.All(Links().Matches(chapter.Body).Select(m => m.Groups[1].Value), l => Assert.True(IsExternal(l) || names.Contains(l), l));
            Assert.Equal(chapter.Links.Select(l => l.Target).Distinct().Count(), Links().Matches(chapter.Body).Select(m => m.Groups[1].Value).Distinct().Count());
        }
    }

    [GeneratedRegex("<a href=\"([^\"]*)\"")]
    private static partial Regex Links();

    /// <summary>The guide of this version, against what is there. Two words are ones that only follow the command. A name that goes away or changes has to go from it too.</summary>
    /// <summary>What to type to check a download is the same everywhere, or one of them would call a good one bad.</summary>
    [Fact]
    public void The_guide_checks_a_download_as_the_README_does()
    {
        var root = new DirectoryInfo(Path.GetDirectoryName(SavedNamesTests.List)!).Parent!.Parent!.FullName;
        static string Command(string text) => string.Join(' ', Verify().Match(text).Value.Split([' ', '\n', '\r', '\\'], StringSplitOptions.RemoveEmptyEntries));
        var command = Command(File.ReadAllText(Path.Combine(root, "README.md")));
        Assert.EndsWith("--source-ref refs/heads/dev", command, StringComparison.Ordinal);
        Assert.Contains("--signer-workflow", command, StringComparison.Ordinal);
        foreach (var chapter in Directory.GetFiles(Path.Combine(root, "docs"), "01-getting-started.md", SearchOption.AllDirectories))
        {
            Assert.Equal(command, Command(File.ReadAllText(chapter)));
        }
    }

    [GeneratedRegex(@"gh attestation verify (\\\r?\n|.)*")]
    private static partial Regex Verify();

    [Fact]
    public void What_the_guide_names_is_there() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        using var actions = new ChatActions(app.App, new TestWindow(app.App) { Editing = new NoEditing() });
        var chapters = GuidePages.Chapters;
        Assert.InRange(chapters.Count, 10, 30);
        Assert.Distinct(chapters.Select(c => c.Title));
        HashSet<string> names = [.. Options.Program.Select(o => o.Name), .. File.ReadLines(SavedNamesTests.List).Where(n => n.StartsWith("/set ", StringComparison.Ordinal)).Select(n => n[5..]), "color"];
        List<string> wrong = [];
        foreach (var chapter in chapters)
        {
            wrong.AddRange(chapter.Links.Where(l => !IsExternal(l.Target) && chapters.All(c => c.Name != l.Target)).Select(l => $"{chapter.Name}: link {l.Target}"));
            wrong.AddRange(Sets().Matches(chapter.Text).Select(m => m.Groups[1].Value).Where(n => n is not ("NAME" or "alone" or "lists") && !names.Contains(n)).Select(n => $"{chapter.Name}: /set {n}"));
        }

        Assert.Equal("", string.Join('\n', wrong.Distinct()));
    });

    /// <summary>Keys in the guide that are others in the menus, or that it doesn't have.</summary>
    internal static IEnumerable<string> WrongKeys(ChatActions actions)
    {
        var told = GuidePages.Chapters.Single(c => c.Name == "keys").Text.Split('\n').Where(l => l.StartsWith("- ", StringComparison.Ordinal) && l.Contains(": ", StringComparison.Ordinal)).Select(l => l[2..].Trim()).ToHashSet();
        return actions.Menus.SelectMany(m => m.Actions).OfType<AppAction>().Where(a => actions.KeysOf(a) is not null)
            .Select(a => $"{KeyStyle.In(actions.KeysOf(a)!.Value.Shown)}: {a.Name}").Where(k => !told.Contains(k));
    }

    /// <summary>Those of plugins, such as NowPlaying.format, are for the plugins to know.</summary>
    [GeneratedRegex(@"/set ([a-z_]+)(?![a-z_*]|\.[a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex Sets();

    internal sealed class NoEditing : IEditing
    {
        public bool CanEdit(EditCommand command) => false;

        public void Edit(EditCommand command)
        {
        }
    }
}
