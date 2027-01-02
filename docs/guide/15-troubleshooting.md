# Troubleshooting

## Connecting

**It can't connect.** The server's own buffer says why. Check the address and the port in the network's settings: 6697 is usual with TLS, and 6667 without. If other networks work, this one may be down.

**A bouncer or server at home fails with "No route to host".** macOS may be blocking it. Since macOS 15, an app needs your permission to reach other computers in your own network, and without it each try fails at once. Open System Settings, Privacy & Security, Local Network, and turn on AppleCat. If it is on already, turn it off and on again, then quit AppleCat and open it again. If AppleCat isn't in that list, connect once more, and choose Allow when macOS asks. Servers on the internet don't need this. If it still fails, check the address, and whether the other computer is on.

**The certificate can't be trusted.** AppleCat says what is wrong with it. If it has expired or the server signed it itself, ask the people who run the network for its fingerprint. When it is the one that AppleCat shows, you can trust that certificate and no other. If you can't ask anyone, don't. Also check the date on your computer: with a wrong one, every certificate looks expired.

**It says that you connect too often, or are throttled.** AppleCat waits longer then. Each new try by hand makes it worse.

**You are banned.** AppleCat stops trying. The message usually says whom to write to. Behind a bouncer, AppleCat stays connected to the bouncer.

**The connection is lost again and again.** AppleCat comes back by itself, more slowly each time. Say lag in the Speech menu, or `/lag`, says the lag, which shows whether the connection is slow. The status bar has it when it is more than a second.

**It breaks every few minutes, always after the same time.** That is often IPv6: some routers give out addresses that run out too soon. AppleCat goes over to IPv4 by itself after the first time. To begin with IPv4, choose Prefer IPv4 under Connection in Settings, or type `/set ip_version prefer_ipv4`. If the server has only IPv6, look for a newer version of your router's software.

**A quiet connection is cut off.** Some routers forget connections that say nothing. A lower number of seconds between two checks, under Connection, Reconnecting, keeps it going.

## Nick and login

**Your nick is taken.** AppleCat takes one of your alternate nicks, or yours with a number, and goes back to yours when it is free. The alternate nicks are on the General page of Settings, under Program (`/set alternate_nick ann_`), or in the settings of the network. If it is you from a connection that broke, `/ns ghost NICK PASSWORD` or `/ns regain NICK PASSWORD` frees it, depending on the network.

**The login fails.** Check the account name: it can differ from your nick. If the network has no SASL, choose NickServ password as the login method. Some want you to confirm your email address first.

**You can't join a channel.** [IRC basics](irc-basics) has what each reason means. If you have to be logged in, put the login into the network's settings and don't type it each time. With a password (SASL), you are logged in before AppleCat joins anything.

## Messages

**A message wasn't sent.** AppleCat says why. Press Up in the message box to bring the text back, and send it again.

**The times are wrong.** AppleCat shows the server's time, in your time zone. If a server's clock is wrong, type `/set timestamp_own_clock on`.

**Old messages are missing.** What your bouncer or server no longer has can't be brought back. Under History and logs, look whether the history on this computer is on and how long it is kept.

**You don't see someone's messages.** Look at Ignored, friends, relay bots and nick colors in the Tools menu, which has everyone you ignore, and at the filters under Messages in Settings. Someone new may wait under message requests in the Tools menu.

**Joins and quits are missing.** They can be hidden, grouped, or left out for people who haven't said anything lately. The page Joins, quits and away in the channel's settings (Option+Return) has what is shown there.

## Speech, sounds and notifications

**Nothing is spoken.** Check these in turn:

1. Is speech on? Command+Shift+S turns it on or off and says which.
2. Is it on here? Shift+F5 does the same for the open buffer.
3. Is AppleCat in the background? Option+F5 is for that.
4. Is Do not disturb on? Command+Shift+D turns it on or off, and it can turn itself on at the hours you chose.

While VoiceOver is off, nothing is spoken unless the Mac's own voice is on, under Accessibility, Fallback voice in Settings.

**Too much is spoken.** See [With a screen reader](screen-readers).

**A channel or chat is silent.** Shift+F5 turns its speech on or off, and its settings in the Buffer menu can mute it or choose what is spoken of it. The settings of its network have a Speech page, for everything on that network. Messages with words that you chose under "Don't speak messages containing" aren't spoken anywhere.

**There are no sounds.** Type `/debug sounds`: from then on, AppleCat says of each sound whether it played, and if not, why. `/debug sounds off` ends that. These are the usual reasons:

1. Sounds are off, or the volume is low. Sounds in Settings has both, and the profile that says which sounds there are.
2. Do not disturb is on. Command+Shift+D turns it on or off.
3. The buffer is muted. That is under Mute in the Buffer menu.
4. There were many in a short time. Flood protection, on the same page as the volume, says how many may play.
5. They go to another device. That is under When playing.

A sound of your own plays for 15 seconds at most.

**There are no notifications.** `/notifications status` says what holds them back, and `/notifications test` sends one. They come only while AppleCat isn't in front, unless you change that. macOS has a switch for AppleCat as well, under Notifications in System Settings. A Focus of macOS, such as Do Not Disturb, holds them back too, unless you allow AppleCat in it.

**The icon in the Dock has no number.** It shows how many mentions and private messages wait, so there is none when nothing waits. macOS shows it only when AppleCat may show notifications. In System Settings, Notifications, AppleCat, allow them and turn on badges.

