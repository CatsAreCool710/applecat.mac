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

using System.Globalization;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>What the user does in the window.</summary>
internal sealed partial class MainWindow
{
    public SettingsHost Host => new(_app, _actions.All)
    {
        Menus = _actions.Menus,
        Play = (sound, files, volume) => _outside.Player.Play(sound, files, volume),
        WhyNotSound = SoundPlayer.WhyNot,
        Devices = SoundDevices.Names,
        Fonts = static () => NSFontManager.SharedFontManager.AvailableFontFamilies,
        Traits = WindowTraits.ThickFocus | WindowTraits.LargeTargets | WindowTraits.Frame | WindowTraits.OnTop | WindowTraits.TitleBar | WindowTraits.SeeThrough,
        Voice = _speaker.Voices,
        HasSpelling = true,
        SystemHighContrast = NSWorkspace.SharedWorkspace.AccessibilityDisplayShouldIncreaseContrast,
        UpdatesItself = true,
        Tray = "Dock",
        Attention = "Have the icon in the _Dock bounce for alerts",
        Waiting = "Show how many wait _on the icon in the Dock",
        IconMenu = "the icon in the Dock",
        Switches = [.. AtLogin, new(LinksName, LinksLabel, Links.Read, Links.Write)],
    };

    private const string LinksName = "open_irc_links";
    private const string LinksLabel = "Open irc: _links in AppleCat";
    private SystemSwitch[] _switches = [];
    private LinkSwitch? _links;

    /// <summary>One for all windows, as macOS is asked once.</summary>
    private LinkSwitch Links => _main?.Links ?? (_links ??= new(() => Registration.OpensLinks(Start.Unusual(_folder)), () => Registration.AskForLinksAsync(Start.Unusual(_folder)), _app.Announcer.Answer));

    // The system starts it without saying where the data is, and so with the usual folder.
    private SystemSwitch[] AtLogin => Start.Unusual(_folder) is null ? [new("start_at_login", "_Start AppleCat when I log in", () => Registration.StartsAtLogin, Registration.SetStartsAtLogin)] : [];

    /// <summary>The same ones each time, as the menus ask them often.</summary>
    public IReadOnlyList<SystemSwitch> Switches => _switches.Length > 0 ? _switches : _switches = [.. AtLogin, new(LinksName, LinksLabel, Links.Read, Links.WriteAloud)];

    public bool IsOwnWindow => _main is not null;

    /// <summary>Not while its keys or its menu are still being looked at.</summary>
    public void CloseWindow() => Views.Later(() => _window.PerformClose(null));

    public TimeSpan DoubleClickTime => TimeSpan.FromSeconds(NSEvent.DoubleClickInterval);

    // ---- Keys.

    private bool OnKey(NSEvent pressed)
    {
        // Letters that are still being put together belong to the system's input method.
        if (_window.AttachedSheet is not null || _box.View.HasMarkedText)
        {
            return false;
        }

        if (KeyNames.From(pressed) is not { } keys)
        {
            return GoOnInBox(pressed);
        }

        if (keys.ToString() == "Escape" && HoverCard.Hide(_window))
        {
            return true;
        }

        if (_actions.HasBegun)
        {
            return _actions.Press(keys, pressed.IsARepeat);
        }

        switch (keys.ToString())
        {
            case "Escape":
                if (IsIn(_box.View) && _box.Writing.Suggestions.Hide())
                {
                    return true;
                }

                if (IsIn(_box.View) && _shown?.ReplyingTo is not null)
                {
                    _actions.CancelReply();
                }
                else
                {
                    FocusBox();
                    if (_shown is { } here)
                    {
                        // F3 still goes on from there.
                        Finding.Unmark(here);
                    }
                }

                return true;
            case "Ctrl+C" when _messages is { HasFocus: true, Selected: { } line }:
                _actions.CopySelected(line);
                return true;
            case "Up" or "Page up" when _messages is { HasFocus: true, IsAtTop: true }:
                _messages.AskForOlder();
                return true;
            case "Down" or "Page down" when _messages is { HasFocus: true, IsAtNewest: true }:
                // Nothing is newer.
                _app.OwnSound(SoundEvent.Edge);
                return true;
            case "Page up" or "Page down" when _messages.HasFocus:
                _messages.MovePage(keys.Key == "Page up" ? -1 : 1, _app.Preferences.ScrollsHalfPages);
                return true;
            case "Home" or "End" when _messages.HasFocus:
                _messages.Move(keys.Key == "Home" ? -1_000_000 : 1_000_000);
                return true;
            case "Shift+F10":
                return ShowMenu();
            default:
                // Option types letters and signs, which is what it is for in a text. Only keys that the user chose go first.
                return (!(IsIn(_box.View) && KeyNames.CanType(keys, pressed.Characters ?? "") && !KeyNames.IsChosen(_app.Preferences, keys)) && _actions.Press(keys, pressed.IsARepeat)) || GoOnInBox(pressed);
        }
    }

