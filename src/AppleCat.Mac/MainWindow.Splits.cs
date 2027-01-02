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

namespace AppleCat.Mac;

/// <summary>
/// Conversations beside each other in the main window. Which they are is in the core, and this shows
/// it. Everything in the window is about the pane that the user is in, whose parts have the short names
/// here. What happens in another one is done in its name with <see cref="In"/>.
/// </summary>
internal sealed partial class MainWindow
{
    private readonly SplitArea _area;
    private List<ChatPane> _panes;

    /// <summary>The one that the user is in.</summary>
    private ChatPane _active;
    private ChatPane? _in;

    /// <summary>What was unread in the one that the user goes to, taken before it counts as read.</summary>
    private string _unread = "";
    private bool _isClicking;

    /// <summary>What had the keyboard before the button of the mouse was pressed.</summary>
    private NSResponder? _beforePress;

    /// <summary>The conversation that the user is at in the list or the tabs.</summary>
    public Conversation? Chosen => _tabs.Focused ?? (_conversations.HasFocus ? _conversations.Selected : null);

    private ChatPane _pane => _in ?? _active;

    private NSTextView _topic => _pane.Topic;

    private NSScrollView _topicPart => _pane.TopicPart;

    private MessageList _messages => _pane.Messages;

    private NSTextField _typing => _pane.Typing;

    private NSTextField _replyText => _pane.ReplyText;

    private NSStackView _replyBar => _pane.ReplyBar;

    private WriteBox _box => _pane.Box;

    private FormatBar _formatBar => _pane.FormatBar;

    private SampleView _preview => _pane.Preview;

    private NSButton _toUnread => _pane.ToUnread;

    private NSButton _toLatest => _pane.ToLatest;

    private MessageLook _look => _pane.Look;

    private Conversation? _shown
    {
        get => _pane.Shown;
        set => _pane.Shown = value;
    }

    private ChatNetwork? _shownNetwork
    {
        get => _pane.ShownNetwork;
        set => _pane.ShownNetwork = value;
    }

    /// <summary>The one that the keyboard is in, or null.</summary>
    private ChatPane? FocusedPane => _panes.Find(p => IsIn(p.View));

    /// <summary>Does something for a pane as if the user were in it, wherever they are.</summary>
    private void In(ChatPane pane, Action action)
    {
        var before = _in;
        _in = pane;
        try
        {
            action();
        }
        finally
        {
            _in = before;
        }
    }

    private void InEach(Action action) => _panes.ForEach(p => In(p, action));

    private ChatPane? PaneOf(Conversation? conversation) => conversation is null ? null : _panes.Find(p => p.Shown?.Buffer == conversation.Buffer);

    private ChatPane NewPane() => new(_app, this, _speaker, RunAsync, Paste, pane => new FileDrop(_ => pane, Say, Offer));

    /// <summary>One more, ready for a conversation.</summary>
    private ChatPane AddPane(Split split)
    {
        var pane = NewPane();
        pane.Split = split;
        In(pane, () =>
        {
            BuildPane();
            UsePanePreferences();
        });
        return pane;
    }

    /// <summary>The user goes to a pane by going into it. A click in one comes before what it does there.</summary>
    private void WatchPanes()
    {
        _listeners.Add(_window.AddObserver("firstResponder", NSKeyValueObservingOptions.New, _ =>
        {
            _panes.ForEach(p => p.LookAt(_window.FirstResponder));
            if (FocusedPane is { } pane)
            {
                Enter(pane);
            }
        }));
        _listeners.Add(Views.OnPress(_window, press =>
        {
            _beforePress = _window.FirstResponder;
            if (PaneAt(press.LocationInWindow) is not { } pane || pane == _active || On(press.LocationInWindow) == pane.Closer)
            {
                return;
            }

            _isClicking = true;
            Enter(pane);
            _isClicking = false;

            // The click can be on something that takes no keyboard, and then the user would still type in the other one.
            Views.Later(() =>
            {
                if (FocusedPane is { } focused && focused != _active)
                {
                    FocusBox();
                }
            });
        }));
    }

    /// <summary>What is at a place in the window.</summary>
    private NSView? On(CGPoint place) => _window.ContentView is { Superview: { } frame } content ? content.HitTest(frame.ConvertPointFromView(place, null)) : null;

    private ChatPane? PaneAt(CGPoint place) => On(place) is { } on ? _panes.Find(p => on.IsDescendantOf(p.View)) : null;

    /// <summary>Files are for the conversation that they are dropped on.</summary>
    private void Offer(ChatPane pane, Conversation where, IReadOnlyList<string> files)
    {
        if (pane.Shown == where)
        {
            Enter(pane);
        }

        _ = RunAsync(_actions.OfferAsync(where, files));
    }

    private void Enter(ChatPane pane)
    {
        if (pane != _active && _in is null && pane.Shown is { } shown && _panes.Contains(pane))
        {
            _unread = SplitLook.UnreadOf(shown.Buffer);
            _app.Current = shown;
            if (_active != pane)
            {
                // It was the open one already, while the user was in another window.
                ShowSplits();
            }
        }
    }

