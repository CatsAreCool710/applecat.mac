# Making it your own

## Keyboard shortcuts

The Keyboard shortcuts page of Settings lists every shortcut there is. Add makes one: say what it does, and then which keys it has. What it does is an action, such as `search`, or a command with its slash. Reset all gives every action its usual shortcut again.

When you add one, Choose from a list has everything that can have a shortcut, and Press it takes the keys that you press.

Delete is the key that erases backwards. To erase forwards, use Forward Delete, or Fn+Delete on a keyboard without it.

`/bind` changes shortcuts too:

    /bind Command+F2 /away Lunch
    /bind F8,A /join #cats
    /bind Command+F3 /away Lunch; /disconnect Lunch

The second has two keys: F8, and then A. The third runs two commands. An action can have several shortcuts. `/bind` alone lists all shortcuts, and `/bind -list` every action that can have one. `/bind -delete Command+F2` takes one away, and `/bind -reset F9` gives a key back what it usually does. `/bind -reset -all -yes` does so for all of them.

While you press a shortcut of several keys, each step is spoken, and Escape cancels it. macOS keeps a few for itself, such as Command+Q, Command+H, Command+M, Command+Space, and Command+Shift with 3, 4 or 5, so those can't be chosen. Command+Grave and Command+Shift+Grave go through the windows of an app. macOS also uses Command+Option with H, D, F5 or Space. You keep any shortcuts you already gave those keys. F10 can't be a shortcut either.

The tab Number keys has what to hold with a number to go to a buffer or to read a recent message. Two of these can't have the same keys: choose what another one has, and they change places. If you already use one of Command+Option+1 to Command+Option+0, you keep your shortcut. Buffers 11 to 20 then have no number keys until you choose others for them. You can also use `/set keys_more_buffers` to see the choices. In the message box, Option with a letter types the sign that your keyboard has there, unless you chose that shortcut yourself.

## Aliases

An alias is a name of your own for one or more commands. AppleCat comes with some, such as `/j` for `/join`. They are on the Aliases page of Settings, where you can change and remove them, and bring back the ones that are gone.

    /alias brb /away Back soon; /me will be right back

`$*` is all that you type after the name, `$0` the first word, and `$1-` everything from the second on.

## Running programs

`/exec` runs a command of the shell and reads you what it writes. Only you see it.

    /exec uptime

`/exec -o` sends it to the open channel or chat instead, and `/exec -msg ann` to ann. Mistakes that the program writes stay with you either way.

AppleCat treats output in the first two seconds after the program starts as an answer to your command. After that, the speech settings of the buffer apply. You hear up to 20 lines at a time. After three seconds of quiet, or when you type something to the program with `/exec -in`, AppleCat starts counting again. When the program ends, it tells you how many lines it left out of the message list.

`/exec -window %0` moves the output of program 0 to your current buffer. If you close the buffer, new lines go to the server buffer.

`/exec` by itself lists what is still running, and `/exec -close %0` ends number 0. All of them end when AppleCat closes.

Commands run in your own folder, with `/bin/sh`. Another folder can be chosen on the General page of Settings, under Running programs, along with how many lines are shown and sent.

It can do all that you can do on this computer, and doesn't ask first. Only run what you know. If you use `/exec` in an alias, leave out variables with the words of others, such as `$topic`, as the shell would run what they wrote. `/help exec` has all of its options.

## Timers

A timer runs a command after a time, once or again and again, such as `/speak Tea is ready` after 4 minutes. Timers in the Tools menu starts, lists and stops them. So does `/timer`. They end when AppleCat is closed.

## Variables

A [variable](variables) is a name with a `$` in front that AppleCat fills in, such as `$N` for your nick. They work in aliases, shortcuts, default messages, CTCP replies, commands on connecting, and scripts. `/variables` lists them.

## Finding a setting

Command+F in Settings finds a setting by any words in its name or the name of its page, and goes to it. Control+Tab and Control+Shift+Tab, or Command+Shift with a bracket, go through the tabs of the open page. Command+Page down and Command+Page up go to the next page or the one before.

## Settings by typing

Everything in Settings has a name for `/set`. The [settings](settings) page lists them, and so does `/set` alone. `/set NAME` says what one is, and `/set NAME VALUE` changes it. Only what macOS itself keeps has commands instead: `/start_at_login` starts AppleCat when you log in, or no longer when you type it again, and `/open_irc_links` has `irc:` links open in AppleCat. macOS can ask you about the links first, and AppleCat then says whether they open in it. `/set -default NAME` puts one back as it was at first. `/set -section` lists the sections of settings, and `/set -default -section speech` puts back all of one, as Reset settings in the window does. For a setting that is a list, `/set -add spelling_words purr` adds one word, and `-remove` takes one out.

