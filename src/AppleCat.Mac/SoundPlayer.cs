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
using AVFoundation;
using CoreFoundation;

namespace AppleCat.Mac;

/// <summary>
/// Plays sounds. They can overlap, and nothing waits for them: after a few quiet seconds the system
/// takes a while to wake what plays them, so they start on a queue of their own. What is known about
/// them here is for the main thread only.
/// </summary>
internal sealed class SoundPlayer : IDisposable
{
    /// <summary>The user's own file can be a whole song. This much of it is enough.</summary>
    private const double Longest = 15;

    /// <summary>How long the last sounds may go on when AppleCat closes.</summary>
    private static readonly TimeSpan Ending = TimeSpan.FromSeconds(2);

    private readonly DispatchQueue _queue = new("AppleCat sounds");
    private readonly List<AVAudioPlayer> _playing = [];
    private int _starting;

    /// <summary>Is told which sounds couldn't be played, and why.</summary>
    public Hearing? Hearing { get; set; }

    /// <summary>What the user wants the sounds played by, or nothing for what everything else uses.</summary>
    public string Device { get; set; } = "";

    /// <summary>How many may play together. For one more, a mention or private message ends the oldest, and anything else isn't played.</summary>
    public int Most { get; set; } = SoundChoice.MostOf(new());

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
        lock (_reported)
        {
            if (!_reported.Add(file))
            {
                return;
            }
        }

        ErrorLog.Write(file + " couldn't be played");
    }

    private static AVAudioPlayer? Open(string file)
    {
        AVAudioPlayer? player = null;
        try
        {
            if (OggSound.Read(file, Longest) is { } wave)
            {
                using var data = NSData.FromArray(wave);
                player = AVAudioPlayer.FromData(data, out _);
            }
            else
            {
                using var url = NSUrl.CreateFileUrl(file, false, null);
                player = AVAudioPlayer.FromUrl(url, out _);
            }
        }
#pragma warning disable CA1031 // A broken file fails in many ways.
        catch (Exception)
#pragma warning restore CA1031
        {
        }

        if (player is null)
        {
            Report(file);
        }

        return player;
    }

    /// <summary>What to tell someone about a file that isn't heard, or null.</summary>
    public static string? WhyNot(string file)
    {
        if (!File.Exists(file))
        {
            return "There is no such file";
        }

        using var sound = Open(file);
        return sound?.Duration > 0 ? null : "This Mac can't play that kind of file";
    }

    /// <summary>Plays the user's file for something if there is one, and AppleCat's if not.</summary>
    public void Play(SoundEvent sound, IReadOnlyDictionary<SoundEvent, string> files, int volume)
        => Start(files.GetValueOrDefault(sound), FileOf(sound), volume, SoundChoice.IsPersonal(sound));

    /// <summary>Plays a file.</summary>
    public void Play(string file, int volume) => Start(null, file, volume);

    private void Start(string? own, string usual, int volume, bool isPersonal = false)
    {
        var (plays, endsOldest) = SoundChoice.Room(_playing.Count, _starting, Most, isPersonal);
        var sound = Path.GetFileNameWithoutExtension(usual);
        if (!plays)
        {
            Hearing?.NotPlayed(sound, $"{Most} sounds play already");
            return;
        }

        if (endsOldest)
        {
            End(_playing[0]);
        }

        _starting++;
        var name = Device;
        _queue.DispatchAsync(() =>
        {
            AVAudioPlayer? started = null;
            try
            {
                SoundChoice.Play(own, usual, file => (started = Start(file, volume, name)) is not null);
            }
#pragma warning disable CA1031 // Nobody is there to catch it, and no sound is worth ending the program.
            catch (Exception e)
#pragma warning restore CA1031
            {
                ErrorLog.Write(e);
            }

            if (started is null)
            {
                Hearing?.NotPlayed(sound, "it couldn't be played");
            }

            DispatchQueue.MainQueue.DispatchAsync(() => Follow(started));
        });
    }

    private static AVAudioPlayer? Start(string file, int volume, string name)
    {
        if (!File.Exists(file))
        {
            return null;
        }

        // One that was pulled out just now can't be used, and then the usual one plays it.
        return (SoundDevices.IdOf(name) is { } device ? StartOn(device) : null) ?? StartOn(null);

        AVAudioPlayer? StartOn(string? device)
        {
            if (Open(file) is not { } one)
            {
                return null;
            }

            // Ears hear steps of loudness, not of strength.
            one.Volume = (float)Math.Pow(Math.Clamp(volume, 0, 100) / 100.0, 2);
            if (device is not null)
            {
                one.CurrentDevice = device;
            }

            if (one.Play())
            {
                return one;
            }

            one.Dispose();
            Report(file);
            return null;
        }
    }

    /// <summary>Keeps one that has started until it is over.</summary>
    private void Follow(AVAudioPlayer? one)
    {
        _starting--;
        if (one is null)
        {
            return;
        }

        _playing.Add(one);
        one.FinishedPlaying += (_, _) => End(one);
        NSTimer.CreateScheduledTimer(Math.Clamp(one.Duration + 0.5, 0.5, Longest), _ => End(one));
    }

    private void End(AVAudioPlayer one)
    {
        if (_playing.Remove(one))
        {
            // Stopping can take as long as starting.
            _queue.DispatchAsync(() =>
            {
                one.Stop();
                one.Dispose();
            });
        }
    }

    /// <summary>Waits until what was asked for last, such as the sound of disconnecting, is heard to its end, but not for long.</summary>
    public async Task FinishAsync()
    {
        for (var since = Stopwatch.GetTimestamp(); _playing.Count + _starting > 0 && Stopwatch.GetElapsedTime(since) < Ending;)
        {
            await Task.Delay(20);
        }
    }

    public void Dispose() => _playing.ToList().ForEach(End);
}
