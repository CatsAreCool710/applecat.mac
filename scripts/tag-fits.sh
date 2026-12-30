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
# Whether a version may be published from a commit: exit code 0 when it has no tag yet, or when its
# tag names that commit. GitHub would publish it with the old commit otherwise, and the files would
# not belong to the source that is shown beside them.
#
#   scripts/tag-fits.sh TAG COMMIT [REPOSITORY]
set -eu
tag=$1 commit=$2 from=${3:-origin}

# A tag with a message has a second line, which names the commit.
found=$(git ls-remote "$from" "refs/tags/$tag" "refs/tags/$tag^{}")
at=$(printf '%s\n' "$found" | sed -n '$s/[[:space:]].*//p')
[ -z "$at" ] || [ "$at" = "$commit" ] || {
    echo "tag-fits: $tag is there already, and names $at instead of $commit. Nothing was published." >&2
    exit 1
}
