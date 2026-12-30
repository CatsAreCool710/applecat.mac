# Working on AppleCat for the Mac

## Setting up

You need the .NET 11 SDK, and to make the app a Mac with Xcode and the `macos` workload, as in the [README](README.md). After cloning, run this once:

```sh
scripts/setup-dev.sh
```

It turns on the hooks, switches to `dev` and gets the libraries. The hooks also use [gitleaks](https://github.com/gitleaks/gitleaks) and [shellcheck](https://www.shellcheck.net) when they are installed.

Without a Mac, the same code is built against Apple's interfaces, which come from NuGet. That finds what doesn't fit, but makes nothing that runs.

## Where things go

The repositories, each with the next as a submodule:

- **`applecat.mac`**: what only the Mac has.
  - `src/AppleCat.Mac`: the app. It only shows what the others decide.
  - `src/AppleCat.Forms`: what the windows of every system have in common, without any toolkit. **It is a copy:** the original is in `applecat.linux`. Change it there, with its tests, and copy it.
- **`applecat.core`**: everything AppleCat does apart from its windows: conversations, settings, history, commands, sounds, what is spoken and in what words. No interface code and no code for only one system. The other versions use it too.
- **`applecat.irc`**: IRC itself. It knows nothing about AppleCat.

The plugins, scripts and website have their own repositories, `applecat-plugins`, `applecat-scripts` and `applecat-site`.

If it can be tested without a window, it belongs in the core. If any IRC program could use it, it belongs in the IRC library.

A change in a library is committed in the library first, on its `dev`. Then the new commit of the submodule is committed in the repository that uses it.

To keep builds from taking the whole processor, `git config applecat.jobs 4` lets the scripts use four at a time.

## Branches

- **`dev`** is where work happens. Larger changes get a branch from it, named for the change, such as `uploads`.
- **`main`** is stable. It only takes merges from `dev`, and only when `scripts/check.sh` passes and someone has used the result with a screen reader and without one.

## Commits

One change per commit, with its tests. The first line is a plain sentence of 72 characters at most that says what changes for someone, such as `Open links with the mouse` or `Keep the place in a list when it changes`. Then comes an empty line, and why it was changed and how it was tried.

A change that people would notice also gets a line in `CHANGELOG.md`, in the same commit: at the top of its heading, so that the newest comes first. The headings are Added, Changed, Removed, Fixed and Security, in this order. Fixed is only for what was wrong in a build that people could have.

## Checks

- **Before a commit:** not on `main`, no secrets, private files or build output, C# formatted, and a good message.
- **Before a push:** `scripts/check.sh`, which also builds without warnings and runs every test. `main` and `dev` can't be rewritten or deleted.

## Rules for the app

- Only AppKit's own controls, and every one with a name.
- Each row of a list is one item with one text for VoiceOver, which `RowCell` gives it.
- New messages never move the keyboard. Only the user does.
- Control, and Control with Option, belong to the system and to VoiceOver.
- What can be tested without AppKit belongs in `AppleCat.Forms`, or in a file of its own that the tests include.
- What people have saved goes on working. An action, or a name where macOS keeps something, stays, or what was saved is changed to the new one, with a test. `tests/AppleCat.Tests/saved-names.txt` has the names that are not from the core, and a test fails when one goes away. `APPLECAT_WRITE_NAMES=1` with the tests puts new ones in.
- No code from other IRC programs. Specifications and observed behavior are fine.
- Names in examples and tests are reserved ones, such as `irc.example.org`. No real people, servers or passwords.

## Releases

Every push to `dev` that changes the program becomes a development build, `X.Y.Z-dev.N`, once the tests pass. The newest three stay on GitHub. On a Mac, `scripts/dmg.sh` makes the same downloads: a disk image, and the zip file that the app updates itself with. The app finds that by the end of its name, `-macos.zip`, which has to stay. The names that people see on the page of a release are in the workflows.

`CHANGELOG.md` is where every version's notes come from. `scripts/release.py check` says whether it is in order.

1. On `dev`: `python3 scripts/release.py X.Y.Z` dates the newest section and commits it.
2. `git switch main && git merge --no-ff dev && git switch dev && git merge --ff-only main && git push origin main dev`. The hook checks that `dev` has the merge before `main` goes up. GitHub tests it, builds it and publishes it with that section as its notes. For 0.1.0, also set the plugins and scripts in the site workflow of [applecat-site](https://github.com/CatsAreCool710/applecat-site) to `main`.
3. On `dev`, run `python3 scripts/release.py next X.Y.Z` with the version after it.

### Building a release again

Whoever wants to know that a download was made from this source can make it again and compare. The same commit gives the same files of AppleCat, in whichever folder it is built:

1. `git clone --recurse-submodules`, and `git checkout --recurse-submodules` with the tag of the version, such as `vX.Y.Z`.
2. The version of the .NET SDK that `global.json` names, and the workload and Xcode that `.github/workflows/package.yml` names.
3. `APPLECAT_VERSION=X.Y.Z scripts/dmg.sh`. For a development build, that is `X.Y.Z-dev.N`.
4. Compare the files `AppleCat.dll` and `AppleCat.*.dll` in both apps, with `shasum -a 256`. The disk image and the zip file themselves always differ, as they have the time in them when they were made.

The clone has to come from GitHub, as the build takes the name of the repository and the commit from it. `scripts/packages.py` stops the build when a library isn't the one that the lock files name.

## License

Every source file starts with the notice of the GNU General Public License, version 3 or later. `scripts/headers.sh --add` writes it into new files, and the commit hook checks for it. What you contribute is under the same license.
