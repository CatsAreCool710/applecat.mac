#!/bin/sh
#
# AppleCat, an accessible IRC client for macOS
# Copyright (C) 2026 Jeremiah Ticket
#
# This program is free software: you can redistribute it and/or modify it under
# the terms of the GNU General Public License as published by the Free Software
# Foundation, either version 3 of the License, or (at your option) any later
# version.
#
# This program is distributed in the hope that it will be useful, but WITHOUT ANY
# WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
# PARTICULAR PURPOSE. See the GNU General Public License for more details.
#
# You should have received a copy of the GNU General Public License along with
# this program. If not, see <https://www.gnu.org/licenses/>.
#
# SPDX-License-Identifier: GPL-3.0-or-later
#
# Makes a disk image, in artifacts/release: AppleCat.app and a link to the Applications folder to
# drag it to. The app is the one that pack.sh makes, which this starts first. It needs a Mac, opens
# no window, and leaves nothing mounted.
#
#   scripts/dmg.sh [OPTION...]    more options for dotnet build
#
# Without git, the version has to be in APPLECAT_VERSION. APPLECAT_SIGN is as for pack.sh.
set -eu
cd "$(dirname "$0")/.."

APPLECAT_VERSION=${APPLECAT_VERSION:-$(scripts/version.sh)}
export APPLECAT_VERSION
app=src/AppleCat.Mac/bin/Release/net11.0-macos/AppleCat.app
image=artifacts/release/AppleCat-$APPLECAT_VERSION.dmg

mkdir -p artifacts/release
rm -f "$image"
place=$(mktemp -d artifacts/dmg-XXXXXX)
mounted=$place/mounted
isgood=

# However it ends, nothing stays behind, and an image that wasn't checked doesn't either.
clean() {
    if [ -e "$mounted/AppleCat.app" ] || mount | grep -qF "/$mounted ("; then
        hdiutil detach "$mounted" -quiet || hdiutil detach "$mounted" -force -quiet || echo "dmg: $mounted is still mounted" >&2
    fi
    # Only what this made. Were the image still mounted, the folder would stay.
    rm -rf "$place/image"
    rmdir "$mounted" "$place" 2>/dev/null || true
    [ -n "$isgood" ] || rm -f "$image"
}
trap clean EXIT
trap 'exit 1' HUP INT TERM

scripts/pack.sh "$@"

mkdir "$place/image" "$mounted"
ditto "$app" "$place/image/AppleCat.app"
ln -s /Applications "$place/image/Applications"
hdiutil create -volname AppleCat -srcfolder "$place/image" -fs HFS+ -format ULFO "$image" > /dev/null
hdiutil verify "$image" > /dev/null

# What people get is what was made: the same files, and a signature that fits them.
hdiutil attach "$image" -readonly -nobrowse -noautoopen -mountpoint "$mounted" > /dev/null
diff -r "$app" "$mounted/AppleCat.app"
codesign --verify --deep --strict "$mounted/AppleCat.app"
[ "$(readlink "$mounted/Applications")" = /Applications ]
isgood=yes
(cd artifacts/release && shasum -a 256 "$(basename "$image")")
