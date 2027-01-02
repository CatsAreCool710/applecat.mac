# Speech, sounds and notifications

## Speech

AppleCat speaks through VoiceOver. It speaks everything in the buffer that is open, what servers say, and mentions and private messages from the other buffers. The Mac's own voice is only used if you turn it on, and while VoiceOver is off.

On the Speech page of Settings you choose what is spoken, in which words and in what order. A network or a buffer can have its own.

- Command+Shift+S turns all speech on or off.
- Shift+F5 turns the open buffer on or off.
- Option+F5 turns speech on or off for while another program is in front.

On the tab What is spoken, one setting is for messages in the current buffer, and Also read messages from is for the others: none of them, Status windows, all of them, or all except Status windows. Mentions and private messages have settings of their own, and each buffer can differ from this in its own settings: everything, only mentions, or nothing, whether your own messages are read there, and whether many at once are summarized.

The Speech page has a tab for each question:

- **What is spoken:** which messages and other news, and from which buffers.
- **How it is spoken:** how a message is worded. Choose one of the presets, such as with the word "mention" before or after it, with the time last, or only the message. Speech formats, under them, lets you write your own. Timestamps, emoji, links and roles are here too.
- **In the background:** what is different while another program is in front: everything as usual, or only mentions, private messages and notices to you, and whether speech goes on while the computer is locked.
- **Summaries:** how many messages of a busy channel are read before the rest are only counted, and what you hear about the messages you missed when you come back.
- **Lists:** how messages and nicks are read in their lists.

Who is typing is spoken and has a sound, also in the background. The Speech and Sounds pages each have a choice of where from: nowhere, the current buffer, private chats too, or all buffers. From a buffer that isn't open, the place is said, as in "ann is typing in #cats". Each buffer can have its own choice, under Speech and alerts.

[With a screen reader](screen-readers) says what is up to VoiceOver, and what to AppleCat.

## Messages and the nick list

The time goes before each message that is spoken. On the Speech page of Settings, under How it is spoken, you can have it after the message or not at all, and only while AppleCat is in the foreground, or only while it is in the background.

When a command such as `/lastlog` or `/names` lists lines, you hear how many there are and then the lines. On that tab you can have only the lines, only how many there are, or nothing. You can also choose from how many lines on a list isn't read out, which starts at 20. The lines are in the message list either way.

On that tab, **Say formatting** starts at **Struck out only**, so you hear which words were crossed out. Choose **All** to hear bold, italic, colors and other formatting too, or **Off** for just the words. You can choose for a single network on its Speech page, and for a buffer under Speech and alerts. Type `/chanset -default speech_formatting` in the buffer to follow the network again.

What commands answer, from the long lists of `/help` and `/names` to a short reply, is read as it stands in the message list, with its timestamps. You can skip the timestamps of all of it on the same tab.

How a message is read in the list is separate from how it looks. You can have the nick first and the time last, for example, or the role of whoever wrote it. The presets on the tab Lists have that, and Message list formats under them lets you write your own.

A message that mentions you has the word "mention" after it in the list. The presets under Lists have it first, after the nick or not at all. In what is spoken as it comes, it is only there with a preset that has it.

## Sounds

More than 70 events have a sound. Each can be turned off or have a file of your own, and [a sound theme](sound-themes) has files for many at once. If a file can't be played, you hear AppleCat's own sound.

Some are off at first. Under Buffers and commands there are sounds for going to a private chat, an encrypted one, a channel, a buffer with several channels, a Status window or a buffer of your own without a channel, and back to where you were with Command+D or Command+Option+K. "You go to another buffer" is for all others, and plays for those as well when you turn only that one on. An encrypted chat sounds like any private chat when its own sound is off. Two more are for going to the next channel in the same buffer, and to another split.

A sound profile says which sounds are on: Default, Essentials, Conversations, Channels, Comings and goings, or Everything. Change a sound in one of them on the Events tab, and it becomes Custom. Save as keeps what is on as a profile of your own, and changes to that are kept in it. `/soundprofile Night` switches to one from the message box, and `/soundprofile rename Night Evening` gives yours another name.

### Sounds of people

Someone can have a sound of their own for their messages. The People tab of Sounds in Settings lists them all, and Sound in the menu of a nick adds or changes one. You choose:

- **who:** a nick, or a mask such as `*!*@example.org`
- **the sound:** one of AppleCat's, one of yours, or any file on your computer
- **where you hear it:** everywhere, only in private messages, only in channels, or only in some channels, and on all networks or one

Space turns one off without removing it. The same person can have different sounds in different places. The tab also has whether you hear them from buffers that aren't open, or where you turned sounds off, and what plays when one of them mentions you.

Manage people sounds on that tab is where you import sounds of your own for them: wav, mp3, flac, ogg or opus files, several at once if you like, or a zip file with many. AppleCat keeps copies, so they still play when the files are gone, and a backup has them too. It also plays, renames and removes them, and says who has which.

`/personsound` and `/own_sounds` do the same. In `/personsound ann meow -private`, meow is the sound, and `-private` is where you hear it.

A sound theme says what the sounds sound like, and goes with any profile. Sounds can play on a device of their own, such as a headset: choose it under When playing. While that one isn't there, the usual one plays them.

When a lot happens at once, sounds are held back. Different ones can play together, up to four at once. When no more can play together, a mention or private message ends the oldest sound, so that you hear it. The Flood protection tab has the numbers: the time between two of the same sound, how many different ones may play together, and how many mentions in how many seconds are too many. On the When playing tab, you choose one sound, every sound or none for the mentions and private messages you missed.

## Notifications

They are those of macOS, for mentions, private messages and more, each of which you can turn off. You can answer in the notification itself, mark the buffer as read there, or mute it for an hour. What VoiceOver has read already doesn't come up, unless you turn on "Pop up even if a screen reader has read the message".

macOS asks whether AppleCat may show them, once: when AppleCat starts with "Show system notifications" on, or when you turn that on and choose OK. If you said no and want them later, turn the setting on again. AppleCat then offers to open System Settings, where only you can allow them.

If a reply can't be sent, look in the message box of the buffer. If AppleCat no longer knows which buffer it was for, it copies the reply to the clipboard and tells you.

`/notifications status` says what you are notified of and whether macOS lets AppleCat show it. It also tells you if both banners and the list are off in System Settings, Notifications, AppleCat, and why the icon in the Dock has no number. `/notifications test`, or the button on the Notifications page, sends one after five seconds.

The icon in the Dock shows how many mentions and private messages wait, and can bounce when one comes. Both are on the Notifications page of Settings. macOS shows the number only when AppleCat may show notifications and badges are on for it, in System Settings, Notifications, AppleCat.

## Quiet

- **Do not disturb** (Command+Shift+D) holds back speech, sounds and notifications until you turn it off, or every day in hours that you choose. `/dnd 30m` turns it on for half an hour. People you choose still get through.
- **Mute everything here,** under Mute in the Buffer menu, is for one buffer. Mute everything for, beside it, has a choice of times, from 30 minutes to a week.
- **Filters** hide messages with a text in them, everywhere or in one channel.
- **Don't speak messages containing** keeps such messages in the list and only leaves out the speech, for a channel with a file server, for example. It is on the Speech page of Settings and of a network, and in the settings of each channel and private chat. `/speechfilter` does the same.
- **Joins, quits and away,** in a channel's settings (Option+Return), says which of these the channel shows, and which are spoken.
- `/ignore` hides what someone writes. Ignored, friends, relay bots and nick colors, in the Tools menu, has everyone you ignore, and you can add and remove them there. If the server can hold back messages itself, its lists are there too.
