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
using AppleCat.Forms;
using AVFoundation;

namespace AppleCat.Mac;

/// <summary>
/// Has VoiceOver say things, in speech and braille. The system's voice only speaks when the user
/// wants it and VoiceOver is off.
/// </summary>
internal sealed class Speaker : ISpeaker, IDisposable
{
    /// <summary>What comes in this time after another is said together with it, since a new announcement can cut off the last.</summary>
    private static readonly TimeSpan Together = TimeSpan.FromMilliseconds(150);

    private readonly List<string> _waiting = [];
    private AVSpeechSynthesizer? _voice;
    private NSTimer? _timer;

    public Func<Preferences?> Preferences { get; set; } = static () => null;

    /// <summary>Is told what took each text, and what nothing took.</summary>
    public Hearing? Hearing { get; set; }

    /// <summary>For choosing a voice.</summary>
    public VoiceChoice Voices => new(static () => [.. AVSpeechSynthesisVoice.GetSpeechVoices().Select(v => v.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)],
        (name, speed, volume, pitch) => Speak(VoiceChoice.Example, interrupts: true, name, speed, volume, pitch));

    public bool IsHeard => NSWorkspace.SharedWorkspace.VoiceOverEnabled;

    public void Say(string text, bool interrupts)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (!IsHeard)
        {
            if (Preferences() is { UsesWindowsVoice: true } p)
            {
                Speak(text, interrupts, p.Voice, p.VoiceSpeed, p.VoiceVolume, p.VoicePitch);
                Hearing?.TakenBy("The system's voice");
            }
            else
            {
                Hearing?.NotTaken(text, "VoiceOver is off");
            }

            return;
        }

        if (interrupts)
        {
            // The answer to what the user just did. What waited is said after it.
            _waiting.Insert(0, text);
            Flush();
            return;
        }

        _waiting.Add(text);
        _timer ??= NSTimer.CreateScheduledTimer(Together, _ => Flush());
    }

    public void Silence()
    {
        _waiting.Clear();
        _voice?.StopSpeaking(AVSpeechBoundary.Immediate);
        if (IsHeard)
        {
            // It has no way to stop, but something new takes the place of what it says.
            Announce(" ", NSAccessibilityPriorityLevel.High);
        }
    }

    public void Dispose()
    {
        _timer?.Invalidate();
        _voice?.Dispose();
    }

    private void Flush()
    {
        _timer?.Invalidate();
        _timer = null;
        if (_waiting.Count > 0)
        {
            var text = string.Join(". ", _waiting);
            _waiting.Clear();

            // With less, VoiceOver drops it when it is busy.
            Announce(text, NSAccessibilityPriorityLevel.High);
            Hearing?.TakenBy("VoiceOver");
        }
    }

    /// <summary>From the program and not from a window: what comes from a window that isn't in front is dropped.</summary>
    internal static void Announce(string text, NSAccessibilityPriorityLevel priority)
    {
        using var said = new NSString(text);
        using var level = NSNumber.FromNInt((nint)(long)priority);
        using var info = new NSMutableDictionary
        {
            [NSAccessibilityNotificationUserInfoKeys.AnnouncementKey] = said,
            [NSAccessibilityNotificationUserInfoKeys.PriorityKey] = level,
        };
        NSAccessibility.PostNotification(NSApplication.SharedApplication, NSView.AnnouncementRequestedNotification, info);
    }

    private void Speak(string text, bool interrupts, string name, int speed, int volume, int pitch)
    {
        _voice ??= new AVSpeechSynthesizer();
        if (interrupts)
        {
            _voice.StopSpeaking(AVSpeechBoundary.Immediate);
        }

        // In the middle, the speed and pitch are the voice's own. An octave down is half, and one up is twice.
        using var spoken = new AVSpeechUtterance(text) { Rate = Math.Clamp(speed, 0, 100) / 100f, Volume = Math.Clamp(volume, 0, 100) / 100f, PitchMultiplier = MathF.Pow(2, (Math.Clamp(pitch, 0, 100) - 50) / 50f) };
        if (name.Length > 0 && Array.Find(AVSpeechSynthesisVoice.GetSpeechVoices(), v => v.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } voice)
        {
            spoken.Voice = voice;
        }

        _voice.SpeakUtterance(spoken);
    }
}
