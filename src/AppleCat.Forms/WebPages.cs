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

using System.Net;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AppleCat.Forms;

/// <summary>Help, news and pages of scripts as web pages in windows of their own.</summary>
public static class WebPages
{
    /// <summary>The headings have ids, which links and searches go to.</summary>
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().UseAutoLinks().UseAutoIdentifiers(AutoIdentifierOptions.GitHub).Build();

    /// <param name="body">What is below the title, as HTML.</param>
    /// <param name="open">Opens the target of a link.</param>
    public static Pages Of(string title, string body, Action<string> open) => Pages.Reading(title, f => f.Add(new WebField(title, body, open)));

    /// <summary>Every command by category, with how it is used and examples.</summary>
    public static Pages Commands(ChatApp app, Action<string> open) => Of("Commands", HelpPage.Commands(app), open);

    /// <summary>Markdown as a web page, or as text where there are none.</summary>
    /// <param name="open">Opens the target of a link, which is on the web or on IRC.</param>
    public static Pages OfMarkdown(IDialogs dialogs, string title, string markdown, Action<string> open)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(open);
        return dialogs.HasWebPages ? Of(title, HtmlOf(markdown) is { Length: > 0 } body ? body : "<p>There is nothing here.</p>", open) : MarkdownPages.Of(title, markdown, open);
    }

    /// <summary>How a script or plugin that is loaded is used, as a web page, or as text where there are none.</summary>
    /// <param name="where">Where the user is, for what its settings are now.</param>
    public static Pages OfExtension(IDialogs dialogs, Extension extension, Conversation? where)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(extension);
        var title = $"How to use {extension.Title}";
        var page = new WebField(title, HelpPage.Of(extension, where), dialogs.Browse);
        return Pages.Reading(title, f =>
        {
            if (dialogs.HasWebPages)
            {
                f.Add(page);
            }
            else
            {
                f.Reading("_Help", page.Text, fills: true);
            }
        });
    }

    /// <summary>What changed in versions of a script or plugin.</summary>
    /// <param name="about">Which version the user has.</param>
    public static string NewsOf(string name, string about, IReadOnlyList<ExtensionChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        return $"<p>{WebUtility.HtmlEncode(about)}</p>\n" + (changes.Count > 0 ? ExtensionChange.PageOf([(name, changes)]) : "<p>Its author hasn't written what is new.</p>");
    }

    /// <summary>
    /// Markdown as HTML. HTML in it is only text. A page can come from anywhere, so its links go nowhere but to
    /// the web and IRC, and its pictures, which would come from elsewhere, are the words for them.
    /// </summary>
    /// <param name="chapterOf">What to call a link to a text that comes with this one, or null for one that isn't there.</param>
    /// <param name="hasTitle">The first heading of all is the title, which is shown by itself.</param>
    public static string HtmlOf(string markdown, Func<string, string?>? chapterOf = null, bool hasTitle = false)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var page = Markdown.Parse(markdown, Pipeline);
        if (hasTitle && page.FirstOrDefault() is HeadingBlock { Level: 1 } title)
        {
            page.Remove(title);
        }

        foreach (var link in page.Descendants<LinkInline>().ToList())
        {
            if (!link.IsImage && !MarkdownPages.IsForUs(link.Url) && chapterOf?.Invoke(link.Url ?? "") is { } chapter)
            {
                link.Url = chapter;
            }
            else if (link.IsImage || (!MarkdownPages.IsForUs(link.Url) && link.Url?.StartsWith('#') != true))
            {
                link.ReplaceBy(new ContainerInline());
            }
        }

        foreach (var link in page.Descendants<AutolinkInline>().Where(l => l.IsEmail || !MarkdownPages.IsForUs(l.Url)).ToList())
        {
            link.ReplaceBy(new LiteralInline(link.Url));
        }

        return page.ToHtml(Pipeline);
    }

    /// <summary>The ids that the headings of a text have in its page, in their order. Those in quotes are left out.</summary>
    internal static IEnumerable<(int Level, string Id)> HeadingsOf(string markdown) =>
        Markdown.Parse(markdown, Pipeline).OfType<HeadingBlock>().Select(h => (h.Level, h.TryGetAttributes()?.Id ?? ""));
}
