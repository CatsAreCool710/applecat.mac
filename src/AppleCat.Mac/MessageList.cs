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

using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>
/// The messages of a conversation. It follows new ones as long as its end is in sight, and stays
/// where it is for whoever reads further up.
/// </summary>
internal sealed class MessageList
{
    /// <summary>Those that were left while reading further up, and whether new messages were still followed there.</summary>
    private readonly ConditionalWeakTable<Conversation, StrongBox<bool>> _above = [];
    private readonly NSObject[] _observers;
    private readonly RowsView<ChatLine> _rows;

    /// <summary>AppKit keeps a weak reference to the search for each rotor.</summary>
    private readonly Rotor[] _rotors;
    private Conversation? _conversation;
    private bool _isFollowing = true;
    private bool _isReading;

    /// <summary>Coming into the list goes to the newest message: nobody was reading an older one, and the user didn't choose otherwise.</summary>
    private bool StartsAtNewest => Rows.Index < 0 || (!_isReading && _conversation?.Network.App.Preferences.ListStartsAtNewest != false);

    /// <summary>Something went to a line, or to another conversation, since <see cref="Answering"/>.</summary>
    private bool _hasMoved;
    private bool _isScrollWaiting;

    /// <summary>The rows don't have all lines yet.</summary>
    private bool _isBehind;
    private bool _isCheckWaiting;
    private ChatLine? _visited;
    private NFloat _height;
    private NFloat _room;
    private bool _isScrolling;

    public MessageList(Func<MessageLook> look)
    {
        _rows = new RowsView<ChatLine>("Messages", (cell, line) =>
        {
            var (text, nick, pictures) = MessageText.Of(line, look());
            cell.Show(text, PicturePages.SpokenOf(line), nick, pictures);
        }, line => look().BackOf(line), takesSeveral: true);
        Rows.SelectionChanged += OnSelected;
        _rotors = [new(this, Core.StepTo.Mention), new(this, Core.StepTo.Link), new(this, null)];
        Rows.Table.AccessibilityCustomRotors = [new("Mentions", _rotors[0]), new("Links", _rotors[1]), new("Unread", _rotors[2])];
        Rows.Chosen += line => Chosen?.Invoke(line);
        Rows.Table.Pointed = point => Rows.At(point) is var (line, cell, _) && look().Home(line) is { } home && cell?.NickPlace is { } its
            && Rows.Table.ConvertRectFromView(its, cell) is var place && place.Contains(point) ? new(home, line.Sender, place) : null;
        Rows.Table.Spotted = point =>
        {
            if (Rows.At(point) is not var (line, cell, _) || cell is null)
            {
                HoverCard.Leave(Rows.Table, typeof(LinkAt));
                return default;
            }

            var (link, tip) = cell.SpotAt(cell.ConvertPointFromView(point, Rows.Table));
            if (LinkCards.Point(Rows.Table, link is NSString to && to.ToString() is var its && its != LineComposer.More && look().Home(line) is { } home ? new(home, line, its) : null, point))
            {
                // The card has it too.
                tip = null;
            }

            return (link switch
            {
                NSString target => () => LinkOpened?.Invoke(target.ToString(), line),
                NSNumber which when PicturePages.Below(line).ElementAtOrDefault(which.Int32Value) is { } picture => () => PictureOpened?.Invoke(picture),
                _ => null,
            }, tip);
        };
        Rows.Table.Focused = isIn =>
        {
            var startsAtNewest = isIn && StartsAtNewest;
            _isReading = isIn || (_isReading && Rows.Index != Rows.Items.Count - 1);
            if (startsAtNewest)
            {
                // Tab only goes to the table. Commands, and going on from there, need a row. A click goes to its own.
                Rows.Select(Rows.Items.Count - 1, scrolls: false);
            }

            if (!isIn && _isFollowing)
            {
                // What came while the keyboard was here can be further down.
                ScrollToEnd();
            }
        };
        var view = Rows.Scroll.ContentView;
        view.PostsBoundsChangedNotifications = true;
        Rows.Table.PostsFrameChangedNotifications = true;
        _observers =
        [
            NSView.Notifications.ObserveBoundsChanged(view, (_, _) =>
            {
                // Rows being added isn't the user moving, and neither is the list getting more or less room.
                var (height, room) = (Rows.Table.Frame.Height, view.Bounds.Height);
                var isSame = NFloat.Abs(height - _height) < 1 && NFloat.Abs(room - _room) < 1;
                (_height, _room) = (height, room);
                if (isSame && !_isScrolling)
                {
                    _isFollowing = ScrollRules.IsAtEnd(Rows.RowsIn(height - view.Bounds.GetMaxY()));
                }
                else if (_isFollowing && !_isScrolling)
                {
                    ScrollToEnd();
                }

                CheckSoon();
            }),
            NSView.Notifications.ObserveFrameChanged(Rows.Table, (_, _) =>
            {
                _height = Rows.Table.Frame.Height;
                if (_isFollowing)
                {
                    ScrollToEnd();
                }
            }),
            NSScrollView.Notifications.ObserveDidLiveScroll(Rows.Scroll, (_, _) =>
            {
                if (view.Bounds.Y <= 0 && !HasFocus)
                {
                    OlderWanted?.Invoke(false);
                }
            }),
        ];
    }

