# Getting started

## Installing

AppleCat needs macOS 14 or later, on a Mac with Apple silicon or an Intel processor. It comes as [development builds](https://github.com/CatsAreCool710/applecat.mac/releases), which have the newest changes and may have bugs.

Under **Assets**, download **AppleCat for the Mac (disk image)**, the file ending in `.dmg`. Checking a download, below, tells how to find out first whether it is really from there. Then open it. Drag AppleCat to the Applications folder, or copy it with Command+C and paste it there with Command+V, and open it from there.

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

Settings stays beside the chat. Command+Comma brings that window back to the front. Choose OK to keep your changes or Cancel to leave them. Until you quit AppleCat, Settings opens at the page and tab you last used.

If most networks would refuse your nick, Setup asks whether to use it anyway. Changing your nick here changes it for the next connection on every network that used the old one. Networks with a nick of their own keep it.

After Setup, macOS asks whether AppleCat may show notifications. If you say no, AppleCat turns its own setting for them off too. If your keychain is locked when there is a password to keep or to read, macOS asks for the password of the keychain.

## Joining a network

Networks (Command+N) lists the well-known ones. Choose one and press Return to connect. For one that isn't there, choose Add.

When the list of networks is too long for you, Only networks that I use leaves out the rest, and so does `/set networks_used_only on`.

Then join a channel with Command+J, or by typing `/join #channel`. If you don't know any, Channel list in the Buffer menu shows what the network has.

## Finding your way

On most Mac keyboards, hold Fn (Globe) with the F keys, or turn on Use F1, F2, etc. keys as standard function keys in System Settings, Keyboard, Keyboard Shortcuts, Function Keys.

The main window has the list of buffers, which are the servers, channels and private chats that you have open, the messages, the message box and the nick list. F6 or Command+Option+N moves to the next pane. Shift+F6 or Command+Option+P moves back. Typing in the message list goes on in the message box, and Escape goes there too. From the message box, Shift+Tab goes to the messages, and Tab, when there is nothing to complete, goes to the nick list. When the formatting bar is shown and Keyboard navigation is on in the settings of macOS, Tab goes there first.

Option+1 opens the first buffer, through Option+0 for the tenth. Command+Option with the same keys takes you to buffers 11 to 20. The [keyboard shortcuts](keys) have all of them.

In the list of buffers, each network has its buffers below it. Left puts them away, and Right shows them again. Return or Space opens one, and typing its first letters finds it.

F1 opens this guide, and Command+F finds a part of it. Shift+F1 lists every command, as Commands in the Help menu does.

## Your account

Most networks let you register your nick, so that nobody else can use it. Register account, in the AppleCat menu, does that on the network you are in, and AppleCat logs in by itself from then on. Some networks send you an email that you have to confirm.

If you have an account already, open the network's settings and fill it in under Identity and login. Passwords are kept encrypted. [Updates and privacy](updates-privacy) says how.

## If something doesn't work

[Troubleshooting](troubleshooting) has the usual reasons, and how to report a problem. [With a screen reader](screen-readers) says what AppleCat does with VoiceOver.

## Start options

You can tell AppleCat what to do when it starts, in Terminal:

- `--connect Libera` connects to that network, or to an address such as `irc.example.org:6697`. `-c` is the same.
- `--join cats` joins #cats there, for this time only.
- `--nick ann` uses that nick, for this time only. In a new data folder, it is kept. `-n` is the same.
- `--command "/away lunch"` runs a command after that. You can give it more than once.
- `--no-connect` doesn't connect to any network by itself, and `--no-scripts` loads no scripts and plugins.
- `--temp` starts with new settings and no history, and deletes them when AppleCat closes.
- `--data FOLDER` keeps settings, history and passwords in that folder. Give its whole path, such as `~/Chats`. AppleCat for the terminal, applecat-cli, has a folder of its own. Don't give both the same one: they don't share saved passwords, and only one can run with it at a time. To take everything along, make a backup with your passwords in one and restore it in the other.
- `--quiet` starts without a window.
- `--quit` closes the AppleCat that is running.
- `--version` says which version it is, and `--help` lists all of these.

For example, this has a data folder of its own, and goes to the channel each time:

    open -n -a AppleCat --args --data ~/Chats --connect irc.example.org --join help

To read what `--help` says, start the program inside the app:

    /Applications/AppleCat.app/Contents/MacOS/AppleCat --help

When AppleCat is running already, it does what the options say.

## Removing AppleCat

In Settings, turn off Start AppleCat when I log in. If AppleCat opens irc: links, choose another program for them. Quit AppleCat with Command+Q, then move it from Applications to the Trash.

Your settings and saved history stay in ~/Library/Application Support/AppleCat. To find Library, hold Option and open the Go menu in the Finder. Open Application Support. Delete the AppleCat folder only if you want to lose all those settings and messages. Emptying the Trash makes that permanent.

If you chose a different data folder at startup, look there instead. Text logs stay in the folder you chose for them, usually AppleCat logs in Documents. Files you received stay where you saved them, usually in Downloads.
