# Encryption and files

Encryption, in the Buffer menu, has Off-the-Record and FiSH in a window. The commands are here.

## Off-the-Record

For private chats with someone whose program has it too. It needs libotr, such as from Homebrew: `brew install libotr`. `/otr init` starts it. Only the two of you can read what is said then, not the server or a bouncer.

To be sure who is there, compare a secret that only you both know:

    /otr authq Where did we meet? Paris

- **It is between two programs.** Your other devices on the same bouncer, and theirs, can't read what is said. They show only the encrypted text, or nothing.
- **Another key than before** is told to you. The other person may have a new computer, or it is someone else. Compare a secret again before you say anything important.
- **When someone changes their nick,** the encryption goes along. It ends if the new nick was somebody else's a moment ago. Nothing that you type is sent then until you choose what to do.
- **When it ends,** also because they closed their program, nothing is sent either until you type `/otr finish` to go on without it, or `/otr init` to start again. So nothing goes out unencrypted by accident.
- **After AppleCat was closed during such a chat,** nothing is sent there either until you type one of these two.
- **A message that can't be read** was encrypted for a chat that isn't there any more on your side. AppleCat tells you so. Type `/otr init`, and ask them to say it again.
- **There are no reactions** in encrypted chats, as everybody in between could read them.

## FiSH

One key for everyone in a channel or private chat. `/setkey` sets it, and `/delkey` stops encrypting and forgets the key. A key of several words needs the name before it, such as `/setkey #cats red green blue`. Tell others the key some other way than IRC. It is older and weaker than Off-the-Record: whoever gets the key can read everything, also what was said before.

## What AppleCat does with it

What is said there stays out of the history, logs, notifications and scripts, unless you choose otherwise. Only you can change that. No script can.

## Sending files

- **To the server:** with a server or bouncer that takes files, or an upload site of your own, paste or drop one, or use Upload file in the Buffer menu. Others get a link. Where and when a photo was taken, and with what, is removed from JPEG, PNG and GIF pictures first, and your own file stays as it is. A name with a date in it becomes `picture`. Other pictures and videos that have such data, or may have it, are held back: AppleCat says why, and asks whether to send it as it is. `/upload -keep FILE` does that for any file, and Settings, File transfers can turn this off.
- **To a person (DCC):** the file goes straight to them. Each of you learns the other's address, and one of you must be able to accept connections. It isn't encrypted, unless you turn on "Encrypt DCC files and chats you start" under File transfers in Settings, and their client can do that too.

When you wait for the other person to connect, AppleCat lets in only the address that the server shows for them. Someone else is turned away, and you hear of it. A person with a bouncer comes from another address than the server shows. Try again then, and the address that was turned away is let in. If the server shows no address, AppleCat takes the first who connects, and tells you from where.

In an encrypted chat, only the link to a file is encrypted. The file isn't, and the site that keeps it can see it. AppleCat says so before one goes.

**Upload sites:** under File transfers, Uploads in Settings you choose where files go on networks that take none.

- catbox.moe takes any file and needs no key. What you send without a key can't be deleted later.
- imgbb.com takes only pictures, and needs the API key of your account there.
- For a server of your own, choose the program it runs and type its address: Zipline, Chibisafe, XBackBone, rustypaste, linx-server or 0x0.
- For any other site, choose Another. Many sites give you a ShareX file, which ends in `.sxcu`. Import a ShareX file fills in the page from it and says where your files will go. Nothing changes until you save the settings.

Your key is kept with your passwords and goes only to that site. "Use the site also where the server takes files" uses it on all networks. `/help upload` has the commands.

AppleCat asks before it takes a file, except from accounts that you trust. `/dcc trust ann` takes files of up to 1 GB from ann's account without asking, and `/dcc trust -remove ann` asks again. macOS warns before it opens a program that someone sent you, as it does with those from the web.

## Direct chats

DCC chat, in the menu of a nick, is a buffer that goes straight to the other person and not through the server. It goes on when the network is lost. You see each other's address.

- **To accept one:** type `/dcc chat ann`, or press Return on it under File transfers and direct chats.
- **To encrypt it:** type `/dcc chat -secure ann`. Both of you are shown a fingerprint. If it is the same, nobody is in between.
