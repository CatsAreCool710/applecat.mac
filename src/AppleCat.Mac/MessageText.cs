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

    /// <param name="width">How wide it can be, or 0 when that isn't known.</param>
    public static NSAttributedString Of(ChatLine line, Preferences p, LineComposer composer, ServerRules rules, NFloat width = default)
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

        var (time, head, body) = composer.Compose(line, rules);
        var dim = new Look(Theme.Dim);
        using var paragraph = new NSMutableParagraphStyle { LineHeightMultiple = p.LineHeight / (NFloat)100 };
        if (p.Layout == MessageLayout.Columns && line.IsChat)
        {
            // The nick ends where its column ends, and the text goes on below itself.
            var nicks = (time.Length == 0 ? 0 : WidthOf(time) + 8) + (NFloat)(p.NickColumnWidth * p.TextScale * p.MessageSize / 100);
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

        if (p.FitsArt && line is { IsChat: true, IsDeleted: false } && TextArt.Is(line.ShownPlainText))
        {
            all.Append(Whole(body, width - (paragraph.HeadIndent > 0 ? paragraph.HeadIndent : time.Length > 0 ? WidthOf(time + " ") : 0)));
        }
        else
        {
            AddAll(body);
        }

        all.AddAttribute(NSStringAttributeKey.ParagraphStyle, paragraph, new NSRange(0, all.Length));
        return all;
    }

    /// <summary>Letters that are all as wide, and so small that the line fits. Below a third nobody can see what it is.</summary>
    private static NSMutableAttributedString Whole(IReadOnlyList<Piece> pieces, NFloat room)
    {
        var all = new NSMutableAttributedString();
        foreach (var (text, look) in pieces)
        {
            all.Append(new NSAttributedString(Plain(text), Attributes(look)));
        }

        void Use(NFloat size) => all.AddAttribute(NSStringAttributeKey.Font, NSFont.MonospacedSystemFont(size, NSFontWeight.Regular)!, new NSRange(0, all.Length));
        var usual = Theme.Messages.Plain.PointSize;
        Use(usual);
        if (room > 0 && all.Size.Width is var wide && wide > room)
        {
            Use(NFloat.Max(usual / 3, NFloat.Floor(usual * room / wide)));
        }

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
