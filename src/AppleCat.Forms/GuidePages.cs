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

using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using AppleCat.Core.Extensions;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AppleCat.Forms;

/// <summary>
/// The guide that comes with AppleCat. Each chapter is a web page, or where there are none, one text to read
/// with its links below it.
/// </summary>
public static partial class GuidePages
{
    private const string Folder = "Guide/";

    /// <summary>What a link to another chapter begins with in a page.</summary>
    private const string Scheme = "guide:";

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().UseAutoLinks().Build();

    /// <summary>The chapters in their order. The lists of commands, settings and the like are pages that only the website makes.</summary>
    public static IReadOnlyList<GuideChapter> Chapters => field ??= ReadAll(Assembly.GetExecutingAssembly(),
        t => OnTheWeb(t, OperatingSystem.IsMacOS() ? "mac" : "linux"));

    /// <summary>Give the pages that are only on the website their addresses for this version.</summary>
    public static string OnTheWeb(string text, string version) => OnTheWeb().Replace(text, $"]({Catalog.Site}{version}/$1/)");

    /// <param name="open">Opens an address on the web or on IRC.</param>
    public static Pages Of(IDialogs dialogs, Action<string> open) => Of(dialogs, Chapters, open);

    public static Pages Of(IDialogs dialogs, IReadOnlyList<GuideChapter> chapters, Action<string> open)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        List<(Form Form, Field Field, Action<GuidePlace> GoTo)> all = [];
        Pages pages = null!;
        async Task FindAsync()
        {
            if (await AskAsync(dialogs, chapters) is { } found)
            {
                Go(found.Chapter, found.Place);
            }
        }

        pages = new Pages("AppleCat help")
        {
            IsReading = true,
            Pressed = keys =>
            {
                if (keys != new KeyChord("F", KeyModifiers.Ctrl))
                {
                    return false;
                }

                _ = FindAsync();
                return true;
            },
        };
        foreach (var chapter in chapters)
        {
            var form = new Form();
            if (dialogs.HasWebPages)
            {
                var page = form.Add(new WebField(chapter.Title, chapter.Body, Follow));
                all.Add((form, page, place => page.GoTo(place.Anchor)));
                pages.Add(chapter.Title, form);
                continue;
            }

            var text = form.Reading("_Text", chapter.Text, fills: true);
            if (chapter.Links.Count > 0)
            {
                var list = form.Add(new ListField("_Links") { IsShort = true });
                list.Chosen = () =>
                {
                    if (chapter.Links.ElementAtOrDefault(list.Selected) is { Target: { } target })
                    {
                        Follow(chapters.Any(c => c.Name == target) ? Scheme + target : target);
                    }

                    return Task.CompletedTask;
                };
                list.Fill(chapter.Links.Select(l => chapters.Any(c => c.Name == l.Target) || l.Text == l.Target ? l.Text : $"{l.Text}, {l.Target}"), 0);
            }

            all.Add((form, text, place => text.GoTo(place.At)));
            pages.Add(chapter.Title, form);
        }

        pages.Extras.Add(new ButtonAction("Find in the guide…", FindAsync));
        return pages;

        void Follow(string target)
        {
            if (!target.StartsWith(Scheme, StringComparison.Ordinal))
            {
                open(target);
            }
            else if (chapters.FirstOrDefault(c => c.Name == target[Scheme.Length..]) is { } other)
            {
                Go(other, new("", 0));
            }
        }

