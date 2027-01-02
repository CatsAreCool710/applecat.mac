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

using System.Diagnostics;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Mac;

internal static class Program
{
    private static AppDelegate? _program;

    /// <summary>Nothing can stop AppleCat from ending now, so what was said goes to the disk first.</summary>
    private static void Crash(object what)
    {
        ErrorLog.Write(what.ToString() ?? "");
        try
        {
            _program?.Rescue();
        }
#pragma warning disable CA1031 // It ends either way, and the first mistake is the one to know.
        catch (Exception e)
#pragma warning restore CA1031
        {
            ErrorLog.Write(e);
        }
    }

    /// <summary>Someone who opened a program and sees nothing has to be told why.</summary>
    public static void Fail(Exception problem, string folder)
    {
        ErrorLog.Write(problem);
        CantStart($"{problem.Message}\n\nMore about it is in errors.log in {folder}.");
    }

    private static void CantStart(string reason)
    {
        using var alert = new NSAlert
        {
            AlertStyle = NSAlertStyle.Critical,
            MessageText = "AppleCat can't start",
            InformativeText = reason,
        };
        NSApplication.SharedApplication.Activate();
        alert.RunModal();
    }

    private static bool _isInitialized;

    /// <summary>A second time would be an error.</summary>
    private static void Init()
    {
        if (!_isInitialized)
        {
            _isInitialized = true;
            NSApplication.Init();
        }
    }

    /// <summary>Another one has the data folder and doesn't answer. That shows, and can be ended, instead of a start where nothing happens.</summary>
    private static bool WaitForOther(Func<bool> isSettled)
    {
        Init();
        NSApplication.SharedApplication.ActivationPolicy = NSApplicationActivationPolicy.Regular;
        using var alert = new NSAlert
        {
            MessageText = "Waiting for another AppleCat to close",
            InformativeText = "It has the same data folder open and doesn't answer. Two at once would spoil each other's files, so this one starts when that one has closed.",
        };
        alert.AddButton("Cancel");
        var isOver = false;
        Exception? problem = null;
        using var timer = NSTimer.CreateRepeatingTimer(0.3, _ =>
        {
            try
            {
                isOver = isOver || isSettled();
            }
            catch (IOException e)
            {
                problem = e;
            }

            if (isOver || problem is not null)
            {
                NSApplication.SharedApplication.StopModal();
            }
        });
        NSRunLoop.Main.AddTimer(timer, NSRunLoopMode.ModalPanel);
        NSApplication.SharedApplication.Activate();
        alert.RunModal();
        timer.Invalidate();
        alert.Window.OrderOut(null);
        return problem is null ? isOver : throw problem;
    }

