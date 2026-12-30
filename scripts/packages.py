#!/usr/bin/env python3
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
# Whether the libraries that a build took are the ones in the lock files: name, version and checksum.
# A build for one kind of processor, or for a Mac, can't be compared while it takes them, so this is
# done with what it wrote down.
#
#   scripts/packages.py FOLDER...    the projects, each with its packages.lock.json
#
# .NET itself isn't compared. It isn't in the lock files, and comes from the same place, in the version
# that global.json names.

import json
import pathlib
import sys

OF_DOTNET = ("microsoft.netcore.app.", "microsoft.aspnetcore.app.", "microsoft.net.illink.", "microsoft.macos.")


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def wrong(project):
    """What a project took that its lock file doesn't have."""
    known = {
        (name.lower(), about["resolved"]): about["contentHash"]
        for packages in read(project / "packages.lock.json")["dependencies"].values()
        for name, about in packages.items()
        if "contentHash" in about
    }
    taken = read(project / "obj" / "project.assets.json")["libraries"]
    for title, about in taken.items():
        name, version = title.lower().split("/")
        if about["type"] != "package" or name.startswith(OF_DOTNET):
            continue
        if (name, version) not in known:
            yield f"{project}: {title} isn't in packages.lock.json"
        elif known[name, version] != about.get("sha512"):
            yield f"{project}: {title} isn't the one in packages.lock.json"


problems = [problem for folder in sys.argv[1:] for problem in wrong(pathlib.Path(folder))]
for problem in problems:
    print("packages: " + problem, file=sys.stderr)
sys.exit(1 if problems or len(sys.argv) < 2 else 0)
