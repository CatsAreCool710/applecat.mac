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
# Exercise the release instructions with local branches and the same check as a push. Nothing leaves the folder.
set -eu
cd "$(dirname "$0")/.."

steps='git switch main && git merge --no-ff dev && git switch dev && git merge --ff-only main && git push origin main dev'
for file in CONTRIBUTING.md scripts/release.py; do
    if ! grep -Fq "$steps" "$file"; then
        echo "try-release: $file needs the merge on both branches before the push" >&2
        exit 1
    fi
done

unset GIT_DIR GIT_INDEX_FILE GIT_WORK_TREE
base=$(cd "${TMPDIR:-/tmp}" && pwd -P)
work=$(mktemp -d "$base/applecat-branches.XXXXXXXX")
[ "$(cd "$work" && pwd -P)" = "$work" ] || exit 1
trap 'rm -rf "$work"' EXIT
hook=$PWD/.githooks/pre-push
git init -q --initial-branch=main "$work"
cd "$work"
git config user.name 'AppleCat tests'
git config user.email 'tests@example.org'
git config commit.gpgsign false

# The example has no program to build. Its check compares both branches with what is on disk.
mkdir scripts
cat > scripts/check.sh <<'EOF'
#!/bin/sh
test "$(git rev-parse main)" = "$(git rev-parse HEAD)" && test "$(git rev-parse dev)" = "$(git rev-parse HEAD)"
EOF
chmod +x scripts/check.sh
git add scripts/check.sh
git commit -qm First
first=$(git rev-parse HEAD)
git switch -q -c dev
git commit -q --allow-empty -m Second
second=$(git rev-parse HEAD)
export GIT_MERGE_AUTOEDIT=no
git switch main && git merge --no-ff dev
merge=$(git rev-parse HEAD)
main="refs/heads/main $merge refs/heads/main $first"
if printf '%s\n' "$main" | sh "$hook" 2>"$work/.git/answer"; then
    echo "try-release: main went ahead of dev" >&2
    exit 1
fi
grep -Fq 'main has commits that dev lacks' "$work/.git/answer"
git switch dev && git merge --ff-only main
printf '%s\n' "$main" "refs/heads/dev $merge refs/heads/dev $second" | sh "$hook"