    /// <summary>
    /// The rows. Older lines come one by one, hundreds in a row, and each would have the list work out
    /// everything again. So they are put in together, before anyone looks at the rows.
    /// </summary>
    public RowsView<ChatLine> Rows
    {
        get
        {
            CatchUp();
            return _rows;
        }
    }

    private void CatchUp()
    {
        if (_isBehind)
        {
            _isBehind = false;
            _rows.Fill([.. _conversation?.Lines ?? []]);
        }
    }

    public bool HasFocus => Rows.HasFocus;

    /// <summary>The line that commands are about, or null when the user isn't at any.</summary>
    public ChatLine? Selected => _isReading ? Rows.Selected : null;

    /// <summary>What is selected when it is more than one message, without what only divides them.</summary>
    public IReadOnlyList<ChatLine> Several => _isReading && Rows.AllSelected.Where(l => !l.IsSeparator).ToList() is { Count: > 1 } several ? several : [];

    /// <summary>The user is at the first line, and wants to go on from there.</summary>
    public bool IsAtTop => Rows.Index == 0;

    /// <summary>The user is at the newest message.</summary>
    public bool IsAtNewest => Rows.Items.Count > 0 && Rows.Index == Rows.Items.Count - 1;

    public event Action<ChatLine>? Chosen;

    /// <summary>A link was clicked, in a message.</summary>
    public event Action<string, ChatLine>? LinkOpened;

    /// <summary>A picture below a message was clicked, to see it larger.</summary>
    public event Action<LinkPreview>? PictureOpened;

    /// <summary>Older messages are wanted. True when that was by keyboard, and so has to be said.</summary>
    public event Action<bool>? OlderWanted;

    /// <summary><see cref="IsFarBack"/> or <see cref="IsUnreadAway"/> changed.</summary>
    public event Action? PlaceChanged;

    /// <summary>So far up that a whole screen or more is below, and as many messages as the user wants.</summary>
    public bool IsFarBack { get; private set; }

    /// <summary>The first unread line is out of sight, and the user hasn't been there yet.</summary>
    public bool IsUnreadAway { get; private set; }

    /// <summary>What the button to that line says.</summary>
    public string UnreadText { get; private set; } = ScreenRows.ToUnread(null);

    /// <summary>Looks at what is in sight.</summary>
    public void CheckPlace()
    {
        var (isFar, isAway) = (false, false);
        var seen = Rows.Table.RowsInRect(Rows.Table.VisibleRect());
        if (_conversation is { } here && seen.Length > 0)
        {
            var end = (int)(seen.Location + seen.Length);
            var (below, visible) = Rows.Seen;
            isFar = visible > 0 && ScrollRules.ShowsLatest(here.Network.App.Preferences, below, visible);
            if (here.Network.App.Preferences.JumpsToUnread && here.FirstUnread is { } first && first != _visited && here.Lines.IndexOf(first) is >= 0 and var at)
            {
                var isInView = at >= (int)seen.Location && at < end;

                // Behind other windows, nobody sees it.
                if (Selected == first || (isInView && here.Network.App.IsReading(here)))
                {
                    _visited = first;
                }
                else
                {
                    isAway = !isInView;
                }
            }
        }

        var text = isAway ? ScreenRows.ToUnread(_conversation?.FirstUnread) : UnreadText;
        if ((isFar, isAway, text) != (IsFarBack, IsUnreadAway, UnreadText))
        {
            (IsFarBack, IsUnreadAway, UnreadText) = (isFar, isAway, text);
            PlaceChanged?.Invoke();
        }
    }

