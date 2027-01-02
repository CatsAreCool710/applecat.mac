# Updates and privacy

## Updates

AppleCat looks for a new version once a day, or as often as you choose on the Updates tab of the General page in Settings. It tells you when there is one, and downloads and installs nothing before you say so. When looking for one hasn't worked for two weeks, it tells you that, and why.

Check for updates in the Help menu, or `/update`, looks right away and shows what is new. There, Update and restart installs it, Skip this version leaves it out, and Open web page shows it in your browser. To have that window open by itself when there is a new version, turn on "Open the update window when there is a new AppleCat" on the Updates tab.

AppleCat checks what it downloaded, quits, puts the new version in the place of the old one, and starts again. If that fails, the version you had stays.

For that, AppleCat has to be in the Applications folder, or in another one that you may change. macOS can want you to allow it, in System Settings under Privacy & Security, App Management. A copy that you built from the source can't update itself.

A development build updates to the next development build, and a finished release to the next release. Update AppleCat to, on the Updates tab, changes that, and so does `/set update_channel dev` or `stable`. Development builds have the newest changes and may have bugs. `/update -install` installs it, and `/update -skip` leaves that version out.

Scripts and plugins have a check of their own there: never, when AppleCat starts, every day or every week. When some of yours have a newer version, you are told which. Update them in Scripts and plugins, or with `/script update` and `/plugin update`. What you wrote yourself or changed stays as it is, unless you say otherwise for that one.

Setup in the Help menu has one choice for both, once a day or never. When you chose something else in Settings, it says what, and nothing changes unless you change it there.

After an update, AppleCat shows what is new when it starts. What's new, in the Help menu, shows it at any time. Show what's new after an update, on the General page of Settings, turns off that it opens by itself.

## What others can see

- The network sees your address, and on many networks others do too. Some hide it once you are logged in.
- Programs of others can ask which program you use and what time it is there. You choose the answers under Default messages in Settings, or turn them off.
- Others see that you are typing, on servers that pass it on. Send typing notifications, under Privacy and security, Privacy in Settings, turns that off.
- When you turn on titles or pictures of links, or pictures of people and networks, the sites that have them see your address, or that of your proxy.
- AppleCat itself sends nothing about you to anyone. It asks GitHub for updates, and the AppleCat website for the list of scripts and plugins.

## What is kept

Settings and history are in `~/Library/Application Support/AppleCat`. To keep them elsewhere, start AppleCat with a folder of your own:

    open -n -a AppleCat --args --data FOLDER

FOLDER is a whole path, such as `~/Chats`. Without `-n`, macOS only brings an AppleCat that is running to the front, and leaves out the folder.

Passwords and keys are encrypted in a file there, and the key to it is in your keychain. When the keychain can't be used, AppleCat forgets passwords when it closes, and says so.

AppleCat gets the key with a program of macOS, `/usr/bin/security`, so that macOS doesn't ask again after each update. Your other programs could get the key in the same way without a question, so this protects your passwords from other people and in copies of the file, and not from a program that you run.

When you remove AppleCat, that folder and the key stay. To take them away too, delete the folder, and in Keychain Access the entry "AppleCat: key for saved passwords". Without the key, nobody can read the saved passwords any more, also not in a copy of the folder.

Open data folder, in About AppleCat, opens that folder. If something goes wrong, `errors.log` in it tells what. Debug report, in About AppleCat, puts the latest errors together with versions and changed settings, without names, addresses or messages, so that you can copy it into a report. Nothing is sent by itself.
