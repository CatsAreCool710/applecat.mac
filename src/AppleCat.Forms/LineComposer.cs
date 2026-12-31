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

using System.Collections.Immutable;
using AppleCat.Core;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Text;

namespace AppleCat.Forms;

/// <summary>How a piece of text looks, and where it leads.</summary>
public readonly record struct Look(
    Rgb? Front = null, Rgb? Back = null, bool IsBold = false, bool IsItalic = false, bool IsUnderlined = false, bool IsStruck = false, bool IsReversed = false, string? Link = null)
{
    /// <summary>Emoji alone, which are shown larger where that is possible.</summary>
    public bool IsLarge { get; init; }
}

/// <summary>How words that were searched for stand out.</summary>
/// <param name="Words">What is searched for now, or null.</param>
public sealed record FoundMarks(Func<FoundWords?> Words, Rgb Back, Rgb Text);

public readonly record struct Piece(string Text, Look Look = default)
{
    /// <summary>It is the nick of whoever wrote the line, which there can be more to know about.</summary>
    public bool IsNick { get; init; }

    /// <summary>The icon that stands here, which is one of <see cref="Icons"/>. There is no text then.</summary>
    public string? Icon { get; init; }
}

/// <summary>
/// What a line of a conversation is made of and how each part looks, by the settings. Where the
/// parts go is up to what shows them.
/// </summary>
/// <param name="background">What is behind the text. Colors are made readable on it.</param>
public sealed class LineComposer(Preferences preferences, bool hasColors, Rgb background)
{
    private readonly bool _isDark = ReadableColors.Contrast(background, Rgb.White) > ReadableColors.Contrast(background, Rgb.Black);

    /// <summary>What shows the line can draw icons. Otherwise signs stand for those of roles, and events have none.</summary>
    public bool HasIcons { get; init; }

    /// <summary>What marks the words that are searched for. Null where nothing is.</summary>
    public FoundMarks? Found { get; init; }

    /// <summary>Checks the other backgrounds too, since black and white can both be readable on gray.</summary>
    public RowColors? Rows { get; init; }

    private Rgb Fit(Rgb color) => Rows?.Fit(color) ?? color;

    /// <summary>Where the words after the start of a long message lead, which show all of it. No address begins like this.</summary>
    public const string More = " more";

    /// <summary>The network that a line is from, for the colors that the user gave to nicks there.</summary>
    public Func<ChatLine, ChatNetwork?>? HomeOf { get; init; }

    /// <summary>What shows the line has a mouse to click on its links.</summary>
    public bool TakesClicks { get; init; }

    /// <summary>Colors in a message still work when the terminal's background is unknown.</summary>
    public bool AllowsMessageColors { get; init; }

    /// <summary>What is before the answer of a command that has no time, if the user wants that.</summary>
    public const string Indent = "  ";

    /// <summary>The time as it is shown, or nothing.</summary>
    public string Time(ChatLine line) => preferences.ShownTime == TimePlace.None || line.ShownTime.Length == 0
        || (preferences.ShowsTimeOnce && line.HasTimeOfPrevious) ? ""
        : preferences.TimeBrackets switch
        {
            Brackets.Square => $"[{line.ShownTime}]",
            Brackets.Round => $"({line.ShownTime})",
            Brackets.Angle => $"<{line.ShownTime}>",
            _ => line.ShownTime,
        };

    /// <summary>The time, who wrote it where that is apart from the text, and the text, in the user's layout.</summary>
    public (string Time, IReadOnlyList<Piece> Head, IReadOnlyList<Piece> Text) Compose(ChatLine line, ServerRules rules)
    {
        ArgumentNullException.ThrowIfNull(line);
        var (head, text) = (new List<Piece>(), new List<Piece>());
        if (preferences.Layout == MessageLayout.Custom && !line.IsSeparator)
        {
            // It has a place for the time itself.
            AddCustom(text, line, rules);
            return ("", head, text);
        }

        var isApart = preferences.Layout is MessageLayout.Columns or MessageLayout.Grouped;
        if (!line.IsChat)
        {
            if (preferences.IndentsAnswers && line.IsAnswer && Time(line).Length == 0)
            {
                text.Add(new(Indent));
            }

            AddFrom(text, line);
            AddIcon(text, line);
            AddTold(text, line);
            return (Time(line), head, text);
        }

        var isContinued = preferences.Layout == MessageLayout.Grouped && line.IsContinued;
        if (!isContinued)
        {
            AddFrom(isApart ? head : text, line);
            AddHead(isApart ? head : text, line, isApart);
        }

        AddAnswered(text, line);
        AddMessage(text, line, rules);
        AddState(text, line);
        return (isContinued ? "" : Time(line), head, text);
    }

