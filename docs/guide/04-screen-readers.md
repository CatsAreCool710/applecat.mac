# With a screen reader

This page is about what AppleCat does with VoiceOver.

If something reads badly, that is a bug. [Troubleshooting](troubleshooting) says how to report it.

On most Mac keyboards, hold Fn (Globe) with the F keys, or turn on Use F1, F2, etc. keys as standard function keys in System Settings, Keyboard, Keyboard Shortcuts, Function Keys.

## Who says what

Two voices take turns, though they sound the same:

- **VoiceOver** reads what has the focus, as in any program: the message that you go to in the list, a button, what you type.
- **AppleCat** has VoiceOver say what happens by itself: new messages, someone joining, the answer to a command. This works while another program is in front too.

So what is spoken as it comes, and how a message reads in the list, are two things with settings of their own. Both are on the Speech page of Settings: Messages are read as, under How it is spoken, and Messages in the list are read as, under Lists. Each has presets, and a button to write your own. You can have the nick first in one and the time first in the other.

While VoiceOver is off, AppleCat is silent. The Mac's own voice can read messages then, if you turn it on under Accessibility, Fallback voice, or with `/set speech_fallback_voice on`.

An answer stays at the bottom of the window until the next answer, even with the status bar off. If you type, send another message or go to another buffer it goes away once you have had ten seconds to read it. Point to the answer to see all of it. In a dialog, look above the buttons for its last answer.

## The message list

Each message is one item, read in one go: who, what, and whatever else you chose. Reactions and what it replies to can be part of it.

- Typing goes on in the message box, so you can start to answer from the list.
- Return opens a link in the message, or lets you choose when there are several. On a message without one, it opens the menu.
- Press VO+Command+Space on a message for its actions. These can include Reply, React, Copy and More for the message menu.
- When new messages come while you read older ones, you stay where you are.
- If you leave the list on its last message, you come back to the newest one, and otherwise to the message you were on. To always come back to the same message, choose "Last position" for "Return to the list at" in Settings, or `/set list_newest off`.
- F4 or Command+Option+V opens the message as text, to go through by word and letter. Press VO+T on a word to hear its formatting, such as bold or struck out, and its colors. Copying gives plain text. Shift+F4 opens all messages of the buffer as text with their formatting. Links and emoji stay as written, even when speech leaves something out. Command+F searches the text. Press Escape to go back to the text and Escape again to close the window.

## Without leaving the message box

- **Command+1 to Command+0** read the last ten messages, the newest first. Press twice to copy one, and three times to copy its link.
- **Option+Up and Option+Down** go through the messages one by one and read them.
- **F12** or **Command+Option+R** shows and says the last thing again. **Shift+F12** goes back: each press says what came before that.
- **Command+I** says where you are, how you are connected and what is unread.
- **Say formatting at the caret**, in Format in the Edit menu, says how the next letter you type will look, such as bold or a color. You can give it a shortcut in Settings.
- **Option+1 to Option+0** open the first ten buffers. Command+Option with the same numbers opens the next ten. For the others, use Command+Option+G or type a command such as `/21`.

## Braille

What AppleCat has VoiceOver say goes to the braille display as well. How long it stays there is up to VoiceOver. The message list is read from the list itself, so it stays for as long as you are on it.

## Too much, or too little

- **Command+Shift+S** turns all speech on or off, **Option+F5** the speech in the background, and **Shift+F5** the open buffer.
- Under Speech, Summaries, a busy channel can be summarized: after so many messages, you hear how many more there were.
- The settings of a buffer have whether everything, only mentions, or nothing is spoken there, and whether joins, parts and quits are.
- Texts that you never want to hear, such as the lines of a file server, go under "Don't speak messages containing" on the tab What is spoken.
- Under How it is spoken, a nick can be said only once for several messages in a row, and links and emoji can be shorter or left out.

## Keys that clash

If a key does something in VoiceOver, macOS or another program, it may not reach AppleCat. Every shortcut can be changed under Keyboard shortcuts in Settings, and what a second and third press of the number keys does too.

In the message box, Option with a letter types the sign that your keyboard has there, such as ł or €. Shortcuts that you choose yourself go before that.
