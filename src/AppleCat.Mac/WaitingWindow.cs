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
namespace AppleCat.Mac;

/// <summary>What is there at the start while the keychain hasn't answered yet, as there is nothing else to show without passwords.</summary>
/// <param name="quit">Ends AppleCat.</param>
internal sealed class WaitingWindow(Action quit)
{
    private const string Text = "Waiting for the keychain";
    private NSWindow? _window;
    private bool _isWaiting;
    private bool _isOver;

    /// <summary>Whether the user is there to see it. When macOS opened AppleCat at login, nobody asked for its window.</summary>
    public bool IsWanted { get; private set; }

    /// <summary>The user opened AppleCat, or came to it.</summary>
    public void Want()
    {
        IsWanted = true;
        Show();
    }

    /// <summary>It takes long.</summary>
    public void Wait()
    {
        _isWaiting = true;
        Show();
    }

    public void Close()
    {
        _isOver = true;
        _window?.Close();
        _window = null;
    }

    /// <summary>Asks whether to try again, with the reason why it didn't work.</summary>
    public bool TriesAgain(string problem)
    {
        _isWaiting = false;
        if (!IsWanted)
        {
            return false;
        }

        using var alert = new NSAlert
        {
            AlertStyle = NSAlertStyle.Warning,
            MessageText = "Your saved passwords can't be read",
            InformativeText = problem + ".\n\nTry again asks the keychain once more. Without your passwords, AppleCat connects to your networks but can't log in where it needs one.",
        };
        alert.AddButton("Try again");
        alert.AddButton("Go on without them").KeyEquivalent = "\u001b";
        NSApplication.SharedApplication.Activate();
        return alert.RunModal() == (nint)(long)NSAlertButtonReturn.First;
    }

    private void Show()
    {
        if (!IsWanted || !_isWaiting || _isOver)
        {
            return;
        }

        if (_window is null)
        {
            var button = Views.Button("Quit AppleCat", quit);
            (button.KeyEquivalent, button.KeyEquivalentModifierMask) = ("q", NSEventModifierMask.CommandKeyMask);
            var all = Views.Column(12, Views.Label(Text), Views.Label("macOS may ask whether AppleCat's key may be used, or want the password of the keychain. AppleCat goes on when that is answered."), button);
            all.EdgeInsets = new(20, 20, 20, 20);
            _window = Views.Window("AppleCat", 420, 160, isResizable: false);

            // Closing it would leave AppleCat waiting with nothing to see.
            _window.StyleMask = NSWindowStyle.Titled;
            _window.ContentView!.Fill(all);
            _window.InitialFirstResponder = button;
            _window.Center();
        }

        _window.MakeKeyAndOrderFront(null);
        NSApplication.SharedApplication.Activate();

        // VoiceOver reads the title and the button by itself, and not the text.
        Speaker.Announce(Text, NSAccessibilityPriorityLevel.High);
    }
}