    private void CheckSoon()
    {
        if (!_isCheckWaiting)
        {
            _isCheckWaiting = true;
            Views.Later(() =>
            {
                _isCheckWaiting = false;
                CheckPlace();
            });
        }
    }

    public void AskForOlder() => OlderWanted?.Invoke(true);

    /// <summary>
    /// To be called before older messages come in above. What it gives is to be done when they are
    /// there. The list keeps a message where it is, but a date stays at the top while older ones of
    /// its day come in under it. So whoever is at the date goes on at the message that was below it.
    /// </summary>
    public Action Staying()
    {
        var (here, at) = (_conversation, Selected);
        var first = Rows.Table.RowsInRect(Rows.Table.VisibleRect());
        var seen = first.Length > 0 && first.Location < Rows.Items.Count ? Rows.Items[(int)first.Location] : null;
        var (line, top) = (here?.StayingAt(at), here?.StayingAt(seen));
        NFloat? place = top is null || top == seen ? null : Rows.TopOf(top);
        var from = place is null && line == at ? -1 : (here?.Lines.Count ?? 0);
        return () =>
        {
            // Whoever moved on in the meantime stays where they are now.
            if (from < 0 || here is null || here != _conversation || at != Selected || here.Lines.Count <= from)
            {
                return;
            }

            if (line is not null && line != at)
            {
                Rows.Select(line);
            }

            if (place is { } height && !_isFollowing)
            {
                Rows.KeepAt(top!, height);
            }
        };
    }

    public bool IsReadingAbove(Conversation conversation) => conversation == _conversation && (!_isFollowing || (HasFocus && Rows.Index < Rows.Items.Count - 1));

    /// <summary>What it shows now.</summary>
    public Conversation? Shown => _conversation;

    public void Show(Conversation? conversation)
    {
        _hasMoved |= conversation != _conversation;
        if (_conversation is { } old)
        {
            old.Lines.CollectionChanged -= OnLinesChanged;
            _above.Remove(old);
            if (Selected is not null && Rows.Index < Rows.Items.Count - 1)
            {
                _above.Add(old, new(_isFollowing));
            }
        }

        _conversation = conversation;
        _isReading = false;
        Rows.Replace(0, Rows.Items.Count, conversation is null ? [] : [.. conversation.Lines]);
        if (conversation is null)
        {
            return;
        }

        ShowName();
        conversation.Lines.CollectionChanged += OnLinesChanged;
        var place = conversation.Place is { } line ? Rows.Items.ToList().IndexOf(line) : -1;
        Rows.Select(place, scrolls: false);
        if (_above.Remove(conversation, out var saved) && place >= 0)
        {
            // Whoever only read a few lines back goes on following the newest, with that line still selected.
            _isReading = true;
            Rows.ScrollTo(place);
            _isFollowing = saved.Value;
            if (_isFollowing)
            {
                ScrollToEnd();
            }
        }
        else if (conversation.Network.App.Preferences.OpensAtUnread && conversation.FirstUnread is { } unread && conversation.Lines.Contains(unread))
        {
            GoTo(unread);
        }
        else
        {
            GoToEnd();
        }
    }

    /// <summary>What the conversation is called while there are others beside it. Otherwise its title is enough.</summary>
    public string Called
    {
        get;
        set
        {
            field = value;
            ShowName();
        }
    } = "";

    public void ShowName() => Rows.Table.Name($"{(Called.Length > 0 ? Called : _conversation?.Title)} messages");

    public void GoToEnd()
    {
        _isFollowing = true;
        _isReading = HasFocus;
        if (HasFocus && Rows.Index < 0)
        {
            // The keyboard was in the list of the conversation before.
            Rows.Select(Rows.Items.Count - 1, scrolls: false);
        }

        ScrollToEnd();
    }

    /// <summary>Something is about to be sent. A command can move the view by itself.</summary>
    public void Answering() => _hasMoved = false;

