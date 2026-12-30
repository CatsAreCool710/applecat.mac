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
using AppleCat.Irc.Text;

namespace AppleCat.Mac;

/// <summary>How messages look, by the settings. It is made again when they change.</summary>
/// <param name="Home">Where a line is from. Null in a preview.</param>
/// <param name="Found">What is searched for in the messages now.</param>
internal sealed record MessageLook(Preferences Preferences, WindowColors Colors, Func<ChatLine, Conversation?> Home, Func<FoundWords?>? Found = null)
{
    private readonly LineComposer _usual = Make(Preferences, Colors, Home, Found, isMention: false);
    private readonly LineComposer _mention = Make(Preferences, Colors, Home, Found, isMention: true);

    private static LineComposer Make(Preferences p, WindowColors colors, Func<ChatLine, Conversation?> home, Func<FoundWords?>? found, bool isMention) => new(p, hasColors: true, Theme.Hardest(p, colors, isMention))
    {
        HasIcons = true,
        TakesClicks = true,
        HomeOf = l => home(l)?.Network,
        Found = found is null ? null : new(found, colors.Found, colors.FoundText),
    };

    /// <summary>The look with some preferences, which needn't be in use.</summary>
    public static MessageLook Of(Preferences p, Func<ChatLine, Conversation?>? home = null, Func<FoundWords?>? found = null) =>
        new(Theme.Shown(p), Theme.ColorsOf(p), home ?? (static _ => null), found);

    /// <summary>For what is on the usual background, and isn't in the list.</summary>
    public LineComposer Written { get; } = new(Preferences, hasColors: true, Colors.Back);

    public (NSFont Plain, NSFont Bold) Fonts { get; } = Theme.FontsOf(Preferences);

    /// <summary>How wide the list is, or 0 when that isn't known.</summary>
    public Func<NFloat> Width { get; init; } = static () => 0;

    /// <summary>Mentions have another background, which their colors have to be readable on.</summary>
    public LineComposer ComposerFor(ChatLine line) => IsMention(line) ? _mention : _usual;

    public ServerRules Rules(ChatLine line) => Home(line)?.Network.Rules ?? ServerRules.Default;

    /// <summary>The color of plain text in a line, or of its time.</summary>
    public Rgb TextOf(ChatLine line, bool isTime = false) => Theme.InMessages(Preferences, Colors, Theme.Hardest(Preferences, Colors, IsMention(line)), isTime);

    public RowBack BackOf(ChatLine line) => new(IsMention(line) ? Colors.Mention : Preferences.ShadesRows && line.IsShaded ? Colors.Shade : Colors.Back, line.Kind == LineKind.NewMessages);

    private static bool IsMention(ChatLine line) => line is { IsMention: true, IsChat: true };
}

/// <summary>A picture in a message that has several frames, perhaps.</summary>
/// <param name="At">Which letter of the text it stands for.</param>
/// <param name="IsRound">It is of someone, in a circle.</param>
internal readonly record struct PictureIn(nint At, CGRect Place, ReadOnlyMemory<byte> File, bool IsRound);

/// <summary>Puts a message together as one text, in the user's layout.</summary>
internal static class MessageText
{
    /// <summary>Goes to a new line without starting a new paragraph, which would lose the indent.</summary>
    private const char LineSeparator = '\u2028';

    /// <summary>What a part of the text has when there is something about it for the mouse: an address, or which picture it is.</summary>
    public static readonly NSString Link = new("AppleCatLink");

    /// <summary>What comes up when the mouse points at it.</summary>
    public static readonly NSString Tip = new("AppleCatTip");

    /// <summary>Give VoiceOver the formatting without changing any letter, line break or selection.</summary>
    public static void ForReading(NSTextStorage storage, IReadOnlyList<TextSpan> parts)
    {
        var ink = new Ink(Theme.Colors.Text, Theme.Colors.Back, Theme.Messages, ColorsEmoji: true);
        storage.BeginEditing();
        try
        {
            nint at = 0;
            foreach (var part in parts)
            {
                var attributes = ink.Attributes(Theme.Written.ForReading(part.Style));
                storage.SetAttributes(attributes.Dictionary, new NSRange(at, part.Text.Length));
                at += part.Text.Length;
            }
        }
        finally
        {
            storage.EndEditing();
        }
    }

