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

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using AppleCat.Mac;

namespace AppleCat.Tests;

/// <summary>Sounds that the system's own player refuses.</summary>
public sealed class OggSoundTests
{
    private static string FileOf(string kind) => Path.Combine(AppContext.BaseDirectory, "SoundFiles", "beep." + kind);

    [Theory]
    [InlineData("ogg", 1)]
    [InlineData("opus", 2)]
    public void It_sounds_as_it_should(string kind, int channels)
    {
        var wave = OggSound.Read(FileOf(kind), 15)!;
        Assert.Equal("RIFF"u8, wave.AsSpan(0, 4));
        Assert.Equal("WAVEfmt "u8, wave.AsSpan(8, 8));
        Assert.Equal(wave.Length - 8, BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(4)));
        Assert.Equal(wave.Length - 44, BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(40)));
        Assert.Equal(channels, BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(22)));
        var rate = BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24));
        var samples = MemoryMarshal.Cast<byte, short>(wave.AsSpan(44)).ToArray().Where((_, i) => i % channels == 0).ToArray();
        Assert.InRange(samples.Length / (double)rate, 0.39, 0.45);

        // A tone of 660 a second, for 0.4 seconds.
        Assert.InRange(samples.Zip(samples.Skip(1)).Count(p => p.First < -300 && p.Second >= -300), 250, 280);
    }

    [Fact]
    public void Only_as_much_as_is_heard_is_read()
    {
        var (all, some) = (OggSound.Read(FileOf("ogg"), 15)!, OggSound.Read(FileOf("ogg"), 0.1)!);
        Assert.InRange(some.Length, all.Length / 5, all.Length / 2);
    }

    [Theory]
    [InlineData("wav")]
    [InlineData("mp3")]
    [InlineData("flac")]
    public void The_system_reads_other_kinds(string kind) => Assert.Null(OggSound.Read(FileOf(kind), 15));

    [Theory]
    [InlineData("ogg")]
    [InlineData("opus")]
    public void A_broken_file_ends_in_a_sound_or_an_error(string kind)
    {
        var path = Path.Combine(Path.GetTempPath(), $"applecat-{Guid.NewGuid():N}.{kind}");
        try
        {
            File.WriteAllBytes(path, [.. "OggS"u8, .. new byte[200]]);
            Assert.Throws<InvalidDataException>(() => OggSound.Read(path, 15));
            var whole = File.ReadAllBytes(FileOf(kind));
            for (var at = 60; at < whole.Length; at += 97)
            {
                File.WriteAllBytes(path, whole[..at]);
                _ = Record.Exception(() => OggSound.Read(path, 15));
                var broken = (byte[])whole.Clone();
                broken[at] ^= 0xff;
                File.WriteAllBytes(path, broken);
                _ = Record.Exception(() => OggSound.Read(path, 15));
            }
        }
        finally
        {
            File.Delete(path);
        }
    }
}