    /// <summary>The user wrote something here, so there is no going back to what was missed. The button for it goes away.</summary>
    public void Answered()
    {
        // What a command went to stays in view.
        if (_hasMoved)
        {
            return;
        }

        _visited = _conversation?.FirstUnread;
        GoToEnd();
        CheckSoon();
    }

    /// <summary>
    /// Goes to a line that is a step away. New messages go on being followed for as long as it is on
    /// the last screen and the keyboard isn't at it.
    /// </summary>
    private ChatLine StepTo(int at)
    {
        var line = Rows.Items[at];
        GoTo(line);
        _isFollowing = ScrollRules.StillFollows(Rows.Items.Count - 1 - at, Rows.Seen.Visible);
        return line;
    }

    public void GoTo(ChatLine line, bool focuses = false)
    {
        _hasMoved = true;
        _isFollowing = false;
        _isReading = true;
        Rows.Select(line);
        if (focuses)
        {
            Rows.Focus();
        }
    }

    /// <summary>Goes so many lines on, and gives the line that is now selected. From nowhere, one step is to the newest.</summary>
    public ChatLine? Move(int by)
    {
        var count = Rows.Items.Count;
        if (count == 0)
        {
            return null;
        }

        var isNowhere = !_isReading || Rows.Index < 0;
        var at = isNowhere && Math.Abs(by) == 1 ? count - 1 : Math.Clamp((isNowhere ? count - 1 : Rows.Index) + by, 0, count - 1);
        return StepTo(at);
    }

    /// <summary>Goes to the nearest message of a kind, from where the user is reading. Without one, it is what to say.</summary>
    public (ChatLine? Line, string Problem) MoveTo(Conversation where, StepTo to, bool isBack)
    {
        var (at, problem) = Stepping.Find(where, Rows.Items, _isReading && Rows.Index >= 0 ? Rows.Index : Rows.Items.Count, isBack, to);
        return at < 0 ? (null, problem) : (StepTo(at), "");
    }

    /// <summary>Search the same rows as the keys, including those beyond the visible part of the table.</summary>
    private sealed class Rotor(MessageList list, StepTo? kind) : NSAccessibilityCustomRotorItemSearchDelegate
    {
        public override NSAccessibilityCustomRotorItemResult? GetResult(NSAccessibilityCustomRotor rotor, NSAccessibilityCustomRotorSearchParameters searchParameters)
        {
            if (list.Shown is not { } here || list.Rows.Table.Window is not { } window)
            {
                return null;
            }

            var rows = list.Rows;
            var back = searchParameters.SearchDirection == NSAccessibilityCustomRotorSearchDirection.Previous;
            var from = list.Selected is null ? rows.Items.Count : rows.Index;
            if (searchParameters.CurrentItem?.TargetElement is Match current && rows.IndexOf(current.Line) is >= 0 and var index)
            {
                from = index;
                if (kind is null && current.Line == here.Buffer.FirstUnread)
                {
                    return null;
                }
            }

            var at = RotorSearch.Find(here, rows.Items, from, back, kind);
            if (at < 0)
            {
                return null;
            }

            rows.ScrollTo(at);
            var line = rows.Items[at];
            var cell = rows.Table.GetView(0, at, true);
            var frame = rows.Table.ConvertRectToView(rows.Table.RectForRow(at), null);
            return new NSAccessibilityCustomRotorItemResult(new Match(list, line)
            {
                AccessibilityElement = true,
                AccessibilityRole = NSAccessibilityRoles.StaticTextRole,
                AccessibilityParent = rows.Table,
                AccessibilityLabel = cell?.AccessibilityValue?.ToString() ?? line.ToString(),
                AccessibilityFrame = window.ConvertRectToScreen(frame),
            });
        }
    }

    /// <summary>A row view is reused as the table scrolls. Keep the message itself as the target.</summary>
    private sealed class Match(MessageList list, ChatLine line) : NSAccessibilityElement
    {
        public ChatLine Line => line;

        public override bool AccessibilityPerformPress()
        {
            if (list.Rows.Table.Window is null || !list.Rows.Items.Contains(line))
            {
                return false;
            }

            list.GoTo(line, focuses: true);
            return true;
        }
    }

