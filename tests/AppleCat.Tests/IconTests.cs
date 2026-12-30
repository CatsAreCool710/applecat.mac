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
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Irc.Protocol;

namespace AppleCat.Tests;

/// <summary>Icons in the list of messages, and what is below messages with links.</summary>
public sealed class IconTests
{
    private static ChatLine Line(TestApp app, LineKind kind, Levels level, bool isEncrypted = false, string status = "") => new(app.App.Wording)
    {
        Time = DateTimeOffset.UtcNow,
        Kind = kind,
        Level = level,
        Sender = "ann",
        Text = "see https://example.org/a",
        IsEncrypted = isEncrypted,
        SenderStatus = status,
    };

    private static List<string> IconsOf(TestApp app, ChatLine line, bool hasIcons = true)
    {
        var (_, head, text) = new LineComposer(app.App.Preferences, hasColors: true, Rgb.White) { HasIcons = hasIcons }.Compose(line, ServerRules.Default);
        return [.. head.Concat(text).Where(p => p.Icon is not null).Select(p => p.Icon!)];
    }

    [Fact]
    public void Everything_has_an_icon_of_its_own()
    {
        var names = Icons.Names.ToList();
        Assert.Equal(names.Count, names.Select(Icons.PathOf).Distinct().Count());
        Assert.All(Enum.GetValues<Role>(), r => Assert.Contains(Icons.Of(r), names));
        Assert.All(Enum.GetValues<ConversationKind>(), k => Assert.Contains(Icons.Of(k), names));

        // Whatever reads these shapes knows no more than these letters.
        Assert.All(names, n => Assert.Matches("^M[MLHVCAZ0-9., ]+Z$", Icons.PathOf(n)));
        Assert.Contains("fill=\"#0A141E\"", Icons.SvgOf("join", new(10, 20, 30)), StringComparison.Ordinal);
    }

    [Fact]
    public void Events_and_encrypted_messages_have_icons_when_wanted() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (joined, secret) = (Line(app, LineKind.Info, Levels.Joins), Line(app, LineKind.Message, Levels.Public, isEncrypted: true));
        Assert.Equal(["join"], IconsOf(app, joined));
        Assert.Equal(["lock"], IconsOf(app, secret));
        Assert.Empty(IconsOf(app, Line(app, LineKind.Message, Levels.Public)));

        // A terminal can't draw them.
        Assert.Empty(IconsOf(app, joined, hasIcons: false));
        app.App.Preferences.ShowsIcons = false;
        Assert.Empty(IconsOf(app, joined));
        Assert.Empty(IconsOf(app, secret));
    });

    [Fact]
    public void Roles_are_icons_or_signs() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var line = Line(app, LineKind.Message, Levels.Public, status: "@");
        app.App.Preferences.MessageRoles = RoleStyle.Icons;
        Assert.Equal(["op"], IconsOf(app, line));
        Assert.Empty(IconsOf(app, line, hasIcons: false));
        app.App.Preferences.MessageRoles = RoleStyle.Signs;
        Assert.Empty(IconsOf(app, line));
    });

    [Fact]
    public void All_of_a_long_message_can_be_shown_with_a_click() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.FoldsMessagesAt = 100;
        var line = new ChatLine(app.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Level = Levels.Public, Sender = "ann", Text = string.Join(' ', Enumerable.Repeat("apple", 40)) };
        List<Piece> Of(bool takesClicks) => [.. new LineComposer(app.App.Preferences, hasColors: true, Rgb.White) { TakesClicks = takesClicks }.Compose(line, ServerRules.Default).Text];
        Assert.True(line.IsFolded);
        Assert.Equal(("Show more", LineComposer.More), (Of(true)[^1].Text, Of(true)[^1].Look.Link));
        Assert.DoesNotContain(Of(false), p => p.Look.Link is not null);
        line.Unfold();
        Assert.DoesNotContain(Of(true), p => p.Look.Link is not null);
    });

    [Fact]
    public void The_title_and_the_pictures_of_links_are_below_the_message() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var line = Line(app, LineKind.Message, Levels.Public);
        var composer = new LineComposer(app.App.Preferences, hasColors: true, Rgb.White);
        Assert.Empty(composer.TitleBelow(line));
        Assert.Empty(PicturePages.Below(line));
        line.Preview = new("https://example.org/a", "How to feed cats", "Cats") { Image = new byte[] { 1 } };
        line.MorePictures = [new("https://example.org/b", "") { Image = new byte[] { 2 } }, new("https://example.org/c", "")];
        Assert.Equal("How to feed cats", Assert.Single(composer.TitleBelow(line)).Text);
        Assert.Equal(["https://example.org/a", "https://example.org/b"], PicturePages.Below(line).Select(p => p.Target));
        Assert.Equal("Picture", PicturePages.Shown(line.MorePictures[0]).Title);

        // It is said once, whoever wrote it.
        Assert.Equal(2, PicturePages.SpokenOf(line).Split("How to feed cats").Length);
        var printed = Line(app, LineKind.Info, Levels.None);
        printed.Preview = new("", "", PictureText: "Queen of hearts") { Image = new byte[] { 1 } };
        Assert.EndsWith(", picture: Queen of hearts", PicturePages.SpokenOf(printed), StringComparison.Ordinal);
        LinkPreviews.Hide(line);
        Assert.Empty(PicturePages.Below(line));
        Assert.Single(composer.TitleBelow(line));
    });

    [Fact]
    public void A_second_link_can_have_a_picture_when_the_first_has_nothing() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var line = new ChatLine(app.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Info, Text = "Cats" };
        var second = new LinkPreview("https://example.org/b", "") { Image = new byte[] { 2 } };
        line.MorePictures = [second, new("https://example.org/c", "")];
        Assert.Equal(second, Assert.Single(PicturePages.Below(line)));
        Assert.True(PicturePages.Has(line));
        LinkPreviews.Hide(line);
        Assert.Empty(PicturePages.Below(line));
        Assert.False(PicturePages.Has(line));
    });

    [Theory]
    [InlineData(100, 50, 320, 0, 100, 50)]
    [InlineData(640, 320, 320, 0, 320, 160)]
    [InlineData(1000, 1000, 320, 0, 180, 180)]
    [InlineData(640, 320, 320, 160, 160, 80)]
    [InlineData(5000, 1, 320, 0, 320, 1)]
    public void Pictures_below_messages_get_smaller_and_never_larger(int width, int height, int most, int room, int shownWidth, int shownHeight) =>
        Assert.Equal((shownWidth, shownHeight), PicturePages.SizeBelow(width, height, most, room));
}
