# Chatting

## Writing

Return sends, and Shift+Return starts a new line. You can also choose Send in the Edit menu or the menu of the message box. To send with Command+Return instead, change "Send messages with" under Writing, Typing in Settings. Text that starts with a / is a command. Commands in the Help menu has all of them, and so does the [commands](commands) page. Start with // to send a / as text. A command leaves the message box when you press Return, also when it can't be done. Up brings it back to change it. What you typed and didn't send is kept when AppleCat closes.

Tab finishes what you began: a nick, a channel, a command, one of its options, or an emoji's name such as `:cat`. Press it again for the next one, or for what can follow, such as the value of a setting. When there is nothing more, AppleCat says "No more matches" and you stay in the message box. Only the Tab after that goes on to the next control. After `/topic `, it puts in the topic there is, so that you can change a part of it.

AppleCat also suggests these as you type:

- Tab uses the first suggestion.
- The Down and Up arrows choose another, and then Return or Tab uses it.
- Return without choosing sends what you typed. To have it use the first suggestion instead, turn on "Return uses the first suggestion" on the Typing tab of the Writing page in Settings.
- Escape puts the suggestions away.

Up on the first line brings back what you sent before.

A whole name such as `:heart:` becomes the emoji as you type it. After a message that is all in capitals, AppleCat asks whether Caps Lock is on. Both can be turned off on the Typing tab too.

Command+B is bold, Command+Shift+I italic, Command+U underline and Command+Shift+X strikethrough. The same key again ends the style, and takes it off selected text that has it. Command+O goes back to plain text. Format in the Edit menu also has monospace, reverse and colors.

## Sending a picture

Paste a picture, drop it on the window, or choose it with Upload file (Command+Shift+U). AppleCat asks before it goes, and Return sends it. Press Tab first to describe it for people who can't see it. The description goes before the link in the message box. With several pictures, each has a field of its own. [Encryption and files](encryption-files) says where files go and what is taken out of pictures.

## Answering

The context menu of a message has Reply, React, Copy and what else can be done with it. Which of them are there depends on the server. Command+R replies to the selected message, or to the newest one from someone else when none is selected, and Command+E reacts to it. Escape in the message box cancels a reply.

Older programs don't show which message a reply is for. AppleCat can quote it for them: turn on "Quote the message in replies" on the Typing tab of the Writing page in Settings.

## Mentions

A message mentions you when your nick is in it as a word of its own. "apples" doesn't count for apple, and neither do links and channels with your nick in them. If your nick is a common word, choose "My nick counts only at the start of a message" under Messages, Highlights and filters in Settings.

Highlight words count as mentions too. They can be for everywhere, one network or one channel, and a `*` in one stands for any letters.

Option+Shift+Up and Option+Shift+Down read the mentions of you in the open buffer. Mentions of you in the Go menu, or Command+Shift+H, has all of them, from every buffer. Return goes to one, and the next time it starts where you were. `/mentions` lists the latest ones here instead, with numbers, and `/mentions goto 2` goes to the second newest.

Option+Page up and Option+Page down go to the messages of the person who wrote the one you are at, or the newest one. Option+Shift+Page up and Option+Shift+Page down go to messages with a link. On a keyboard without these keys, Fn with Up and Down is Page up and Page down.

## Copying

Command+C in the message list copies the message, in the format that you choose under Messages, Copying in Settings. Command+Shift+C copies only its link. `/copy -words` copies only what was said last, `/copy -time` puts the time before it, and `/copy -last 5` copies the last five messages.

### By number

Command and a number is for one of the last ten messages, from anywhere in the window. Command+1 reads the newest. Pressed twice quickly it copies the message, and three times its link. Option+Shift and a number copies the message in another format, only what was said at first. Twice goes to it in the message list, and three times opens its link.

You can choose Command+Shift in place of Option+Shift. But macOS takes pictures of the screen with Command+Shift+3, 4 and 5, so those three don't reach AppleCat then.

What each press does, and which keys these are, is under Keyboard shortcuts, Number keys in Settings. The two formats are under Messages, Copying.

### Several at once

Shift+Up and Shift+Down in the message list select several messages, and Command+A selects all. Command+C then copies them, one on a line.

## Links

Return on a message opens its link. When there are several, you choose from a list.

A message's menu can look up the title of its link, and so does `/title`. Under Privacy and security, Links in Settings, AppleCat can look up all new links, and show their pictures small under the message, with or without the titles. That is off at first, because the sites see your address, or that of your proxy. Links in encrypted messages are never looked up by themselves.