    /// <returns>The text, where the nick of whoever wrote it is in there, and the pictures.</returns>
    public static (NSAttributedString Text, NSRange Nick, IReadOnlyList<PictureIn> Pictures) Of(ChatLine line, MessageLook look)
    {
        var p = look.Preferences;
        var ink = new Ink(look.TextOf(line), look.BackOf(line).Color, look.Fonts, p.ColorsEmoji);
        List<PictureIn> pictures = [];
        var all = new NSMutableAttributedString();
        var nick = new NSRange(0, 0);
        void Add(string text, Look its = default)
        {
            var start = all.Length;
            all.Append(ink.Write(text, its));
            if (its.Link is { } link && all.Length > start)
            {
                using var target = new NSString(link);
                all.AddAttribute(Link, target, new NSRange(start, all.Length - start));
                if (link != LineComposer.More)
                {
                    all.AddAttribute(Tip, target, new NSRange(start, all.Length - start));
                }
            }
        }

        void AddImage(NSImage image, CGRect place, ReadOnlyMemory<byte> file = default, bool isRound = false)
        {
            if (!file.IsEmpty)
            {
                pictures.Add(new(all.Length, place, file, isRound));
            }

            all.Append(NSAttributedString.FromAttachment(new NSTextAttachment { Image = image, Bounds = place }));
        }

        void AddAll(IReadOnlyList<Piece> pieces)
        {
            foreach (var piece in pieces)
            {
                var start = all.Length;
                if (piece.Icon is { } name && Pictures.OfIcon(name, piece.Look.Front ?? ink.Text) is { } icon)
                {
                    // As large as the letters, and at their height.
                    var size = NFloat.Round(ink.Fonts.Plain.PointSize);
                    AddImage(icon, new CGRect(0, NFloat.Round((ink.Fonts.Plain.CapHeight - size) / 2), size, size));
                    Add(" ");
                    continue;
                }

                Add(piece.Text, piece.Look);
                if (piece.IsNick)
                {
                    nick = new NSRange(start, all.Length - start);
                }
            }
        }

        var (time, head, body) = look.ComposerFor(line).Compose(line, look.Rules(line));
        if (line.Kind == LineKind.NewMessages)
        {
            body = [.. body.Select(b => b with { Look = b.Look with { IsBold = true } })];
        }

        var face = (head.Any(h => h.IsNick) || body.Any(b => b.IsNick)) && look.Home(line) is { } home ? home.Network.App.Avatars.Of(home.Network, line.Sender) : default;
        var picture = Pictures.ReadRound(face);
        var side = NFloat.Ceiling(ink.Fonts.Plain.Ascender - ink.Fonts.Plain.Descender);
        void AddPicture()
        {
            if (picture is not null)
            {
                // It is as high as the letters, so that no row gets higher with it.
                AddImage(picture, new CGRect(0, ink.Fonts.Plain.Descender, side, side), face, isRound: true);
                Add(" ");
            }
        }

        var dim = new Look(look.TextOf(line, isTime: true));
        void AddTime(string text)
        {
            var start = all.Length;
            Add(text, dim);
            using var whole = new NSString(line.Time.ToLocalTime().ToString("F", System.Globalization.CultureInfo.CurrentCulture));
            all.AddAttribute(Tip, whole, new NSRange(start, all.Length - start));
        }

        // It goes before all of it, or after what is said. When the nick is above that, it goes after the nick.
        var isAfter = p.ShownTime == TimePlace.After && time.Length > 0;
        var before = isAfter ? "" : time;
        using var paragraph = new NSMutableParagraphStyle { LineHeightMultiple = p.LineHeight / (NFloat)100 };
        if (p.Layout == MessageLayout.Columns && line.IsChat)
        {
            // The nick ends where its column ends, and the text goes on below itself. With pictures, there is room for those.
            var nicks = (before.Length == 0 ? 0 : ink.WidthOf(before) + 8) + (NFloat)(p.NickColumnWidth * p.TextScale * p.MessageSize / 100) + (p.ShowsAvatars ? side + 4 : 0);
            paragraph.TabStops = [new(NSTextTabType.Right, nicks), new(NSTextTabType.Left, nicks + 8)];
            paragraph.HeadIndent = nicks + 8;
            AddTime(before + "\t");
            AddPicture();
            AddAll(head);
            Add("\t");
        }
        else
        {
            if (before.Length > 0)
            {
                AddTime(before + " ");
            }

            AddPicture();
            if (head.Count > 0)
            {
                AddAll(head);
                if (isAfter)
                {
                    AddTime(" " + time);
                    isAfter = false;
                }

                Add(LineSeparator.ToString());
            }
        }

        if (p.FitsArt && line is { IsChat: true, IsDeleted: false } && TextArt.Is(line.ShownPlainText))
        {
            var beside = paragraph.HeadIndent > 0 ? paragraph.HeadIndent + (isAfter ? ink.WidthOf(" " + time) : 0)
                : (before.Length > 0 || isAfter ? ink.WidthOf(time + " ") : 0) + (picture is null || head.Count > 0 ? 0 : side + 4);
            var start = all.Length;
            AddAll(body);
            Fit(all, new NSRange(start, all.Length - start), ink.Fonts.Plain.PointSize, look.Width() - 16 - beside);
        }
        else
        {
            if (p.MessageWidth > 0)
            {
                // In a wide window, long lines are hard to follow.
                var widest = (p.MessageWidth * ink.WidthOf("0123456789") / 10) + (paragraph.HeadIndent > 0 ? paragraph.HeadIndent : before.Length > 0 && head.Count == 0 ? ink.WidthOf(before + " ") : 0);
                if (look.Width() <= 0 || widest < look.Width() - 16)
                {
                    paragraph.TailIndent = widest;
                }
            }

            AddAll(body);
        }

        if (isAfter)
        {
            AddTime(" " + time);
        }

        if (look.ComposerFor(line).TitleBelow(line) is { Count: > 0 } title)
        {
            Add(LineSeparator.ToString());
            AddAll(title);
        }

        // Beside each other as far as there is room, as words are.
        var isFirst = true;
        foreach (var (at, below) in PicturePages.Below(line).Index())
        {
            if (Pictures.ReadBelow(below, p.LinkPictureWidth, (int)(look.Width() - 24 - paragraph.HeadIndent)) is var (image, size))
            {
                Add(isFirst ? LineSeparator.ToString() : " ");
                isFirst = false;
                AddImage(image, new CGRect(0, 0, size.Width, size.Height), below.Image);
                using var which = NSNumber.FromInt32(at);
                all.AddAttribute(Link, which, new NSRange(all.Length - 1, 1));
            }
        }

        all.AddAttribute(NSStringAttributeKey.ParagraphStyle, paragraph, new NSRange(0, all.Length));
        return (all, nick, pictures);
    }

