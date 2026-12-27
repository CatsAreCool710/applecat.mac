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

namespace AppleCat.Forms;

/// <summary>Every mention of the user, or every link, to go to from a list.</summary>
public sealed class FoundPages
{
    /// <summary>The mention that was gone to last, so that the next time starts there.</summary>
    private static FoundLine? _last;

    private readonly IDialogs _dialogs;
    private readonly ChatApp _app;
    private readonly Conversation? _here;
    private readonly bool _isLinks;
    private readonly TextField _filter;
    private readonly ChoiceField? _where;
    private readonly ListField _list;
    private readonly Action<FoundLine> _open;
    private readonly Action<FoundLink> _openLink;
    private IReadOnlyList<FoundLine> _mentions = [];
    private IReadOnlyList<FoundLink> _links = [];
    private List<Row> _rows = [];

    private FoundPages(IDialogs dialogs, ChatApp app, Conversation? here, bool isLinks, Action<FoundLine> open, Action<FoundLink> openLink)
    {
        (_dialogs, _app, _here, _isLinks, _open, _openLink) = (dialogs, app, here, isLinks, open, openLink);
        var f = new Form();
        _filter = f.Text("_Filter", "");
        if (isLinks && here?.IsTalk == true)
        {
            _where = f.Choice("_In", [here.Title, "Everywhere"], 0);
            _where.Changed += async () =>
            {
                await LoadAsync();
                _dialogs.Say(Wording.Count(_rows.Count, "link", "links"));
            };
        }

        _list = f.Add(new ListField(isLinks ? "_Links" : "_Mentions"));
        _list.Chosen = () =>
        {
            Use(isOpened: isLinks);
            return Task.CompletedTask;
        };
        _list.Menu = () => [.. Actions().Select(b => new MenuEntry(b.Label, () => _ = b.Run()))];
        _filter.Changed += () => Refresh();
        f.Buttons([.. Actions()]);
        Pages = new(isLinks ? "Links" : "Mentions of you") { IsReading = true, StartField = _list };
        Pages.Add("", f);
    }

    private Pages Pages { get; }

    /// <summary>Shows them, or says that there are none.</summary>
    /// <param name="open">Goes to a message.</param>
    /// <param name="openLink">Opens a link.</param>
    public static async Task ShowAsync(IDialogs dialogs, ChatApp app, Conversation? here, bool isLinks, Action<FoundLine> open, Action<FoundLink> openLink)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);

        // Filled before it is shown, so that the keyboard has a row to go to.
        IReadOnlyList<FoundLine> mentions = isLinks ? [] : await app.Finding.MentionsAsync();
        IReadOnlyList<FoundLink> links = isLinks ? await app.Finding.LinksAsync(here?.IsTalk == true ? here : null) : [];
        if (mentions.Count + links.Count == 0 && (!isLinks || here?.IsTalk != true))
        {
            dialogs.Say(isLinks ? "No links" : "No mentions");
            return;
        }

        dialogs.Open(own =>
        {
            var made = new FoundPages(own, app, here, isLinks, open, openLink) { _mentions = mentions, _links = links };
            made.Refresh(made._mentions.ToList().FindIndex(m => m == _last));
            return made.Pages;
        });
    }

    private IEnumerable<ButtonAction> Actions() => _isLinks
        ? [new("_Open link", () => Use(isOpened: true)), new("_Go to message", () => Use(isOpened: false)), new("_Copy link", Copy)]
        : [new("_Go to message", () => Use(isOpened: false)), new("_Copy message", Copy)];

    private async Task LoadAsync()
    {
        _links = await _app.Finding.LinksAsync(_where?.Value == 0 ? _here : null);
        Refresh();
    }

    private void Refresh(int selected = 0)
    {
        // Two networks can both have a #cats.
        var words = _filter.Trimmed;
        string Place(FoundLine found)
        {
            var network = _app.Networks.Count > 1 ? _app.Networks.FirstOrDefault(n => n.Config.Id == found.NetworkId)?.Title : null;
            return found.Conversation + (network is null ? "" : " on " + network);
        }

        var hasPlace = _where?.Value != 0;
        IEnumerable<Row> all = _isLinks
            ? _links.Select(l => new Row($"{l.Target}, {l.Message.Line.Sender}{(hasPlace ? $" in {Place(l.Message)}" : "")}, {Wording.Moment(l.Message.Line.Time)}", l.Message, l))
            : _mentions.Select(m => new Row(MorePages.RowOf(_app, m), m, null));
        _rows = [.. all.Where(r => words.Length == 0 || r.Text.Contains(words, StringComparison.CurrentCultureIgnoreCase))];
        _list.Fill(_rows.Select(r => r.Text), Math.Max(0, selected));
    }

    private void Use(bool isOpened)
    {
        if (_rows.ElementAtOrDefault(_list.Selected) is not { } row)
        {
            return;
        }

        if (isOpened && row.Link is { } link)
        {
            _openLink(link);
            return;
        }

        _last = _isLinks ? _last : row.Message;
        Pages.Close();
        _open(row.Message);
    }

    private void Copy()
    {
        if (_rows.ElementAtOrDefault(_list.Selected) is { } row)
        {
            _dialogs.Copy(row.Link?.Target ?? row.Text, row.Link is { } link ? "Copied " + Wording.Shorten(link.Target, 100) : "Copied");
        }
    }

    private sealed record Row(string Text, FoundLine Message, FoundLink? Link);
}