Show picture in a message's menu, or `/picture`, opens the picture of its link in a window, with what the page says is in it. There you can copy it, save it or see it in full size. A click on a small picture opens it too, and Hide picture in the message's menu, or `/picture -hide`, puts it away. When a message has several links, all of their pictures are shown. Show picture lists them by title and file size so you can choose one.

### Links that may be fake

Some links pretend to go to another site. The name can have a letter of another alphabet that looks and sounds like an ordinary one, or a well-known name stands in front of an @, where it means nothing. AppleCat asks before it opens such a link. It says where the link really goes and what is wrong with it, and No is the default. When you copy one, it says the same after "Copied". Ordinary names in other alphabets are left alone. The setting is under Privacy and security, Links in Settings.

AppleCat asks the same about addresses that are only numbers, about names such as `example.com.other.net`, where the real site is the one at the end, and about files that can run as a program. In the same place, you can turn that off, list sites that you trust, and list sites to always be asked about.

### Links that other programs open

A web page opens in your browser, and a link to a chat server in AppleCat. An ftp or gemini link opens in whatever program your Mac has for it, so AppleCat always asks first and says which site it goes to. No is the default. It doesn't ask for the sites that you trust, which are under Privacy and security, Links in Settings. A link to an e-mail address opens your mail program with only the address.

### Links from everywhere

Links in the Go menu has every link that was sent here, or everywhere. Return opens one, and Go to message shows what was said about it.

## Bookmarks

Bookmark message, in the menu of a message, keeps it for later, also when the history around it is gone. Bookmarks in the Go menu has all of them, where you go to one, give it a note or remove it. `/bookmark` and `/bookmarks` do the same.

Send again, in the menu of a message that didn't go out, sends it once more, and so does `/resend`.

Find their messages, in the same menu, goes to the message before that one from the same person. Command+G and Command+Shift+G go on from there, as do F3 and Shift+F3. On most Mac keyboards, hold Fn (Globe) with the F keys.

## What you missed

`/missed` says what came while you were away from a buffer: how many messages, who wrote, and how many mention you. AppleCat can say it by itself when you come back from another program, after a number of minutes you choose. That and what it says are under Speech, Summaries in Settings.

## Sending later

Send later in the Buffer menu asks when what you wrote should go out: after a time, such as 10m, or at one, such as 18:30, tomorrow 9:00 or friday 18:00. `/schedule 18:30 hello` does the same. Scheduled messages in the Tools menu lists those that wait, to change, send or remove them.

AppleCat has to be running and connected at that time. When it wasn't, and more than 10 minutes have passed, the message isn't sent: you are told, and it stays in the list. Messages to an encrypted chat can't wait, as they would have to be saved without encryption.

## Long texts

When what you send would make five messages or more, AppleCat asks first. One very long line counts too, as it has to be broken into several messages, and so do commands such as `/me` with many lines after them. You can choose to:

- upload it as a text file and send the link, when the server takes files or you have an upload site of your own. AppleCat says where it goes. This isn't offered in an encrypted chat, as everyone with the link could read it.
- join it into one line.
- send it as it is. AppleCat says how many messages that makes, and how long it takes if that is more than a few seconds.
- put it on a paste site and send the link. That is dpaste.com, which deletes it after a week. Anyone who has the link can read it, so this isn't offered in an encrypted chat either.

Escape goes back to your text. `/cancel` stops one that is still being sent. AppleCat also asks before a command that you pasted runs. You can run it, send it as a message or cancel.

If you close AppleCat while a long text is still on its way to the site, it comes back as a draft the next time you start. Where AppleCat can't keep a draft, it asks before closing.

All of this is on the Long pastes tab of the Writing page in Settings: how many messages it takes to be asked, where 0 turns the question off, what to do without asking, the paste site and how long it keeps a text. dpaste.org and paste.rs work too, and so does any site that takes texts from a web form. pastebin.com needs the API key of your account there. privatebin.net, and other sites that run PrivateBin, get the text encrypted: the key is only in the link.

A message too long for one line goes out in parts. Two fields on the same tab put marks there, such as ... at the end of a part that goes on.

`/paste ~/notes.txt` puts a text file there and gives you the link, without the message box.

How fast many lines go out is on the Sending speed tab of the Connection page in Settings, and each network can have its own. Servers disconnect who sends too fast.

