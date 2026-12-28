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
# Fails when anything in an app that a processor runs directly isn't there for both kinds of Mac.
#
#   scripts/processors.sh APP
set -eu

app=$1
list=$(mktemp)
trap 'rm -f "$list"' EXIT
find "$app" -type f >"$list"
found=0
wrong=0
while IFS= read -r file; do
    kinds=$(lipo -archs "$file" 2>/dev/null) || continue
    found=$((found + 1))
    for processor in arm64 x86_64; do
        case " $kinds " in
            *" $processor "*) ;;
            *) echo "processors: $file has nothing for $processor, only $kinds" >&2; wrong=1 ;;
        esac
    done
done <"$list"
lipo "$app/Contents/MacOS/AppleCat" -verify_arch arm64 x86_64 || wrong=1
[ "$wrong" = 0 ] || exit 1
echo "All $found parts are there for Apple silicon and Intel."
