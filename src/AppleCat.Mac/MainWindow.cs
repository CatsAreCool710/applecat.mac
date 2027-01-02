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
    /// <summary>For the system, this means any key and the mouse.</summary>
    private const CGEventType AnyInput = (CGEventType)uint.MaxValue;

    private readonly NSWindow _window;
    private readonly Opened _opened;
    private readonly ChatApp _app;
    private readonly string _folder;
    private readonly Action _left;
    private readonly Speaker _speaker;
    private readonly Outside _outside;
    private readonly ConnectionWatch _watch;
    private readonly Updater _updates;
    private readonly ChatActions _actions;
    private readonly Queue<CertificateQuestion> _certificates = [];
    private readonly HashSet<ChatNetwork> _networks = [];
    private readonly List<IDisposable> _listeners = [];

    private readonly ConversationList _conversations;
    private readonly ConversationTree _tree = new();
    private readonly TabStrip _tabs = new();
    private readonly RowsView<Person> _people;
    private readonly NSTextField _count = Views.Label("", wraps: false);
    private readonly NSView _peopleBox = new();
    private readonly SideArea _sides;
    private readonly NSTextField _status = Views.Label("", wraps: false);
    private readonly NSTextField _caption = Views.Label("", wraps: false);
    private readonly NSTextField _sound = Views.Label("", wraps: false);
    private readonly NSStackView _bar;
    private readonly NSStackView _whole = Views.Column(0);
    private readonly AnswerCaption _answer = new();

    private string? _arriving;
    private long _soundUntil;
    private long _frameAt;
    private bool _isAsking;
    private bool _isFillWaiting;
    private bool _isCounting;

    /// <summary>The menu of the buffer list, and whether it is open.</summary>
    private (NSMenu? Menu, bool IsOpen) _listMenu;
    private bool _arePicturesNew;
    private Task? _leaving;
    private NSObject? _awake;
    private (string Text, long At) _survived;
    private readonly Queue<string> _toOpen = [];
    private bool _isOpening;

    /// <summary>Opened at login. What takes the screen or asks something waits until the user comes.</summary>
    private TaskCompletionSource? _comes;
    private long _beganAt;

    /// <param name="left">Called when everything is saved and the window is gone.</param>
    /// <param name="main">The main window, for one that has a conversation of its own.</param>
    private MainWindow(NSWindow window, Speaker speaker, Opened opened, string folder, Action left, MainWindow? main, Conversation? conversation, WindowPlace place)
        : base(() => window, text => opened.App.Announcer.Answer(text))
    {
        (_window, _speaker, _opened, _app, _folder, _left) = (window, speaker, opened, opened.App, folder, left);
        (_main, _place) = (main, place);
        Theme.Use(_app.Preferences);
        _outside = main?._outside ?? new Outside(_app, where =>
        {
            Front.Present();
            Go(where, focusesBox: true);
        }, Copy, () => _ = Front.RunAsync(Front.OfferNotificationSettingsAsync()));
        _watch = main?._watch ?? new ConnectionWatch(_app);
        _updates = main?._updates ?? new Updater(_app, ProgramVersion.Of(typeof(MainWindow).Assembly), NSBundle.MainBundle.BundlePath, () =>
            // The command that asked for it tells first that it is ready.
            Views.Later(() => _ = RunAsync(UpdateNowAsync())))
        { AnotherCopy = AnotherCopy };
        if (main is null)
        {
            DialogSizes.App = _app;
            _updates.Arrived += found => _ = RunAsync(ShowUpdateAsync(found));
            static Func<Preferences?> From(ChatApp app) => () => app.Preferences;
            speaker.Preferences = From(_app);
        }

        _conversations = new ConversationList(_tree, (cell, c) =>
            cell.Show($"{_tree.UnreadOf(c)} {MorePages.NameOf(c)}".TrimStart(), _tree.Spoken(c), new()
            {
                IsBold = _tree.UnreadOf(c).Length > 0,
                Color = Theme.Rows.Of(_tree.ActivityOf(c)),
                Mark = Theme.Rows.MarkOf(c),
                Scale = _app.Preferences.TreeSize / (NFloat)100,
                Picture = (c.Kind == ConversationKind.Server ? Pictures.ReadRound(_app.Avatars.OfNetwork(c.Network)) : null)
                    ?? (_app.Preferences.ShowsIcons ? Pictures.OfIcon(Icons.Of(c), Theme.Colors.Dim) : null),
            }));
        _people = new RowsView<Person>("Nick list", (cell, p) =>
            cell.Show(MorePages.TextOf(p, _app.Preferences), p.Spoken, new()
            {
                // The words after the nick say it too.
                IsDim = p.IsAway && _app.Preferences.DimsAway,
                Color = _shown is null ? null : Theme.Rows.OfNick(_shown.Network, p.Nick),
                Colored = MorePages.PartsOf(p, _app.Preferences) is var (before, nick, _) ? before.Length..(before.Length + nick.Length) : default,
                Scale = _app.Preferences.NickListSize / (NFloat)100,
                Picture = Pictures.Beside(_shown is { } here ? Pictures.ReadRound(_app.Avatars.Of(here.Network, p.Nick)) : null, Pictures.OfIcons(
                    [.. MorePages.RoleIconsOf(p, _app.Preferences).Select(r => (r.Icon, _app.Preferences.ColorsRoles ? Theme.Chat(_app.Preferences, Theme.Colors, r.Color) : Theme.Colors.Text))])),

                Heading = p.Heading,

                // Pointing at the nick shows more than its text.
                HasTip = !_app.Preferences.ShowsNickCards,
            }), takesSeveral: true, nameOf: p => p.Nick, hasHeading: static p => p.Heading.Length > 0);
        _panes = [_active = NewPane()];
        _area = new SplitArea(_app, Say);
        _sides = new SideArea(_app, Say, _area, (_conversations.Scroll, () => _conversations.Widest()), (_peopleBox, () => _people.Widest()));
        _actions = new ChatActions(_app, this) { IdleTime = static () => TimeSpan.FromSeconds(CGEventSource.GetSecondsSinceLastEventType(CGEventSourceStateID.CombinedSession, AnyInput)), Notified = () => _outside.Describe() };
        _bar = Views.Row(8, _status, _caption, _sound);
        BuildPane();
        _caption.Tell("");
        _sound.Tell("");
        BuildLayout();
        BuildMenus();
        Listen();
        UsePreferences();
        FillConversations();
        ShowConversation(conversation, isQuiet: main is not null);
        ShowSplits();
    }

    /// <summary>AppleCat is to start again after ending, as a backup was restored.</summary>
    public bool StartsAgain { get; private set; }

    /// <summary>A newer AppleCat is to take the place of this one once it has ended.</summary>
    public bool IsUpdating { get; private set; }

    public static bool AnotherCopy() => Updater.InUse(NSBundle.MainBundle.BundlePath, Environment.ProcessId,
        NSWorkspace.SharedWorkspace.RunningApplications.Where(a => !a.Terminated).Select(a => (a.BundleUrl?.Path, a.ProcessIdentifier)));

    /// <summary>For when it has ended. The new version starts with the same data.</summary>
    public void Replace() => _updates.Replace(Start.Unusual(_folder) is { } other ? ["--data", other] : []);

    public Conversation? Shown => _shown;

    public ChatLine? Selected => _messages.Selected;

    public IReadOnlyList<ChatLine> Several => _messages.Several;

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

    /// <param name="secrets">The passwords of the data folder.</param>
    /// <param name="problem">What went wrong before, or null.</param>
    public static MainWindow Open(string folder, ISecretStore secrets, string? problem, Action left, StartOptions options)
    {
        var speaker = new Speaker();
        var opened = Start.Open(folder, speaker, secrets, problem);
        speaker.Hearing = opened.App.Hearing;
        opened.App.Take(options);
        MacSecrets.OnAsked(secrets, asking => Views.Later(() => _ = KeychainWait.TellAsync(asking, () => secrets.Problem, opened.App.Announcer.Answer, TimeProvider.System)));
        return new MainWindow(Frame(opened.App.Settings.Window), speaker, opened, folder, left, null, opened.App.Current, opened.App.Settings.Window);
    }

    /// <summary>With the lists gone, the messages have enough of it.</summary>
    private const int LeastWidth = 300;

    private static NSWindow Frame(WindowPlace place)
    {
        var window = Views.Window("AppleCat", (NFloat)Math.Max(LeastWidth, place.Width), (NFloat)Math.Max(300, place.Height));
        window.ContentMinSize = new CGSize(LeastWidth, 300);
        window.CollectionBehavior |= NSWindowCollectionBehavior.FullScreenPrimary;
        Put(window, place);
        if (place.IsMaximized)
        {
            window.IsZoomed = true;
        }

        return window;
    }

    /// <summary>Shows the window, and connects to what is connected to at the start.</summary>
    /// <param name="links">Links, and packages, to open once everything is there.</param>
    /// <param name="isQuiet">The system opened AppleCat at login, and not the user.</param>
    public Task BeginAsync(IReadOnlyList<string> links, StartOptions options, bool isQuiet) => RunAsync(BeginNowAsync(links, options, isQuiet));

    private async Task BeginNowAsync(IReadOnlyList<string> links, StartOptions options, bool isQuiet)
    {
        (IsAway, _beganAt) = (true, Environment.TickCount64);
        if (isQuiet)
        {
            // Whoever is in front stays there.
            _comes = new();
            NSApplication.SharedApplication.Hide(null);
        }
        else
        {
            Present();
        }

        NSRunLoop.Main.AddTimer(NSTimer.CreateRepeatingTimer(1, _ =>
        {
            try
            {
                Tick();
            }
#pragma warning disable CA1031 // The system never calls a timer again that something got out of.
            catch (Exception e)
#pragma warning restore CA1031
            {
                Survived(e);
            }
        }), NSRunLoopMode.Common);
        var unchanged = Updater.Clean(_folder);
        if (!isQuiet)
        {
            await TellAsync();
        }

        await _app.StartAsync();
        bool IsNew() => !_app.Settings.IsSetUp && _app.Networks.All(n => n.Config.Nick.Length == 0);
        var follows = links.Count == 0 && options.HasWishes;
        if (_comes is { } waiting)
        {
            if (follows && !IsNew())
            {
                follows = false;
                await _app.FollowAsync(options);
            }

            // Everything else is for someone who is there.
            await waiting.Task;
            await TellAsync();
        }

        async Task TellAsync()
        {
            foreach (var text in new[] { unchanged, _opened.Problem }.OfType<string>())
            {
                await this.TellAsync(text);
            }
        }

        if (MorePages.NewsAfterUpdate(_app) is { } news)
        {
            _actions.ShowNews(news);
        }

        if (_app.History.Problem is { } trouble)
        {
            Say("The history can't be used: " + trouble);
        }

        if (IsNew())
        {
            // Before anything is connected to, because that needs the nick.
            await SetUpAsync();
        }

        if (links.Count > 0)
        {
            links.ToList().ForEach(_toOpen.Enqueue);
            await OpenWaitingAsync();
        }
        else if (follows)
        {
            await _app.FollowAsync(options);
        }
        else if (_app.Current is null)
        {
            await _actions.ShowNetworksAsync();
        }

        // Last, so that a new user isn't asked by Setup and the system at the same time.
        _ = _outside.AskAsync();
    }

    /// <summary>The system asks only once whether AppleCat may show notifications, so the rest is up to the user.</summary>
    private async Task OfferNotificationSettingsAsync()
    {
        if (await AgreesAsync("Notifications for AppleCat are off in System Settings, and only you can turn them on there. Do you want to open them?", yes: "Open System Settings")
            && (NSUrl.FromString("x-apple.systempreferences:com.apple.Notifications-Settings.extension?id=" + NSBundle.MainBundle.BundleIdentifier) is not { } page
                || !NSWorkspace.SharedWorkspace.OpenUrl(page)))
        {
            Say("Open System Settings, Notifications, AppleCat");
        }
    }

    /// <summary>AppleCat was opened again while it was running, or a link was.</summary>
    public void Called(string text)
    {
        if (_leaving is null)
        {
            Present();
            if (text.Length > 0 && !_toOpen.Contains(text) && _toOpen.Count < 20)
            {
                _toOpen.Enqueue(text);
                _ = RunAsync(OpenWaitingAsync());
            }
        }
    }

    /// <summary>Opens links and packages one after the other, whenever no dialog is in the way.</summary>
    private async Task OpenWaitingAsync()
    {
        if (_isOpening)
        {
            return;
        }

        _isOpening = true;
        try
        {
            while (!All.Any(w => w._window.AttachedSheet is not null) && _toOpen.TryDequeue(out var text))
            {
                await (StartOptions.FromText(text) is { } wishes ? _app.FollowAsync(wishes, isRunning: true) : Front._actions.OpenLinkAsync(text));
            }
        }
        finally
        {
            _isOpening = false;
        }
    }

    private async Task ShowUpdateAsync(ProgramRelease found)
    {
        if (_comes is { } waiting)
        {
            await waiting.Task;
        }

        var front = Front;
        UpdatePages.Show(front, _updates, found, front._actions.OpenFromPage, _app);
    }

    /// <summary>AppleCat runs, but its main window isn't on the screen: it was closed, or never shown since login.</summary>
    public bool IsAway { get; private set; }

    /// <summary>The main window goes, and AppleCat stays in the Dock. Windows of conversations stay too.</summary>
    /// <param name="wasFull">It was in full screen until now, and is to be again.</param>
    private void CloseMain(bool wasFull)
    {
        if (IsFullScreen)
        {
            // Hidden in full screen, it would leave an empty space of its own.
            void Go(object? sender, EventArgs e)
            {
                _window.DidExitFullScreen -= Go;
                Views.Later(() => CloseMain(wasFull: true));
            }

            _window.DidExitFullScreen += Go;
            IsFullScreen = false;
            return;
        }

        KeepPlace();
        _place.IsFullScreen = wasFull;
        var closed = Closing.Closed(_app.Preferences, _own.Count > 0);
        _app.SaveSoon();
        IsAway = true;
        Say(closed);
        _window.OrderOut(null);
        var isAnyLeft = false;
        NSApplication.SharedApplication.EnumerateWindows(0, (NSWindow window, ref bool _) => isAnyLeft |= window.IsVisible && window.CanBecomeKeyWindow);
        if (!isAnyLeft)
        {
            // Without a window, there is nothing to do here. The program before gets the keyboard.
            NSApplication.SharedApplication.Hide(null);
        }
    }

    /// <summary>The user came to AppleCat, and finds its window again if it was away.</summary>
    private void ComeBack()
    {
        if (!IsAway || _leaving is not null || All.Any(w => w._window.IsVisible))
        {
            return;
        }

        if (_comes is not null && Environment.TickCount64 - _beganAt < 3000)
        {
            // This is only the system, which has just opened it.
            NSApplication.SharedApplication.Hide(null);
            return;
        }

        Present();
    }

    public void Present()
    {
        if (IsAway)
        {
            IsAway = false;
            Views.Later(() =>
            {
                _sides.Lay();
                FocusBox();
                IsFullScreen = _place.IsFullScreen;
                OpenAgain();
                _comes?.TrySetResult();
                _comes = null;
            });
        }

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
        _panes.ForEach(p => p.Close());
        _watch.Dispose();
        _updates.Dispose();
        _outside.Dispose();
        _speaker.Dispose();
    }

    /// <summary>For a window of its own that is gone: it shares everything else with the main one.</summary>
    private void DisposeOwn()
    {
        _app.PreferencesChanged -= UsePreferences;
        _actions.Changed -= OnActionsChanged;
        _actions.Dispose();
        _listeners.ForEach(l => l.Dispose());
        _panes.ForEach(p => p.Close());
    }

    // ---- Layout.

    private void BuildLayout()
    {
        _status.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Horizontal);
        _bar.EdgeInsets = new NSEdgeInsets(2, 8, 4, 8);
        _area.Show(_panes, _active);
        var people = Views.Column(4);
        people.Distribution = NSStackViewDistribution.Fill;
        people.AddArrangedSubview(_count);
        _count.LeadingAnchor.ConstraintEqualTo(people.LeadingAnchor, 6).Active = true;
        _count.WidthAnchor.ConstraintLessThanOrEqualTo(people.WidthAnchor, 1, -8).Active = true;
        people.AddWide(_people.Scroll);
        _people.Scroll.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Vertical);
        _peopleBox.Fill(people);
        if (_window is OrderedWindow window)
        {
            window.Parts = () => _sides.Order;
            window.Panes = () => _area.Seen;
        }

        var content = new DropView { Upload = new FileDrop(place => PaneAt(place) ?? _active, Say, Offer) };
        _window.ContentView = content;
        _whole.AddWide(_sides);
        _whole.AddWide(_tabs.View);
        _whole.AddWide(_bar);
        _tabs.View.Hidden = true;
        _sides.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Vertical);
        content.Fill(_whole);
    }

    /// <summary>Puts a pane together, while it is the one that is being made.</summary>
    private void BuildPane()
    {
        var pane = _pane;
        pane.Look = NewLook();
        pane.Build(_actions, run =>
        {
            Enter(pane);
            run();
        }, GoToLatest, text => _app.Announcer.Answer(text));
        ListenToPane();
    }

    /// <summary>A Mac has one menu bar, for the window in front.</summary>
    private void BuildMenus()
    {
        if (Front == this)
        {
            NSApplication.SharedApplication.MainMenu = MakeMenus();
        }
    }

    private NSMenu MakeMenus() => Menus.Bar(_actions,
        () => Main._leaving is null && Main._window.AttachedSheet is null && _window.AttachedSheet is null,
        () => NSApplication.SharedApplication.KeyWindow is not { } front || front == _window, Present);

    private MessageLook NewLook()
    {
        var pane = _pane;
        return MessageLook.Of(_app.Preferences, line => pane.Shown is null ? null : ChatApp.HomeOf(pane.Shown, line), () => pane.Shown?.Found) with { Width = () => pane.Messages.Rows.Table.Frame.Width };
    }

    private void UsePreferences()
    {
        var p = _app.Preferences;
        Theme.Use(p);
        _app.IsSystemDark = Theme.IsSystemDark;
        HoverCard.Hide();
        Painting.Paint(_window);
        _window.AlphaValue = Theme.OpacityOf(p);
        Moving.All.Choice = p.Animations;
        (_status.Font, _caption.Font, _sound.Font, _count.Font) = (Theme.Control, Theme.Control, Theme.Control, Theme.Control);
        InEach(UsePanePreferences);
        _area.Lay();
        foreach (var person in _shown?.People ?? [])
        {
            person.Reword();
        }

        _conversations.Table.RowHeight = Theme.RowHeightOf(p.TreeSize);
        (_people.Table.RowHeight, _people.Scale) = (Theme.RowHeightOf(p.NickListSize), p.NickListSize / 100.0);
        _window.Level = p.StaysOnTop ? NSWindowLevel.Floating : NSWindowLevel.Normal;

        _people.Refresh();
        _conversations.Refresh();
        ShowPeople();
        ShowState();
        ShowBar();
        PlaceTabs();
    }

    private void UsePanePreferences()
    {
        var p = _app.Preferences;
        _pane.Look = NewLook();
        _pane.Use();
        _box.CheckSpelling(p);
        _pane.Around.UsePreferences(p);
        _messages.Rows.Table.GridStyleMask = p.HasDividers ? NSTableViewGridStyle.SolidHorizontalLine : NSTableViewGridStyle.None;
        foreach (var person in _shown?.People ?? [])
        {
            person.Reword();
        }

        _messages.Rows.Refresh();
        _box.UseLines(p.BoxLinesAtLeast, p.BoxLines);
        ShowTopic();
        _formatBar.Use();
        if (p.ShowsFormatBar)
        {
            _formatBar.View.Show(true, _window);
        }
        else
        {
            Hide(_formatBar.View);
        }

        _formatBar.Update();
        ShowPreview();
    }

    /// <summary>Shows the conversations as tabs, above or below everything else, or not at all.</summary>
    private void PlaceTabs()
    {
        var place = _main is null ? _app.Preferences.ConversationTabs : TabPlace.None;
        if (place == TabPlace.None)
        {
            Hide(_tabs.View);
            FillTabs();
            return;
        }

        // Moving it takes the keyboard from it, so it is only moved when it has to be.
        var at = place == TabPlace.Top ? 0 : 1;
        if (_whole.ArrangedSubviews[at] != _tabs.View)
        {
            _whole.RemoveArrangedSubview(_tabs.View);
            _whole.InsertArrangedSubview(_tabs.View, at);
        }

        if (_tabs.View.Hidden)
        {
            _tabs.View.Show(true, _window);
            FillTabs();
        }
        else
        {
            _tabs.Refresh();
        }
    }

    /// <summary>
    /// Shows how a message with formatting will look, while it is written. The box itself keeps plain
    /// text, which is what gets sent.
    /// </summary>
    private void ShowPreview()
    {
        var pieces = _app.Preferences.ShowsFormatPreview ? _look.Written.Preview(_box.Text) : [];
        if (pieces.Count > 0)
        {
            _preview.Show(pieces, _look);
        }

        _preview.Hidden = pieces.Count == 0;
    }

    /// <summary>The keys or the commands of the user are other ones now.</summary>
    private void OnActionsChanged()
    {
        BuildMenus();
        _panes.ForEach(p => p.FormatBar.Use());
    }

    /// <summary>A picture came that some row waits for. Many come together, and all are shown at once.</summary>
    private void OnPictureCame(ChatNetwork network)
    {
        if (!_arePicturesNew)
        {
            _arePicturesNew = true;
            Views.Later(() =>
            {
                _arePicturesNew = false;
                foreach (var window in All)
                {
                    window._conversations.Refresh();
                    window._tabs.Refresh();
                    window._people.Refresh();
                    window._panes.ForEach(p => p.Messages.Rows.Refresh());
                }
            });
        }
    }

    // ---- What happens.

    /// <summary>What happens in the whole program, which is for the main window to pass on.</summary>
    private void ListenToAll()
    {
        _app.Client = _actions;
        _app.Written = () => Front._box.Text;
        _app.MayOpen = () => !_app.HasDialog && !MorePages.HasSettingsOpen(_app) && Front._box.Text.Trim().Length == 0;
        _app.IsBeingReadAbove = c => All.Any(w => w._panes.Exists(p => p.Messages.IsReadingAbove(c)));
        _app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChatApp.Current))
            {
                FollowCurrent();
            }
        };
        _app.Splits.Changed += ShowSplits;
        _app.Extensions.StatusChanged += () =>
        {
            foreach (var window in All)
            {
                window.ShowState();
            }
        };
        _app.Announcer.Answered += text => Views.Later(() => Front.ShowAnswer(text));
        _app.WhoisArrived += (network, whois) => ShowText(whois.User.Nick, string.Join('\n', network.DescribeWhois(whois)));
        _app.WindowAsked += OnWindowAsked;
        _app.LineAsked += (_, line) => GoToLine(line);
        _app.CertificateAsked += question =>
        {
            _certificates.Enqueue(question);
            Views.Later(() => _ = AskAboutCertificatesAsync());
        };
        _app.Uploads.Finished += OnUploaded;
        _app.Avatars.Came += OnPictureCame;
        _app.ColorsChanged += OnPictureCame;
        _app.Alerted += alert =>
        {
            if (_app.Preferences.FlashesWindow && alert.Kind is AlertKind.Mention or AlertKind.PrivateMessage)
            {
                foreach (var window in All)
                {
                    window.ShowFrame(isShown: true);
                }
            }
        };
        _app.Sounded += sound =>
        {
            if (_app.Preferences.ShowsSounds)
            {
                Front.ShowSound("♪ " + Sounds.Of(sound).Name);
            }
        };
        _app.SoundTried += (sound, _) =>
        {
            if (_app.Preferences.ShowsSounds)
            {
                Front.ShowSound("♪ " + Sounds.Of(sound).Name);
            }
        };
        Copied += () => _app.OwnSound(SoundEvent.Copied);
        _app.FileSounded += (_, about) =>
        {
            if (_app.Preferences.ShowsSounds)
            {
                Front.ShowSound("♪ " + Wording.Shorten(about, 100));
            }
        };

        // What is said in a dialog answers no command, so it isn't a line in the messages.
        _listeners.Add(NSWindow.Notifications.ObserveWillBeginSheet((_, _) => _app.HasDialog = true));
        _listeners.Add(NSWindow.Notifications.ObserveDidEndSheet((_, _) => OnSheetChanged(All.Any(w => w._window.AttachedSheet?.IsKeyWindow == true))));

        _app.Networks.CollectionChanged += OnNetworksChanged;
        _app.Windows.CollectionChanged += OnConversationsChanged;
        _app.Layouts.Starting += OnLayoutStarting;
        _app.Layouts.Used += FillSoon;
        WatchNetworks();
        _listeners.Add(NSApplication.Notifications.ObserveDidBecomeActive((_, _) =>
        {
            _outside.Look();
            OnActive();
            Views.Later(ComeBack);
        }));
        _listeners.Add(NSApplication.Notifications.ObserveDidResignActive((_, _) => OnActive()));

        // The system has no other way to say this. Without it, nothing happens.
        var system = NSDistributedNotificationCenter.DefaultCenter;
        _listeners.Add(system.AddObserver(new NSString("com.apple.screenIsLocked"), _ => Views.Later(() => _app.ComputerLocked(true))));
        _listeners.Add(system.AddObserver(new NSString("com.apple.screenIsUnlocked"), _ => Views.Later(() => _app.ComputerLocked(false))));

        // While AppleCat has a look of its own, its appearance doesn't follow the system's, but its colors can.
        _listeners.Add(system.AddObserver(new NSString("AppleInterfaceThemeChangedNotification"), _ => Views.Later(OnSystemLook)));
        _listeners.Add(NSApplication.SharedApplication.AddObserver("effectiveAppearance", NSKeyValueObservingOptions.New, _ => Views.Later(OnSystemLook)));
        _listeners.Add(NSLocale.Notifications.ObserveCurrentLocaleDidChange((_, _) => Views.Later(OnSystemTime)));
        _listeners.Add(NSColor.Notifications.ObserveSystemColorsChanged((_, _) => Views.Later(OnSystemLook)));
        _listeners.Add(NSWorkspace.SharedWorkspace.NotificationCenter.AddObserver(NSWorkspace.DisplayOptionsDidChangeNotification, _ => Views.Later(OnSystemLook)));
    }

    private void Listen()
    {
        if (_main is null)
        {
            ListenToAll();
        }

        _app.PreferencesChanged += UsePreferences;
        _actions.Changed += OnActionsChanged;
        _conversations.Chosen += c => Go(c, focusesBox: true);

        // A click opens a conversation at once. The arrow keys only look through the list.
        _conversations.Clicked += c => Go(c);
        _conversations.MiddleClicked += c => Views.Later(() => _actions.MiddleClick(c));
        _tabs.LeftTabs += FocusBox;
        _tabs.Chosen += c => Go(c, focusesBox: true);
        _tabs.MiddleClicked += c => Views.Later(() => _actions.MiddleClick(c));
        _tabs.MenuWanted = c => Menus.Of(_actions.ConversationMenu(c));
        if (_main is null)
        {
            _conversations.LetDrag((dragged, over, isAfter) => PlaceAt(dragged, over, isAfter) is var (beside, isBelow) ? (_tree.RowOf(beside), isBelow) : null, Drop);
            _conversations.DragEnded += OnDragEnded;
            _tabs.LetDrag(PlaceAt, Drop);
        }

        _people.Table.Pointed = point => _shown is { } here && _people.At(point) is var (person, _, place) ? new(here, person.Nick, place) : null;
        _people.Chosen += p => _actions.ChooseNick(p.Nick);
        _conversations.Table.MenuWanted = () => (_listMenu = (Menus.Of(_actions.ConversationMenu(_conversations.Selected, _tree, _conversations.Open)), false)).Menu;
        _listeners.Add(NSMenu.Notifications.ObserveDidBeginTracking((_, e) => OnListMenu(e.Notification.Object, isOpen: true)));
        _listeners.Add(NSMenu.Notifications.ObserveDidEndTracking((_, e) => OnListMenu(e.Notification.Object, isOpen: false)));
        _people.Table.MenuWanted = () => Menus.Of(_actions.PeopleMenu(_shown, [.. _people.AllSelected.Select(p => p.Nick)]));
        WatchPanes();
        _window.WindowShouldClose = window =>
        {
            if (_main is null && _app.Preferences.KeepsRunning)
            {
                CloseMain(wasFull: false);
            }
            else if (_main is null)
            {
                _ = RunAsync(ExitAsync());
            }
            else
            {
                CloseOwn();
            }

            return false;
        };
        _window.DidBecomeKey += (_, _) => OnFront();
        _window.DidResignKey += (_, _) =>
        {
            HoverCard.Hide(_window);
            _actions.ForgetKeys();
            _box.Writing.Suggestions.Hide();
        };
        if (_main is null)
        {
            _listeners.Add(Views.OnBackButton(_window, () => Go(_app.GoingBack())));
        }

        // Without the keyboard, it shows which conversation is open.
        _conversations.Table.Focused = isIn =>
        {
            if (!isIn)
            {
                Views.Later(() =>
                {
                    SelectShown();

                    // What was read while the user was in the list can go now.
                    FillIfUnread();
                });
                _sides.LaySoon();
            }
        };
        _people.Table.Focused = isIn =>
        {
            if (!isIn)
            {
                _sides.LaySoon();
            }
        };
        _listeners.Add(Views.OnKey(_window, OnKey));
        _listeners.Add(Views.OnCommandWheel(_window, _actions.Zoom));
    }

    /// <summary>What a pane tells of, while it is the one that is being made.</summary>
    private void ListenToPane()
    {
        var pane = _pane;
        pane.ClosePressed += () =>
        {
            if (pane.Shown is { } shown)
            {
                // The button goes too, and AppKit isn't done with it.
                Views.Later(() => _app.Splits.Close(shown));
            }
        };
        _box.Moved += () => In(pane, ShowPreview);
        _messages.PlaceChanged += () => In(pane, ShowJumps);
        _messages.Chosen += line =>
        {
            // Opening the menu can move the keyboard to the list. Make that pane current too.
            Enter(pane);
            _actions.ChooseMessage(line);
        };
        _messages.LinkOpened += (target, line) =>
        {
            if (pane.Shown is { } shown)
            {
                var home = ChatApp.HomeOf(shown, line);
                Views.Later(() => _ = RunAsync(_actions.OpenTargetAsync(target, line, home)));
            }
        };
        _messages.PictureOpened += picture => Views.Later(() => _actions.Enlarge(picture));
        _messages.OlderWanted += isAsked => _ = RunAsync(LoadOlderAsync(pane, isAsked));
        _box.Writing.Sending += _messages.Answering;
        _box.Writing.Sent += _messages.Answered;
        _box.View.TextDidChange += (_, _) => _answer.Typed();
        _box.Writing.Sending += _answer.Typed;
        var table = _messages.Rows.Table;
        table.AllSelected = _actions.SaySelected;
        table.Copied = () =>
        {
            if (pane.Messages.Selected is { } line)
            {
                _actions.CopySelected(line);
            }
        };

        // The list has nowhere of its own to put it.
        table.Pasted = () =>
        {
            _window.MakeFirstResponder(pane.Box.View);
            pane.Box.View.PasteAsPlainText(null);
        };
        table.MenuWanted = () =>
        {
            Enter(pane);
            return Menus.Of(_actions.MessageMenu(pane.Messages.Rows.Selected));
        };
    }

    /// <summary>The region or the switch for 24-hour time is another.</summary>
    private void OnSystemTime()
    {
        if (SystemTime.Follow(AppDelegate.Hours))
        {
            foreach (var window in All)
            {
                window.UsePreferences();
            }
        }
    }

    /// <summary>The system is dark or light now, or its contrast or its accent color is another.</summary>
    private void OnSystemLook()
    {
        var was = Theme.Colors;
        Theme.Use(_app.Preferences);
        _app.IsSystemDark = Theme.IsSystemDark;
        var opacity = Theme.OpacityOf(_app.Preferences);
        foreach (var window in All)
        {
            // Reduce transparency can change without any change in color.
            window._window.AlphaValue = opacity;
            if (was != Theme.Colors)
            {
                window.UsePreferences();
            }
        }
    }

    /// <summary>Keep the answer where it can be read, also when the status bar is off.</summary>
    private void ShowAnswer(string text)
    {
        _caption.Tell(Wording.Shorten(text.ReplaceLineEndings(" "), 300));
        _caption.ToolTip = text;
        _answer.Show(Environment.TickCount64);
        ShowBar();
    }

    /// <summary>Shows what was played, beside an answer that is still to be read.</summary>
    private void ShowSound(string text)
    {
        _sound.Tell(text.ReplaceLineEndings(" "));
        _soundUntil = Environment.TickCount64 + 5000;
        ShowBar();
    }

    private void ShowBar()
    {
        _status.Show(_app.Preferences.ShowsStatusBar, _window);
        _bar.Show(!_status.Hidden || _answer.IsShown || _soundUntil != 0, _window);
    }

    /// <summary>The buttons below the messages are only there while they lead somewhere.</summary>
    private void ShowJumps()
    {
        _toUnread.Title = _messages.UnreadText;
        foreach (var (button, isWanted) in new[] { (_toUnread, _messages.IsUnreadAway), (_toLatest, _messages.IsFarBack) })
        {
            if (!isWanted && IsIn(button))
            {
                // The keyboard would be nowhere.
                _messages.Focus();
            }

            button.Show(isWanted, _window);
        }
    }

    /// <summary>To the newest message: to read it with the keyboard, or on to writing with the mouse.</summary>
    private void GoToLatest()
    {
        _messages.Move(1_000_000);
        if (NSApplication.SharedApplication.CurrentEvent?.Type is NSEventType.LeftMouseUp or NSEventType.LeftMouseDown)
        {
            FocusBox();
        }
        else
        {
            _messages.Focus();
        }
    }

    private void OnActive()
    {
        // The program can be in front without a window, and then nobody reads.
        _app.IsActive = IsActive && All.Any(w => w._window.IsVisible);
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
        _updates.Tick();
        _outside.Update();
        if (_toOpen.Count > 0)
        {
            _ = RunAsync(OpenWaitingAsync());
        }

        StayAwake(_app.Preferences.KeepsAwake && _app.Networks.Any(n => n.IsConnected));
        foreach (var window in All)
        {
            window.TickHere();
        }
    }

    /// <summary>Asks the system not to go to sleep by itself, or no longer.</summary>
    private void StayAwake(bool isWanted)
    {
        if (isWanted)
        {
            _awake ??= NSProcessInfo.ProcessInfo.BeginActivity(NSActivityOptions.IdleSystemSleepDisabled, "Connected to a network");
        }
        else if (_awake is { } awake)
        {
            NSProcessInfo.ProcessInfo.EndActivity(awake);
            _awake = null;
        }
    }

    private void TickHere()
    {
        _panes.ForEach(p => p.Box.Writing.Tick());
        if (_main is null && _tree.IsOld())
        {
            _conversations.Refresh();
        }

        _panes.ForEach(p => p.Messages.CheckPlace());
        if (Front == this)
        {
            Measure();
        }

        if (_frameAt > 0 && Environment.TickCount64 - _frameAt > 1000)
        {
            ShowFrame(isShown: false);
        }

        if (_answer.MayHide(Environment.TickCount64))
        {
            _caption.Tell("");
            _caption.ToolTip = null;
            _answer.Hide();
            ShowBar();
        }

        if (_soundUntil > 0 && Environment.TickCount64 > _soundUntil)
        {
            _sound.Tell("");
            _soundUntil = 0;
            ShowBar();
        }
    }

    /// <summary>One frame that goes away again. Nothing blinks, which some people can't have.</summary>
    private void ShowFrame(bool isShown)
    {
        var content = _window.ContentView!;
        content.WantsLayer = true;
        if (content.Layer is { } layer)
        {
            layer.BorderColor = Theme.Attention.ToColor().CGColor;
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

    private void OnConversationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _listed!.Look();
        FillSoon();
    }

    private ListWatch? _listed;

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

        _listed ??= new ListWatch(_app, FillSoon);
        _listed.Look();
    }

    private void OnNetworkChanged(object? sender, PropertyChangedEventArgs e)
    {
        FillSoon();
        foreach (var window in All)
        {
            window.ShowState();
        }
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
                SettleWindows();
            });
        }
    }

    private void FillIfUnread()
    {
        if (_app.Preferences.TreeFilter == TreeFilter.Unread)
        {
            FillSoon();
        }
    }

    private void OnListMenu(NSObject? menu, bool isOpen)
    {
        if (menu is not null && menu == _listMenu.Menu)
        {
            _listMenu.IsOpen = isOpen;
            if (!isOpen)
            {
                FillIfUnread();
            }
        }
    }

    private void FillConversations()
    {
        if (_main is not null)
        {
            // A window of its own has no such list. Rows listen to their conversations, and would go on after it closed.
            return;
        }

        // Nothing goes from under the user while they are in the list, or in a menu that they opened there.
        _conversations.Fill(_app.Conversations, stays: _conversations.HasFocus || _listMenu.IsOpen);

        // Whoever moves through the list keeps their place in it.
        if (!_conversations.HasFocus && _shown is not null)
        {
            SelectShown();
        }

        FillTabs();
    }

    private void FillTabs() => _tabs.Fill(_tabs.View.Hidden ? [] : [.. _app.Conversations], _shown?.Buffer);

    private void SelectShown() => _conversations.Select(_shown is null ? null : _tree.RowOf(_shown.Buffer));

    // ---- What is shown.

    private void ShowConversation(Conversation? next, bool isQuiet = false)
    {
        if (_shown is { } old)
        {
            old.PropertyChanged -= OnConversationChanged;
            old.People.CollectionChanged -= OnPeopleChanged;
        }

        _shown = next;
        _shownNetwork = next?.Network;
        if (_main is null && _pane == _active)
        {
            _app.Splits.Put(next);
        }

        if (next is not null)
        {
            next.PropertyChanged += OnConversationChanged;
            next.People.CollectionChanged += OnPeopleChanged;
        }

        _box.Writing.Show(next);
        if (_messages.Shown != next?.Buffer)
        {
            _messages.Show(next?.Buffer);
            _pane.Around.Show(next?.Buffer);
        }

        ShowTopic();
        ShowTyping();
        ShowReply();
        if (_pane == _active)
        {
            ShowOpen(isQuiet);
        }
    }

    private void OnConversationChanged(object? sender, PropertyChangedEventArgs e) => _panes.FindAll(p => p.Shown == sender).ForEach(p => In(p, () => OnShownChanged(e)));

    private void OnShownChanged(PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Conversation.Topic):
                ShowTopic();
                break;
            case nameof(Conversation.TypingText):
                ShowTyping();
                break;
            case nameof(Conversation.TalkName):
                // What it is in can have another name with it.
                _pane.NameBox();
                _messages.ShowName();
                NamePanes();
                ShowState();
                break;
            case nameof(Conversation.ReplyingTo):
                ShowReply();
                break;
            case nameof(Conversation.Network) or nameof(Conversation.Name) or nameof(Conversation.IsIn):
                _shownNetwork = _shown!.Network;
                if (_main is not null)
                {
                    _app.Rename(_place, _shown.Buffer);
                }

                _messages.ShowName();
                NamePanes();
                ShowState();
                break;
        }
    }

    private void OnPeopleChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (sender != _active.Shown?.People)
        {
            // The nick list has those of the open conversation only.
            return;
        }

        if (!_isCounting)
        {
            // Many come and go at once in a netsplit.
            _isCounting = true;
            Views.Later(() =>
            {
                _isCounting = false;
                CountPeople();
            });
        }

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                _people.Replace(e.NewStartingIndex, 0, [.. e.NewItems!.Cast<Person>()]);
                break;
            case NotifyCollectionChangedAction.Remove:
                _people.Replace(e.OldStartingIndex, e.OldItems!.Count, []);
                break;
            default:
                _people.Fill([.. _active.Shown!.People]);
                break;
        }
    }

    /// <summary>The lists that the user wants here. How wide they are, and whether there is room, is for what they are in.</summary>
    private void ShowPeople()
    {
        var wants = (Tree: _main is null && _app.Preferences.ShowsConversations, People: _app.Preferences.ShowsPeople && _active.Shown?.Kind == ConversationKind.Channel);
        if ((!wants.Tree && IsIn(_conversations.Scroll)) || (!wants.People && IsIn(_peopleBox)))
        {
            // Before it goes away, or the keyboard would be nowhere.
            FocusBox();
        }

        CountPeople();
        _sides.Wants = wants;
        _sides.Lay();
    }

    private void CountPeople()
    {
        _count.Show(_app.Preferences.CountsPeople, _window);
        _count.StringValue = _active.Shown?.PeopleCount ?? "";
    }

    /// <summary>Hides a part. The keyboard in one that goes away moves to the message box, or it would be nowhere.</summary>
    private void Hide(NSView part)
    {
        var hadFocus = IsIn(part);
        part.Show(false, _window);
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
        if (_topic.Value != topic)
        {
            _topic.Value = topic;
        }

        if (_app.Preferences.ShowsTopic && topic.Length > 0)
        {
            _topicPart.Show(true, _window);
            _pane.FitTopic();
        }
        else
        {
            Hide(_topicPart);
        }
    }

    // Its line stays when it is empty, so that the messages don't jump.
    private void ShowTyping() => _typing.Tell(_shown?.TypingText ?? "");

    private void ShowReply()
    {
        var line = _shown?.ReplyingTo;
        _replyText.StringValue = line is null ? "" : $"Replying to {line.Sender}: {Wording.Shorten(line.ShownPlainText)}";
        _pane.NameBox();
        if (line is null)
        {
            Hide(_replyBar);
        }
        else
        {
            _replyBar.Show(true, _window);
        }
    }

    private void ShowState()
    {
        _window.Title = MorePages.TitleOf(_active.Shown);
        var status = MorePages.StatusOf(_app, _active.Shown);
        _status.Tell(status);

        // What plugins and scripts put there can be too long for it. The system gives the tip to VoiceOver as help, and that would say it all again.
        (_status.ToolTip, _status.AccessibilityHelp) = (_app.Extensions.StatusTexts.Count > 0 ? status : "", "");
        _panes.ForEach(p => p.ShowNick());
    }
}
