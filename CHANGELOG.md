# Changelog

What people using AppleCat would notice, in the style of [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow [Semantic Versioning](https://semver.org).

## [0.1.0] Unreleased

### Added

- AppleCat looks for newer versions of itself, as often as the settings say, and tells what is new. It installs one only when you choose that, or type `/update`: it checks the download, exits, puts the new version in its place and starts again. If that fails, the version you had stays.
- The setup asks how often to look for updates.
- Pictures of links can be shown below the messages, with the settings `link_pictures` and `link_picture_width`, or for one conversation with `pictures`. A click makes one larger. The title of a page is shown there too, with `link_titles`.
- Joins, parts and other events, encrypted messages and conversations have icons, which `/set icons off` takes away. Roles can be icons too. Screen readers say what they mean, and not that there is an icon.
- Links in messages can be clicked, and pointing at one shows where it goes. Pointing at the time of a message shows its date.
- Several messages can be selected, with Shift and the arrows, Command+A or the mouse, and copied together with Command+C. Several nicks can be selected in the same way, to mention, copy, invite, ignore, op or kick them all from their menu.
- While you type a command, or a word that starts with @, # or a colon, suggestions come up: commands, nicks, channels and emoji. Up and Down choose one, Tab uses it, and Escape puts them away. Focus stays in the message box. The first one is spoken when you pause. The Typing tab of Settings has it all, and `/set suggestions off` turns it off.
- Sounds can go to a device you choose, on the Sounds page of Settings. While that one isn't there, the usual one plays them.
- A network can have several servers, each with its own password, port and kind of address. They are tried in turn. They are in a list in the network's settings, where you can choose which is the first.
- `/network add -nick ann Example irc.example.org` adds a network with all that goes with it, and `/server` and `/channel` do so for its servers and channels. Add, modify, remove and list work with all three. A server can be typed in any usual way, such as `irc.example.org:+6697`.
- Settings has a Channels page, with when and how channels are joined, what they show, and how bans and the like work for ops. A network can have its own of these.
- A quit, someone who goes away and your own new nick can be shown only once, and not in every channel that you share. Long lists of nicks after a netsplit can be cut short.
- Reset settings, in Settings, puts all of one kind back to how AppleCat came. `/set -default -section NAME` does so too, and `/set -section` lists the kinds.
- Commands can begin with another sign besides the slash, such as a period, with `/set cmdchars`. `/3` goes to window 3, and a ^ as in `/^join #cats` does a command without a word about it.
- `/backup` keeps your settings, scripts and history in a file and takes them back, `/cat` shows a text file, `/resend` sends a message again that didn't go out, `/foreach` does a command in every channel, chat or network, and `/wall` writes to the ops of a channel.
- Friends who go away, and the accounts of people who join, are noticed on servers that don't tell of them too. How often AppleCat asks can be set.
- When a command needs a module that ZNC hasn't loaded, AppleCat says how to load it.
- Channels of a network can have commands to run after joining, only when a certain bot is there if you like, and can be kept without joining them.
- What happens with a text that is too long for one message can be chosen on the new Writing page of Settings: ask, upload it, join it into one line, send it, or put it on a paste site. `/paste` puts a file or a text there.
- Colors for what you write are all there: the 99 numbered ones by name, any exact color, and a background, with a line that shows how it looks. Command+Shift+J finds an emoji by its name, for the message box and for reactions.
- Color themes can be chosen, saved from the colors you have, added from a file, given to others and removed, on the new Colors page of Settings. There is an accent color, and every color can be changed there, also those of the windows and the 16 that people use in messages. The window follows them, and high contrast, in all its parts.
- How formatted text will look can be shown above the message box, and buttons for formatting, color and emoji below it. Text that people type as \*bold\* or \_underlined\_ is shown that way, with /slashes/ for italics if you like, and with or without the signs.
- Conversations can be tabs in a row above or below the messages, besides the list.
- How fast many lines are sent can be set, whether people who flood you are ignored for a while, and what marks a message that goes on in the next line.
- Pictures of people and of networks can be shown. This is off at first, since the sites they are on see your IP address.
- People who are away are dimmer in the nick list, and pointing at a nick shows what is known about them. Details in the menu of a nick has the same.
- Messages have more contrast while Increase contrast is on in the settings of macOS.
- Option+Shift+Up and Option+Shift+Down go through the messages that mention you. Command+Shift+H lists all mentions, Command+Shift+R marks everything as read, Command+Option+K goes to the last viewed conversation, and F2 changes the topic.
- Text can be struck through, with Command+Shift+X, in letters of equal width, or with reversed colors, and Command+O goes back to plain text. All of it is under Format in the Edit menu.
- Settings has a Connection page: prefer IPv4 or IPv6, how long to wait and how often to try again, which channels to join then, and one proxy for all networks and the web. Each network can have its own, and `/set` changes all of it.
- Plugins can put something in the status bar, such as what is playing or how busy the computer is, in a format of your own. Status bar in the Extras menu turns each on, and Say status reads it.
- `/exec` runs a program and shows what it writes, or sends it to a conversation or a person. The General page of Settings has a tab for it.
- You choose whether the time of a new message is spoken always, only while AppleCat is in the foreground, or only in the background.
- Whoever makes scripts, plugins or sound themes can have them checked for mistakes, and loaded again each time they are saved. `/debug` shows what goes on inside AppleCat, and `/rawlog` writes what the servers send to a file.
- Bookmarks keep a message for later, with a note. They are in the Go menu, and `/bookmark` adds one.
- Conversations move up and down with Command+Shift+Page up and Page down, and a layout saves the whole order, with pins and windows, to go back to it.
- The settings of a conversation have what is spoken there, whether that is everything, only mentions or nothing, your own messages, and whether many at once are summarized. What Settings hides everywhere can still be shown there.
- What you missed can be told when you come back from another program, with who wrote and how many messages mention you. `/missed` does it at any time.
- Someone can have a sound of their own, for all their messages or only for private ones, some channels or a network. The People tab of Sounds in Settings lists them, and Sound in the menu of a nick adds one.
- Sound files, or a zip file with many, can be imported and used for people, with Manage people sounds on the same tab. AppleCat keeps copies, and backups have them too.
- What a server offers and what of it is used is in the Tools menu and with `/cap info`. The settings of a network turn each one on or off.
- You choose what a double click on a nick and a middle click on a conversation do. Page up and Page down in the message box can scroll the messages, or go half a page, and Command with the mouse wheel changes the zoom.
- Plugins can ask players and browsers on the Mac what they show, after macOS has asked you for each of them.
- Messages, the message box and the list of conversations each have a text size of their own, beside the zoom.
- Before a script or plugin is installed, the files that come with it are listed, with where they are from and their license.
- Search history looks in the open conversation, its network or everywhere, for one person or all, and in what the bouncer keeps too.
- Find their messages, in the menu of a message, goes back through what one person said.
- Do not disturb can turn itself on every day, in hours you choose.
- A script or plugin that needs a key for a site has a button to sign in on its page in Settings, and a command of its own for it.
- Scripts and plugins can show windows of their own, with lists, texts, buttons, questions and pictures. An Extras menu is there when one of them adds something to it.
- Before a link is opened that looks fake, or goes to a site you want to be asked about, AppleCat says why and asks.
- A picture that a link goes to can be shown in a window, and saved.
- Several joins and quits can be gathered in one line, and long messages folded. `/unfold` shows all of it.
- The settings have new pages for private chats, reading, links, spam and scams, many sounds at once, and privacy.
- The list of conversations can be hidden, and the window made more compact.
- Drawings made of letters stay whole, and are made smaller to fit.
- The number keys can go to conversations or networks, or read messages, and a shortcut can be two keys one after the other.
- What's new is shown once after an update.
- A command that you pasted is run only after a question.
- Tools for channels, server operators, bouncers and timers, and lists of who is ignored, a friend or a relay bot, each in a window.
- File transfers and direct chats in a window. Files can be dropped on a conversation or pasted into the message box.
- Scripts and plugins can be found, installed, updated and set up in one window, which also says what is new in each.
- A conversation can have a window of its own (Command+Shift+W).
- One message, or a report for whoever looks into a fault, opens as text that can be read by letter, word and line (F4).
- Lists of every mention of you and every link, and F3 to find the same words again.
- Buttons to go to the first unread and to the newest message, which are there only while they lead somewhere.
- Networks can be imported from other programs, and accounts registered.
- Encryption, saved history and the raw log each have a window.
- AppleCat for the Mac, with networks, conversations, the nick list, search, backups and every setting.

### Changed

- Keyboard shortcuts in Settings lists only what has one. Add takes an action or a command, typed or chosen from a list of everything, and a shortcut, typed or pressed. `/bind` lists only those too, and `/bind -list` every action.
- Shortcuts of your own can have Command and Option together.
- What a command answers is a line in the messages too, and no longer only spoken.
- The time of a new message is spoken before it, unless you turn that off. It was off at first.
- Removing a network asks about its history only when there is some. For one that never connected it is just yes or no.
- AppleCat also asks about one very long line that makes many messages, and about commands such as `/me` with many lines. It says how long sending takes and where an upload goes, and doesn't offer to upload what you write in an encrypted chat.
- A connection that breaks every few minutes is retried more slowly each time. Connect works while AppleCat waits, and connects at once.
- What you send from another device, such as your phone, is read in the background too, as are reactions, deleted messages and channels you join or leave.
- The Conversation menu has menus of their own for muting, DCC and the order of windows.
- Shortcuts of your own go before the number keys, so a number can do something else. Two uses of the number keys can't have the same keys.
- Variables of scripts and plugins start with the name of what they are from, such as `$nowplaying.title`.

### Fixed

- A command to run after joining keeps a semicolon in it, written as `;;`. It was split in two each time you saved the channel.
- A password for NickServ, or in a command on connecting, isn't sent to another server of a network that has no encryption when the first one has.
- When Off-the-Record didn't start because the other person didn't answer, the first message after it is held back.
- Deleting history says that bookmarks aren't deleted either, and removing a script or plugin says that its keys and passwords are kept.
- `/network set` says why it refuses something, as the network's window does.
- Times are right again soon after the computer's time zone changes.
- Your own colors behind messages give way when nobody could read the text on them.
- AppleCat starts faster with a long history.
- Notifications still open the right conversation, take your reply and go away when the person has changed their nick.
- The nick list keeps the person you have selected when they become an operator, get voice or change their nick. When they leave, the next one is selected. The conversation list does the same when you close the one you are at.
- When you change the conversation with the keyboard in the message list, the newest message is selected, and Up no longer loads older messages right away.
- Stop in the Timers window stops the timer that is shown there, also when another one has ended since the window was opened.
- Channel tools can be used as soon as you become an operator, without opening the window again.
- When the system refuses to start AppleCat at login or to open links in it, you are told after the settings have closed. The message closed together with them.
- When macOS wants you to allow that AppleCat starts at login, AppleCat says so.
- Starting at login is only offered with the usual data folder, since macOS doesn't start AppleCat with another one.
- Command+M minimizes the window.
- Command+Shift+3, 4 and 5 can't be chosen as a shortcut any more, as macOS takes pictures of the screen with them.
- Full screen is said to be on when it goes on, and off when it goes off.
- The icon in the Dock brings back the window you used last, and not always the main one.
- Command+Q twice asks only once whether to exit.
- When several links or packages start AppleCat, all of them are opened.
- Looking through the presets of a script's setting, or of a format, no longer loses your own text. Custom brings it back.
- On networks that take IPv6 addresses away every few minutes, AppleCat no longer loses its connections again and again. After it happened once, it connects over IPv4. You can turn that off.
- After Return, VoiceOver no longer reads the text that left the message box over the message that was sent. With Up, Down and Tab, and when a conversation with a draft opens, it reads the new text and not the old one.
- Closed private chats stay closed until someone writes something new there. They could come back after connecting.
- A ban on the network behind your bouncer no longer cuts AppleCat off from the bouncer.
- Page up, Page down, Home and End go to other messages in the list, so that VoiceOver reads them. They only scrolled.
- Settings, passwords and logs can only be read by you, also those from before.
- The app can be built on a Mac. A list of packages for other systems was in the way, and so was a missing name.
- The sounds are in the app.
- The app has the version of AppleCat, not 1.0.
- AppleCat no longer keeps the processor busy while nothing happens.
- AppleCat opens the keychain only when it has a password to keep or to read, not each time it starts.
- VoiceOver gets the name of a setting and the text of a message once, not twice.
- Shortcuts work on keyboards with other letters, such as Cyrillic ones.
- Command+W closes windows with help and texts.
- Menus and lists of shortcuts say Control+Tab, which goes to the next conversation. Command+Tab goes to other programs.
- You are marked away by yourself after the time you chose.
- Command+V sends files and pictures that were copied.
- The settings for spelling are there: whether it is checked, in which language, and words of your own.
- Option types letters and signs in the message box, such as ł and €, instead of going to a conversation. Shortcuts that you choose yourself go first.
- Escape means no for risky questions too.
- Notifications come as soon as you allow them in System Settings, and don't stay when you read the conversation at that moment.
- `irc:` links open with the data folder of the AppleCat that you turned them on in.
- `/input` puts its text where the cursor is.
