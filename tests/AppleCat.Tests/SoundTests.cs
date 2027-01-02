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
using SoundChoice = AppleCat.Mac.SoundChoice;

namespace AppleCat.Tests;

public sealed class SoundTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_file_the_Mac_cannot_play_leaves_the_usual_sound(bool usualPlays)
    {
        var tried = new List<string>();
        SoundChoice.Play("my.wav", "usual.wav", file =>
        {
            tried.Add(file);
            return file == "usual.wav" && usualPlays;
        });
        Assert.Equal(["my.wav", "usual.wav"], tried);
    }

    [Theory]
    [InlineData(4, 250, true, 6)]
    [InlineData(12, 250, true, 12)]
    [InlineData(20, 5000, true, 20)]
    [InlineData(4, 0, true, 20)]
    [InlineData(4, 250, false, 20)]
    public void As_many_sounds_play_together_as_the_user_chose(int together, int gap, bool limits, int most)
    {
        var p = new Preferences { SoundsTogether = together, SoundGap = gap, LimitsSounds = limits };
        Assert.Equal(most, SoundChoice.MostOf(p));
        Assert.Equal((true, false), SoundChoice.Room(most - 2, 1, most, isPersonal: false));
        Assert.Equal((false, false), SoundChoice.Room(most - 1, 1, most, isPersonal: false));
    }

    [Fact]
    public void A_mention_ends_the_oldest_sound_when_there_is_no_room()
    {
        Assert.Equal((true, true), SoundChoice.Room(6, 0, 6, isPersonal: true));
        Assert.Equal((true, true), SoundChoice.Room(1, 5, 6, isPersonal: true));

        // None of those that are about to play can be ended yet.
        Assert.Equal((true, false), SoundChoice.Room(0, 6, 6, isPersonal: true));
        Assert.Equal([SoundEvent.Private, SoundEvent.Mention, SoundEvent.HighlightWord], Enum.GetValues<SoundEvent>().Where(SoundChoice.IsPersonal));
    }

    [Theory]
    [InlineData(null, "usual.wav")]
    [InlineData("my.wav", "my.wav")]
    public void One_sound_is_enough(string? own, string wanted)
    {
        var tried = new List<string>();
        SoundChoice.Play(own, "usual.wav", file =>
        {
            tried.Add(file);
            return true;
        });
        Assert.Equal(wanted, Assert.Single(tried));
    }
}