F4 or Command+Option+V opens the selected message by itself, in a box where you can read it by letter, word and line, and select and copy a part of it. Below the message are what it answers, its reactions and when it came. `/view` does the same with the last message.

## Private chats

`/query nick` opens one, and so does Return in the nick list, unless you choose something else for it under General, Scrolling and mouse in Settings. Command+D goes to the last one. Pressed again, it goes to the one before, and after all of them back to where you were, so with one private chat it goes there and back.

### Message requests

When someone writes to you, their chat opens by itself, and you stay where you are. "Go to a private chat when it opens", under Messages, Private chats in Settings, or `/set autofocus_query on`, takes you there, unless there is something in the message box.

Private messages from strangers can wait until you accept them. Turn that on under Messages, Private chats in Settings. You hear once that someone wrote. Message requests in the Tools menu, or `/requests`, shows who is waiting, and there you accept, refuse or ignore them. Friends, people you wrote to and people in your channels aren't strangers. A setting in the same place makes those in your channels strangers too.

### Spam and scams

Spam protection, under Privacy and security, Spam protection in Settings or with `/spam on`, is off at first. With it on, a message that comes again and again, or that names many people at once, isn't read out and makes no sound. It is still in the list, unless you choose otherwise. You also set how many times it takes, how many names are too many, and whether who sent spam is ignored for some minutes. People you know are never taken for spam.

Caught spam in the Tools menu shows what was caught, and so does `/spam`. If a message there wasn't spam, choose It wasn't spam. What that person writes is never taken for spam again, and they are no longer ignored for it.

Many messages of one person in a short time are a flood. Under Privacy and security, Floods in Settings, you choose what counts, such as private messages, notices, CTCPs or invitations, and how many in how many seconds. Whoever sends more is ignored for as long as you choose, and AppleCat tells you. That is off at first too, and people you know are never ignored for it.

AppleCat warns you when a stranger's nick passes for NickServ or a friend of yours, and when someone wants you to type a command that could give them your account.

### Read receipts

Privacy and security, Privacy in Settings has read receipts for private chats. They are off at first, and work both ways: you see whether others have read your messages when they see that of you. The other side needs a program that knows them.

### Your profile

On networks that keep profiles, Your profile in the AppleCat menu has your pronouns, status and more for others to see. Details in the menu of a nick shows theirs.

## Being away

`/away Lunch` tells others that you are away, and `/back` that you are here. The nick list says for how long someone has been away, and `/awaylist` lists them with their reasons.

You are told when a friend goes away or comes back, or someone you have a private chat with, and why. For everyone else that is off. Turn it on in Settings, Channels, What channels show, or for one channel in its own settings (Option+Return), Joins, quits and away. Whether it is spoken too is on the Speech page, once for when AppleCat is in front and once for the background, and each channel can differ. With "Hide joins, parts, quits and nick changes from inactive nicks" on, under Messages, Highlights and filters in Settings, you are only told of people who said something lately.

`/away -time 30m Lunch`, or `/awayfor 30m Lunch`, sets you away for half an hour. In Settings, Default messages, Away, AppleCat can also mark you away when you haven't used the computer for a while or have locked it.

The Away tab has more, which is off at first:

- **Nick while I'm away:** with `$N|away`, ann is ann|away while she is away, and ann again when she is back. `$N` stands for your usual nick. Each network can have its own in its settings (`$N` alone keeps your nick there). When someone writes your usual nick, it is still a mention. Many channels don't welcome nicks that change often. On networks where your nick is registered, add this one to your account too, or services may take it away. The command is `/set away_nick $N|away`.
- **Mark me back when I send a message:** messages and actions that you send yourself count. Notices, messages to services such as NickServ, and what scripts say don't.
- **Answer private messages while I'm away:** each person who writes to you gets one answer, such as "I'm away: Lunch", until you are back. Bots, services, people you ignore and encrypted OTR chats get none. The server tells people that you are away too, but not every program shows that. If another of your devices on the same bouncer answers too, people get both.

A channel can be told when you use `/away` and when you are back. Many channels don't welcome that, so none is told until you choose it, with `/awaytell` in the channel or in its settings (Option+Return), Channel and messages. `/awaytell list` lists the ones you chose. Going away again within five minutes isn't told.

Away limits, on the Default messages page, has how often a channel is told, after how long the same person gets another answer, and how many people are answered in a short time.
