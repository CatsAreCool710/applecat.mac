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
using Concentus;
using Concentus.Oggfile;
using NVorbis;

namespace AppleCat.Mac;

/// <summary>Reads ogg and opus files, which NSSound knows the length of but doesn't play, and has them as what it does.</summary>
internal static class OggSound
{
    /// <summary>Opus always gives this, whatever it was made from.</summary>
    private const int OpusRate = 48000;

    /// <summary>The start of a wav file, up to the sound itself.</summary>
    private const int Head = 44;

    /// <summary>A file as a wav file, or null when it is of another kind.</summary>
    /// <param name="longest">How many seconds of it are enough.</param>
    public static byte[]? Read(string path, double longest)
    {
        using var file = File.OpenRead(path);
        Span<byte> start = stackalloc byte[64];
        start = start[..file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)];
        file.Position = 0;
        return !start.StartsWith("OggS"u8) ? null
            : start.IndexOf("OpusHead"u8) >= 0 ? ReadOpus(file, longest)
            : start.IndexOf("\u0001vorbis"u8) >= 0 ? ReadVorbis(file, longest)
            : throw new InvalidDataException("An ogg file needs Vorbis or Opus in it");
    }

    private static byte[] ReadOpus(Stream file, double longest)
    {
        // It would look for a library of the system first, and load whatever has its name.
        OpusCodecFactory.AttemptToUseNativeLibrary = false;
        var opus = new OpusOggReadStream(OpusCodecFactory.CreateDecoder(OpusRate, 2), file);
        var samples = new List<short>();
        var most = (int)(longest * OpusRate) * 2;
        while (samples.Count < most && opus.HasNextPacket)
        {
            samples.AddRange(opus.DecodeNextPacket() ?? []);
        }

        return Wave(samples, OpusRate, 2);
    }

    private static byte[] ReadVorbis(Stream file, double longest)
    {
        using var vorbis = new VorbisReader(file, closeOnDispose: false);
        if (vorbis.Channels is not (1 or 2) || vorbis.SampleRate is < 8000 or > 192000)
        {
            throw new InvalidDataException("Only usual mono and stereo sounds can be played");
        }

        var samples = new List<short>();
        var most = (int)(longest * vorbis.SampleRate) * vorbis.Channels;
        var part = new float[4096 * vorbis.Channels];
        while (samples.Count < most && vorbis.ReadSamples(part) is > 0 and var count)
        {
            foreach (var sample in part.AsSpan(0, count))
            {
                samples.Add((short)Math.Clamp(sample * 32768, short.MinValue, short.MaxValue));
            }
        }

        return Wave(samples, vorbis.SampleRate, vorbis.Channels);
    }

    private static byte[] Wave(List<short> samples, int rate, int channels)
    {
        if (samples.Count == 0)
        {
            throw new InvalidDataException("There is no sound in it");
        }

        var wave = new byte[Head + (samples.Count * 2)];
        var all = wave.AsSpan();
        "RIFF"u8.CopyTo(all);
        BinaryPrimitives.WriteInt32LittleEndian(all[4..], wave.Length - 8);
        "WAVEfmt "u8.CopyTo(all[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(all[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(all[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(all[22..], (short)channels);
        BinaryPrimitives.WriteInt32LittleEndian(all[24..], rate);
        BinaryPrimitives.WriteInt32LittleEndian(all[28..], rate * channels * 2);
        BinaryPrimitives.WriteInt16LittleEndian(all[32..], (short)(channels * 2));
        BinaryPrimitives.WriteInt16LittleEndian(all[34..], 16);
        "data"u8.CopyTo(all[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(all[40..], samples.Count * 2);
        for (var i = 0; i < samples.Count; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(all[(Head + (i * 2))..], samples[i]);
        }

        return wave;
    }
}