    /// <summary>One of the colors of chat. What looks like any other text keeps the usual color, unless the user chose one.</summary>
    public Rgb? Chat(string name)
    {
        var color = ChatColors.All.First(c => c.Name == name);
        var usual = ChatColors.All[0];
        return !hasColors || (color.Light == usual.Light && color.Dark == usual.Dark && ChatColors.OwnOf(preferences, name) is null) ? null
            : Fit(ChatColors.Of(preferences, color, _isDark, background));
    }

    public Look LookOf(ChatLine line) => line.Kind switch
    {
        LineKind.Day => new(IsBold: true),
        LineKind.NewMessages => new(Chat("mention"), IsBold: true),
        LineKind.Error => new(Chat("error"), IsBold: true),
        _ when line.IsChat => new(Chat(line.IsMention ? "mention" : line.IsOwn ? "own" : line.Kind switch { LineKind.Action => "action", LineKind.Notice => "notice", _ => "text" }),
            IsBold: preferences.HasBoldText || line.IsMention),
        _ when !preferences.ColorsEvents => new(Chat("event")),
        _ when (line.Level & Levels.Joins) != 0 => new(Chat("join")),
        _ when (line.Level & (Levels.Parts | Levels.Quits | Levels.Kicks)) != 0 => new(Chat("part")),
        _ => new(Chat("event")),
    };

    private void AddIcon(List<Piece> to, ChatLine line)
    {
        if (HasIcons && preferences.ShowsIcons && Icons.Of(line) is { } icon)
        {
            to.Add(new("", LookOf(line)) { Icon = icon });
        }
    }

    /// <summary>What the page of a link calls itself, for below the message, or nothing.</summary>
    public IReadOnlyList<Piece> TitleBelow(ChatLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line is { IsDeleted: false, Preview: { Title.Length: > 0 } page }
            ? [new(page.Site.Length > 0 && !page.Title.Contains(page.Site, StringComparison.CurrentCultureIgnoreCase) ? $"{page.Title} · {page.Site}" : page.Title, new(Chat("event")))] : [];
    }

    /// <summary>What a line says that isn't from a person. It can have colors too, as the list of them and what a script writes have.</summary>
    public void AddTold(List<Piece> to, ChatLine line)
    {
        var usual = LookOf(line);
        if (line.LaidText is not null || line.IsDeleted || line.Text == line.PlainText)
        {
            to.Add(new(line.LaidText ?? line.PlainText, usual));
            return;
        }

        AddFormatted(to, line.Text, usual);
    }

    /// <summary>Text with the codes for colors and styles in it, such as a topic, on whatever is behind it.</summary>
    public void AddFormatted(List<Piece> to, string text, Look usual) => to.AddRange(FormattedText.Parse(text).Select(s => new Piece(s.Text, Dress(usual, s.Style))));

    /// <summary>Where a line in a window of the user's is from.</summary>
    public void AddFrom(List<Piece> to, ChatLine line)
    {
        if (line.From.Length > 0)
        {
            to.Add(new(line.From + " ", new(Chat("event"))));
        }
    }

    private double Contrast => preferences.HasHighContrast ? ReadableColors.Strong : ReadableColors.Enough;

    private Piece Nick(ChatLine line)
    {
        // The shape only helps the eye. What is said about a message is without it.
        var shape = preferences.ShowsNickShapes && line.Sender.Length > 0 ? ReadableColors.ShapeOf(line.Sender) + " " : "";
        return new(shape + line.Sender, new(
            !hasColors ? null : NickColors.Of(HomeOf?.Invoke(line), line.Sender, line.IsOwn, preferences, background, Contrast) is { } nick ? Fit(nick) : Chat(line.IsOwn ? "own_nick" : "nick"),
            IsBold: true))
        { IsNick = true };
    }

    /// <summary>Who wrote it.</summary>
    /// <param name="isApart">It isn't in one line with the text.</param>
    public void AddHead(List<Piece> to, ChatLine line, bool isApart)
    {
        var dim = new Look(Chat("event"));
        var (before, after) = line.Kind == LineKind.Action ? (isApart ? "" : "* ", "") : preferences.NickMarks switch
        {
            NickMarks.Angle => ("<", ">"),
            NickMarks.Square => ("[", "]"),
            NickMarks.Colon when !isApart => ("", ":"),
            _ => ("", ""),
        };
        if (line.Kind == LineKind.Notice)
        {
            to.Add(new("Notice from ", dim));
        }

        if (isApart && line.Kind == LineKind.Action && preferences.Layout == MessageLayout.Columns)
        {
            // The nick is part of what is said here.
            to.Add(new("*"));
            return;
        }

        to.Add(new(before));
        AddRoles(to, line);
        to.Add(Nick(line));
        AddAbout(to, line);
        to.Add(new(after + (isApart ? "" : " ")));
    }

    private bool ShowsRoleIcons => HasIcons && preferences.MessageRoles == RoleStyle.Icons;

