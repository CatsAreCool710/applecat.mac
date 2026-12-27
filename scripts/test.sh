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
# Runs every test. They need no Mac, and open no window.
set -eu
cd "$(dirname "$0")/.."

# Leaves nothing running afterwards. To keep some of the computer free, set how many
# things are built at once: git config applecat.jobs 4
export MSBUILDDISABLENODEREUSE=1
jobs=${APPLECAT_JOBS:-$(git config --get applecat.jobs || true)}
quiet="${jobs:+-maxcpucount:$jobs} -p:UseSharedCompilation=false -verbosity:quiet -nologo"
# shellcheck disable=SC2086 # Several options.
dotnet build tests/AppleCat.Tests --configuration Release $quiet
exec dotnet tests/AppleCat.Tests/bin/Release/net11.0/AppleCat.Tests.dll "$@"