    /// <summary>Shows the splits as the core has them now. Those that stay are left alone, with everything in them.</summary>
    private void ShowSplits()
    {
        if (_main is not null || _leaving is not null)
        {
            return;
        }

        var splits = _app.Splits;
        foreach (var window in _own.Where(w => splits.Of(w._active.Shown) is not null && !_app.HasOwnWindow(w._active.Shown!)).ToList())
        {
            // A conversation is in one place only. This one lets go before it is shown here.
            window.CloseOwn();
        }

        var (before, shown) = (_active, _active.Shown);
        var focused = FocusedPane;
        var old = _panes;
        if (_panes.TrueForAll(p => p.Split is null))
        {
            _active.Split = splits.Here;
        }

        _panes = [.. splits.All.Select(s => old.Find(p => p.Split == s) ?? AddPane(s))];
        _active = _panes[splits.At];

        // Whoever loses a conversation gives up what was being written before another one shows it.
        var changed = _panes.Where(p => p.Messages.Shown != p.Split!.Shown).ToList();
        var gone = old.Except(_panes).ToList();
        foreach (var pane in changed.Concat(gone))
        {
            pane.Box.Writing.Keep();
        }

        NamePanes();
        if (focused is not null && gone.Contains(focused) && _active.View is { Hidden: false, Superview: not null })
        {
            // Before it goes, or the keyboard would be nowhere for a moment.
            FocusBox();
        }

        _area.Show(_panes, _active);
        foreach (var pane in changed.Where(p => p != _active))
        {
            In(pane, () => ShowConversation(pane.Split!.Shown?.Talk, isQuiet: true));
        }

        // A screen reader reads the name of a pane that the user comes into, which says it all.
        var isMoving = focused is not null && focused != _active;
        var isEntered = _active != before && IsIn(_active.View);
        var isNamed = splits.IsSplit && (isMoving || isEntered);
        var isQuiet = _app.Current?.Buffer != splits.Here.Shown || isNamed;
        if (changed.Contains(_active))
        {
            ShowConversation(splits.Here.Shown?.Talk, isQuiet);
            _untold = isQuiet && !isNamed && _active == before && _active.Shown != shown ? _active.Shown : null;
        }
        else if (_active.Shown != splits.Here.Shown?.Talk)
        {
            // Another channel in the same buffer, which the core tells of.
            ShowConversation(splits.Here.Shown?.Talk, isQuiet: _active == before || isQuiet);
        }
        else if (_active != before)
        {
            ShowOpen(isQuiet || _active.Shown == shown);
        }

        NamePanes();
        if (isMoving && !_isClicking)
        {
            FocusBox();
        }

        if (isNamed && _unread.Length > 0 && _window.IsKeyWindow)
        {
            Say(_unread);
        }

        _unread = "";
        foreach (var pane in gone)
        {
            In(pane, () => ShowConversation(null, isQuiet: true));
            pane.Close();
            Views.Later(() => Views.LetGo(pane.View));
        }
    }

    /// <summary>
    /// It came into the open pane before the core said that the user is there, as when the channel they
    /// were at is taken out of a buffer. Its name is said when they are.
    /// </summary>
    private Conversation? _untold;

    /// <summary>Everything around the panes is about the open conversation.</summary>
    private void ShowOpen(bool isQuiet)
    {
        FillConversations();
        _people.Replace(0, _people.Items.Count, _shown is null ? [] : [.. _shown.People]);
        ShowPeople();
        ShowState();
        if (_shown is { } open && !isQuiet && IsActive)
        {
            _app.Announcer.Arrived(_arriving ?? MorePages.SpokenOf(open));

            // Whoever goes on to another buffer is done with the last answer, as when they type.
            _answer.Typed();
        }

        _arriving = null;
    }

    /// <summary>With others beside it, a pane and its parts are called by the conversation.</summary>
    private void NamePanes()
    {
        foreach (var pane in _panes)
        {
            var its = pane.Split?.Shown ?? pane.Shown?.Buffer;
            pane.Call(_main is null ? SplitLook.NameOf(_app.Splits, its) : "", SplitLook.TitleOf(its), pane == _active);
        }
    }

    // ---- Dragging conversations into another order. The core knows where they can go.

    private (Conversation Beside, bool IsAfter)? PlaceAt(Conversation dragged, Conversation over, bool isAfter) =>
        _app.ListOrder.PlaceAt(dragged, over, isAfter) is { } place ? (place.Beside, place.IsAfter) : null;

    private void Drop(Conversation dragged, Conversation over, bool isAfter)
    {
        if (_app.ListOrder.PlaceAt(dragged, over, isAfter) is { } place && _app.ListOrder.Move(dragged, place.To))
        {
            Say(_app.ListOrder.Describe(dragged));
        }
    }

    /// <summary>Dragging isn't a reason to be somewhere else afterwards.</summary>
    private void OnDragEnded()
    {
        if (_conversations.HasFocus && _beforePress is NSView before && before != _conversations.Table && before.Window == _window)
        {
            _window.MakeFirstResponder(before);
        }
    }
}
