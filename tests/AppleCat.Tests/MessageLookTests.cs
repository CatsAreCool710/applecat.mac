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

/// <summary>What messages look like: found words, large emoji, marks, buttons, and what is behind them or moves in them.</summary>
public sealed class MessageLookTests
{
    private static ChatLine Line(TestApp app, string text, LineKind kind = LineKind.Message) => new(app.App.Wording)
    {
        Time = DateTimeOffset.UtcNow,
        Kind = kind,
        Level = Levels.Public,
        Sender = "ann",
        Text = text,
    };

    private static FoundWords Words(string words) => new(SearchWords.Read(words, DateTimeOffset.UtcNow), StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Found_words_stand_out_in_messages_and_links() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        FoundWords? found = null;
        var composer = new LineComposer(app.App.Preferences, hasColors: true, Rgb.White) { Found = new(() => found, Rgb.Black, Rgb.White) };
        List<Piece> Of(string text) => [.. composer.Compose(Line(app, text), ServerRules.Default).Text];
        Assert.DoesNotContain(Of("a cat"), p => p.Look.Back == Rgb.Black);
        found = Words("cat");
        var pieces = Of("my \u0002Ca\u0002t at https://example.org/cats now");
        Assert.EndsWith("my Cat at https://example.org/cats now", string.Concat(pieces.Select(p => p.Text)), StringComparison.Ordinal);
        var marked = pieces.Where(p => p.Look.Back == Rgb.Black).ToList();
        Assert.Equal(["Ca", "t", "cat"], marked.Select(p => p.Text));
        Assert.All(marked, p => Assert.Equal((Rgb.White, true), (p.Look.Front!.Value, p.Look.IsUnderlined)));
        Assert.True(marked[0].Look.IsBold);

        // The link still opens as a whole.
        Assert.Equal("https://example.org/cats", marked[2].Look.Link);
        app.App.Preferences.MarksFound = false;
        Assert.DoesNotContain(Of("a cat"), p => p.Look.Back == Rgb.Black);
    });

    [Fact]
    public void Only_a_message_of_a_few_emoji_is_large() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        bool IsLarge(string text) => new LineComposer(app.App.Preferences, hasColors: true, Rgb.White).Compose(Line(app, text), ServerRules.Default).Text.Any(p => p.Look.IsLarge);
        Assert.True(IsLarge("😀 👍🏽"));
        Assert.False(IsLarge("😀 hi"));
        app.App.Preferences.EnlargesEmoji = false;
        Assert.False(IsLarge("😀"));
    });

    [Fact]
    public void Marks_are_where_their_lines_are() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "irc.example.org", Nick = "me", Channels = [new() { Name = "#cats" }] });
        var channel = app.Conversation("#cats");
        for (var i = 0; i < 100; i++)
        {
            channel.Lines.Add(Line(app, i is 10 or 11 or 80 ? "a cat" : "a dog"));
        }

        var (drawn, waiting) = (0, new List<Action>());
        using var bar = new MarkBar((_, a) => waiting.Add(a), () => drawn++) { IsOn = true };
        bar.Show(channel);
        Assert.Empty(bar.Drawn(0, 1000));
        channel.Found = Words("cat");
        Assert.Single(waiting);
        waiting[0]();
        var line = channel.Lines[80];
        Assert.Equal([(ScrollMarkKind.Found, 105), (ScrollMarkKind.Found, 115), (ScrollMarkKind.Found, 805)], bar.Drawn(0, 1000));

        // Those that would be on each other are one, and many near the mouse aren't all told.
        Assert.Equal(2, bar.Drawn(0, 20).Count());
        Assert.Same(line, bar.ToGoTo(809, 0, 1000));
        Assert.Null(bar.ToGoTo(700, 0, 1000));
        Assert.StartsWith("Found, ann: a cat", MarkBar.TipOf(bar.At(805, 0, 1000)), StringComparison.Ordinal);
        Assert.Null(MarkBar.TipOf([]));
        Assert.EndsWith("\nand 2 more", MarkBar.TipOf([.. Enumerable.Repeat(bar.At(805, 0, 1000)[0], 7)]), StringComparison.Ordinal);

        // A line that is gone can't be gone to.
        channel.Lines.Remove(line);
        Assert.Null(bar.ToGoTo(805, 0, 1000));
        bar.IsOn = false;
        Assert.Empty(bar.Drawn(0, 1000));
        var before = waiting.Count;
        channel.Found = null;
        Assert.Equal(before, waiting.Count);
    });

    [Fact]
    public void Marks_can_be_seen_on_any_background()
    {
        foreach (var isStrong in new[] { false, true })
        {
            foreach (var back in new[] { "#FFFFFF", "#000000", "#777777", "#0000FF" })
            {
                var p = new Preferences { Colors = new() { ["background"] = back }, HasHighContrast = isStrong };
                var colors = WindowColors.Of(p, false);
                Assert.All(Enum.GetValues<ScrollMarkKind>(), k => Assert.True(ReadableColors.Contrast(colors.Back, MarkBar.ColorOf(k, p, colors)) >= (isStrong && back is "#FFFFFF" or "#000000" ? 7 : 3)));
            }
        }
    }

    [Fact]
    public void Buttons_go_where_there_are_no_words()
    {
        IReadOnlyList<MessageButton> all = [MessageButton.Reply, MessageButton.React, MessageButton.Copy, MessageButton.More];
        var row = new RowPart(0, 100, 500, 30);

        // At the right, and at the left when the words are there.
        Assert.Equal((all, 26, 390, 100), ButtonPlaces.Find(all, row, [new(0, 105, 200, 20)])!.Value);
        Assert.Equal((all, 26, 6, 100), ButtonPlaces.Find(all, row, [new(300, 105, 200, 20)])!.Value);

        // Beside the last line of a longer message, and smaller when that line is low.
        var tall = new RowPart(0, 100, 500, 60);
        var (some, size, x, y) = ButtonPlaces.Find(all, tall, [new(0, 100, 500, 20), new(0, 120, 500, 20), new(0, 140, 100, 20)])!.Value;
        Assert.Equal((4, 19, 500 - 6 - (4 * 19), 140), (some.Count, size, x, y));

        // Only the one for everything where there is little room, and none in the middle of words.
        Assert.Equal([MessageButton.More], ButtonPlaces.Find(all, row, [new(0, 100, 430, 30)])!.Value.Buttons);
        Assert.Null(ButtonPlaces.Find(all, row, [new(0, 100, 500, 30)]));
        Assert.Null(ButtonPlaces.Find([], row, []));
        Assert.All(all, b => Assert.Contains(ButtonPlaces.IconOf(b), Icons.Names));
    }

    private static string Written(byte[] bytes)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void A_background_is_read_once_and_only_where_it_may_be() => OneThread.Run(async () =>
    {
        var (good, bad) = (Written([1]), Written([2]));
        try
        {
            var reads = 0;
            var backdrops = new Backdrops<byte[]>(
                f =>
                {
                    Interlocked.Increment(ref reads);
                    return f[0] == 1 ? ([200, 100, 50, 255], 1, 1) : null;
                }, (pixels, _, _) => pixels);
            var (now, told) = ((byte[]?)null, new List<string>());
            var place = new Backdrops<byte[]>.Place(backdrops, p => now = p, told.Add);
            async Task Until(Func<bool> isDone)
            {
                for (var i = 0; i < 200 && !isDone(); i++)
                {
                    await Task.Delay(10);
                }

                Assert.True(isDone());
            }

            var p = new Preferences { BackgroundStrength = 10 };
            var colors = WindowColors.Of(p, false);
            place.Show(good, p, colors);
            await Until(() => now is not null);

            // Near the background, however strong the picture is.
            Assert.True(ReadableColors.Contrast(colors.Back, new(now![2], now[1], now[0])) < 1.4);
            place.Show("", p, colors);
            Assert.Null(now);
            place.Show(good, p, colors);
            Assert.NotNull(now);
            place.Show(good, new() { HasHighContrast = true }, colors);
            Assert.Null(now);
            Assert.Equal(1, reads);

            place.Show(bad, p, colors);
            await Until(() => told.Count > 0);
            Assert.Null(now);
            Assert.Equal($"The background picture can't be shown: {Path.GetFileName(bad)}", Assert.Single(told));
            place.Show("", p, colors);
            place.Show(bad, p, colors);
            await Task.Delay(50);
            Assert.Single(told);

            Assert.Null(backdrops.WhyNot(good));
            Assert.Null(backdrops.WhyNot(""));
            Assert.Equal("That file can't be read as a picture", backdrops.WhyNot(bad));
            Assert.StartsWith("There is no file", backdrops.WhyNot(good + "x"), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(good);
            File.Delete(bad);
        }
    });

    /// <summary>Refuses pictures as a system does that can't read them.</summary>
    private sealed class Refusing : Answers, IDialogs
    {
        string? IDialogs.WhyNotPicture(string file) => file.Contains("bad", StringComparison.Ordinal) ? "That file can't be read as a picture" : null;
    }

    [Theory]
    [InlineData("set")]
    [InlineData("chanset")]
    public void Commands_check_the_background_with_the_same_reader_as_settings(string command) => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var here = t.App.Current = t.Network.Open("#cats", ConversationKind.Channel);
        var path = Path.Combine(Directory.CreateDirectory(t.App.DataFolder).FullName, "bad.png");
        await File.WriteAllTextAsync(path, "tea", TestContext.Current.CancellationToken);
        IDialogs reader = new Refusing();
        using var actions = new ChatActions(t.App, new TestWindow(t.App) { ReadPicture = reader.WhyNotPicture });
        t.App.Client = actions;
        Assert.False(await Commands.TypedAsync(t.App, here, $"/{command} background_picture {path}"));
        Assert.Equal(reader.WhyNotPicture(path), here.Lines[^1].Text);
        Assert.Empty(t.App.Preferences.BackgroundPicture);
        Assert.False(here.HasOwnBackground);
    });

    [Fact]
    public void A_file_that_is_no_picture_is_refused_for_all_and_for_one() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "irc.example.org", Nick = "me", Channels = [new() { Name = "#cats" }] });
        var pages = SettingsPages.Make(new(app.App, []), new Refusing());
        static IEnumerable<Field> FieldsOf(Pages all) => all.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields);
        var file = FieldsOf(pages).OfType<TextField>().First(f => f.Name.StartsWith("Background picture", StringComparison.Ordinal));
        file.Value = "/bad.png";
        Assert.Equal(((Field)file, "That file can't be read as a picture"), (pages.Check()!.Field, pages.Check()!.Text));
        file.Value = "/good.png";
        Assert.Null(pages.Check());
        pages.Accept();
        Assert.Equal("/good.png", app.App.Preferences.BackgroundPicture);

        var channel = app.Conversation("#cats");
        async Task Edit(int kind, string picture, string? problem)
        {
            var answers = new Refusing();
            answers.Next.Enqueue(asked =>
            {
                var choice = FieldsOf(asked).OfType<ChoiceField>().First(f => f.Name == "Background picture");
                var its = FieldsOf(asked).OfType<TextField>().First(f => f.Name == "Picture file");
                choice.Value = kind;
                Assert.Equal(kind == 2, its.IsShown);
                its.Value = picture;
                Assert.Equal(problem, asked.Check()?.Text);
                return problem is null;
            });
            await ConversationPages.ShowAsync(answers, channel);
        }

        await Edit(2, "", "Choose a picture, or none");
        await Edit(2, "/bad.png", "That file can't be read as a picture");
        Assert.False(channel.HasOwnBackground);
        await Edit(2, "/its.png", null);
        Assert.Equal("/its.png", channel.BackgroundPicture);
        await Edit(2, "/its.png", null);
        await Edit(1, "/its.png", null);
        Assert.Equal((true, ""), (channel.HasOwnBackground, channel.BackgroundPicture));
        await Edit(0, "", null);
        Assert.Equal((false, "/good.png"), (channel.HasOwnBackground, channel.BackgroundPicture));
    });

    /// <summary>A GIF without what is in its frames. The first is whole, and the second one point.</summary>
    private static byte[] Gif() =>
        [.. "GIF89a"u8, 2, 0, 2, 0, 0x80, 0, 0, 0, 0, 0, 255, 255, 255,
            0x21, 0xF9, 4, 4, 100, 0, 0, 0, 0x2C, 0, 0, 0, 0, 2, 0, 2, 0, 0, 2, 2, 0x4C, 1, 0,
            0x21, 0xF9, 4, 4, 100, 0, 0, 0, 0x2C, 1, 0, 1, 0, 1, 0, 1, 0, 0, 2, 2, 0x4C, 1, 0, 0x3B];

    /// <summary>What the time does is up to the test.</summary>
    private sealed class Clock
    {
        private readonly Queue<(TimeSpan Time, Action Run)> _next = [];

        public bool IsWaiting => _next.Count > 0;

        public void Later(TimeSpan time, Action run) => _next.Enqueue((time, run));

        /// <summary>Everything that was waiting happens.</summary>
        public void Go()
        {
            for (var i = _next.Count; i > 0; i--)
            {
                _next.Dequeue().Run();
            }
        }
    }

    /// <summary>The one point is as large as it is, or in its place in the whole, as systems differ.</summary>
    private static MovingPictures<byte[]> Moving(Clock clock, bool isWhole = false, Func<bool>? isStill = null, bool isBroken = false) => new(
        file =>
        {
            var isFirst = file[27 + 5] == 2;
            byte[] all = isFirst ? [.. Enumerable.Repeat((byte)255, 16)] : isWhole ? [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 9, 9, 9, 255] : [9, 9, 9, 255];
            return isBroken ? null : (all, isFirst || isWhole ? 2 : 1, isFirst || isWhole ? 2 : 1);
        }, (pixels, _, _) => pixels, clock.Later, isStill ?? (() => false));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pictures_move_for_a_while_and_are_still_again(bool isWhole)
    {
        var clock = new Clock();
        var moving = Moving(clock, isWhole);
        var (file, shown) = (Gif(), new List<byte[]?>());
        Assert.Null(moving.Let(file, shown.Add));
        moving.Choice = Motion.Always;
        Assert.Null(moving.Let(new byte[] { 1, 2, 3 }, shown.Add));
        var one = moving.Let(file, shown.Add)!;
        Assert.False(one.IsMoving);
        one.IsSeen = true;
        Assert.True(one.IsMoving);
        clock.Go();
        Assert.Equal(2, shown.Count);
        Assert.Equal((255, 9), (shown[1]![0], shown[1]![12]));
        for (var i = 0; i < 4; i++)
        {
            clock.Go();
        }

        // Five seconds, and then only when asked for.
        Assert.False(one.IsMoving);
        Assert.Null(shown[^1]);
        Assert.False(clock.IsWaiting);
        one.IsPointedAt = true;
        Assert.True(one.IsMoving);
        one.IsPointedAt = false;
        Assert.False(one.IsMoving);
        one.IsSelected = true;
        Assert.True(one.IsMoving);
        one.IsSeen = false;
        Assert.False(one.IsMoving);
        clock.Go();
        Assert.False(clock.IsWaiting);
    }

    [Fact]
    public void Nothing_moves_that_should_not()
    {
        var (clock, isStill) = (new Clock(), true);
        var moving = Moving(clock, isStill: () => isStill);
        moving.Choice = Motion.Always;
        Assert.Null(moving.Let(Gif(), _ => { }));
        isStill = false;
        var one = moving.Let(Gif(), _ => { })!;
        (one.IsSeen, isStill) = (true, true);

        // The system can be set to that while it moves.
        clock.Go();
        Assert.False(one.IsMoving);
        isStill = false;
        moving.Choice = Motion.Hover;
        var pointed = moving.Let(Gif(), _ => { })!;
        pointed.IsSeen = true;
        Assert.False(pointed.IsMoving);
        pointed.IsPointedAt = true;
        Assert.True(pointed.IsMoving);

        // Where there is a switch, the time doesn't stop it.
        var switched = moving.Let(Gif(), _ => { }, hasSwitch: true)!;
        (switched.IsSeen, switched.IsSwitchedOn) = (true, true);
        for (var i = 0; i < 20; i++)
        {
            clock.Go();
        }

        Assert.True(switched.IsMoving);
        switched.IsSwitchedOn = false;
        Assert.False(switched.IsMoving);

        var broken = Moving(new(), isBroken: true);
        broken.Choice = Motion.Always;
        var its = broken.Let(Gif(), _ => { })!;
        its.IsSeen = true;
        Assert.False(its.IsMoving);
    }

    [Fact]
    public void A_picture_that_moves_has_a_switch_in_its_window()
    {
        var (dialogs, picture) = (new Moves(), new ShownPicture("Cat", "", Gif(), null));
        static IEnumerable<Field> FieldsOf(Pages all) => all.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields);
        Assert.DoesNotContain(FieldsOf(PicturePages.Of(dialogs, picture, _ => { })), f => f.Name == "Play");
        Assert.DoesNotContain(FieldsOf(PicturePages.Of(new Answers(), picture, _ => { }, Motion.Always)), f => f.Name == "Play");
        foreach (var motion in new[] { Motion.Hover, Motion.Always })
        {
            var fields = FieldsOf(PicturePages.Of(dialogs, picture, _ => { }, motion)).ToList();
            var (play, shown) = (fields.OfType<CheckField>().First(f => f.Name == "Play"), fields.OfType<PictureField>().Single());
            Assert.Equal((true, motion == Motion.Always, motion == Motion.Always), (shown.CanMove, shown.Plays, play.Value));
            play.Value = !play.Value;
            Assert.Equal(play.Value, shown.Plays);
        }
    }

    private sealed class Moves : Answers, IDialogs
    {
        bool IDialogs.ReducesMotion => false;
    }
}