    private void AddRoles(List<Piece> to, ChatLine line)
    {
        if (HasIcons && preferences.ShowsIcons && line.IsEncrypted)
        {
            to.Add(new("", new(Chat("time"))) { Icon = "lock" });
        }

        foreach (var role in preferences.MessageRoles == RoleStyle.None ? [] : line.Roles)
        {
            if (ShowsRoleIcons)
            {
                to.Add(new("", new(preferences.ColorsRoles ? Chat(role.Color) : null)) { Icon = Icons.Of(role.Role) });
                continue;
            }

            var text = preferences.MessageRoles == RoleStyle.Words ? role.Name + " " : role.Sign;
            to.Add(new(text, new(preferences.ColorsRoles ? Chat(role.Color) : null)));
        }

        if (preferences.MessageRoles == RoleStyle.Signs && Wording.HasEmptyMode(line, preferences) && line.Roles.All(r => r.Sign.Length == 0))
        {
            to.Add(new(" "));
        }
    }

    private void AddAbout(List<Piece> to, ChatLine line)
    {
        void Say(string text) => to.Add(new($" ({text})", new(Chat("event"))));
        if (preferences.MessageRoles is RoleStyle.Signs or RoleStyle.Icons && !ShowsRoleIcons)
        {
            foreach (var role in line.Roles.Where(r => r.Sign.Length == 0))
            {
                Say(role.Name);
            }
        }

        if (line.RelayedBy.Length > 0)
        {
            Say("via " + line.RelayedBy);
        }

        if (line.OnlyFor.Length > 0 || line.IsPrivateInChannel)
        {
            Say(line.OnlyFor.Length > 0 ? $"to {line.OnlyFor} only" : "to you only");
        }

        if (line.Note.Length > 0)
        {
            Say(line.Note);
        }

        if (line.IsNotEncrypted)
        {
            Say("not encrypted");
        }
    }

    /// <summary>What it is a reply to.</summary>
    public void AddAnswered(List<Piece> to, ChatLine line)
    {
        if (line.RepliesTo is { } original)
        {
            to.Add(new($"(to {original.Sender}: {Wording.Shorten(original.ShownPlainText)}) ", new(Chat("event"))));
        }
    }

    /// <summary>Whether it was sent, and the reactions to it.</summary>
    public void AddState(List<Piece> to, ChatLine line)
    {
        // A line that is on its way is shown once, as sent. Trouble is told when it comes.
        if (line.SendState == SendState.Failed)
        {
            to.Add(new($" (not sent{(line.Trouble.Length > 0 ? ": " + line.Trouble : "")})", new(Chat("error"))));
        }
        else if (line.SendState == SendState.Unknown)
        {
            to.Add(new(" (may not have been sent)", new(Chat("error"))));
        }

        if (line.IsRead)
        {
            to.Add(new(" (read)", new(Chat("event"))));
        }

        if (!line.Reactions.IsEmpty)
        {
            to.Add(new($" ({Wording.Reactions(line.Reactions)})", new(Chat("event"))));
        }
    }

    /// <summary>What was said.</summary>
    public void AddMessage(List<Piece> to, ChatLine line, ServerRules rules)
    {
        if (preferences.Layout == MessageLayout.Columns && line.Kind == LineKind.Action)
        {
            to.Add(Nick(line));
            AddAbout(to, line);
            to.Add(new(" "));
        }

        if (line.IsDeleted)
        {
            to.Add(new("deleted message", new(IsItalic: true)));
        }
        else
        {
            AddText(to, line, rules);
            if (TakesClicks && line.IsFolded)
            {
                to.Add(new(" "));
                to.Add(new("Show more", new(Chat("link"), IsUnderlined: true, Link: More)));
            }
        }
    }

    /// <summary>The text in pieces that look the same, cut again where links begin and end.</summary>
    private void AddText(List<Piece> to, ChatLine line, ServerRules rules)
    {
        var usual = LookOf(line) with { IsLarge = preferences.EnlargesEmoji && line.HasOnlyEmoji };
        var plain = FormattedText.Strip(line.VisibleText);
        var links = Links.Find(plain, rules, preferences.LinksMail);
        var found = preferences.MarksFound && Found?.Words() is { } words ? words.In(line, plain) : [];
        var at = 0;
        var link = 0;
        foreach (var span in FormattedText.Parse(line.VisibleText))
        {
            var text = span.Text;
            while (text.Length > 0)
            {
                while (link < links.Length && links[link].Start + links[link].Length <= at)
                {
                    link++;
                }

                var isInside = link < links.Length && links[link].Start <= at;
                var next = link >= links.Length ? int.MaxValue : isInside ? links[link].Start + links[link].Length : links[link].Start;
                var length = Math.Min(text.Length, next - at);
                var look = Dress(usual, span.Style);
                if (isInside && Links.IsSafe(links[link].Target))
                {
                    look = look with { Front = look.Front ?? Chat("link"), IsUnderlined = true, Link = links[link].Target };
                }

                AddFound(to, text[..length], at, found, look);
                at += length;
                text = text[length..];
            }
        }
    }

