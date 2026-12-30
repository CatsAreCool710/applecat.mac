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

namespace AppleCat.Forms;

/// <summary>Sounds of people, and those that the user brings.</summary>
internal static class SoundPages
{
    private const string AFile = "A file on this computer";

    /// <summary>Asks whose messages have a sound of their own, which one, and where it is heard. Null when it was cancelled.</summary>
    /// <param name="hear">Plays a sound, given as it is written in a <see cref="PersonSound"/>.</param>
    /// <param name="whyNot">Why it can't be added, such as that there is one for this already.</param>
    public static async Task<PersonSound?> AskAsync(IDialogs dialogs, SettingsHost host, PersonSound? old, string nick, Action<string> hear, Func<PersonSound, string?> whyNot)
    {
        PersonSound? its = null;
        return await dialogs.ShowAsync(own => Make(own, host, old, nick, hear, whyNot, made => its = made)) ? its : null;
    }

    private static Pages Make(IDialogs dialogs, SettingsHost host, PersonSound? old, string nick, Action<string> hear, Func<PersonSound, string?> whyNot, Action<PersonSound> keep)
    {
        var folder = host.App.DataFolder;
        List<(string Text, string Sound)> sounds = [];
        var f = new Form();
        var who = f.Text("_Nick, or a mask such as *!*@example.org", old?.Who ?? nick, null,
            static t => Parts.Word(t) ?? (t.AsSpan().ContainsAny('=', ';') ? "A nick can't have = or ; in it" : null));
        var sound = f.Add(new ListField("_Sound"));
        var file = f.Text("_File", "");
        string Chosen() => sound.Selected < 0 ? "" : sounds[sound.Selected].Sound is { Length: > 0 } known ? known : file.Trimmed.Trim('"');

        // The user's own ones come first.
        void Fill(string wanted, bool focuses = false)
        {
            sounds = [.. OwnSounds.List(folder).Select(s => (s.Name, s.Name)), .. Sounds.All.Select(s => ("AppleCat: " + s.Name, s.File)), (AFile, "")];
            var name = Sounds.All.FirstOrDefault(s => s.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase))?.File ?? wanted;
            var at = wanted.Length == 0 ? -1 : sounds.FindIndex(s => s.Sound.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (at < 0)
            {
                at = sounds.Count - 1;
                file.Value = wanted;
            }

            sound.Fill(sounds.Select(s => s.Text), at, focuses);
        }

        async Task HearAsync()
        {
            if (PersonSounds.WhyNot(folder, Chosen()) is { } wrong)
            {
                await dialogs.TellAsync(wrong);
                return;
            }

            hear(Chosen());
        }

        async Task BrowseAsync()
        {
            if (await dialogs.OpenFileAsync("Sound", [.. OwnSounds.Kinds]) is { } picked && await PlaysAsync(dialogs, host, picked))
            {
                Fill(picked, focuses: true);
            }
        }

        async Task ImportHereAsync()
        {
            if (await ImportAsync(dialogs, host) is [var first, ..])
            {
                Fill(first.Name, focuses: true);
            }
        }

        sound.Chosen = HearAsync;
        f.Buttons(new ButtonAction("_Hear", HearAsync), new ButtonAction("_Browse…", BrowseAsync), new ButtonAction("_Import…", ImportHereAsync));
        var place = f.Choice("_Where you hear it", ["Everywhere", "Only in private messages", "Only in channels", "Only in some channels"], old is null ? 0 : old.Channels.Length > 0 ? 3 : (int)old.Place);
        var channels = f.Text("_Channels, such as #cats, #dogs", old?.Channels.Replace(",", ", ", StringComparison.Ordinal) ?? "", null,
            static t => t.Trim(',', ' ').Length == 0 ? "Type at least one channel" : null);
        string[] networks = [.. host.App.Networks.Select(n => n.Title).Append(old?.Network ?? "").Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
        var network = f.Choice("N_etwork", ["All networks", .. networks], 1 + Array.FindIndex(networks, n => n.Equals(old?.Network, StringComparison.OrdinalIgnoreCase)));
        var isOn = f.Check("_On", old is not { IsPaused: true });

        void ShowFields()
        {
            file.IsShown = sound.Selected == sounds.Count - 1;
            channels.IsShown = place.Value == 3;
        }

        Fill(old?.Sound ?? "private");
        sound.Changed += ShowFields;
        place.Changed += ShowFields;
        ShowFields();
        PersonSound Typed() => new()
        {
            Who = who.Trimmed,
            Sound = Chosen(),
            Place = place.Value switch { 1 => PersonPlace.Private, 2 or 3 => PersonPlace.Channels, _ => PersonPlace.Anywhere },
            Channels = place.Value == 3 ? string.Join(',', channels.Value.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries)) : "",
            Network = network.Value > 0 ? networks[network.Value - 1] : "",
            IsPaused = !isOn.Value,
        };
        f.Keep(() => keep(Typed()));
        var pages = new Pages(old is null ? "Add sound of a person" : "Change sound of a person")
        {
            StartField = who.Value.Length > 0 ? sound : who,
            WhyNot = () =>
            {
                var typed = Typed();
                var where = file.IsShown ? (Field)file : sound;

                // One that is gone can stay, as it was so before.
                return typed.Sound != old?.Sound && PersonSounds.WhyNot(folder, typed.Sound) is { } wrong ? new(where, typed.Sound.Length == 0 ? "Choose a file, or another sound" : wrong)
                    : whyNot(typed) is { } other ? new(who, other) : null;
            },
        };
        pages.Add("", f);
        return pages;
    }

