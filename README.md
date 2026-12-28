# AppleCat for the Mac

An IRC client that works as well with VoiceOver as without it. It is written in C#, with the Mac's own controls. Everything but what you see is in [AppleCat.Core](https://github.com/CatsAreCool710/applecat.core), which the [Windows version](https://github.com/CatsAreCool710/applecat.windows) and the [Linux version](https://github.com/CatsAreCool710/applecat.linux) use too, and IRC itself is in [AppleCat.Irc](https://github.com/CatsAreCool710/applecat.irc).

Status: **this app has never been built or run on a Mac.** It was written on another system, where its code is checked against Apple's interfaces, and where the parts that need no window are tested. Expect to fix things when it is first started. What has to be tried is listed [below](#not-tried).

## Building it

It needs a Mac with macOS 26.6 or later, Xcode 27.3, and the .NET 11 SDK. The app itself is meant for macOS 14 and later. Get it with its libraries, which are submodules:

```sh
git clone --recurse-submodules https://github.com/CatsAreCool710/applecat.mac
```

Then, in its folder:

```sh
dotnet workload install macos
dotnet build src/AppleCat.Mac
open src/AppleCat.Mac/bin/Debug/net11.0-macos/*/AppleCat.app
```

Off-the-Record needs libotr, for example from Homebrew: `brew install libotr`.

Settings, history and errors are kept in `~/Library/Application Support/AppleCat`. To keep them elsewhere, start it with `open -a AppleCat --args --data FOLDER`.

Passwords are encrypted in a file there, and the key is in your keychain. When the keychain can't be used, passwords are forgotten when AppleCat closes, and it says so.

## Using it

Conversations are on the left, messages with the message box below them in the middle, and the nick list on the right. F6 goes from one to the next. The commands, menus and settings are those of the Windows version, and F1 lists every command.

- Each message is one item of a list, with one sentence for VoiceOver.
- Shortcuts are the same as in Windows, with Command for Ctrl and Option for Alt. Command+Q, Command+H and Command+M belong to the Mac, so Command+Shift+M goes to the messages, Command+Shift+K to the last private chat, and Command+Shift+F to full screen. Control+Tab goes to the next conversation. Every shortcut can be changed.
- Where Option types a sign such as @ on your keyboard, it still does.
- Notifications have buttons to reply, to mark as read and to mute. The icon in the Dock shows how many mentions and private messages wait.
- It follows the dark or light appearance of the system, unless you choose one in the settings.
- The settings have a page for accessibility, with zoom, high contrast, bold text, shapes before nicks, larger buttons, a frame around the window for mentions, and the system's own voice.

What the Windows version has and this one doesn't: suggestions while you type, pictures of links inside the list of messages, icons for joins and other events, choosing the device for sounds, selecting several messages, and updates of AppleCat itself. A plugin can also be for some systems only, and AppleCat says so.

## Not tried

Nothing here has been seen or heard on a Mac:

- Building the app, its bundle with sounds and icon, signing, and starting it.
- VoiceOver: that a message is read once and as a whole, that announcements come in order and none is lost, and that lists, settings and questions read well.
- Every window: how it looks, light and dark, and in large text.
- Following new messages, and staying in place when older ones are loaded above.
- Conversations with a window of their own: that the menu bar and the keyboard follow the window in front, and that they are back after a restart.
- Dropping and pasting files and pictures. Being marked away when the screen is locked, or the Mac is not used for a while.
- Text that is only to read: that the arrows move through it, and nothing can be typed there.
- The message box: Return, Shift+Return, Tab, Up and Down, undo, spelling, letters with Option, and input methods.
- Shortcuts, menus, and the menu of an item, by keyboard, mouse and VoiceOver.
- The keychain, notifications and their buttons, sounds, the system's voice, the Dock.
- Starting at login, `irc:` links, and opening packages in the Finder.
- Windows of scripts and plugins that change while they are open, and pictures in a window.
- Hiding the list of conversations and showing it again, the compact window, and drawings made of letters.
- Sending with Command+Return, when Return is set to start a new line.
- Keeping the Mac awake while connected.
- Sleep and waking up, a second start, logging out while it runs, and starting again after a backup is restored.

Tested on other systems: the forms of the settings and dialogs, shortcuts and their names on a Mac, menus and what they do, how messages are put together, and how the message box behaves. The core has tests of its own.

## Tests

```sh
scripts/check.sh
```

This runs every check and test, and opens no window. It works on Windows and Linux too, where the app itself is only checked and not made.

See [CONTRIBUTING.md](CONTRIBUTING.md) for how it is put together, [docs/design.md](docs/design.md) for why, and [CHANGELOG.md](CHANGELOG.md) for what changed.

## Other people's work in it

- [.NET for macOS](https://github.com/dotnet/macios) by the .NET Foundation and Contributors, for using AppKit from .NET: MIT.

What is in AppleCat.Core is listed [there](applecat.core/README.md).

## How it is made

Much of AppleCat's code and text is written with AI coding tools, mainly Claude, directed by its maintainer, a programmer who uses a screen reader every day and decides what goes in and how it works. Changes are built and tested automatically before they are committed. The app was written without a Mac, and nobody has tried it on one yet. Encryption uses established libraries, and no ciphers of its own.

Even so, AI can get things wrong in ways that aren't obvious. If software made with AI isn't for you, that's completely fine, and no hard feelings.

## License

Copyright (C) 2026 Jeremiah Ticket.

AppleCat is free software under the [GNU General Public License](LICENSE), version 3 or, at your option, any later version. It comes without any warranty. The libraries and sounds that come with it have licenses of their own, listed above.
