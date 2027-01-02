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
# Makes what people download, in artifacts/release: AppleCat.app in a zip, for both kinds of
# processor. It needs a Mac. Installs and starts nothing.
#
#   scripts/pack.sh [OPTION...]    more options for dotnet build
#
# The app looks for newer versions by the end of this name, so it has to stay the same.
#
# With the name of a certificate in APPLECAT_SIGN, such as "Developer ID Application: Ann (ABC)", the
# app is signed with that. Otherwise its signature only says that nothing in it was changed.
set -eu
cd "$(dirname "$0")/.."

export MSBUILDDISABLENODEREUSE=1
jobs=${APPLECAT_JOBS:-$(git config --get applecat.jobs || true)}
quiet="${jobs:+-maxcpucount:$jobs} -p:UseSharedCompilation=false -verbosity:quiet -nologo"
version=${APPLECAT_VERSION:-$(scripts/version.sh)}
app=src/AppleCat.Mac/bin/Release/net11.0-macos/AppleCat.app
zip=artifacts/release/AppleCat-$version-macos.zip

rm -rf "$app" "$zip"
mkdir -p artifacts/release

# What's new, by development build when this is one and git can tell.
news=
case $version in
    *-dev.*)
        if git rev-parse --quiet --verify HEAD >/dev/null 2>&1; then
            news=$PWD/artifacts/news.md
            python3 scripts/release.py news "$version" >"$news"
        fi
        ;;
esac
# ContinuousIntegrationBuild leaves out the folder that it is built in, so that anyone who builds the same source gets
# the same files.
# shellcheck disable=SC2086 # Several options.
dotnet build src/AppleCat.Mac --configuration Release "-p:Version=$version" ${news:+"-p:AppleCatNews=$news"} \
    -p:DebugType=none -p:ContinuousIntegrationBuild=true $quiet "$@"

# The app's own list of packages is off on a Mac, so what it took is compared afterwards.
python3 scripts/packages.py applecat.core/src/AppleCat.Core src/AppleCat.Forms src/AppleCat.Mac
sh scripts/check-download.sh "$app/Contents/Resources"
if [ -n "${APPLECAT_SIGN:-}" ]; then
    codesign --force --deep --options runtime --timestamp --entitlements src/AppleCat.Mac/Entitlements.plist --sign "$APPLECAT_SIGN" "$app"
fi

# What an update checks too, before it takes the place of the app that is there.
codesign --verify --deep --strict "$app"
number=$(plutil -extract CFBundleShortVersionString raw -o - "$app/Contents/Info.plist")
build=$(plutil -extract CFBundleVersion raw -o - "$app/Contents/Info.plist")
[ "$build" = "$number" ] || number=$number-dev.$build
[ "$number" = "$version" ] || { echo "pack: the app says that it is version $number and not $version, so nobody could update to it" >&2; exit 1; }
for processor in arm64 x86_64; do
    lipo "$app/Contents/MacOS/AppleCat" -verify_arch "$processor" || { echo "pack: there is nothing for $processor" >&2; exit 1; }
done
if grep -rqF "$PWD/" "$app"; then
    echo "pack: the app has the folder in it that it was built in" >&2
    exit 1
fi
ditto -c -k --keepParent "$app" "$zip"
(cd artifacts/release && shasum -a 256 "$(basename "$zip")")
