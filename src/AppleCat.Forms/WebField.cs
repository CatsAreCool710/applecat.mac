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

using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using AppleCat.Core;

namespace AppleCat.Forms;

/// <summary>What a web page in a window goes by, so that it looks as the rest of the program does.</summary>
/// <param name="Font">The one that the user chose for windows, or nothing for that of the system.</param>
/// <param name="Scale">How large text is, where 1 is as usual.</param>
public sealed record PageLook(WindowColors Colors, string Font, double Scale)
{
    public string Css
    {
        get
        {
            var (back, text, line, link) = (Of(Colors.Back), Of(Colors.Text), Of(Colors.Line), Of(Colors.Accent));

            // A name in quotes can't end them, or the style sheet.
            var font = string.Concat(Font.Where(c => c is not ('"' or '\\' or '<' or '>') && !char.IsControl(c)));
            var size = (16 * Scale).ToString("0.##", CultureInfo.InvariantCulture);
            return FontFiles.Faces(Font) + $$"""
                html{color-scheme:{{(Colors.IsDark ? "dark" : "light")}};background:{{back}}}
                body{background:{{back}};color:{{text}};font:{{size}}px/1.5 {{(font.Length > 0 ? $"\"{font}\"," : "")}}system-ui,-apple-system,sans-serif;margin:.5em 1em 1em;max-width:50em;overflow-wrap:break-word}
                a{color:{{text}}}
                a:focus-visible{outline:2px solid {{link}};outline-offset:2px}
                [tabindex="-1"]{outline:none}
                h1{font-size:1.7em;font-weight:600;margin:.3em 0}
                h2{font-size:1.4em;font-weight:600;margin-top:1.6em;border-bottom:1px solid {{line}}}
                h3{font-size:1.1em;font-weight:600;margin-bottom:.2em}
                p{margin:.3em 0}
                li{margin:.3em 0}
                code,pre{font-family:ui-monospace,monospace}
                pre{white-space:pre-wrap}
                """;
        }
    }

    private static string Of(Rgb color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
}

/// <summary>
/// A web page to read, which screen readers go through as they do on the web: by heading, by list, by link.
/// Nothing in it runs or comes from elsewhere, and a link in it goes to the program and not to a page here.
/// </summary>
/// <param name="body">What is below the title, as HTML.</param>
/// <param name="open">Opens the target of a link.</param>
public sealed class WebField(string title, string body, Action<string> open) : Field(Escape(title))
{
    /// <summary>What a link to a place in the page itself begins with. The page has no address, which some engines need for it.</summary>
    private const string Here = "place:";

    /// <summary>Only what is written in the page itself is shown, whatever gets into it.</summary>
    private const string Policy = """
        <head>
        <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; font-src data:">
        <meta http-equiv="x-dns-prefetch-control" content="off">
        """;

    /// <summary>What is below the title, as HTML.</summary>
    public string Body => body;

    /// <summary>The place to be at, by the id of its heading. Nothing is the top.</summary>
    public string Place { get; private set; } = "";

    /// <summary>For the view: the reading goes on somewhere else in the page.</summary>
    public event Action? Going;

    /// <summary>All of it as text, for where a page can't be shown after all.</summary>
    public string Text => TextOf(body);

    /// <summary>The same, and where in it the heading with an id begins. That is 0 when there is none.</summary>
    public (string Text, int At) TextAt(string place)
    {
        var id = body.IndexOf($" id=\"{System.Net.WebUtility.HtmlEncode(place)}\"", StringComparison.Ordinal);
        if (id < 0)
        {
            return (Text, 0);
        }

        var start = body.LastIndexOf('<', id);
        var before = TextOf(body[..start]);
        before += before.Length > 0 ? "\n\n" : "";
        return (before + TextOf(body[start..]), before.Length);
    }

    private static string TextOf(string html)
    {
        var text = new StringBuilder();
        using var page = new HtmlParser().ParseDocument(html);
        Write(text, page.Body!, "");
        return text.ToString().Trim();
    }

    /// <summary>Goes to a heading by its id, or to the top with nothing.</summary>
    public void GoTo(string place)
    {
        Place = place;
        Going?.Invoke();
    }

    /// <summary>The whole page.</summary>
    public string Html(PageLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        return HelpPage.Document(Name, body.Replace("href=\"#", "href=\"" + Here, StringComparison.Ordinal), look.Css).Replace("<head>", Policy, StringComparison.Ordinal);
    }

    /// <summary>Something in the page was activated. A place in the page is gone to, and everything else is for the program.</summary>
    public void Follow(string? address)
    {
        if (address?.StartsWith(Here, StringComparison.Ordinal) == true)
        {
            GoTo(Uri.UnescapeDataString(address[Here.Length..]));
        }
        else if (!string.IsNullOrEmpty(address) && !address.StartsWith("about:", StringComparison.Ordinal))
        {
            open(address);
        }
    }

    /// <summary>For the view: puts the reading, and so the screen reader, at the place that was asked for.</summary>
    public string GoingScript =>
        $$"""
        (function() {
            var to = '{{JavaScriptEncoder.Default.Encode(Place)}}';
            var place = to ? document.getElementById(to) : document.querySelector('h1');
            if (!place) return;
            if (!place.matches('a[href]')) place.tabIndex = -1;
            place.focus({ preventScroll: true });
            if (to) place.scrollIntoView(); else window.scrollTo(0, 0);
        })()
        """;

    /// <summary>For the view: gives a page that is open other colors and sizes, and leaves the reading where it is.</summary>
    public static string StyleScript(PageLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        return $"document.querySelector('style').textContent = '{JavaScriptEncoder.Default.Encode(look.Css)}'";
    }

    private static void Write(StringBuilder text, IElement within, string mark)
    {
        foreach (var part in within.Children)
        {
            switch (part.LocalName)
            {
                case "ul" or "ol" or "blockquote" or "div":
                    Write(text, part, part.LocalName switch { "ul" => "- ", "ol" => "1. ", _ => "" });
                    break;
                case "li" when part.Children.Any(c => c.LocalName is "p" or "ul" or "ol"):
                    Line(text, mark + string.Concat(part.ChildNodes.Where(n => n is not IElement { LocalName: "ul" or "ol" }).Select(n => n.TextContent)).Trim());
                    foreach (var list in part.Children.Where(c => c.LocalName is "ul" or "ol"))
                    {
                        Write(text, list, "  - ");
                    }

                    break;
                case "li":
                    Line(text, mark + part.TextContent.Trim());
                    break;
                default:
                    text.AppendLine();
                    Line(text, part.TextContent.Trim());
                    break;
            }
        }

        static void Line(StringBuilder text, string line) => text.AppendLine(line);
    }
}
