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
using System.ComponentModel;
using AppleCat.Core;
using AppleCat.Forms;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;
using AppleCat.Irc.Text;

namespace AppleCat.Mac;

/// <summary>
/// The window: conversations on the left, messages with the box to write in below them, and the
/// nick list on the right. The keyboard moves only when the user moves it.
/// </summary>
internal sealed partial class MainWindow : WindowDialogs, IChatWindow, IDisposable
{
    private readonly NSWindow _window;
    private readonly Opened _opened;
    private readonly ChatApp _app;
    private readonly string _folder;
    private readonly Action _left;
    private readonly Speaker _speaker;
    private readonly Outside _outside;
    private readonly ConnectionWatch _watch;
    private readonly ChatActions _actions;
    private readonly Queue<CertificateQuestion> _certificates = [];
    private readonly HashSet<ChatNetwork> _networks = [];
    private readonly List<IDisposable> _listeners = [];

    private readonly RowsView<Conversation> _conversations;
    private readonly NSTextView _topic;
    private readonly NSScrollView _topicPart;
    private readonly NSLayoutConstraint _topicHeight;
    private readonly MessageList _messages;
    private readonly NSTextField _typing = Views.Label(" ", wraps: false);
    private readonly NSTextField _replyText = Views.Label("", wraps: false);
    private readonly NSStackView _replyBar;
    private readonly WriteBox _box;
    private readonly RowsView<Person> _people;
    private readonly NSSplitView _split = new() { IsVertical = true, DividerStyle = NSSplitViewDividerStyle.Thin, TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly NSTextField _status = Views.Label("", wraps: false);
    private readonly NSTextField _caption = Views.Label("", wraps: false);
    private readonly NSStackView _bar;

    private MessageLook _look;
    private Conversation? _shown;
    private ChatNetwork? _shownNetwork;
    private string? _arriving;
    private long _captionAt;
    private long _frameAt;
    private bool _hasWidths;
    private bool _isLoadingOlder;
    private bool _isAsking;
    private bool _isFillWaiting;
    private Task? _leaving;

    /// <param name="left">Called when everything is saved and the window is gone.</param>
    private MainWindow(NSWindow window, Speaker speaker, Opened opened, string folder, Action left)
        : base(() => window, text => opened.App.Announcer.Answer(text))
    {
        (_window, _speaker, _opened, _app, _folder, _left) = (window, speaker, opened, opened.App, folder, left);
        Theme.Use(_app.Preferences);
        _outside = new Outside(_app, where =>
        {
            Present();
            Go(where, focusesBox: true);
        });
        _watch = new ConnectionWatch(_app);
        speaker.Preferences = () => _app.Preferences;

        _look = NewLook();
        _conversations = new RowsView<Conversation>("Conversations", static (cell, c) =>
            cell.Show((c.Unread > 0 ? MorePages.UnreadOf(c) + " " : "") + MorePages.NameOf(c), c.Spoken, c.IsTalk ? 16 : 2, c.Unread > 0));
        _messages = new MessageList(() => _look);
        _people = new RowsView<Person>("Nick list", (cell, p) =>
            cell.Show(MorePages.TextOf(p, _app.Preferences), p.Spoken, 2, isBold: false, _app.Preferences.NickListSize / (NFloat)100));
        _box = new WriteBox(_app, this, RunAsync);
        (_topic, _topicPart) = Views.TextBox("Topic", "", isEditable: false, hasBorder: false);
        _topic.DoCommandBySelector = static (box, command) => FormView.LeavesWithTab(box, command);
        _topicHeight = _topicPart.HeightAnchor.ConstraintEqualTo(24);
        _topicHeight.Active = true;
        _actions = new ChatActions(_app, this) { IdleTime = static () => null };
        _replyBar = Views.Row(8, _replyText, Views.Button("Cancel reply", _actions.CancelReply));
        _bar = Views.Row(8, _status, _caption);
        BuildLayout();
        BuildMenus();
        Listen();
        UsePreferences();
        FillConversations();
        ShowConversation(_app.Current);
    }

    /// <summary>AppleCat is to start again after ending, as a backup was restored.</summary>
    public bool StartsAgain { get; private set; }

    public Conversation? Shown => _shown;

    public ChatLine? Selected => _messages.Selected;

    public bool IsInMessages => _messages.HasFocus;

    public string Input
    {
        get => _box.Text;
        set => _box.Writing.Put(value);
    }

    public bool CanStayOnTop => true;

    public bool IsFullScreen
    {
        get => _window.StyleMask.HasFlag(NSWindowStyle.FullScreenWindow);
        set
        {
            if (value != IsFullScreen)
            {
                _window.ToggleFullScreen(null);
            }
        }
    }

    private static bool IsActive => NSApplication.SharedApplication.Active;

    public static MainWindow Open(string folder, Action left)
    {
        var speaker = new Speaker();
        var opened = Start.Open(folder, speaker);
        var place = opened.App.Settings.Window;
        var window = Views.Window("AppleCat", (NFloat)Math.Max(400, place.Width), (NFloat)Math.Max(300, place.Height));
        window.ContentMinSize = new CGSize(400, 300);
        window.CollectionBehavior |= NSWindowCollectionBehavior.FullScreenPrimary;
        window.Center();
        if (place.IsMaximized)
        {
            window.IsZoomed = true;
        }

        return new MainWindow(window, speaker, opened, folder, left);
    }

    /// <summary>Shows the window, and connects to what is connected to at the start.</summary>
    public Task BeginAsync(string? link) => RunAsync(BeginNowAsync(link));

    private async Task BeginNowAsync(string? link)
    {
        Present();
        FocusBox();
        PlaceDividers();
        NSRunLoop.Main.AddTimer(NSTimer.CreateRepeatingTimer(1, _ => Tick()), NSRunLoopMode.Common);
        if (_opened.Problem is { } problem)
        {
            await TellAsync($"Your settings couldn't be read, so AppleCat starts with {(_opened.IsOlder ? "the ones saved before" : "the defaults")}. A copy of the file is in {_folder}.\n\n{problem}");
        }

        await _app.StartAsync();
        if (_app.History.Problem is { } trouble)
        {
            Say("The history can't be used: " + trouble);
        }

        if (link is not null)
        {
            await _actions.OpenLinkAsync(link);
        }
        else if (!_app.Settings.IsSetUp && _app.Networks.All(n => n.Config.Nick.Length == 0))
        {
            await SetUpAsync();
            if (_app.Current is null)
            {
                await _actions.ShowNetworksAsync();
            }
        }
        else if (_app.Current is null)
        {
            await _actions.ShowNetworksAsync();
        }
    }

    /// <summary>AppleCat was opened again while it was running, or a link was.</summary>
    public void Called(string text)
    {
        if (_leaving is null)
        {
            Present();
            if (text.Length > 0)
            {
                _ = RunAsync(_actions.OpenLinkAsync(text));
            }
        }
    }

    public void Present()
    {
        if (_window.IsMiniaturized)
        {
            _window.Deminiaturize(null);
        }

        _window.MakeKeyAndOrderFront(null);
        NSApplication.SharedApplication.Activate();
    }

    public void Dispose()
    {
        _listeners.ForEach(l => l.Dispose());
        _messages.Close();
        _watch.Dispose();
        _outside.Dispose();
        _speaker.Dispose();
    }

    // ---- Layout.

    private void BuildLayout()
    {
        _typing.TextColor = NSColor.SecondaryLabel;
        _replyText.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Horizontal);
        _status.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Horizontal);
        (_replyBar.EdgeInsets, _bar.EdgeInsets) = (new NSEdgeInsets(2, 8, 2, 8), new NSEdgeInsets(2, 8, 4, 8));

