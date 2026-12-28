# Updates and privacy

## Updates

AppleCat looks for a new version once a day, or as often as you choose on the Updates tab of the General page in Settings. It shows what is new, and asks before it downloads or installs anything. Update and restart installs it, Skip this version leaves it out, and Open web page shows it in your browser.

AppleCat checks what it downloaded, exits, puts the new version in the place of the old one, and starts again. If that fails, the version you had stays.

For that, AppleCat has to be in the Applications folder, or in another one that you may change. macOS can want you to allow it, in System Settings under Privacy & Security, App Management. A copy that you built from the source can't update itself.

Update AppleCat to, on the same tab, has stable releases, or development builds, which have the newest changes and may have bugs. `/set update_channel dev` or `stable` does the same. `/update` looks for a new version right away, as Check for updates in the Help menu does. `/update -install` installs it, and `/update -skip` leaves that version out.

Scripts and plugins have a check of their own there: never, when AppleCat starts, every day or every week. When some of yours have a newer version, you are told which. Update them in Scripts and plugins, or with `/script update` and `/plugin update`.

Setup in the Help menu has one choice for both, once a day or never. When you chose something else in Settings, it says what, and nothing changes unless you change it there.

What's new, in the Help menu, shows what changed in the version you have.

## What others can see

- The network sees your address, and on many networks others do too. Some hide it once you are logged in.
- Programs of others can ask which program you use and what time it is there. You choose the answers under Default messages in Settings, or turn them off.
- AppleCat itself sends nothing about you to anyone. It asks GitHub for updates, and the AppleCat website for the list of scripts and plugins.

## What is kept

Settings and history are in `~/Library/Application Support/AppleCat`. To keep them elsewhere, start AppleCat with a folder of your own:

    open -a AppleCat --args --data FOLDER

Passwords and keys are encrypted in a file there, and the key to it is in your keychain. When the keychain can't be used, AppleCat forgets passwords when it closes, and says so.

AppleCat gets the key with a program of macOS, `/usr/bin/security`, so that macOS doesn't ask again after each update. Your other programs could get the key in the same way without a question, as on Windows, so this protects your passwords from other people and in copies of the file, and not from a program that you run.

If something goes wrong, `errors.log` in that folder tells what. Debug report, in About AppleCat, puts the latest errors together with versions and changed settings, without names, addresses or messages, so that you can copy it into a report. Nothing is sent by itself.
