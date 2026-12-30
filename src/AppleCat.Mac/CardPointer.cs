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

/// <summary>The pointer has time to cross the gap in either direction.</summary>
internal sealed class CardPointer(Action close)
{
    private bool _source;
    private bool _card;
    private int _turn;

    public required Action<TimeSpan, Action> Later { get; init; }

    public void Source(bool inside) => Change(ref _source, inside);

    public void Card(bool inside) => Change(ref _card, inside);

    private void Change(ref bool was, bool inside)
    {
        if (was == inside)
        {
            return;
        }

        was = inside;
        var turn = ++_turn;
        if (!_source && !_card)
        {
            Later(TimeSpan.FromMilliseconds(300), () =>
            {
                if (turn == _turn)
                {
                    close();
                }
            });
        }
    }
}
