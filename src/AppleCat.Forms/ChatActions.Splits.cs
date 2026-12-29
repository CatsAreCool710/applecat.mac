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

/// <summary>Conversations beside each other, and their order in the list.</summary>
public sealed partial class ChatActions
{
    /// <summary>The menu for what is beside each other.</summary>
    private const string SplitMenu = "S_plits";

    private void MakeSplitActions()
    {
        bool IsSplit() => !_window.IsOwnWindow && _app.Splits.IsSplit;
        void Add(string id, string title, string keys, Action run, Func<bool> canRun) =>
            _all.Add(new AppAction(id, title, KeyStyle.Usual.GetValueOrDefault(id, keys), run) { CanRun = canRun, Group = SplitMenu });
        Add("split_beside", "Open _beside", "", () => OpenSplit(Shown!, isBelow: false), () => Shown is not null);
        Add("split_below", "Open belo_w", "", () => OpenSplit(Shown!, isBelow: true), () => Shown is not null);
        Add("next_split", "_Next split", "Ctrl+F6", () => _window.Go(_app.Splits.Neighbor(1), focusesBox: true), IsSplit);
        Add("previous_split", "_Previous split", "Ctrl+Shift+F6", () => _window.Go(_app.Splits.Neighbor(-1), focusesBox: true), IsSplit);
        Add("swap_splits", "_Swap splits", "", () =>
        {
            _app.Splits.Swap();
            _window.Say(_app.Splits.Describe(Shown!));
        }, IsSplit);
        _all.Add(new AppAction("split_grid", "Three or four in _two rows", KeyStyle.Usual.GetValueOrDefault("split_grid", ""), () =>
        {
            _app.Splits.Arrange(!_app.Splits.WantsGrid);
            _window.Say(!_app.Splits.WantsGrid ? "One row" : _app.Splits.IsGrid ? _app.Splits.DescribeAll() : "Three or four buffers will be in two rows");
        })
        { CanRun = () => !_window.IsOwnWindow, Group = SplitMenu, IsOn = () => _app.Splits.WantsGrid });
        Add("close_split", "_Close split", "", () => _app.Splits.Close(Shown!), IsSplit);
    }

    private static readonly string[] _ownNickIds = ["change_nick", "away", "own_profile"];

    /// <summary>What a click on the own nick beside the message box offers.</summary>
    public IReadOnlyList<MenuEntry> OwnNickMenu() =>
    [
        .. _ownNickIds.Select(id => _all.Find(a => a.Id == id)).OfType<AppAction>()
            .Select(a => new MenuEntry(TitleOf(a), a.Run, a.IsOn?.Invoke()) { Keys = KeysOf(a), CanRun = a.CanRun() }),
    ];

    private void OpenSplit(Conversation conversation, bool isBelow)
    {
        var wasOpen = _app.IsAt(conversation);
        if (_app.Splits.Open(conversation, isBelow) is { } problem)
        {
            _window.Say(problem);
        }
        else if (wasOpen)
        {
            // Another one came at its side, and nothing else would tell which.
            _window.Say(_app.Splits.DescribeAll());
        }
    }

    /// <summary>For the menu of a conversation in the list.</summary>
    private MenuEntry SplitEntries(Conversation conversation)
    {
        List<MenuEntry> all = [new("Open _beside", () => OpenSplit(conversation, isBelow: false)), new("Open belo_w", () => OpenSplit(conversation, isBelow: true))];
        if (_app.Splits.IsSplit && _app.Splits.Of(conversation) is not null)
        {
            all.Add(new("_Close split", () => _app.Splits.Close(conversation)));
        }

        return new(SplitMenu, Entries: all);
    }

    /// <summary>
    /// Past the next or previous one in the list, as dragging it does: the one that the user is at in
    /// the list or the tabs, or else the open one. The number keys go to it at its new place.
    /// </summary>
    private void Move(int by)
    {
        var moved = _window.Chosen ?? Shown!.Buffer;
        _window.Say(_app.ListOrder.Step(moved, by) ? _app.ListOrder.Describe(moved) : $"{moved.Title} is {(by < 0 ? "first" : "last")} already");
    }
}