    private static int Main(string[] args)
    {
        string folder;
        bool isChosen;
        List<string> links;
        StartOptions options;
        try
        {
            (folder, isChosen, links, options) = Start.Read(args);
        }
        catch (Exception e) when (e is FormatException or ArgumentException or IOException or NotSupportedException)
        {
            // Whoever typed it in Terminal reads it there.
            Console.Error.WriteLine(e.Message);
            NSApplication.Init();
            NSApplication.SharedApplication.ActivationPolicy = NSApplicationActivationPolicy.Regular;
            CantStart(e.Message);
            return 1;
        }

        if (options.AsksForHelp || options.AsksForVersion)
        {
            Console.WriteLine(options.AsksForHelp ? Start.Usage : "AppleCat " + ChatApp.Version);
            return 0;
        }

        try
        {
            if (options.Quits)
            {
                var isRunning = !options.IsTemporary && Directory.Exists(folder) && Quit(DataFolder.Real(folder));
                Console.WriteLine(isRunning ? "AppleCat is closing" : "AppleCat isn't running");
                return 0;
            }

            if (options is { IsTemporary: true, Folder: null })
            {
                folder = TemporaryData.Make();
            }

            Start.Make(folder);

            // From here on, a symbolic link to a folder is the same as the folder. One for one time is known by its path.
            folder = TemporaryData.IsOne(folder) ? folder : DataFolder.Real(folder);
            ErrorLog.Path = Path.Combine(folder, "errors.log");
            var instance = SingleInstance.Start(folder, links.FirstOrDefault() ?? (options.HasWishes ? options.ToText() : ""), wait: WaitForOther);
            if (instance is null)
            {
                // The one that is running comes to the front.
                foreach (var link in links.Skip(1))
                {
                    SingleInstance.Start(folder, link)?.Dispose();
                }

                return 0;
            }

            (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Usual) = (("Command", "Option"), KeyNames.Taken, KeyNames.Usual);
            KeyStyle.Kept = KeyNames.Kept;
            KeyStyle.HasAltGr = false;
            Init();
            FontLoader.Load();
            AppDomain.CurrentDomain.UnhandledException += static (_, e) => Crash(e.ExceptionObject);

            // What goes wrong in something that AppKit called. AppKit goes on after it, and so does AppleCat.
            ObjCRuntime.Runtime.MarshalManagedException += static (_, e) => _program?.Survived(e.Exception);

            // Everything that is waited for goes on here. .NET for macOS has one of its own in most cases.
            if (SynchronizationContext.Current is null)
            {
                SynchronizationContext.SetSynchronizationContext(new MainThread());
            }

            using var program = new AppDelegate(folder, instance, isChosen, options) { Items = [.. links.Select(link => (link, File.Exists(link)))] };
            _program = program;
            NSApplication.SharedApplication.Delegate = program;
            NSApplication.SharedApplication.Run();
            return 0;
        }
        catch (OperationCanceledException)
        {
            return 1;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Init();
            NSApplication.SharedApplication.ActivationPolicy = NSApplicationActivationPolicy.Regular;
            Fail(e, folder);
            return 1;
        }
    }

    /// <summary>Asks the one that is running to close. False when there is none.</summary>
    private static bool Quit(string folder)
    {
        using var none = SingleInstance.Start(folder, Start.QuitText);
        return none is null;
    }
}

/// <summary>Runs things on the main thread, one after the other.</summary>
internal sealed class MainThread : SynchronizationContext
{
    public override void Post(SendOrPostCallback d, object? state) => NSApplication.SharedApplication.BeginInvokeOnMainThread(() => d(state));

    public override void Send(SendOrPostCallback d, object? state) => NSApplication.SharedApplication.InvokeOnMainThread(() => d(state));

    public override SynchronizationContext CreateCopy() => this;
}

/// <summary>What the system tells the program: that it has started, what to open, and that it is to end.</summary>
/// <param name="isChosen">The folder was given at the start.</param>
/// <param name="options">What else was given.</param>
internal sealed class AppDelegate(string folder, SingleInstance instance, bool isChosen, StartOptions options) : NSApplicationDelegate
{
    private readonly WaitingWindow _waiting = new(static () => NSApplication.SharedApplication.Terminate(null));
    private MainWindow? _window;
    private NSObject? _activity;
    private bool _hasEnded;

    /// <summary>What to open was looked at. What comes later is looked at when it comes.</summary>
    private bool _hasBegun;
    private bool _isAsked;

    /// <summary>What to open once the window is there.</summary>
    private readonly List<string> _links = [];

    /// <summary>How the system writes an hour, which has the switch for 24 hours in it.</summary>
    public static string Hours => NSDateFormatter.GetDateFormatFromTemplate("j", 0, NSLocale.CurrentLocale) ?? "";

    /// <summary>What to open once everything is there.</summary>
    public List<(string Text, bool IsFile)> Items { get; init; } = [];

