// AppleCat, an accessible IRC client for macOS
// Copyright (C) 2026 Jeremiah Ticket
//
// This program is free software: you can redistribute it and/or modify it under
// the terms of the GNU General Public License as published by the Free Software
// Foundation, either version 3 of the License, or (at your option) any later
// version.
//
// This program is distributed in the hope that it will be useful, but WITHOUT ANY
// WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
// PARTICULAR PURPOSE. See the GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License along with
// this program. If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-or-later

namespace AppleCat.Mac;

/// <summary>How long an answer stays at the bottom of the window. Times are in milliseconds.</summary>
internal sealed class AnswerCaption
{
    private long _earliest;
    private bool _hasTyped;

    public bool IsShown => _earliest > 0;

    public void Show(long now)
    {
        _earliest = now + 10000;
        _hasTyped = false;
    }

    public void Hide() => _earliest = 0;

    public void Typed() => _hasTyped = true;

    public bool MayHide(long now) => IsShown && _hasTyped && now >= _earliest;
}
