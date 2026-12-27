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
using AppleCat.Forms;
using AppleCat.Irc.Protocol;

namespace AppleCat.Mac;

/// <summary>Puts a message together as one text, in the user's layout.</summary>
internal static class MessageText
{
    /// <summary>Goes to a new line without starting a new paragraph, which would lose the indent.</summary>
    private const char LineSeparator = '\u2028';

    public static NSAttributedString Of(ChatLine line, Preferences p, LineComposer composer, ServerRules rules)
    {
        var all = new NSMutableAttributedString();
        void Add(string text, Look look = default) => all.Append(new NSAttributedString(Plain(text), Attributes(look)));
        void AddAll(IReadOnlyList<Piece> pieces)
        {
            foreach (var (text, look) in pieces)
            {
                Add(text, look);
            }
        }

        if (line.IsFirstUnread)
        {
            Add("New messages" + LineSeparator, new(IsBold: true, Front: composer.Chat("mention")));
        }

        var (time, head, body) = composer.Compose(line, rules);
        var dim = new Look(composer.Chat("event"));
        using var paragraph = new NSMutableParagraphStyle { LineHeightMultiple = p.LineHeight / (NFloat)100 };
        if (p.Layout == MessageLayout.Columns && line.IsChat)
        {
            // The nick ends where its column ends, and the text goes on below itself.
            var nicks = (time.Length == 0 ? 0 : WidthOf(time) + 8) + (NFloat)(p.NickColumnWidth * p.TextScale);
            paragraph.TabStops = [new(NSTextTabType.Right, nicks), new(NSTextTabType.Left, nicks + 8)];
            paragraph.HeadIndent = nicks + 8;
            Add(time + "\t", dim);
            AddAll(head);
            Add("\t");
        }
        else
        {
            if (time.Length > 0)
            {
                Add(time + " ", dim);
            }

            if (head.Count > 0)
            {
                AddAll(head);
                Add(LineSeparator.ToString());
            }
        }

        AddAll(body);
        all.AddAttribute(NSStringAttributeKey.ParagraphStyle, paragraph, new NSRange(0, all.Length));
        return all;
    }

    /// <summary>One item stays one paragraph, whatever is in it.</summary>
    internal static string Plain(string text) =>
        string.Concat(text.ReplaceLineEndings(LineSeparator.ToString()).Select(c => char.IsControl(c) && c != '\t' ? '\uFFFD' : c));

    private static NFloat WidthOf(string text)
    {
        using var measured = new NSAttributedString(text, Attributes(default));
        return measured.Size.Width;
    }

    private static NSStringAttributes Attributes(Look look)
    {
        var (front, back) = look.IsReversed ? (look.Back ?? Theme.Background, look.Front ?? Theme.Text) : (look.Front ?? Theme.Text, look.Back);
        return new()
        {
            Font = look.IsBold ? Theme.Messages.Bold : Theme.Messages.Plain,
            ForegroundColor = front.ToColor(),
            BackgroundColor = back?.ToColor(),
            UnderlineStyle = look.IsUnderlined || look.Link is not null ? (int)NSUnderlineStyle.Single : null,
            StrikethroughStyle = look.IsStruck ? (int)NSUnderlineStyle.Single : null,

            // Not every font has an italic, but every one can lean.
            Obliqueness = look.IsItalic ? 0.2f : null,
        };
    }
}