    public override void DidFinishLaunching(NSNotification notification)
    {
        var other = Items.Count > 0 && !isChosen ? Registration.PlaceOfLinks(folder) : null;
        var (here, away) = DataFolder.ToOpen(Items, other);
        Items.Clear();
        if (away.Count > 0)
        {
            if (here.Count == 0)
            {
                // The system started this copy only for links that belong to another folder.
                _hasEnded = true;
                instance.StopListening();
                instance.Dispose();
                OpenThere(other!, away);
                NSApplication.SharedApplication.Terminate(this);
                return;
            }

            OpenThere(other!, away);
        }

        _ = SystemTime.Follow(Hours);

        // The menu has its own entry for this, with keys that can be changed.
        NSUserDefaults.StandardUserDefaults.SetBool(false, "NSFullScreenMenuItemEverywhere");

        // Otherwise the system slows down programs that aren't in front, and servers would give up on us.
        _activity = NSProcessInfo.ProcessInfo.BeginActivity(NSActivityOptions.InitiatedAllowingIdleSystemSleep, "Staying connected");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            BeginInvokeOnMainThread(() => Survived(e.Exception.GetBaseException()));
        };
        _hasBegun = true;
        _links.AddRange(here);
        if (_links.Count > 0 || !(IsLogin || options.IsQuiet))
        {
            _waiting.Want();
        }