/// <summary>Every line to and from the servers, for finding out what goes wrong.</summary>
public static class RawPages
{
    private const int Most = 5000;

    public static void Open(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        dialogs.Open(own =>
        {
            var lines = new List<string>();
            var list = new ListField("_Raw log");
            var isWaiting = false;
            var pages = Pages.Reading("Raw log", f =>
            {
                f.Add(list);
                f.Buttons(
                    new ButtonAction("_Copy all", () => own.Copy(string.Join('\n', lines), "Copied")),
                    new ButtonAction("C_lear", () =>
                    {
                        lines.Clear();
                        list.Fill([], 0);
                    }));
            });

            // A burst of lines is shown at once. Someone who reads one stays there.
            async Task ShowAsync()
            {
                isWaiting = true;
                await Task.Delay(200);
                isWaiting = false;
                var isAtEnd = list.Selected >= list.Rows.Count - 1;
                var selected = list.Selected;
                if (lines.Count > Most + 500)
                {
                    lines.RemoveRange(0, 500);
                    selected -= 500;
                }

                list.Fill(lines, isAtEnd ? lines.Count - 1 : Math.Max(0, selected));
            }

            void Add(ChatNetwork network, Irc.Net.RawLineEvent line)
            {
                lines.Add($"{network.Title} {(line.IsFromServer ? "in" : "out")}: {line.Line}");
                if (!isWaiting)
                {
                    _ = ShowAsync();
                }
            }

            app.RawLine += Add;
            app.ShowRawLines(true);
            pages.Closed += () =>
            {
                app.RawLine -= Add;
                app.ShowRawLines(false);
            };
            return pages;
        });
    }
}

/// <summary>What to do with a text of many lines.</summary>
public static class LongText
{
    public enum Way
    {
        AsFile,
        InOneLine,
        AsItIs,
    }

    /// <summary>What the user chose, or null to go back to the text.</summary>
    public static async Task<Way?> AskAsync(IDialogs dialogs, Conversation where, int lines)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(where);

        // The first is what fills a channel the least, for whoever presses Enter once too often.
        List<(Way Way, string Text)> ways = where.Network.CanUpload ? [(Way.AsFile, "Upload it as a text file, and send the link")] : [];
        ways.Add((Way.InOneLine, "Join it into one line"));
        ways.Add((Way.AsItIs, where.Network.Can("draft/multiline") ? $"Send it as one message with {lines} lines" : $"Send it as {lines} messages"));
        return await dialogs.PickAsync($"Send {lines} lines to {where.Title}", "_How", [.. ways.Select(w => w.Text)]) is { } picked ? ways[picked].Way : null;
    }
}
