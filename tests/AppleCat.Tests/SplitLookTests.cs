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
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;
using AppleCat.Forms;

namespace AppleCat.Tests;

/// <summary>Conversations beside each other in the window, and the order of the list, as far as all systems do it alike.</summary>
public sealed class SplitLookTests
{
    private static (Conversation Ants, Conversation Bees, Conversation Cats) Open(TestApp app)
    {
        Conversation Channel(string name) => app.Network.Open(name, ConversationKind.Channel);
        var all = (Channel("#ants"), Channel("#bees"), Channel("#cats"));
        app.App.Current = all.Item1;
        return all;
    }

    private static AppAction Of(ChatActions actions, string id) => actions.All.First(a => a.Id == id);

    [Theory]
    [InlineData(1, false, 100, 100, 1, false, false)]
    [InlineData(2, false, 480, 100, 1, false, false)]
    [InlineData(2, false, 479, 360, 1, true, false)]
    [InlineData(2, false, 479, 359, 1, true, true)]
    [InlineData(2, true, 1000, 360, 1, true, false)]
    [InlineData(2, true, 1000, 300, 1, false, false)]
    [InlineData(2, false, 900, 700, 2, true, true)]
    [InlineData(2, false, 960, 100, 2, false, false)]
    [InlineData(3, false, 0, 0, 1, false, false)]
    public void Those_that_do_not_fit_beside_each_other_are_below(int count, bool isBelow, double width, double height, double scale, bool isBelowNow, bool isAlone) =>
        Assert.Equal((isBelowNow, isAlone, false), SplitLook.Fit(count, isBelow, width, height, scale));

    [Fact]
    public void Two_rows_need_room_for_two_each_way()
    {
        Assert.Equal((false, false, true), SplitLook.Fit(3, false, 480, 360, 1, isGrid: true));
        Assert.Equal((false, false, true), SplitLook.Fit(4, true, 480, 360, 1, isGrid: true));
        Assert.Equal((true, true, false), SplitLook.Fit(3, false, 479, 360, 1, isGrid: true));
        Assert.Equal((false, false, false), SplitLook.Fit(3, false, 960, 300, 1, isGrid: true));
        Assert.Equal((false, false, true), SplitLook.Fit(3, false, 0, 0, 1, isGrid: true));
    }

    [Fact]
    public void The_last_of_three_has_a_row_for_itself()
    {
        var b = SplitLook.Between;
        var three = SplitLook.Grid(3, 60, 50, 1000 + b, 600 + b, ([60, 60], [60, 60]));
        Assert.Equal([(0, 0, 600, 300), (600 + b, 0, 400, 300), (0, 300 + b, 1000 + b, 300), (600, 0, b, 300), (0, 300, 1000 + b, b)], three);
        var four = SplitLook.Grid(4, 50, 25, 1000 + b, 400 + b, ([60, 60], [60, 60]));
        Assert.Equal([(0, 0, 500, 100), (500 + b, 0, 500, 100), (0, 100 + b, 500, 300), (500 + b, 100 + b, 500, 300), (500, 0, b, 400 + b), (0, 100, 1000 + b, b)], four);
    }