        _ = instance.ListenAsync(text => BeginInvokeOnMainThread(() => Called(text)));
        _ = OpenAsync();
    }

    /// <summary>Opens the window as soon as the passwords are there. Until then, nothing connects.</summary>
    private async Task OpenAsync()
    {
        try
        {
            var problem = Start.Finish(folder);
            var secrets = await KeychainWait.OpenAsync(() => Start.Secrets(folder), _waiting.Wait, _waiting.TriesAgain, TimeProvider.System);
            _waiting.Close();
            if (_hasEnded)
            {
                return;
            }

            _window = MainWindow.Open(folder, secrets, problem, End, options);
        }
#pragma warning disable CA1031 // Whatever it is, it has to be told.
        catch (Exception e)
#pragma warning restore CA1031
        {
            _waiting.Close();
            Program.Fail(e, folder);
            End();
            return;
        }

        _ = _window.BeginAsync(_links, options, isQuiet: _links.Count == 0 && !_waiting.IsWanted);
    }

    /// <summary>AppleCat was opened again while it was running, or a link was.</summary>
    private void Called(string text)
    {
        if (text == Start.QuitText)
        {
            NSApplication.SharedApplication.Terminate(this);
            return;
        }

        if (_window is not null)
        {
            _window.Called(text);
            return;
        }

        if (text.Length > 0 && !_links.Contains(text))
        {
            _links.Add(text);
        }

        _waiting.Want();
    }

    /// <summary>The system opened AppleCat when the user logged in, and nobody asked for its window.</summary>
    private static bool IsLogin => NSAppleEventManager.SharedAppleEventManager.CurrentAppleEvent is { } opened
        && opened.ParamDescriptorForKeyword(Code("prdt"))?.EnumCodeValue() == Code("lgit");

    /// <summary>The system ends every program, because the user logs out, restarts or shuts down. A question would stop that.</summary>
    internal static bool IsLogout(NSAppleEventDescriptor? quit) =>
        (quit?.AttributeDescriptorForKeyword(Code("why?")) ?? quit?.ParamDescriptorForKeyword(Code("why?"))) is { } why
        && (LogoutReasons.Contains(why.EnumCodeValue()) || LogoutReasons.Contains(why.TypeCodeValue));

    /// <summary>Quit all, log out, log out at once, restart and shut down, with or without the system's own question before.</summary>
    private static readonly uint[] LogoutReasons = [.. new[] { "quia", "logo", "rlgo", "rrst", "rsdn", "rest", "shut" }.Select(Code)];

    /// <summary>The four letters by which the system calls something in its events.</summary>
    private static uint Code(string letters) => letters.Aggregate(0u, (sum, letter) => (sum << 8) | letter);

    /// <summary>Something went wrong that AppleCat got over.</summary>
    public void Survived(Exception problem)
    {
        if (_window is null)
        {
            ErrorLog.Write(problem);
        }
        else
        {
            _window.Survived(problem);
        }
    }

    /// <summary>AppleCat crashes.</summary>
    public void Rescue() => _window?.Rescue();

    /// <summary>Links, and packages that were opened in the Finder. It can come before the start is done.</summary>
    public override void OpenUrls(NSApplication application, NSUrl[] urls)
    {
        foreach (var url in urls)
        {
            if ((url.IsFileUrl ? url.Path : url.AbsoluteString) is { } text)
            {
                Items.Add((text, url.IsFileUrl));
            }
        }

        if (!_hasBegun)
        {
            return;
        }

        var other = Registration.PlaceOfLinks(folder);
        var (here, away) = DataFolder.ToOpen(Items, other);
        Items.Clear();
        foreach (var text in here)
        {
            Called(text);
        }

        if (away.Count > 0)
        {
            OpenThere(other!, away);
        }
    }

    /// <summary>Has the AppleCat with another data folder open links. It starts for that, or takes them from the one that does.</summary>
    private static void OpenThere(string other, IEnumerable<string> links)
    {
        using var there = Process.Start("/usr/bin/open", ["-n", "-a", NSBundle.MainBundle.BundlePath, "--args", "--data", other, .. links.SelectMany(l => new[] { "--link", l })]);
    }

    /// <summary>The icon in the Dock was clicked.</summary>
    public override bool ApplicationShouldHandleReopen(NSApplication sender, bool hasVisibleWindows)
    {
        if (_window is null && !_hasEnded)
        {
            _waiting.Want();
        }

        if (_window is null || _window.IsLeaving)
        {
            return false;
        }

        if (hasVisibleWindows && !_window.IsAway)
        {
            // The system brings the one to the front that was there last.
            return true;
        }

        _window.Present();
        return false;
    }

    /// <summary>What the menu of the icon in the Dock has besides what macOS puts there. It is asked for whenever that opens.</summary>
    public override NSMenu ApplicationDockMenu(NSApplication sender) => _dockMenu = (_window is { IsLeaving: false } window ? window.DockMenu() : null) ?? new NSMenu();

    /// <summary>Kept for as long as macOS shows it.</summary>
    private NSMenu? _dockMenu;

    /// <summary>From the Dock, or because the user logs out. It waits until everything is saved.</summary>
    public override NSApplicationTerminateReply ApplicationShouldTerminate(NSApplication sender)
    {
        if (_window is null && !_hasEnded)
        {
            // It still waits for the keychain. Nothing was changed yet.
            _hasEnded = true;
            Start.Keychain.Stop();
            _waiting.Close();
            instance.StopListening();
            instance.Dispose();
        }

        if (_hasEnded || _window is null)
        {
            return NSApplicationTerminateReply.Now;
        }

        var logout = IsLogout(NSAppleEventManager.SharedAppleEventManager.CurrentAppleEvent);
        if (Closing.Asks(logout, _window.HasToAsk, _window.LosesChanges))
        {
            // While the system waits for an answer, it lets nothing else happen here. So it is no for now, and
            // after a yes from the user AppleCat ends by itself.
            _window.AskToExit(logout);
            return NSApplicationTerminateReply.Cancel;
        }

        _isAsked = true;
        _ = _window.LeaveAsync();
        return NSApplicationTerminateReply.Later;
    }

    public override bool SupportsSecureRestorableState(NSApplication application) => true;

    /// <summary>Everything is saved. After this, the system ends the program at once.</summary>
    private void End()
    {
        _hasEnded = true;
        Start.Keychain.Stop();
        instance.StopListening();
        if (_activity is not null)
        {
            NSProcessInfo.ProcessInfo.EndActivity(_activity);
        }

        _window?.Dispose();
        instance.Dispose();
        if (_window?.IsUpdating == true)
        {
            // A second copy may have started while the first was closing.
            if (!MainWindow.AnotherCopy())
            {
                _window.Replace();
            }
        }
        else if (_window?.StartsAgain == true)
        {
            using var again = Process.Start("/usr/bin/open", ["-n", "-a", NSBundle.MainBundle.BundlePath, "--args", "--data", folder]);
        }
        else if (TemporaryData.IsOne(folder) && TemporaryData.Delete(folder) is { } problem)
        {
            Console.Error.WriteLine($"{folder} couldn't be deleted: {problem.Message}");
        }

        if (_isAsked)
        {
            NSApplication.SharedApplication.ReplyToApplicationShouldTerminate(true);
        }
        else
        {
            NSApplication.SharedApplication.Terminate(this);
        }
    }
}
