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
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AppleCat.Forms;

/// <summary>
/// Shows Markdown to read, where there are no web pages. Each heading is an entry of the list beside the text, to go from one to the next
/// with the arrow keys, and the links of what is open are in a list below it.
/// </summary>
public static class MarkdownPages
{
    private sealed record Section(string Title, string Text, IReadOnlyList<(string Text, string Target)> Links);

    /// <param name="open">Opens the target of a link.</param>
    public static Pages Of(string title, string markdown, Action<string> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        var pages = new Pages(title) { IsReading = true };
        foreach (var section in Read(markdown).DefaultIfEmpty(new("", "There is nothing here.", [])))
        {
            var form = new Form();
            form.Reading("_Text", section.Text, fills: true);
            if (section.Links.Count > 0)
            {
                var list = form.Add(new ListField("_Links") { IsShort = true });
                list.Chosen = () =>
                {
                    if (section.Links.ElementAtOrDefault(list.Selected) is { Target: not null } link)
                    {
                        open(link.Target);
                    }

                    return Task.CompletedTask;
                };
                list.Fill(section.Links.Select(l => l.Text == l.Target || l.Text.Length == 0 ? l.Target : $"{l.Text}, {l.Target}"), 0);
            }

            pages.Add(section.Title, form);
        }

        return pages;
    }

    /// <summary>What is below each heading. A heading inside another one is called by both.</summary>
    private static IEnumerable<Section> Read(string markdown)
    {
        var pipeline = new MarkdownPipelineBuilder().DisableHtml().UseAutoLinks().Build();
        var headings = Markdown.Parse(markdown, pipeline).OfType<HeadingBlock>().ToList();
        Section Of(string title, int from, int to)
        {
            var source = markdown[Math.Min(from, to)..to];
            var links = Markdown.Parse(source, pipeline).Descendants<LinkInline>().Where(l => !l.IsImage && IsForUs(l.Url)).Select(l => (TextOf(l), l.Url!));
            return new(title, Markdown.ToPlainText(source, pipeline).Trim(), [.. links.Distinct()]);
        }

        if (Of("Start", 0, headings.Count > 0 ? headings[0].Span.Start : markdown.Length) is { Text.Length: > 0 } start)
        {
            yield return start;
        }

        // The title of the whole text isn't said again with every part of it.
        var top = headings.Count > 1 && headings[0].Level == 1 && headings.Skip(1).All(h => h.Level > headings[0].Level) ? 1 : 0;
        var above = new Stack<(int Level, string Title)>();
        for (var i = 0; i < headings.Count; i++)
        {
            while (above.Count > 0 && above.Peek().Level >= headings[i].Level)
            {
                above.Pop();
            }

            above.Push((headings[i].Level, TextOf(headings[i].Inline)));
            var section = Of(string.Join(": ", above.Reverse().Where(a => a.Level > top || i == 0).Select(a => a.Title)), headings[i].Span.End + 1, i + 1 < headings.Count ? headings[i + 1].Span.Start : markdown.Length);
            if (section.Text.Length > 0)
            {
                yield return section;
            }
        }
    }

    /// <summary>A page can come from anywhere, so nothing but the web and IRC is opened from it.</summary>
    internal static bool IsForUs(string? address) => Uri.TryCreate(address, UriKind.Absolute, out var to) && to.Scheme is ("https" or "http" or "irc" or "ircs");

    internal static string TextOf(ContainerInline? inline) => inline is null ? "" : string.Concat(inline.Descendants().Select(i => i switch
    {
        LiteralInline text => text.Content.ToString(),
        CodeInline code => code.Content,
        HtmlEntityInline entity => entity.Transcoded.ToString(),
        AutolinkInline link => link.Url,
        LineBreakInline => " ",
        _ => "",
    }));
}
