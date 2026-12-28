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
    private static int Main(string[] args)
    {
        var folder = Start.Folder(args);
        try
        {
            Start.Make(folder);
            ErrorLog.Path = Path.Combine(folder, "errors.log");
            var links = Start.Links(args);
            var instance = SingleInstance.Start(folder, links.FirstOrDefault() ?? "");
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
            KeyStyle.HasAltGr = false;
            NSApplication.Init();
            AppDomain.CurrentDomain.UnhandledException += static (_, e) =>
            {
                if (e.ExceptionObject is Exception problem)
                {
                    ErrorLog.Write(problem);
                }
            };

            // Everything that is waited for goes on here. .NET for macOS has one of its own in most cases.
            if (SynchronizationContext.Current is null)
            {
                SynchronizationContext.SetSynchronizationContext(new MainThread());
            }

            using var program = new AppDelegate(folder, instance, args.Contains("--data")) { Links = links };
            NSApplication.SharedApplication.Delegate = program;
            NSApplication.SharedApplication.Run();
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            Console.Error.WriteLine("AppleCat can't start: " + e.Message);
            return 1;
        }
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
internal sealed class AppDelegate(string folder, SingleInstance instance, bool isChosen) : NSApplicationDelegate
{
    private MainWindow? _window;
    private NSObject? _activity;
    private bool _hasEnded;
    private bool _isAsked;

    /// <summary>What to open once everything is there.</summary>
    public List<string> Links { get; init; } = [];

    public override void DidFinishLaunching(NSNotification notification)
    {
        if (Links.Count > 0 && !isChosen && Registration.FolderForLinks is { } other && other != folder)
        {
            // The system started this one for a link, and links belong to another folder. The one there takes it.
            _hasEnded = true;
            instance.StopListening();
            instance.Dispose();
            using var there = Process.Start("/usr/bin/open", ["-n", "-a", NSBundle.MainBundle.BundlePath, "--args", "--data", other, .. Links.SelectMany(l => new[] { "--link", l })]);
            NSApplication.SharedApplication.Terminate(this);
            return;
        }

        // The menu has its own entry for this, with keys that can be changed.
        NSUserDefaults.StandardUserDefaults.SetBool(false, "NSFullScreenMenuItemEverywhere");

        // Otherwise the system slows down programs that aren't in front, and servers would give up on us.
        _activity = NSProcessInfo.ProcessInfo.BeginActivity(NSActivityOptions.InitiatedAllowingIdleSystemSleep, "Staying connected");
        TaskScheduler.UnobservedTaskException += (_, e) => ErrorLog.Write(e.Exception);
        try
        {
            _window = MainWindow.Open(folder, End);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            using var alert = new NSAlert { AlertStyle = NSAlertStyle.Critical, MessageText = "AppleCat can't start", InformativeText = e.Message };
            alert.RunModal();
            End();
            return;
        }

        _ = _window.BeginAsync(Links);
        _ = instance.ListenAsync(text => BeginInvokeOnMainThread(() => _window.Called(text)));
    }

    /// <summary>Links, and packages that were opened in the Finder. It can come before the start is done.</summary>
    public override void OpenUrls(NSApplication application, NSUrl[] urls)
    {
        foreach (var url in urls)
        {
            var text = url.IsFileUrl ? url.Path : url.AbsoluteString;
            if (text is null)
            {
                continue;
            }

            if (_window is null)
            {
                Links.Add(text);
            }
            else
            {
                _window.Called(text);
            }
        }
    }

    /// <summary>The icon in the Dock was clicked.</summary>
    public override bool ApplicationShouldHandleReopen(NSApplication sender, bool hasVisibleWindows)
    {
        if (_window is null || _window.IsLeaving)
        {
            return false;
        }

        if (hasVisibleWindows)
        {
            // The system brings the one to the front that was there last.
            return true;
        }

        _window.Present();
        return false;
    }

    /// <summary>From the Dock, or because the user logs out. It waits until everything is saved.</summary>
    public override NSApplicationTerminateReply ApplicationShouldTerminate(NSApplication sender)
    {
        if (_hasEnded || _window is null)
        {
            return NSApplicationTerminateReply.Now;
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
        instance.StopListening();
        if (_activity is not null)
        {
            NSProcessInfo.ProcessInfo.EndActivity(_activity);
        }

        _window?.Dispose();
        instance.Dispose();
        if (_window?.IsUpdating == true)
        {
            _window.Replace();
        }
        else if (_window?.StartsAgain == true)
        {
            using var again = Process.Start("/usr/bin/open", ["-n", "-a", NSBundle.MainBundle.BundlePath, "--args", "--data", folder]);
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