        var middle = Views.Column(2);
        middle.Distribution = NSStackViewDistribution.Fill;
        foreach (var view in new NSView[] { _topicPart, _messages.Rows.Scroll, _typing, _replyBar, _box.Scroll })
        {
            middle.AddWide(view);
        }

        // The messages get what room is left.
        _messages.Rows.Scroll.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Vertical);
        _messages.Rows.Scroll.HeightAnchor.ConstraintGreaterThanOrEqualTo(60).Active = true;

        _split.AddArrangedSubview(_conversations.Scroll);
        _split.AddArrangedSubview(middle);
        _split.AddArrangedSubview(_people.Scroll);
        _split.SetHoldingPriority(200, 1);
        _conversations.Scroll.WidthAnchor.ConstraintGreaterThanOrEqualTo(80).Active = true;
        middle.WidthAnchor.ConstraintGreaterThanOrEqualTo(200).Active = true;
        _people.Scroll.WidthAnchor.ConstraintGreaterThanOrEqualTo(60).Active = true;

        var content = _window.ContentView!;
        var whole = Views.Column(0);
        whole.AddWide(_split);
        whole.AddWide(_bar);
        _split.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Vertical);
        content.Fill(whole);
    }

    private void BuildMenus() => NSApplication.SharedApplication.MainMenu =
        Menus.Bar(_actions, () => _leaving is null && _window.AttachedSheet is null && (NSApplication.SharedApplication.KeyWindow is not { } front || front == _window));

    private MessageLook NewLook() => new(_app.Preferences, line => _shown is null ? ServerRules.Default : ChatApp.HomeOf(_shown, line).Network.Rules);

    private void UsePreferences()
    {
        var p = _app.Preferences;
        Theme.Use(p);
        _look = NewLook();
        _messages.Rows.Table.BackgroundColor = Theme.Background.ToColor();
        _messages.Rows.Table.GridStyleMask = p.HasDividers ? NSTableViewGridStyle.SolidHorizontalLine : NSTableViewGridStyle.None;
        foreach (var box in new[] { _box.View, _topic })
        {
            box.Font = Theme.Control;
        }

        foreach (var label in new[] { _typing, _replyText, _status, _caption })
        {
            label.Font = Theme.Control;
        }

        foreach (var person in _shown?.People ?? [])
        {
            person.Reword();
        }

        _conversations.Table.RowHeight = Theme.RowHeight;
        _people.Table.RowHeight = NFloat.Max(Theme.RowHeight, (Theme.Control.PointSize * p.NickListSize / 100) + 11);
        _window.Level = p.StaysOnTop ? NSWindowLevel.Floating : NSWindowLevel.Normal;

        _messages.Rows.Refresh();
        _people.Refresh();
        _conversations.Refresh();
        _box.Fit();
        ShowPeople();
        ShowTopic();
        ShowState();
        _bar.Hidden = !p.ShowsStatusBar;
    }

    // ---- What happens.

    private void Listen()
    {
        _app.Client = _actions;
        _app.MayOpen = () => _box.Text.Trim().Length == 0;
        _app.IsBeingReadAbove = _messages.IsReadingAbove;
        _app.PreferencesChanged += UsePreferences;
        _actions.Changed += BuildMenus;
        _app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChatApp.Current))
            {
                ShowConversation(_app.Current);
            }
        };
        _app.WhoisArrived += (_, whois) => ShowText(whois.User.Nick, string.Join('\n', Wording.Whois(whois, _app.Clock.GetUtcNow())));
        _app.WindowAsked += OnWindowAsked;
        _app.LineAsked += (_, line) => GoToLine(line);
        _app.CertificateAsked += question =>
        {
            _certificates.Enqueue(question);
            Views.Later(() => _ = AskAboutCertificatesAsync());
        };
        _app.Uploads.Finished += OnUploaded;
        _app.Alerted += alert =>
        {
            if (_app.Preferences.FlashesWindow && alert.Kind is AlertKind.Mention or AlertKind.PrivateMessage)
            {
                ShowFrame(isShown: true);
            }
        };
        _app.Sounded += sound =>
        {
            if (_app.Preferences.ShowsSounds)
            {
                _caption.StringValue = "♪ " + Sounds.Of(sound).Name;
                _captionAt = Environment.TickCount64;
            }
        };

        _app.Networks.CollectionChanged += OnNetworksChanged;
        _app.Windows.CollectionChanged += OnConversationsChanged;
        WatchNetworks();
        _conversations.Chosen += c => Go(c, focusesBox: true);

        // A click opens a conversation at once. The arrow keys only look through the list.
        _conversations.Table.Activated += (_, _) => Go(_conversations.Selected);
        _people.Chosen += p => Go(_shown!.Network.OpenChat(p.Nick), focusesBox: true);
        _messages.Chosen += _ => _actions.ChooseMessage();
        _messages.OlderWanted += isAsked => _ = RunAsync(LoadOlderAsync(isAsked));
        _box.Writing.Sent += _messages.GoToEnd;
        _conversations.Table.MenuWanted = () => Menus.Of(_actions.ConversationMenu(_conversations.Selected));
        _people.Table.MenuWanted = () => Menus.Of(_actions.PersonMenu(_shown, _people.Selected?.Nick));
        _messages.Rows.Table.MenuWanted = () => Menus.Of(_actions.MessageMenu(_messages.Rows.Selected));

        _window.WindowShouldClose = window =>
        {
            _ = RunAsync(ExitAsync());
            return false;
        };
        _listeners.Add(Views.OnKey(_window, OnKey));
        _listeners.Add(NSApplication.Notifications.ObserveDidBecomeActive((_, _) => OnActive()));
        _listeners.Add(NSApplication.Notifications.ObserveDidResignActive((_, _) => OnActive()));
        _listeners.Add(NSApplication.SharedApplication.AddObserver("effectiveAppearance", NSKeyValueObservingOptions.New, _ => Views.Later(() =>
        {
            var was = Theme.IsDark;
            Theme.Use(_app.Preferences);
            if (was != Theme.IsDark)
            {
                UsePreferences();
            }
        })));
    }

    private void OnActive()
    {
        _app.IsActive = IsActive;
        if (_app.IsActive)
        {
            _ = AskAboutCertificatesAsync();
        }
    }

    private void Tick()
    {
        if (_leaving is not null)
        {
            return;
        }

        OnActive();
        _app.Tick();
        _watch.Tick();
        _outside.Update();
        _box.Writing.Tick();
        Measure();
        if (_frameAt > 0 && Environment.TickCount64 - _frameAt > 1000)
        {
            ShowFrame(isShown: false);
        }

        if (_captionAt > 0 && Environment.TickCount64 - _captionAt > 5000)
        {
            _caption.StringValue = "";
            _captionAt = 0;
        }
    }

    /// <summary>One frame that goes away again. Nothing blinks, which some people can't have.</summary>
    private void ShowFrame(bool isShown)
    {
        var content = _window.ContentView!;
        content.WantsLayer = true;
        if (content.Layer is { } layer)
        {
            layer.BorderColor = Theme.Mention.ToColor().CGColor;
            layer.BorderWidth = isShown ? 6 : 0;
            _frameAt = isShown ? Environment.TickCount64 : 0;
        }
    }

    /// <summary>Says how many letters fit across the messages, for what is shown in columns.</summary>
    private void Measure()
    {
        using var ten = new NSAttributedString("0123456789", new NSStringAttributes { Font = Theme.Messages.Plain });
        if (_messages.Rows.Table.Frame.Width is var all && all > 0 && ten.Size.Width is var width && width > 0)
        {
            _app.ListWidth = Math.Max(20, (int)(all * 10 / width) - _app.Wording.Time(DateTimeOffset.Now).Length - 4);
        }
    }

    private void OnNetworksChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        WatchNetworks();
        FillSoon();
    }

    private void OnConversationsChanged(object? sender, NotifyCollectionChangedEventArgs e) => FillSoon();

    private void WatchNetworks()
    {
        foreach (var gone in _networks.Except(_app.Networks).ToList())
        {
            _networks.Remove(gone);
            gone.PropertyChanged -= OnNetworkChanged;
            gone.Conversations.CollectionChanged -= OnConversationsChanged;
        }

        foreach (var added in _app.Networks.Where(_networks.Add))
        {
            added.PropertyChanged += OnNetworkChanged;
            added.Conversations.CollectionChanged += OnConversationsChanged;
        }
    }

    private void OnNetworkChanged(object? sender, PropertyChangedEventArgs e)
    {
        FillSoon();
        ShowState();
    }

    /// <summary>Once for however many conversations came or went.</summary>
    private void FillSoon()
    {
        if (!_isFillWaiting)
        {
            _isFillWaiting = true;
            Views.Later(() =>
            {
                _isFillWaiting = false;
                FillConversations();
                _conversations.Refresh();
            });
        }
    }

    private void FillConversations()
    {
        _conversations.Fill([.. _app.Conversations]);

        // Whoever moves through the list keeps their place in it.
        if (!_conversations.HasFocus && _shown is not null)
        {
            _conversations.Select(_shown);
        }
    }

    // ---- What is shown.

    private void ShowConversation(Conversation? next)
    {
        if (_shown is { } old)
        {
            old.PropertyChanged -= OnConversationChanged;
            old.People.CollectionChanged -= OnPeopleChanged;
        }

        _shown = next;
        _shownNetwork = next?.Network;
        if (next is not null)
        {
            next.PropertyChanged += OnConversationChanged;
            next.People.CollectionChanged += OnPeopleChanged;
        }

        FillConversations();
        _box.Writing.Show(next);
        _messages.Show(next);
        _people.Replace(0, _people.Items.Count, next is null ? [] : [.. next.People]);
        ShowPeople();
        ShowTopic();
        ShowTyping();
        ShowReply();
        ShowState();
        if (next is not null && IsActive)
        {
            Say(_arriving ?? next.Spoken);
        }

        _arriving = null;
    }

    private void OnConversationChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Conversation.Topic):
                ShowTopic();
                break;
            case nameof(Conversation.TypingText):
                ShowTyping();
                break;
            case nameof(Conversation.ReplyingTo):
                ShowReply();
                break;
            case nameof(Conversation.Network) or nameof(Conversation.Name) or nameof(Conversation.IsIn):
                _shownNetwork = _shown!.Network;
                _messages.ShowName();
                ShowState();
                break;
        }
    }

    private void OnPeopleChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                _people.Replace(e.NewStartingIndex, 0, [.. e.NewItems!.Cast<Person>()]);
                break;
            case NotifyCollectionChangedAction.Remove:
                _people.Replace(e.OldStartingIndex, e.OldItems!.Count, []);
                break;
            default:
                _people.Fill([.. _shown!.People]);
                break;
        }
    }

    private void ShowPeople()
    {
        var part = _people.Scroll;
        if (_app.Preferences.ShowsPeople && _shown?.Kind == ConversationKind.Channel)
        {
            if (part.Hidden)
            {
                part.Hidden = false;
                Views.Later(PlaceDividers);
            }
        }
        else
        {
            KeepWidths();
            Hide(part);
        }
    }

    /// <summary>Gives the conversations and the nick list the widths that the user gave them.</summary>
    private void PlaceDividers()
    {
        var p = _app.Preferences;
        _split.LayoutSubtreeIfNeeded();
        if (_split.Frame.Width is var width && width > 0)
        {
            _split.SetPositionOfDivider(p.TreeWidth, 0);
            if (!_people.Scroll.Hidden)
            {
                _split.SetPositionOfDivider(NFloat.Max(p.TreeWidth + 200, width - p.NickListWidth), 1);
            }

            _hasWidths = true;
        }
    }

    /// <summary>Keeps the widths as the user left them, once they have been what was kept.</summary>
    private void KeepWidths()
    {
        if (!_hasWidths)
        {
            return;
        }

        _app.Preferences.TreeWidth = (int)_conversations.Scroll.Frame.Width;
        if (!_people.Scroll.Hidden)
        {
            _app.Preferences.NickListWidth = (int)_people.Scroll.Frame.Width;
        }
    }

    /// <summary>Hides a part. The keyboard in one that goes away moves to the message box, or it would be nowhere.</summary>
    private void Hide(NSView part)
    {
        var hadFocus = IsIn(part);
        part.Hidden = true;
        if (hadFocus)
        {
            FocusBox();
        }
    }

    /// <summary>The keyboard is in a part of the window.</summary>
    private bool IsIn(NSView part) => _window.FirstResponder is NSView at && at.IsDescendantOf(part);

    private void ShowTopic()
    {
        var topic = FormattedText.Strip(_shown?.Topic ?? "");
        _topic.Value = topic;
        if (_app.Preferences.ShowsTopic && topic.Length > 0)
        {
            _topicPart.Hidden = false;
            Views.Fit(_topic, _topicHeight, 24, 72);
        }
        else
        {
            Hide(_topicPart);
        }
    }

    // Its line stays when it is empty, so that the messages don't jump.
    private void ShowTyping() => _typing.StringValue = _shown?.TypingText is { Length: > 0 } text ? text : " ";

    private void ShowReply()
    {
        var line = _shown?.ReplyingTo;
        _replyText.StringValue = line is null ? "" : $"Replying to {line.Sender}: {Wording.Shorten(line.ShownPlainText)}";
        _box.View.Name(line is null ? "Message" : $"Reply to {line.Sender}");
        if (line is null)
        {
            Hide(_replyBar);
        }
        else
        {
            _replyBar.Hidden = false;
        }
    }

    private void ShowState()
    {
        _window.Title = MorePages.TitleOf(_shown);
        _status.StringValue = MorePages.StatusOf(_app, _shown);
    }
}