    /// <summary>Text on the usual background of messages, such as what is still being written.</summary>
    public static NSAttributedString Of(IReadOnlyList<Piece> pieces, MessageLook look)
    {
        var ink = new Ink(Theme.InMessages(look.Preferences, look.Colors, look.Colors.Back), look.Colors.Back, look.Fonts, look.Preferences.ColorsEmoji);
        var all = new NSMutableAttributedString();
        foreach (var piece in pieces)
        {
            all.Append(ink.Write(piece.Text, piece.Look));
        }

        return all;
    }

    /// <summary>Letters that are all as wide, and so small that the line fits. Below a third nobody can see what it is.</summary>
    private static void Fit(NSMutableAttributedString all, NSRange part, NFloat usual, NFloat room)
    {
        void Use(NFloat size) => all.AddAttribute(NSStringAttributeKey.Font, NSFont.MonospacedSystemFont(size, NSFontWeight.Regular)!, part);
        Use(usual);
        if (room > 0 && all.Substring(part.Location, part.Length).Size.Width is var wide && wide > room)
        {
            Use(NFloat.Max(usual / 3, NFloat.Floor(usual * room / wide)));
        }
    }

    /// <summary>One item stays one paragraph, whatever is in it.</summary>
    internal static string Plain(string text) =>
        string.Concat(text.ReplaceLineEndings(LineSeparator.ToString()).Select(c => char.IsControl(c) && c != '\t' ? '\uFFFD' : c));

    /// <summary>What a line is written with, and on.</summary>
    private readonly record struct Ink(Rgb Text, Rgb Back, (NSFont Plain, NSFont Bold) Fonts, bool ColorsEmoji)
    {
        public NSAttributedString Write(string text, Look look)
        {
            text = Plain(text);
            var its = Attributes(look);
            if (ColorsEmoji || EmojiText.Find(text) is not { Length: > 0 } emoji)
            {
                return new(text, its);
            }

            var all = new NSMutableAttributedString();
            var at = 0;
            foreach (var part in emoji)
            {
                all.Append(new NSAttributedString(text[at..part.Start], its));
                var one = text[part.Start..part.End];
                if (Pictures.OfEmoji(one, look.IsReversed ? look.Back ?? Back : look.Front ?? Text, its.Font!) is { } image)
                {
                    // It stands for a letter, so what is behind and below the letters goes on there.
                    var letter = new NSMutableAttributedString(NSAttributedString.FromAttachment(new NSTextAttachment { Image = image, Bounds = new CGRect(0, its.Font!.Descender, image.Size.Width, image.Size.Height) }));
                    letter.AddAttributes(its, new NSRange(0, letter.Length));
                    all.Append(letter);
                }
                else
                {
                    all.Append(new NSAttributedString(one, its));
                }

                at = part.End;
            }

            all.Append(new NSAttributedString(text[at..], its));
            return all;
        }

        public NFloat WidthOf(string text)
        {
            using var measured = Write(text, default);
            return measured.Size.Width;
        }

        public NSStringAttributes Attributes(Look look)
        {
            var (front, back) = look.IsReversed ? (look.Back ?? Back, look.Front ?? Text) : (look.Front ?? Text, look.Back);
            var font = look.IsBold ? Fonts.Bold : Fonts.Plain;
            font = look.IsLarge ? NSFontManager.SharedFontManager.ConvertFont(font, font.PointSize * 2) ?? font : font;
            var italic = look.IsItalic ? Theme.Italic(font) : null;
            return new()
            {
                Font = italic ?? font,
                ForegroundColor = front.ToColor(),
                BackgroundColor = back?.ToColor(),
                UnderlineStyle = look.IsUnderlined || look.Link is not null ? (int)NSUnderlineStyle.Single : null,
                StrikethroughStyle = look.IsStruck ? (int)NSUnderlineStyle.Single : null,

                // Not every font has an italic, but every one can lean.
                Obliqueness = look.IsItalic && italic is null ? 0.2f : null,
            };
        }
    }
}