    /// <summary>Scrolls a page or half of one, and leaves the selection and the keyboard where they are.</summary>
    public void Page(int step, bool isHalf)
    {
        var view = Rows.Scroll.ContentView;
        var most = NFloat.Max(0, Rows.Table.Frame.Height - view.Bounds.Height);
        var before = view.Bounds.Y;
        if (step < 0 && before <= 0)
        {
            OlderWanted?.Invoke(true);
            return;
        }

        var wanted = before + (step * view.Bounds.Height * (isHalf ? 0.5f : 1));
        if (step > 0 && wanted >= most - (2 * Theme.RowHeight))
        {
            // The button to the latest message takes a little room, so a page back and one on aren't quite the same.
            _isFollowing = true;
            ToLast();
            return;
        }

        view.ScrollToPoint(new CGPoint(view.Bounds.X, NFloat.Max(0, wanted)));
        Rows.Scroll.ReflectScrolledClipView(view);
    }

    /// <summary>Goes as many lines on as are in sight, or half of them. The table itself only scrolls, which nobody hears.</summary>
    public void MovePage(int step, bool isHalf)
    {
        var seen = (int)Rows.Table.RowsInRect(Rows.Table.VisibleRect()).Length;
        Move(step * Math.Max(1, isHalf ? seen / 2 : seen - 1));
    }

    /// <summary>Goes into the list, to the last place there or the newest message.</summary>
    public void Focus()
    {
        if (StartsAtNewest)
        {
            Rows.Select(Rows.Items.Count - 1);
        }

        Rows.Focus(otherwise: Rows.Items.Count - 1);
        _isReading = true;
    }

    /// <summary>Stops listening to the scrolling.</summary>
    public void Close()
    {
        Rows.Table.AccessibilityCustomRotors = [];
        foreach (var rotor in _rotors)
        {
            rotor.Dispose();
        }

        NSNotificationCenter.DefaultCenter.RemoveObservers(_observers);
    }

    private void OnSelected()
    {
        CheckSoon();
        if (_conversation is { } here && Rows.Selected is { } line)
        {
            here.Place = line;
        }
    }

    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_isBehind)
        {
            return;
        }

        if (e.Action == NotifyCollectionChangedAction.Add && ((ChatLine)e.NewItems![0]!).IsHistory)
        {
            _isBehind = true;
            Views.Later(CatchUp);
            return;
        }

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                _rows.Replace(e.NewStartingIndex, 0, [.. e.NewItems!.Cast<ChatLine>()]);
                break;
            case NotifyCollectionChangedAction.Remove:
                _rows.Replace(e.OldStartingIndex, e.OldItems!.Count, []);
                break;
            case NotifyCollectionChangedAction.Replace:
                _rows.Replace(e.NewStartingIndex, e.OldItems!.Count, [.. e.NewItems!.Cast<ChatLine>()]);
                break;
            default:
                _rows.Fill([.. _conversation!.Lines]);
                break;
        }
    }

    /// <summary>With the keyboard in the list, only as far as its row stays on the screen, however high the new ones are.</summary>
    private bool MayMove() => !HasFocus || Rows.Index < 0
        || (ScrollRules.MayMove(true, Rows.Items.Count - 1 - Rows.Index, Rows.Seen.Visible)
            && Rows.Table.RectForRow(Rows.Index).Y >= Rows.Table.Frame.Height - Rows.Scroll.ContentView.Bounds.Height);

    /// <summary>Once for however many lines came. With the keyboard in the list, only while its row stays on the screen.</summary>
    private void ScrollToEnd()
    {
        if (_isScrollWaiting)
        {
            return;
        }

        _isScrollWaiting = true;
        Views.Later(() =>
        {
            _isScrollWaiting = false;
            if (_isFollowing && MayMove())
            {
                ToLast();
                if (HasFocus && Rows.Index >= 0 && Rows.Table.RectForRow(Rows.Index).Y < Rows.Table.VisibleRect().Y)
                {
                    // The new rows turned out higher than the system guessed.
                    Rows.ScrollTo(Rows.Index);
                }
            }
        });
    }

    private void ToLast()
    {
        _isScrolling = true;
        Rows.ScrollTo(Rows.Items.Count - 1);

        // The rows that came into sight get their real height now, and can push the last one out of it.
        Rows.Table.LayoutSubtreeIfNeeded();
        Rows.ScrollTo(Rows.Items.Count - 1);
        _isScrolling = false;
    }
}