    /// <summary>Plays one of AppleCat's sounds, or one of the user's. False when it is gone.</summary>
    public static bool Hear(SettingsHost host, string sound, IReadOnlyDictionary<SoundEvent, string> files, int volume)
    {
        if (Sounds.All.FirstOrDefault(s => s.File.Equals(sound, StringComparison.OrdinalIgnoreCase) || s.Name.Equals(sound, StringComparison.OrdinalIgnoreCase)) is { } known)
        {
            host.Play(known.Event, files, volume);
            return true;
        }

        if (PersonSounds.FileOf(host.App.DataFolder, sound) is { } file)
        {
            host.Play(SoundEvent.Message, new Dictionary<SoundEvent, string> { [SoundEvent.Message] = file }, volume);
            return true;
        }

        return false;
    }

    /// <summary>Copies what the user chooses to AppleCat's folder, several at once if they like.</summary>
    public static async Task<IReadOnlyList<OwnSound>> ImportAsync(IDialogs dialogs, SettingsHost host)
    {
        List<OwnSound> added = [];
        foreach (var file in await dialogs.OpenFilesAsync("Import sounds, or zip files with sounds"))
        {
            try
            {
                if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || await PlaysAsync(dialogs, host, file))
                {
                    added.AddRange(OwnSounds.Add(host.App.DataFolder, file));
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
            {
                await dialogs.TellAsync($"{Path.GetFileName(file)} wasn't imported: {e.Message}");
            }
        }

        return added;
    }

    private static async Task<bool> PlaysAsync(IDialogs dialogs, SettingsHost host, string file)
    {
        if (host.WhyNotSound(file) is { } problem)
        {
            await dialogs.TellAsync($"{Path.GetFileName(file)} can't be played: {problem}");
            return false;
        }

        return true;
    }

    /// <summary>The sounds that the user imported, for people to have. All of it is done at once, as it is about files.</summary>
    /// <param name="hear">Plays a sound by its name.</param>
    /// <param name="whoHas">The people that have a sound now.</param>
    /// <param name="rename">Gives a sound another name, everywhere.</param>
    internal static Pages Manage(IDialogs dialogs, SettingsHost host, Action<string> hear, Func<string, IReadOnlyList<string>> whoHas, Action<OwnSound, string> rename)
    {
        var pages = new Pages("Manage people sounds") { IsReading = true };
        var f = new Form("Sounds");
        var folder = host.App.DataFolder;
        var all = OwnSounds.List(folder);
        var list = f.Add(new ListField("_Sounds for people") { Empty = "No sounds imported" });
        void Fill(string? name, bool focuses = false)
        {
            var at = list.Selected;
            all = OwnSounds.List(folder);
            var same = all.ToList().FindIndex(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            list.Fill(all.Select(s => whoHas(s.Name) is { Count: > 0 } people ? $"{s.Name}, for {Phrases.Join(people)}" : s.Name), same < 0 ? at : same, focuses);
        }

        async Task WithAsync(Func<OwnSound, Task> act)
        {
            if (all.ElementAtOrDefault(list.Selected) is not { } sound)
            {
                return;
            }

            try
            {
                await act(sound);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                await dialogs.TellAsync(e.Message);
            }
        }

        async Task ImportAsync()
        {
            if (await SoundPages.ImportAsync(dialogs, host) is { Count: > 0 } added)
            {
                Fill(added[0].Name, focuses: true);
                dialogs.Say($"{Wording.Count(added.Count, "sound", "sounds")} imported");
            }
        }

        Task HearAsync() => WithAsync(s =>
        {
            hear(s.Name);
            return Task.CompletedTask;
        });

        Task RenameAsync() => WithAsync(async sound =>
        {
            if (await dialogs.AskAsync("Rename sound", "_Name", sound.Name, t => OwnSounds.WhyNot(folder, t, sound.Name)) is { } name && name != sound.Name)
            {
                rename(sound, name);
                Fill(name, focuses: true);
            }
        });

        Task RemoveAsync() => WithAsync(async sound =>
        {
            if (whoHas(sound.Name) is { Count: > 0 } people)
            {
                await dialogs.TellAsync($"{Phrases.Join(people)} {(people.Count == 1 ? "has" : "have")} this sound. Give them another one first, and choose OK in Settings");
            }
            else if (await dialogs.AgreesAsync($"Delete AppleCat's copy of {sound.Name}?", isRisky: true, yes: "Delete"))
            {
                OwnSounds.Remove(sound);
                Fill(null, focuses: true);
            }
        });

        list.Chosen = HearAsync;
        list.Removed = () => _ = RemoveAsync();
        Func<bool> isAny = () => all.Length > 0;
        var buttons = f.Buttons(
            new ButtonAction("_Import…", ImportAsync),
            new ButtonAction("_Hear", HearAsync) { CanRun = isAny },
            new ButtonAction("Re_name…", RenameAsync) { CanRun = isAny },
            new ButtonAction("_Remove", RemoveAsync) { CanRun = isAny });
        list.Filled += _ => buttons.Refresh();
        Fill(null);
        f.Note("AppleCat keeps a copy of each, so they still play when the files are gone. A zip file can bring many at once.");
        pages.Add(pages.Title, f);
        return pages;
    }
}