    /// <summary>What is typed in the messages is meant for the message box.</summary>
    private bool GoOnInBox(NSEvent pressed)
    {
        // AppKit gives keys such as the arrows letters of their own, from F700 on.
        if (!_messages.HasFocus || pressed.Characters is not { Length: > 0 } text || text[0] is <= ' ' or '\u007f' or (>= '\uF700' and <= '\uF8FF')
            || (pressed.ModifierFlags & (NSEventModifierMask.CommandKeyMask | NSEventModifierMask.ControlKeyMask)) != 0)
        {
            return false;
        }

        FocusBox();
        _box.Writing.GoOnWith(text);
        return true;
    }

    /// <summary>The menu of the list that has the keyboard. False where the control has its own.</summary>
    private bool ShowMenu()
    {
        switch (_window.FirstResponder)
        {
            case IRowTable list:
                list.ShowMenu();
                return true;
            case TabStrip.TabButton tab:
                tab.ShowMenu();
                return true;
            default:
                return false;
        }
    }

    public void ShowMessageMenu()
    {
        if (!_messages.HasFocus)
        {
            _messages.Focus();
        }

        ShowMenu();
    }

    // ---- Moving around.

    public void Go(Conversation? conversation, bool focusesBox = false, string? said = null)
    {
        if (conversation is null)
        {
            return;
        }

        conversation = conversation.Talk;
        if (focusesBox)
        {
            FocusBox();
        }

        if (conversation != _app.Current)
        {
            // Taken before it is opened, which marks it as read.
            Main._arriving = said ?? MorePages.SpokenOf(conversation);
            _app.Current = conversation;
        }

        if (Front != this)
        {
            Front.Present();
            Front.FocusBox();
        }
    }

    public void FocusBox() => _window.MakeFirstResponder(_box.View);

    public void FocusMessages() => _messages.Focus();

    public void GoToLine(ChatLine line)
    {
        Front.Present();
        Front._messages.GoTo(line, focuses: true);
    }

    public ChatLine? MoveMessage(int by) => _messages.Move(by);

    public (ChatLine? Line, string Problem) MoveTo(StepTo kind, bool isBack) => _messages.MoveTo(Shown!, kind, isBack);

    public string FitLists() => _sides.FitToNames();

    public void MoveArea(int by)
    {
        List<(NSView Area, Action Focus)> areas = [];
        if (_sides.Wants.Tree)
        {
            areas.Add((_conversations.Table, () => _sides.BringOut(isTree: true, _conversations.Focus)));
        }

        if (!_tabs.View.Hidden && _app.Preferences.ConversationTabs == TabPlace.Top)
        {
            areas.Add((_tabs.View, _tabs.Focus));
        }

        foreach (var pane in _area.Seen)
        {
            if (!pane.TopicPart.Hidden)
            {
                areas.Add((pane.Topic, () => _window.MakeFirstResponder(pane.Topic)));
            }

            areas.Add((pane.Messages.Rows.Table, pane.Messages.Focus));
            areas.Add((pane.Box.View, () => _window.MakeFirstResponder(pane.Box.View)));
        }

        if (_sides.Wants.People)
        {
            areas.Add((_people.Table, () => _sides.BringOut(isTree: false, () => _people.Focus())));
        }

        if (!_tabs.View.Hidden && _app.Preferences.ConversationTabs == TabPlace.Bottom)
        {
            areas.Add((_tabs.View, _tabs.Focus));
        }

        var at = areas.FindIndex(a => IsIn(a.Area));
        areas[at < 0 ? areas.FindIndex(a => a.Area == _box.View) : (at + by + areas.Count) % areas.Count].Focus();
    }

    public void LoadOlder() => _messages.AskForOlder();

    private Task LoadOlderAsync(ChatPane pane, bool isAsked) => pane.Shown is { } shown
        ? pane.Older.LoadAsync(shown, isAsked, async () =>
        {
            var stay = pane.Messages.Staying();
            var count = await Commands.LoadOlderAsync(_app, shown, says: isAsked);
            stay();
            return count;
        }, Say)
        : Task.CompletedTask;

    // ---- The message box.

    public void Insert(string text) => _box.Writing.InsertName(text);