        void Go(GuideChapter chapter, GuidePlace place)
        {
            var (form, field, goTo) = all[chapters.ToList().IndexOf(chapter)];
            pages.Open(form);
            pages.GoTo(field);
            goTo(place);
        }
    }

    /// <summary>The parts that have every word. Those whose own title has them all come first.</summary>
    public static IEnumerable<(GuideChapter Chapter, GuidePlace Place)> Find(IEnumerable<GuideChapter> chapters, string words)
    {
        ArgumentNullException.ThrowIfNull(chapters);
        ArgumentNullException.ThrowIfNull(words);
        var parts = chapters.SelectMany(c => c.Places.Select((place, i) => (Chapter: c, Place: place, Text: c.Text[place.At..(i + 1 < c.Places.Count ? c.Places[i + 1].At : c.Text.Length)])));
        return FoundField.Matching(parts, words, p => $"{p.Chapter.Title} {p.Place.Title}", p => p.Text).Select(p => (p.Chapter, p.Place));
    }

    private static async Task<(GuideChapter Chapter, GuidePlace Place)?> AskAsync(IDialogs dialogs, IReadOnlyList<GuideChapter> chapters)
    {
        List<(GuideChapter Chapter, GuidePlace Place)> found = [];
        ListField? list = null;
        Pause? pause = null;
        var isAgreed = await dialogs.ShowAsync(own => Pages.Of("Find in the guide", f =>
        {
            var text = f.Text("_Find", "");
            list = text.Finds = f.Add(new ListField("_Parts") { Empty = "Nothing found" });
            void Fill()
            {
                found = [.. Find(chapters, text.Trimmed)];
                list.Fill(found.Select(o => o.Place.Title.Length == 0 ? o.Chapter.Title : $"{o.Place.Title}, in {o.Chapter.Title}"), 0);
            }

            text.Changed += Fill;
            pause = Pause.Saying(text, own, () => Pause.First(list.Rows));
            Fill();
        }, "_Go there"));
        pause?.Stop();
        return isAgreed && list!.Selected >= 0 && list.Selected < found.Count ? found[list.Selected] : null;
    }

    /// <summary>The chapters that are in a program, in their order.</summary>
    /// <param name="change">What to do with the text of each before it is read.</param>
    public static IReadOnlyList<GuideChapter> ReadAll(Assembly from, Func<string, string>? change = null)
    {
        ArgumentNullException.ThrowIfNull(from);
        return [.. from.GetManifestResourceNames().Where(n => n.StartsWith(Folder, StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(name =>
        {
            using var reader = new StreamReader(from.GetManifestResourceStream(name)!);

            // The number only keeps them in order.
            var text = reader.ReadToEnd();
            return Read(name[(name.IndexOf('-', StringComparison.Ordinal) + 1)..], change?.Invoke(text) ?? text);
        })];
    }

    /// <param name="name">What links in other chapters call it.</param>
    public static GuideChapter Read(string name, string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var document = Markdown.Parse(markdown, Pipeline);
        var title = document.FirstOrDefault() is HeadingBlock { Level: 1 } first ? MarkdownPages.TextOf(first.Inline) : name;
        List<GuidePlace> places = [new("", 0)];
        var anchors = new Queue<string>(WebPages.HeadingsOf(markdown).Where(h => h.Level > 1).Select(h => h.Id));
        var text = new StringBuilder();
        foreach (var block in document)
        {
            if (block is HeadingBlock { Level: 1 })
            {
                // It is what the chapter is called in the list.
                continue;
            }

            if (block is LinkReferenceDefinitionGroup)
            {
                continue;
            }

            if (text.Length > 0)
            {
                text.Append("\n\n");
            }

            if (block is HeadingBlock heading)
            {
                places.Add(new(MarkdownPages.TextOf(heading.Inline), text.Length, anchors.Dequeue()));
            }

            Write(text, block, "");
        }

        return new(name, title, text.ToString(), places.Count > 1 && places[1].At == 0 ? places[1..] : places,
            [.. document.Descendants<LinkInline>().Where(l => !l.IsImage && l.Url is { Length: > 0 }).Select(l => (MarkdownPages.TextOf(l), l.Url!)).Distinct()])
        {
            Body = WebPages.HtmlOf(markdown, link => link.Length > 0 && link.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ? Scheme + link : null, hasTitle: true),
        };
    }

    [GeneratedRegex(@"\]\((commands|settings|variables|scripting|games|plugins)\)")]
    private static partial Regex OnTheWeb();

    private static void Write(StringBuilder text, Block block, string indent)
    {
        switch (block)
        {
            case ListBlock list:
                var number = int.TryParse(list.OrderedStart, out var start) ? start : 1;
                var isFirst = true;
                foreach (var item in list.OfType<ListItemBlock>())
                {
                    text.Append(isFirst ? "" : "\n").Append(indent).Append(list.IsOrdered ? $"{number++}. " : "- ");
                    isFirst = false;
                    for (var i = 0; i < item.Count; i++)
                    {
                        if (i > 0)
                        {
                            text.Append('\n').Append(item[i] is ListBlock ? "" : indent + "  ");
                        }

                        Write(text, item[i], indent + "  ");
                    }
                }

                break;
            case CodeBlock code:
                text.Append(string.Join('\n', code.Lines.Lines.Take(code.Lines.Count).Select(l => $"{indent}    {l.Slice}")));
                break;
            case LeafBlock leaf:
                text.Append(MarkdownPages.TextOf(leaf.Inline));
                break;
            case ContainerBlock container:
                for (var i = 0; i < container.Count; i++)
                {
                    text.Append(i > 0 ? "\n\n" : "");
                    Write(text, container[i], indent);
                }

                break;
        }
    }
}

/// <param name="Name">What links in other chapters call it.</param>
/// <param name="Text">All of it, without the title.</param>
/// <param name="Links">What the links say, and the name of a chapter or an address.</param>
public sealed record GuideChapter(string Name, string Title, string Text, IReadOnlyList<GuidePlace> Places, IReadOnlyList<(string Text, string Target)> Links)
{
    /// <summary>The same as HTML, for a page.</summary>
    public string Body { get; init; } = "";
}

/// <summary>Where a part of a chapter begins. What is before the first heading has no title.</summary>
/// <param name="At">In the text.</param>
/// <param name="Anchor">In the page.</param>
public sealed record GuidePlace(string Title, int At, string Anchor = "");
