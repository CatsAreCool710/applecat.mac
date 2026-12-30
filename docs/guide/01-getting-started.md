# Getting started

## Installing

AppleCat needs macOS 14 or later, on a Mac with Apple silicon or an Intel processor. It comes as [development builds](https://github.com/CatsAreCool710/applecat.mac/releases), which have the newest changes and may have bugs.

Download the disk image there. Checking a download, below, tells how to find out first whether it is really from there. Then open it. Drag AppleCat to the Applications folder, or copy it with Command+C and paste it there with Command+V, and open it from there.

At the first start, macOS says that it can't check who made AppleCat, because it isn't signed with a certificate from Apple. If you want to open it anyway, go to Privacy & Security in System Settings, and choose Open Anyway. This is needed once. Updates that AppleCat installs itself don't ask again.

AppleCat can only update itself in a folder that you may change. A copy that you [built yourself](https://github.com/CatsAreCool710/applecat.mac#building-it) is updated by building it again.

Off-the-Record needs libotr, such as from Homebrew: `brew install libotr`. Everything else is there.

If IRC itself is new to you, [IRC basics](irc-basics) explains the words and the few commands that everybody uses.

## Checking a download

GitHub signs which project, workflow and commit made each download, so you can find out whether a file is really from there before you open it. macOS can't tell you that, since AppleCat has no certificate from Apple. With the [GitHub CLI](https://cli.github.com), type this in Terminal, with the name of the file in place of `FILE`:

    gh attestation verify FILE --repo CatsAreCool710/applecat.mac --signer-workflow CatsAreCool710/applecat.mac/.github/workflows/dev.yml --source-ref refs/heads/dev

It says that the verification succeeded, or that it failed. When it failed, don't open the file.

That is for development builds. For a release, put `release.yml` in place of `dev.yml`, and `refs/heads/main` in place of `refs/heads/dev`.

## The first start

Setup asks for your nick, how AppleCat looks, and what it speaks and plays. It also asks whether to keep your messages on this computer, start AppleCat when you log in, and open `irc:` links in it. Nothing in it is final: Setup in the Help menu opens it again, and Settings (Command+Comma) has much more.

When the first notification comes, macOS asks whether AppleCat may show them. If your keychain is locked when there is a password to keep or to read, macOS asks for the password of the keychain.

## Joining a network

Networks (Command+N) lists the well-known ones. Choose one and press Enter to connect. For one that isn't there, choose Add.

When the list of networks is too long for you, Only networks that I use leaves out the rest, and so does `/set networks_used_only on`.

Then join a channel with Command+J, or by typing `/join #channel`. If you don't know any, Channel list in the Buffer menu shows what the network has.

## Finding your way

The main window has the list of buffers, which are the servers, channels and private chats that you have open, the messages, the message box and the nick list. F6 and Shift+F6 go from one to the next. Typing in the message list goes on in the message box, and Escape goes there too.

Option+1 opens the first buffer, Option+2 the second and so on. The [keyboard shortcuts](keys) have all of them.

In the list of buffers, each network has its buffers below it. Left puts them away, and Right shows them again. Enter or Space opens one, and typing its first letters finds it.

F1 opens this guide, and Command+F finds a part of it. Shift+F1 lists every command, as Commands in the Help menu does.

## Your account

Most networks let you register your nick, so that nobody else can use it. Register account, in the AppleCat menu, does that on the network you are in, and AppleCat logs in by itself from then on. Some networks send you an email that you have to confirm.

If you have an account already, open the network's settings and fill it in under Identity and login. Passwords are kept encrypted. [Updates and privacy](updates-privacy) says how.

## If something doesn't work

[Troubleshooting](troubleshooting) has the usual reasons, and how to report a problem. [With a screen reader](screen-readers) says what AppleCat does with VoiceOver.