## Scripts and plugins

`/script find` and `/plugin find` list what you can get, and so does Get more in the window for them, in the Tools menu. `/script refresh` and `/plugin refresh` look for what is new there right away. Get more can show one category at a time, such as Channel games, and `/script find -category` lists the categories. Before anything is installed, AppleCat shows who made it, its license and what it does.

Some scripts use a library, which is a script with functions for others. It is installed and updated along with them, and AppleCat tells you so. It isn't removed while a script needs it.

That window has a tab for plugins and one for scripts. Each tab tells how many have updates. What's new says what an update brings before you install it with Update or Update all. Shift+F10 has what you can do with the selected one. Choose Reload when saved to load it again whenever its file changes. The list says which ones you have chosen. Choose it again to stop, or close AppleCat. If one fails to load at startup, choose Load to try again or Turn off to stop trying at each start. Their settings are in Settings, on a page for each. What one has for a single channel or private chat, such as announcing new tracks there, is on its page in Buffer settings, which Option+Return opens.

Update all leaves alone what you wrote yourself or changed, and the list says which ones those are. Update does one of them after a question. Your files are then kept in the folder `before-update`, among your scripts or plugins. While something is on its way, Cancel stops it, and nothing is installed. So does closing the window.

Remove asks what happens to the data of a script or plugin: its settings, shortcuts and files. Keep it if you want to install that one again later. Passwords and keys that it had are always deleted. The script itself goes to the Trash, so you can get it back. Clean up data, in the same window, lists what removed ones left behind and how much that is. You can delete it for one, for several or for all of them. That can't be undone, but a [backup](history) from before still has it. `/script cleanup` and `/plugin cleanup` do the same.

`/help plugin` and the name of a plugin tells how to use it, and `/help script` does that for a script. How to use it, in the window for them, shows the same as a page. All of it can be set by typing:

- `/help plugin NowPlaying`: its commands, settings, texts and variables, with examples
- `/help NowPlaying.format`: one setting. `/set NowPlaying.format` shows what it is now
- `/set -preset NowPlaying.format`: the texts that it offers, with what each would say now. Put a number or name after it to take one
- `/set NowPlaying.format /me is listening to $title[ by $artist]`: a text of your own. What starts with `$` is filled in, and a part in square brackets is left out when there is nothing to fill in
- `/chanset NowPlaying.announce on`: a setting that every channel and private chat has for itself

Some need a key for a site, such as RoomTemps for Sensibo. Each signs in with a command of its own, such as `/roomtemp signin`, or with the button on its page in Settings. The page where you get the key opens in your browser, and you paste the key into AppleCat, which keeps it encrypted. `/roomtemp signout` forgets it. No script or plugin asks for the password of your account.

What they add to the [variables](variables) starts with their name or a short one, such as `$np.title` for NowPlaying. In their own settings, the short name is enough.

Scripts are written in JavaScript. [How to write one](scripting) has everything they can do, and there are pages about [games](games) and [plugins](plugins). `/help script` has the commands for making one.

If you use another editor, `/script watch hello` loads the script again each time that you save it. `/script check hello` says what to mend before you give it to others. `/script test hello` tries it out in a pretend channel, with people, a bot and a lost connection, and says what went wrong. Nothing goes to a real network. All three are in the menu on Shift+F10 too. For plugins, `/plugin new Hello` begins one.

New script and Edit, on the Scripts tab, open an editor. So do `/script new hello` and `/script edit hello`. What you change there is kept whenever you stop typing for two seconds. If AppleCat or the computer stops before you save, it is there the next time that you open the script.

If the script changed meanwhile, AppleCat asks whether to open your changes or the newer script. Problems says when a draft couldn't be read. AppleCat keeps your new changes in another file then. If it can't keep them, it asks before you quit.

- Command+S saves. F5 saves the script and loads it again, so that you can try it at once.
- If something is wrong with it, AppleCat says what and in which line, and puts the caret there. Problems keeps the message.
- Command+L goes to a line. Command+F finds a text. Command+G and Command+Shift+G go to the next and previous place with it, as do F3 and Shift+F3.
- A new line begins as far in as the one before. Tab goes to the buttons.
