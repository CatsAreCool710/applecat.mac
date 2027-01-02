# AppleCat for the Mac

An IRC client that works as well with VoiceOver as without it. It is written in C#, with the Mac's own controls. Everything but what you see is in [AppleCat.Core](https://github.com/CatsAreCool710/applecat.core), which the [Windows version](https://github.com/CatsAreCool710/applecat.windows) and the [Linux version](https://github.com/CatsAreCool710/applecat.linux) use too, and IRC itself is in [AppleCat.Irc](https://github.com/CatsAreCool710/applecat.irc).

## Installing

There is no finished release yet, only [development builds](https://github.com/CatsAreCool710/applecat.mac/releases), made from every change that passes the tests. They may break. Each is for Macs with Apple silicon and with Intel processors, and for macOS 14 and later.

Under **Assets**, download **AppleCat for the Mac (disk image)**, the file ending in `.dmg`, open it, and drag AppleCat to Applications. macOS says at the first start that it can't check who made the app, because it isn't signed with a certificate from Apple. If you want to open it anyway, choose Open Anyway in System Settings under Privacy & Security. After that, AppleCat updates itself when you choose that. You can also [build it](#building-it) yourself.

GitHub signs which repository, workflow, and commit made each download. To check one, with the GitHub CLI:

```sh
gh attestation verify FILE --repo CatsAreCool710/applecat.mac \
    --signer-workflow CatsAreCool710/applecat.mac/.github/workflows/dev.yml \
    --source-ref refs/heads/dev
```

A release is made from `main`: for that, the workflow is `release.yml`, and the ref is `refs/heads/main`.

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

With another Xcode the build stops and says which one it wants. Xcode 26.6 works too, with `-p:ValidateXcodeVersion=false` after `dotnet build`.

Off-the-Record needs libotr, for example from Homebrew: `brew install libotr`.

Settings, history and errors are kept in `~/Library/Application Support/AppleCat`. To keep them elsewhere, start it with `open -n -a AppleCat --args --data FOLDER` or `open -n -a AppleCat --args --data=FOLDER`, with the whole path of the folder. Without `-n`, macOS only brings an AppleCat that is running to the front. Give one folder at a time and put quotes around a path that contains spaces. If the folder is missing from the command or you mistype an option, AppleCat explains the mistake and quits.

Passwords are encrypted in a file there, and the key is in your keychain. AppleCat gets it with `/usr/bin/security`, a program of macOS that stays the same, so macOS doesn't ask again after each update or build. Your other programs could get the key in the same way without a question, as on Windows, so this protects your passwords from other people and in copies of the file, and not from a program that you run. When the keychain can't be used, passwords are forgotten when AppleCat closes, and it says so.

## Using it

On most Mac keyboards, hold Fn (Globe) with the F keys, or turn on Use F1, F2, etc. keys as standard function keys in System Settings, Keyboard, Keyboard Shortcuts, Function Keys.

Buffers are on the left, messages with the message box below them in the middle, and the nick list on the right. F6 or Command+Option+N goes from one to the next. F1 opens the guide, and Shift+F1 lists every command.

- Each message is one item of a list, with one sentence for VoiceOver.
- Shortcuts are made with Command and Option. Command+Q, Command+H and Command+M do what they do in every program, so Command+Shift+M goes to the messages, Command+D to the last private chat, Command+Option+K to the last viewed buffer, and Command+Shift+F to full screen. Control+Tab goes to the next buffer. Every shortcut can be changed.
- Where Option types a sign such as @ on your keyboard, it still does.
- Notifications have buttons to reply, to mark as read and to mute. The icon in the Dock shows how many mentions and private messages wait.
- It follows the dark or light appearance of the system, unless you choose one in the settings. Color themes, one for day and one for night if you like, an accent color and every single color are on the Colors tab of its Appearance page. Nicks and networks can have colors of your own.
- Below the message box are buttons for formatting, color and emoji, which are two groups with the arrow keys inside. Tab reaches them when Keyboard navigation is on in the settings of macOS, and all of it is in the Edit menu too. Buffers can be tabs, or up to four beside each other, and pictures of people can be shown.
- The settings have a page for accessibility, with zoom, high contrast, bold text, shapes before nicks, larger buttons, a frame around the window for mentions, and a fallback voice for when VoiceOver is off.
- It can keep running when its window is closed. A click on its icon in the Dock brings the window back.
- Help, Check for updates looks for a newer version, shows what is new, and installs it if you want that.

The [guide](docs/guide/01-getting-started.md) has more. In AppleCat, F1 opens it.

## Getting help

Report a problem on [GitHub](https://github.com/CatsAreCool710/applecat.mac/issues). You can also ask in [#applecat on irc.stormux.org](ircs://irc.stormux.org:6697/applecat). The channel is public. Don't post passwords there.

## Tests

```sh
scripts/check.sh
```

This runs every check and test, and opens no window. It works on Windows and Linux too, where the app itself is only checked and not made.

See [CONTRIBUTING.md](CONTRIBUTING.md) for how it is put together, [docs/design.md](docs/design.md) for why, and [CHANGELOG.md](CHANGELOG.md) for what changed.

## Other people's work in it

- [.NET for macOS](https://github.com/dotnet/macios) by the .NET Foundation and Contributors, for using AppKit from .NET: MIT.
- [Concentus](https://github.com/lostromb/concentus) by the Xiph.Org Foundation, Skype Limited, Logan Stromberg and others, for opus files: BSD 3-Clause.
- [Concentus.OggFile](https://github.com/lostromb/concentus.oggfile) by Logan Stromberg and Andrew Ward, for opus files: MIT.
- [NVorbis](https://github.com/NVorbis/NVorbis) by Andrew Ward, for ogg files: MIT.

What is in AppleCat.Core is listed [there](applecat.core/README.md).

## How it is made

Much of AppleCat's code and text is written with AI coding tools, mainly Claude, directed by its maintainer, a programmer who uses a screen reader every day and decides what goes in and how it works. Changes are built and tested automatically before they are committed. Encryption uses established libraries, and no ciphers of its own.

Even so, AI can get things wrong in ways that aren't obvious. If software made with AI isn't for you, that's completely fine, and no hard feelings.

## License

Copyright (C) 2026 Jeremiah Ticket.

AppleCat is free software under the [GNU General Public License](LICENSE), version 3 or, at your option, any later version. It comes without any warranty. The libraries and sounds that come with it have licenses of their own, listed above.