    public void InsertAsIs(string text) => _box.Writing.GoOnWith(text);

    public void Format(char code, string name, string value = "")
    {
        _box.Writing.Format(code, name, value);
        FocusBox();
    }

    /// <summary>Files and pictures that were copied are sent. Text is for the message box itself.</summary>
    private bool Paste(ChatPane pane)
    {
        var where = pane.Shown;
        var board = NSPasteboard.GeneralPasteboard;
        if (Dropping.FilesOn(board) is { Count: > 0 } files)
        {
            _ = RunAsync(_actions.OfferAsync(where, files));
            return true;
        }

        if (Dropping.PictureOn(board) is { } picture)
        {
            _ = RunAsync(_actions.OfferPictureAsync(where, picture));
            return true;
        }

        return false;
    }

    public Task SendAsync() => RunAsync(_box.Writing.SendAsync());

    private void OnUploaded(Conversation where, string link)
    {
        Writing.AddTo(where, link);
        Say($"The link is in the message box{(where == _app.Current ? "" : " of " + where.Title)}");
    }

    // ---- Other windows.

    public void ShowText(string title, string text, bool startsAtEnd = false, IReadOnlyList<AppleCat.Irc.Text.TextSpan>? parts = null) =>
        TextWindow.Show(title, text, startsAtEnd, parts);

    public void ShowPages(Pages pages) => _ = new DialogWindow(_window, Say, _ => pages, isApart: true).ShowAsync();

    public void ShowSearch(Conversation where, string text) => _ = RunAsync(SearchAsync(where, text));

    public void ShowChannels(ChatNetwork network, string text) => _ = RunAsync(MorePages.ListChannelsAsync(this, network, text));

    public Task ShowSettingsAsync(string page = "") => MorePages.ShowSettingsAsync(this, Host, page, isApart: true);

    public Task SetUpAsync() => MorePages.SetUpAsync(this, Host);

    public Task BackUpAsync() => MorePages.BackUpAsync(this, _app);

    public Task InstallAsync(string package) => ExtensionPages.InstallAsync(this, _app, package);

    public async Task RestoreAsync()
    {
        if (await ScriptEditor.MayCloseAllAsync(this, static () => { }, _app) && await MorePages.RestoreAsync(this, _folder, ready => Start.Secrets(_folder, ready), _app.Settings.AgreedLimits))
        {
            Main.StartsAgain = true;
            await LeaveAsync();
        }
    }

    public async Task RestoreAsync(string path, string password)
    {
        await Backup.PrepareAsync(path, _folder, password, ready => Start.Secrets(_folder, ready), _app.Settings.AgreedLimits);
        Main.StartsAgain = true;

        // The command that asked for it tells first that it is ready.
        Views.Later(() => _ = LeaveAsync());
    }

    public IProgramUpdates Updates => _updates;

    public void ShowAbout() => About.Open(this, _app, _folder, Path.Combine(NSBundle.MainBundle.ResourcePath ?? "", "Licenses"));

    private async Task SearchAsync(Conversation where, string text)
    {
        if (await MorePages.SearchAsync(this, _app, where, text) is { } line)
        {
            GoToLine(line);
        }
    }

    private void OnWindowAsked(WindowRequest request, Conversation where, string text)
    {
        if (Front != this)
        {
            Front.OnWindowAsked(request, where, text);
            return;
        }

        switch (request)
        {
            case WindowRequest.View:
                if (RecentMessages.At(where, int.Parse(text, CultureInfo.InvariantCulture)) is { } viewed)
                {
                    _actions.View(viewed);
                }

                break;
            case WindowRequest.DebugReport:
                MorePages.ShowDebugReport(this, _app);
                break;
            case WindowRequest.Help:
                _actions.ShowCommands();
                break;
            case WindowRequest.Search:
                ShowSearch(where, text);
                break;
            case WindowRequest.ChannelList:
                ShowChannels(where.Network, text);
                break;
            case WindowRequest.Browse:
                _ = RunAsync(_actions.BrowseAsync(text));
                break;
            case WindowRequest.Copy:
                Copy(text, (text.Split('\n') is { Length: > 1 } lines ? $"Copied {lines.Length} lines" : "Copied " + text) + _app.CopyNotice(text));
                break;
            case WindowRequest.Settings:
                // Not while the command that asked for it is still running.
                Views.Later(() => _ = RunAsync(ShowSettingsAsync(text)));
                break;
        }
    }

