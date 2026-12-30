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

using System.Diagnostics;
using AppleCat.Core;

namespace AppleCat.Mac;

/// <summary>Plays sounds. They can overlap, and nothing waits for them.</summary>
internal sealed class SoundPlayer : IDisposable
{
    /// <summary>So many at once are enough. The newest can go.</summary>
    private const int Most = 6;

    /// <summary>The user's own file can be a whole song. This much of it is enough.</summary>
    private const double Longest = 15;

    /// <summary>How long the last sounds may go on when AppleCat closes.</summary>
    private static readonly TimeSpan Ending = TimeSpan.FromSeconds(2);

    private readonly List<NSSound> _playing = [];

    /// <summary>What the user wants the sounds played by, or nothing for what everything else uses.</summary>
    public string Device { get; set; } = "";

    /// <summary>The file of AppleCat's own sound for something.</summary>
    private static string FileOf(SoundEvent sound)
    {
        // In the app, what isn't code can be in a folder of its own.
        var name = Path.Combine("Sounds", Sounds.Of(sound).File + ".wav");
        var beside = Path.Combine(AppContext.BaseDirectory, name);
        return File.Exists(beside) ? beside : Path.Combine(NSBundle.MainBundle.ResourcePath ?? "", name);
    }

    private static readonly HashSet<string> _reported = new(StringComparer.Ordinal);

    private static void Report(string file)
    {
        if (_reported.Add(file))
        {
            ErrorLog.Write(file + " couldn't be played");
        }
    }

    private static NSSound? Open(string file)
    {
        try
        {
            return OggSound.Read(file, Longest) is { } wave ? new NSSound(NSData.FromArray(wave)) : new NSSound(file, byRef: true);
        }
#pragma warning disable CA1031 // AppKit can refuse the file at construction, before Play can say no. A broken ogg file fails in many ways.
        catch (Exception)
#pragma warning restore CA1031
        {
            Report(file);
            return null;
        }
    }

    /// <summary>What to tell someone about a file that isn't heard, or null.</summary>
    public static string? WhyNot(string file)
    {
        if (!File.Exists(file))
        {
            return "There is no such file";
        }

        using var sound = Open(file);
        return sound?.Duration() > 0 ? null : "This Mac can't play that kind of file";
    }

    /// <summary>Plays the user's file for something if there is one, and AppleCat's if not.</summary>
    public void Play(SoundEvent sound, IReadOnlyDictionary<SoundEvent, string> files, int volume)
        => SoundChoice.Play(files.GetValueOrDefault(sound), FileOf(sound), file => Play(file, volume));

    /// <summary>Plays a file.</summary>
    public bool Play(string file, int volume)
    {
        if (_playing.Count >= Most || !File.Exists(file))
        {
            return false;
        }

        // One that was pulled out just now can't be used, and then the usual one plays it.
        if (SoundDevices.IdOf(Device) is { } device && Play(file, volume, device))
        {
            return true;
        }

        return Play(file, volume, null);
    }

    private bool Play(string file, int volume, string? device)
    {
        if (Open(file) is not { } one)
        {
            return false;
        }

        // Ears hear steps of loudness, not of strength.
        one.Volume = (float)Math.Pow(Math.Clamp(volume, 0, 100) / 100.0, 2);
        if (device is not null)
        {
            one.PlaybackDeviceID = device;
        }

        one.DidFinishPlaying += (_, _) => _playing.Remove(one);
        if (!one.Play())
        {
            one.Dispose();
            Report(file);
            return false;
        }

        _playing.Add(one);
        NSTimer.CreateScheduledTimer(Longest, _ => one.Stop());
        return true;
    }

    /// <summary>Waits until what was asked for last, such as the sound of disconnecting, is heard to its end, but not for long.</summary>
    public async Task FinishAsync()
    {
        for (var since = Stopwatch.GetTimestamp(); _playing.Count > 0 && Stopwatch.GetElapsedTime(since) < Ending;)
        {
            await Task.Delay(20);
        }
    }

    public void Dispose() => _playing.ToList().ForEach(s => s.Stop());
}