**The window is gone, but AppleCat still runs.** AppleCat keeps running when you close the main window if "Keep running in the Dock when closed" is on under General. It is on for new users. Click the icon in the Dock to bring the window back, or press Command+Q to quit.

## Passwords

**AppleCat forgets passwords.** It keeps the key to them in your keychain. When the keychain can't be used or doesn't give the key, AppleCat says so, and forgets new passwords when it closes. If none was saved before, unlock the keychain and save another password: AppleCat asks the keychain again then, and keeps those from before too. [Updates and privacy](updates-privacy) has more.

**AppleCat waits for the keychain.** When the keychain is locked, or macOS asks whether AppleCat's key may be used, AppleCat starts with a small window that says so. Nothing is connected until you have answered macOS. If the keychain doesn't give the key within two minutes, or you say no, AppleCat asks whether to try again or to go on without your passwords. They stay saved either way. When you save your first password while the keychain is locked, AppleCat says that it waits, and goes on meanwhile.

**macOS asks about "AppleCat: key for saved passwords".** Versions from before December 28, 2026 kept this key in another way. The first start after the update reads it once, and macOS asks one last time whether AppleCat may do that. Type the password of your keychain, usually the one you log in to your Mac with, and choose Allow. If you deny it, nothing is lost: AppleCat offers to try again. If you go on without, it forgets new passwords when it closes, and asks again at the next start.

**The key for the passwords isn't in the keychain.** That happens when the folder with your data was moved, or came from another computer. AppleCat then leaves the file with your passwords as it is, and forgets new ones when it closes. Put the folder back where it was, or close AppleCat, take `secrets.json` out of the folder, and type your passwords again. To take passwords along from another computer, use `/backup create -password PASSWORD` there, and restore that backup here.

## Files

**A file offered to you, or by you, doesn't start, and neither does a direct chat.** It goes straight from one computer to the other, so one of the two has to accept connections. The reason is in File transfers and direct chats in the Tools menu, where `/dcc` lists them too, and in the server's buffer. Then try these:

- Let the other side accept the connection. That is DCC send mode, under File transfers in Settings.
- If that has to be you and you are behind a router, three things are needed on the same page: choose a few DCC ports, open these in the router so that they lead to your computer, and type the router's own address, which others see, as the DCC IP address. Without the address, the other side is told one that works only in your home. In commands, they are `/set file_ports 5000-5010` and `/set file_address 203.0.113.5`.
- When the server's buffer says that someone was turned away, the other person probably uses a bouncer, so they connect from another address than AppleCat expected. Try the same file again, and that address is let in. [Encryption and files](encryption-files) has more.
- With a proxy, nobody can connect to your computer. Only you can connect to them.

When the server or your bouncer takes files, uploading is much easier. If it still isn't clear, the raw log has the offer with its address and port.

**A file or direct chat with someone in your own network fails with "No route to host".** macOS may be blocking it. Turn on AppleCat in System Settings, Privacy & Security, Local Network, and try again.

**A transfer won't continue.** If the sender doesn't answer within 15 seconds, AppleCat keeps the part you have. Ask for another offer. To start over in a separate file, type `/dcc get -new ann cat.jpg` with the sender's nick and the file name.

## Starting

**AppleCat starts slowly.** Once after an update that is usual. If it is slow each time, start it without scripts and plugins: `open -na AppleCat --args --no-scripts`. If it is fast then, unload them one by one. If not, tell us, and send the debug report with it.

## Scripts and plugins

If something odd started after you added one, unload it in Scripts and plugins and try again. One that needs a newer AppleCat says so.

## Off-the-Record

**It isn't there.** It needs libotr, such as from Homebrew: `brew install libotr`.

**Your key can't be read.** The keychain didn't give the key to your saved passwords. Unlock it, and start AppleCat again. AppleCat doesn't make another key meanwhile, so nobody has to verify you again. If the old key is gone for good, `/otr newkey` makes another one.

**A message can't be read.** The other program still has a chat that yours doesn't know any more. Type `/otr init` to start again, and ask them to say it once more.

## Updates

**AppleCat can't update itself.** It has to be in the Applications folder, or in another one that you may change. If macOS says that AppleCat was prevented from changing apps, allow it in System Settings under Privacy & Security, App Management. [Updates and privacy](updates-privacy) has more.

## Finding out more

- **Raw log,** in the Tools menu or with `/rawlog -window`, has each line as it goes to the server and comes back. Passwords are hidden in it. Messages aren't, so look through it before you show it to anyone.
- **`/rawlog open`** writes the same lines to a file, which goes on when the window is closed. `/rawlog close` ends it.
- **`/debug sounds`** shows each sound, and why it didn't play.
- **`/debug line`** tells all about the newest line, such as its levels and hidden characters.
- **`/debug errors`** lists the mistakes of scripts and plugins.
- **`/cap`** lists what a server can do and what of that is used.
- **Debug report,** in About AppleCat or with `/debugreport`, has versions, the settings that you changed and the latest errors. It leaves out nicks, channels, networks, addresses, messages and passwords.

## Reporting a problem

Open an issue in [AppleCat for the Mac](https://github.com/CatsAreCool710/applecat.mac/issues) on GitHub. Issues are public. You can also ask in [#applecat on irc.stormux.org](ircs://irc.stormux.org:6697/applecat). The channel is public. Don't post passwords there.

When you report a problem, include as much of this as you can.

- what you did, what you expected, and what happened
- the version, from About AppleCat
- the version of macOS
- whether you use VoiceOver, if it is about reading
- the debug report, after you have read it
