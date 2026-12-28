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
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AppleCat.Forms;

/// <summary>The guide that comes with AppleCat. Each chapter is one text to read, with its links below it.</summary>
public static class GuidePages
{
    private const string Folder = "Guide/";

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().UseAutoLinks().Build();

    /// <summary>The chapters in their order.</summary>
    public static IReadOnlyList<GuideChapter> Chapters => field ??= [.. ReadAll()];

    /// <param name="open">Opens an address on the web or on IRC.</param>
    public static Pages Of(IDialogs dialogs, Action<string> open) => Of(dialogs, Chapters, open);

    public static Pages Of(IDialogs dialogs, IReadOnlyList<GuideChapter> chapters, Action<string> open)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        List<(Form Form, TextField Text)> all = [];
        Pages pages = null!;
        async Task FindAsync()
        {
            if (await AskAsync(dialogs, chapters) is { } found)
            {
                Go(found.Chapter, found.Place.At);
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
            var text = form.Reading("_Text", chapter.Text, fills: true);
            if (chapter.Links.Count > 0)
            {
                var list = form.Add(new ListField("_Links") { IsShort = true });
                list.Chosen = () =>
                {
                    if (chapter.Links.ElementAtOrDefault(list.Selected) is { Target: { } target })
                    {
                        if (chapters.FirstOrDefault(c => c.Name == target) is { } other)
                        {
                            Go(other, 0);
                        }
                        else
                        {
                            open(target);
                        }
                    }

                    return Task.CompletedTask;
                };
                list.Fill(chapter.Links.Select(l => chapters.Any(c => c.Name == l.Target) || l.Text == l.Target ? l.Text : $"{l.Text}, {l.Target}"), 0);
            }

            all.Add((form, text));
            pages.Add(chapter.Title, form);
        }

        pages.Extras.Add(new ButtonAction("Find in the guide…", FindAsync));
        return pages;

        void Go(GuideChapter chapter, int at)
        {
            var (form, text) = all[chapters.ToList().IndexOf(chapter)];
            pages.Open(form);
            pages.GoTo(text);
            text.GoTo(at);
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
            list = text.Finds = f.Add(new ListField("_Parts"));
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

    private static IEnumerable<GuideChapter> ReadAll()
    {
        var from = Assembly.GetExecutingAssembly();
        foreach (var name in from.GetManifestResourceNames().Where(n => n.StartsWith(Folder, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var reader = new StreamReader(from.GetManifestResourceStream(name)!);

            // The number only keeps them in order.
            yield return Read(name[(name.IndexOf('-', StringComparison.Ordinal) + 1)..], reader.ReadToEnd());
        }
    }

    /// <param name="name">What links in other chapters call it.</param>
    public static GuideChapter Read(string name, string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var document = Markdown.Parse(markdown, Pipeline);
        var title = document.FirstOrDefault() is HeadingBlock { Level: 1 } first ? MarkdownPages.TextOf(first.Inline) : name;
        List<GuidePlace> places = [new("", 0)];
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
                places.Add(new(MarkdownPages.TextOf(heading.Inline), text.Length));
            }

            Write(text, block, "");
        }

        return new(name, title, text.ToString(), places.Count > 1 && places[1].At == 0 ? places[1..] : places,
            [.. document.Descendants<LinkInline>().Where(l => !l.IsImage && l.Url is { Length: > 0 }).Select(l => (MarkdownPages.TextOf(l), l.Url!)).Distinct()]);
    }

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
public sealed record GuideChapter(string Name, string Title, string Text, IReadOnlyList<GuidePlace> Places, IReadOnlyList<(string Text, string Target)> Links);

/// <summary>Where a part of a chapter begins. What is before the first heading has no title.</summary>
public sealed record GuidePlace(string Title, int At);
