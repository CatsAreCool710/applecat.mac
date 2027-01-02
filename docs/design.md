# Design

Why AppleCat for the Mac is built the way it is. The [README](../README.md) says what it does, and [CONTRIBUTING](../CONTRIBUTING.md) how to work on it. What all versions share is described in the core.

Bugs and versions named here were looked up on 26 December 2026.

## Aims

- **As good with VoiceOver as without it,** and good to look at too.
- **The same AppleCat as in Windows:** the same commands, settings, words and files. Only what is around them differs.
- **At home on the Mac:** its menus, keys, folders, keychain, notifications and voice, and its way of installing and updating.

## The toolkit: AppKit

The choice is the Mac's own AppKit, with .NET's bindings for it. VoiceOver is made for these controls, and what they tell it is what people know from every other program.

What speaks for it:

- Text boxes, lists, menus, sheets and check boxes are complete for VoiceOver and braille without any work of ours.
- A row of a list can be one element with one text, whatever is drawn in it.
- Programs can have text announced, which goes to speech and braille.
- The bindings are made and kept up by Microsoft together with .NET itself.

What to look out for:

- An announcement from a window that isn't in front is dropped ([Mozilla 1888310](https://bugzilla.mozilla.org/show_bug.cgi?id=1888310)), so ours come from the program and not from a window.
- Announcements can cut each other off, and nothing says when one was finished ([Apple's forum](https://developer.apple.com/forums/thread/709501)). So what comes within a moment is said together, with high priority.
- The bindings fail when the order of the parts within an element is overridden, as they give it another type than it has ([26846](https://github.com/dotnet/macios/issues/26846)). So `OrderedWindow` sets it by the name of the property. That order is a list of what there was when it was made. Show and hide parts of the main window with `Views.Show` and texts with `Views.Tell`, which have it made again on the next turn of the run loop.
- The app can only be made on a Mac with the matching Xcode.

How it is used here:

- **What is in a window is written once,** in `AppleCat.Forms`, which knows no toolkit: fields, pages, menus and shortcuts. AppKit only shows it, as GTK does on Linux.
- **Lists are table views** with one column, which only have the rows that are in sight, so thousands of messages stay quick.
- **Questions are sheets** on the window they belong to. Settings and text to read have windows of their own, which can stay open beside the chat.
- **What is only to read is a web page,** where it has headings and links: the guide, the commands, what is new, pages of scripts. VoiceOver is good at those. The system's WebKit shows them without page scripts and without the network, and a link goes to AppleCat, which opens it as any other.
- **Tabs are AppKit's,** and Control+Tab says the name of the tab it goes to.
- **Command stands for Ctrl and Option for Alt.** Settings keep the names of Windows, so a backup works on every system. The window looks at the keys before the menus do, because the user can change them.
- **A window lets go of its views after it closes.** AppKit still uses them during the close. On the next turn, detach the content view and stop the lists listening to their rows. A removed split and the pages of a dialog that were out of sight do the same. AppKit can still own parts of a control, and other windows can share pictures, colors and fonts, so leave those to their owners.
- **A buffer can have a window of its own.** The window in front decides which buffer is the open one, and the menu bar belongs to that window.
- **Text that is only to read can be "edited",** but every change is refused. Otherwise a text view has no caret, and the arrows only scroll.
- **Whether the screen is locked** comes from a notice that the system sends to all programs, but doesn't document. If it ever stops, nobody is set away by it, and nothing else changes.
- **The controls have the system's colors** until the user has a color theme, a color of their own or high contrast. Then `Painting` tells each kind of control the user's, as AppKit has no way to say it once for all. Text is always made readable on what it is on: 4.5 to 1, or 7 to 1 with high contrast or the system's Increase contrast.
- **Which color the system has** comes from the app's own appearance, or from the system's settings while AppleCat has another. That such a setting changed is told to all programs, but isn't documented. If it ever stops, the colors follow at the next start.
- **The selected message is drawn by us,** with an outline while the list has the keyboard. The system's own selection would cover the colors in it.
- **Only pictures move.** Reduce motion stops animated pictures in messages, profiles and the picture window.
- **How a message will look is above the box and not in it.** The box keeps plain text, which VoiceOver and the undo of the system know. The line can't have the keyboard, and VoiceOver doesn't come across it.
- **The buttons for formatting are segmented controls,** which have the arrow keys, the states and the names of their parts from the system. One has the styles, which stay on, and one what opens a window.
- **Tabs of buffers are buttons in a group of tabs.** AppKit's own tabs open what the arrow keys go to, and that would mark each buffer as read on the way.
- **What comes up at a nick** is only for the mouse. Details in the menu has the same, for the keyboard and VoiceOver.
- **A color is chosen in the system's own window,** which opens with sliders and numbers. It has no way to agree or to cancel, so AppleCat adds two buttons. A color can be typed too, without that window.
- **Each notification belongs to a buffer,** and goes away when that is read.

What was left out, and why:

- **Avalonia** would have done Linux and the Mac at once. In version 12.2.2 it has open bugs with VoiceOver ([22787](https://github.com/AvaloniaUI/Avalonia/issues/22787), [20685](https://github.com/AvaloniaUI/Avalonia/issues/20685), [22390](https://github.com/AvaloniaUI/Avalonia/issues/22390), [22902](https://github.com/AvaloniaUI/Avalonia/issues/22902)), and more with Orca.
- **SwiftUI** can't be used from C#, and the core would have to be reached from another language.
- **A web view** for the whole program is heavy, and has VoiceOver read a page instead of a program.

## Passwords

They are in a file, encrypted with AES-GCM. The key is one entry in the keychain, however many passwords there are.

The keychain remembers which program made an entry, and asks before another one gets it. Without a certificate, each version of AppleCat is another program. So `/usr/bin/security` keeps the key and gets it back: it is part of macOS, and stays the same. The price is that any program of the user can ask it too, as is so with the protection that Windows has. With a certificate, AppleCat could do it by itself again. The key never stands on a command line, where all programs can see it, but goes in as a line to read.

An entry goes by the real path of the data folder, whichever way led there, and so does the socket for a second start. While passwords are saved that no key opens, no new key is made: that would hide what may still be read with the right one. The first password that is saved has the keychain asked on another thread, as macOS can want its password, and the window must not stand still meanwhile. When the keychain can't be used, passwords are kept in memory only, and the user is told. A key beside the file would protect nothing.

## One at a time

Only one AppleCat can have a data folder open, because it keeps the settings and history in memory. A second one brings the first to the front. The lock is on a file, so it goes away with the program however that ends.

With Keep running in the Dock when closed, closing the main window leaves AppleCat connected. Without it, closing the main window quits AppleCat. The setting starts on for new users. Existing settings keep the choice made there. Command+Q always quits.

When you log out, AppleCat leaves without asking about the connections. It stops the logout to ask about unsaved changes in the script editor or a long text still being uploaded only when it can't keep a draft. After you answer, log out again.

## Updates

AppleCat finds newer versions of itself among the releases on GitHub, and takes only a file that ends in `-macos.zip` and whose SHA-256 GitHub tells. It is unpacked with the Mac's own tool, and its signature has to fit what is in it. Its `Info.plist` has to have the version of the release. A version such as 0.2.0-dev.3 is a development build also when its release isn't marked as one.

A program can't well replace itself while it runs, because .NET reads parts of it only when they are needed. So a small shell script waits until AppleCat has ended, brings the new app beside the old one, changes the names, and opens it. If the second name can't be changed, the first is changed back. The script is in a process group of its own, so that the system doesn't end it together with AppleCat. What goes wrong is told at the next start.

A copy that macOS runs from another place, because it was opened where it was downloaded, can't be replaced, and says to move it to the Applications folder. Neither can one that was built from its source.

While the app isn't signed with a certificate, each version is another program to macOS, which then asks again about permissions, such as controlling other programs.