    /// <summary>A piece of a message, cut once more where what was found begins and ends.</summary>
    /// <param name="start">Where it starts in the whole text, which is what <paramref name="found"/> counts from.</param>
    private void AddFound(List<Piece> to, string text, int start, ImmutableArray<TextPart> found, Look look)
    {
        var at = 0;
        foreach (var part in found)
        {
            var (from, end) = (Math.Clamp(part.Start - start, at, text.Length), Math.Clamp(part.End - start, at, text.Length));
            if (end <= from)
            {
                continue;
            }

            if (from > at)
            {
                to.Add(new(text[at..from], look));
            }

            // Underlined as well: the background of a selected line can be close to that of what was found.
            to.Add(new(text[from..end], look with { Front = Found!.Text, Back = Found.Back, IsUnderlined = true, IsReversed = false }));
            at = end;
        }

        if (at < text.Length)
        {
            to.Add(new(text[at..], look));
        }
    }

    /// <summary>How a text will look that someone writes, with the codes for bold and the like in it.</summary>
    public IReadOnlyList<Piece> Written(string text) =>
        [.. FormattedText.Parse(Emphasis.Apply(text, preferences)).Select(s => new Piece(s.Text, Dress(default, s.Style)))];

    /// <summary>
    /// The same for what is in the message box, or nothing while all of it looks like any other text.
    /// A command isn't seen by anyone, apart from /me.
    /// </summary>
    public IReadOnlyList<Piece> Preview(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        const string Action = "/me ";
        if (Commands.IsCommand(text, preferences))
        {
            text = Commands.Meant(text, preferences);
            if (!text.StartsWith(Action, StringComparison.OrdinalIgnoreCase))
            {
                return [];
            }

            text = text[Action.Length..];
        }

        var pieces = Written(text);
        return pieces.Any(p => p.Look != default) ? pieces : [];
    }

    /// <summary>A word in View message has the same formatting as in the list.</summary>
    public Look ForReading(TextStyle style) => Dress(default, style);

    private Look Dress(Look look, TextStyle style)
    {
        if (preferences.ShowsFormatting)
        {
            look = look with { IsBold = look.IsBold || style.Bold, IsItalic = style.Italic, IsUnderlined = style.Underline, IsStruck = style.Strikethrough };
        }

        if (!preferences.ShowsColors || (!hasColors && !AllowsMessageColors))
        {
            // Reversing needs no colors. In what is reversed already, it is the other way round.
            return look with { IsReversed = look.IsReversed ^ (style.Reversed && preferences.ShowsColors) };
        }

        var (front, back) = style.Reversed ? (style.Background, style.Foreground) : (style.Foreground, style.Background);
        if (style.Reversed && front is null && back is null)
        {
            return look with { IsReversed = true };
        }

        if (back is { } b)
        {
            var behind = ChatColors.Of(preferences, b);

            // Text in the color of its background is hidden on purpose.
            return look with
            {
                Back = behind,
                Front = front is not { } f ? ReadableColors.On(behind, _isDark ? Rgb.White : Rgb.Black, Contrast) : f == b ? behind : ReadableColors.On(behind, ChatColors.Of(preferences, f), Contrast),
            };
        }

        if (front is not { } own)
        {
            return look;
        }

        var color = ReadableColors.On(look.Back ?? background, ChatColors.Of(preferences, own), Contrast);
        return look with { Front = look.Back is null ? Fit(color) : color };
    }

    /// <summary>In the order that the user's own formats give.</summary>
    public void AddCustom(List<Piece> to, ChatLine line, ServerRules rules)
    {
        AddAnswered(to, line);
        foreach (var (name, text) in line.Pieces)
        {
            switch (name)
            {
                case "time":
                    to.Add(new(text, new(Chat("time"))));
                    break;
                case "nick":
                    to.Add(Nick(line));
                    AddAbout(to, line);
                    break;
                case "role" when ShowsRoleIcons:
                    AddRoles(to, line);
                    break;
                case "role" or "sign":
                    to.Add(new(text, new(preferences.ColorsRoles && line.Roles.Length > 0 ? Chat(line.Roles[0].Color) : null)));
                    break;
                case "channel":
                    to.Add(new(text, new(Chat("event"))));
                    break;
                case "message" when line.IsChat:
                    AddMessage(to, line, rules);
                    break;
                case "message":
                    AddIcon(to, line);
                    AddTold(to, line);
                    break;
                default:
                    to.Add(new(text));
                    break;
            }
        }

        AddState(to, line);
    }
}