    [Fact]
    public void Two_rows_are_sized_by_column_and_row() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (_, bees, cats) = Open(app);
        var splits = app.App.Splits;
        Assert.Null(splits.Open(bees, isBelow: false));
        Assert.Null(splits.Open(cats, isBelow: false));
        splits.Arrange(true);
        Assert.True(splits.IsGrid);
        Assert.Equal("Width of the buffers on the left, 50%", SplitLook.SizeOf(splits, 0, isGrid: true));
        Assert.Equal("Height of the first row, 50%", SplitLook.SizeOf(splits, 1, isGrid: true));
        Assert.Equal("55%", SplitLook.Step(splits, 0, 1, isGrid: true));
        Assert.Equal("45%", SplitLook.Step(splits, 1, -1, isGrid: true));
        Assert.Equal((55, 45), (SplitLook.PercentAt(splits, 0, isGrid: true), SplitLook.PercentAt(splits, 1, isGrid: true)));
    });

    [Fact]
    public void The_room_is_divided_without_a_rest()
    {
        Assert.Equal([700, 300], SplitLook.Divide([70, 30], 1000, [60, 60]));
        Assert.Equal([60, 940], SplitLook.Divide([1, 99], 1000, [60, 60]));
        Assert.Equal([600, 400], SplitLook.Divide([90, 10], 1000, [60, 400]));
        Assert.Equal(1001, SplitLook.Divide([1, 1, 1], 1001, [60, 60, 60]).Sum());
        Assert.Equal([20, 20, 20], SplitLook.Divide([80, 10, 10], 60, [60, 60, 60]));
        Assert.Equal([5], SplitLook.Divide([1], 5, [60]));
        Assert.Empty(SplitLook.Divide([], 5, []));
    }

    [Fact]
    public void The_parts_of_a_split_are_called_by_its_conversation() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (ants, bees, _) = Open(app);
        var splits = app.App.Splits;
        Assert.Equal("", SplitLook.NameOf(splits, ants));
        Assert.Equal("Message", SplitLook.Name("Message", SplitLook.NameOf(splits, ants)));
        splits.Open(bees, isBelow: false);
        Assert.Equal("Message, #ants", SplitLook.Name("Message", SplitLook.NameOf(splits, ants)));
        Assert.Equal("#bees, " + app.Network.Title, SplitLook.TitleOf(bees));
        Assert.Equal("Size of #ants, 50%", SplitLook.SizeOf(splits, 0));
        Assert.Equal("55%", SplitLook.Step(splits, 0, 1));
        Assert.Equal("Size of #ants, 55%", SplitLook.SizeOf(splits, 0));
        Assert.Equal("90%", SplitLook.Step(splits, 0, 20));
        Assert.Equal("10%", SplitLook.Step(splits, 0, -20));
    });

    [Fact]
    public void What_waits_is_told_as_the_user_comes() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (_, bees, _) = Open(app);
        Assert.Equal("", SplitLook.UnreadOf(bees));
        (bees.Unread, bees.Mentions) = (5, 2);
        Assert.Equal("2 mentions, 5 unread", SplitLook.UnreadOf(bees));
        bees.Mentions = 0;
        Assert.Equal("5 unread", SplitLook.UnreadOf(bees));
    });

    [Fact]
    public void Splits_have_actions_and_are_in_the_menu_of_a_conversation() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (ants, bees, cats) = Open(app);
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        Assert.True(((IClientActions)actions).Can(ClientAbility.Splits));
        Assert.All(["next_split", "previous_split", "swap_splits", "close_split"], id => Assert.False(Of(actions, id).CanRun()));

        IReadOnlyList<MenuEntry> Entries(Conversation c) => actions.ConversationMenu(c).Single(e => e.Title == "S_plits").Entries!;
        Assert.Equal(["Open _beside", "Open belo_w"], Entries(cats).Select(e => e.Title));
        Entries(cats)[1].Run!();
        Assert.True(app.App.Splits.IsBelow);
        Assert.Equal([ants, cats], app.App.Splits.All.Select(s => s.Shown));
        Assert.Same(cats, app.App.Current);

        // Beside the open one itself comes the one from before, and that is told.
        app.App.Splits.Close(ants);
        Of(actions, "split_beside").Run();
        Assert.Equal(["#ants beside #cats"], window.Said);
        Of(actions, "next_split").Run();
        Assert.Same(ants, app.App.Current);
        Of(actions, "swap_splits").Run();
        Assert.Equal("#ants, 2 of 2", window.Said[^1]);
        Entries(cats)[2].Run!();
        Assert.False(app.App.Splits.IsSplit);
        Assert.Same(ants, app.App.Current);
        Assert.DoesNotContain(bees, app.App.Splits.All.Select(s => s.Shown));

        var own = new TestWindow(app.App) { IsOwnWindow = true };
        app.App.Splits.Open(bees, isBelow: false);
        using var others = new ChatActions(app.App, own);
        Assert.False(Of(others, "close_split").CanRun());
    });

    [Fact]
    public void Moving_is_for_the_one_that_the_user_is_at() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var (ants, bees, cats) = Open(app);
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        IEnumerable<Conversation> Now() => app.Network.Conversations.Where(c => c.IsTalk);
        Of(actions, "move_up").Run();
        Assert.Equal("#ants is first already", window.Said[^1]);
        Of(actions, "move_down").Run();
        Assert.Equal([bees, ants, cats], Now());
        Assert.Equal(app.App.ListOrder.Describe(ants), window.Said[^1]);

        window.Chosen = cats;
        Of(actions, "move_down").Run();
        Assert.Equal("#cats is last already", window.Said[^1]);
        Of(actions, "move_up").Run();
        Assert.Equal([bees, cats, ants], Now());
        Assert.Same(ants, app.App.Current);
    });

    [Fact]
    public void The_mouse_leaves_room_to_read_in()
    {
        double Dragged(double one, double next, double wanted, double scale = 1) => SplitLook.Dragged((one, next), wanted, (60, 60), isBelow: false, scale);
        Assert.Equal(400, Dragged(500, 500, 400));
        Assert.Equal((SplitLook.LeastWidth, 1000 - SplitLook.LeastWidth), (Dragged(500, 500, 10), Dragged(500, 500, 990)));
        Assert.Equal(SplitLook.LeastWidth * 1.5, Dragged(500, 500, 10, scale: 1.5));

        // One that the keys made smaller stays so, and can grow.
        Assert.Equal((100, 130), (Dragged(100, 900, 50), Dragged(100, 900, 130)));
        Assert.Equal(100, Dragged(100, 100, 10));
    }

    [Fact]
    public void What_the_desktop_draws_is_not_offered() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        IClientActions its = actions;
        Assert.True(its.Can(ClientAbility.TitleBar) && its.Can(ClientAbility.SeeThrough) && its.Can(ClientAbility.Splits));
        window.Traits = WindowTraits.SeeThrough;
        Assert.Equal((false, true), (its.Can(ClientAbility.TitleBar), its.Can(ClientAbility.SeeThrough)));
    });
}
