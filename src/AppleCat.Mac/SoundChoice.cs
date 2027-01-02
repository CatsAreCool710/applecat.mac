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

using AppleCat.Core;

namespace AppleCat.Mac;

internal static class SoundChoice
{
    /// <summary>Fewer than this never have to make room, whatever the user chose.</summary>
    private const int Least = 6;

    /// <summary>The highest number that sound_flood_together takes.</summary>
    private const int Most = 20;

    /// <summary>How many may play together, by what the user set. Without a time to count them in, that is any number.</summary>
    public static int MostOf(Preferences preferences) =>
        preferences is { SoundGap: > 0, LimitsSounds: true } ? Math.Clamp(preferences.SoundsTogether, Least, Most) : Most;

    /// <summary>Someone wants the user, so this is heard even when there is no room for it.</summary>
    public static bool IsPersonal(SoundEvent sound) => sound is SoundEvent.Mention or SoundEvent.HighlightWord or SoundEvent.Private;

    /// <summary>Whether one more may play, and whether the oldest has to end for it.</summary>
    /// <param name="playing">How many are heard now.</param>
    /// <param name="starting">How many are about to be.</param>
    public static (bool Plays, bool EndsOldest) Room(int playing, int starting, int most, bool isPersonal) =>
        playing + starting < most ? (true, false) : (isPersonal, isPersonal && playing > 0);

    public static void Play(string? own, string usual, Func<string, bool> tryPlay)
    {
        if (own is null || !tryPlay(own))
        {
            tryPlay(usual);
        }
    }
}