    private async Task AskAboutCertificatesAsync()
    {
        // Only while the user is here: a question that takes the keyboard must not come out of nowhere.
        if (_isAsking || !IsActive || _leaving is not null)
        {
            return;
        }

        _isAsking = true;
        try
        {
            while (_certificates.TryDequeue(out var question))
            {
                await MorePages.AskAsync(Front, question);
            }
        }
        finally
        {
            _isAsking = false;
        }
    }

    /// <summary>Something that the user started. When it goes wrong, they are told.</summary>
    private async Task RunAsync(Task task)
    {
        try
        {
            await task;
        }
#pragma warning disable CA1031 // The user is told, and the program goes on.
        catch (Exception e)
#pragma warning restore CA1031
        {
            Failed(e);
        }
    }

    public void Failed(Exception problem)
    {
        ErrorLog.Write(problem);
        Say("Something went wrong: " + problem.Message);
    }

    /// <summary>
    /// Says a mistake that AppleCat got over, and that nobody waits for an answer about. The same one
    /// again and again is said only now and then.
    /// </summary>
    public void Survived(Exception problem)
    {
        ErrorLog.Write(problem);
        if (_leaving is null && (_survived.Text != problem.Message || Environment.TickCount64 - _survived.At > 30_000))
        {
            _survived = (problem.Message, Environment.TickCount64);
            Say("AppleCat error: " + problem.Message.Trim());
        }
    }

    /// <summary>AppleCat crashes, and nothing can stop that. What was said goes to the disk first. Any thread may call it.</summary>
    public void Rescue() => _app.Rescue(TimeSpan.FromSeconds(3));

    // ---- Leaving.

    /// <summary>Ends AppleCat, so that the version that was downloaded takes its place.</summary>
    private async Task UpdateNowAsync()
    {
        // Both the command and the update window have already asked about the editor and long texts.
        IsUpdating = true;
        _app.WillGoOn();
        await LeaveAsync();
    }

    public Task ExitAsync() => ExitAsync(logout: false);

    private async Task ExitAsync(bool logout)
    {
        if (_main is not null)
        {
            await _main.ExitAsync(logout);
        }
        else if (_leaving is null && !_isExiting)
        {
            _isExiting = true;
            try
            {
                if (!logout && IsAway && HasToAsk)
                {
                    // A question needs a window that it belongs to.
                    Present();
                }

                if ((logout || !HasToAsk || await AgreesAsync("Quit AppleCat?", yes: "Quit")) && await ScriptEditor.MayCloseAllAsync(this, Present, _app))
                {
                    await LeaveAsync();
                }
            }
            finally
            {
                _isExiting = false;
            }
        }
    }

    /// <summary>The user is being asked whether to exit. Command+Q once more doesn't ask again.</summary>
    private bool _isExiting;

    /// <summary>The user wants to be asked before AppleCat ends, and it is connected.</summary>
    public bool HasToAsk => _leaving is null && _app.Preferences.AsksBeforeExit && _app.Networks.Any(n => n.IsConnected);

    public void SayFormatting() => _box.Writing.SayFormatting();

    /// <summary>A reason to ask even when the user is logging out.</summary>
    public bool LosesChanges => ScriptEditor.NotKept().Count > 0 || _app.WhatClosingCutsOff() is not null;

    /// <summary>The menu of the icon in the Dock.</summary>
    public NSMenu? DockMenu() => Menus.Of([.. _actions.IconMenu(Present).Select(e => e.Entry)]);

    /// <summary>For Quit in the menu of the Dock, where another program can be in front.</summary>
    public void AskToExit(bool logout)
    {
        Present();
        _ = RunAsync(ExitAsync(logout));
    }

    public bool IsLeaving => _leaving is not null;

    public Task LeaveAsync() => _main?.LeaveAsync() ?? (_leaving ??= LeaveNowAsync());

    private async Task LeaveNowAsync()
    {
        try
        {
            foreach (var window in All)
            {
                window.KeepPlace();
            }

            ScriptEditor.KeepAll();
            _app.SaveSoon();
            foreach (var window in All)
            {
                window._window.OrderOut(null);
            }

            // Saying goodbye takes a moment, but a server that doesn't answer isn't waited for.
            await _app.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        }
#pragma warning disable CA1031 // Whatever goes wrong, a program without a window must not stay behind.
        catch (Exception e)
#pragma warning restore CA1031
        {
            ErrorLog.Write(e);
        }

        try
        {
            // A password that was typed just now may still be on its way to the keychain.
            await MacSecrets.SettledAsync(_app.Secrets).WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch (TimeoutException)
        {
            ErrorLog.Write("The keychain didn't answer before AppleCat closed, so the last passwords weren't saved");
        }

        await _outside.Player.FinishAsync();
        _left();
    }
}
