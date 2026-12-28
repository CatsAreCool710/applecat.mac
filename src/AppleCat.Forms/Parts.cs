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

/// <summary>Fields that several forms have.</summary>
public static class Parts
{
    public static readonly string[] BanKinds = ["Host", "Nick", "User and host", "Domain", "Account", "User and domain", "Chosen parts"];

    /// <summary>In the order of <see cref="AppleCat.Irc.Net.AddressKind"/>.</summary>
    internal static readonly string[] AddressKinds = ["Automatic, whichever answers first", "IPv4 only", "IPv6 only", "Prefer IPv4", "Prefer IPv6"];

    /// <summary>In the order of <see cref="AppleCat.Irc.Net.RejoinKind"/>.</summary>
    internal static readonly string[] RejoinKinds = ["All that you were in", "Only those that are joined on connecting", "None"];

    internal static readonly string[] Routes = ["Server window", "Server window and current conversation", "All conversations"];
    internal static readonly string[] ErrorRoutes = ["None", "Current conversation", "All conversations"];

    /// <summary>The file of a picture behind the messages, with a button to look for it. One that was set stays, also when it is gone.</summary>
    internal static (TextField File, ButtonsField Browse) Background(this Form form, IDialogs dialogs, string label, string value, Action<string> keep, string browse, Func<string, string?>? whyNot = null)
    {
        var file = form.Text(label, value, v => keep(Backdrop.PathOf(v)), t => whyNot?.Invoke(t) ?? (t.Length == 0 || t == value ? null : dialogs.WhyNotPicture(t)));
        var button = form.Buttons(new ButtonAction(browse, async () =>
        {
            if (await dialogs.OpenFileAsync("Background picture", "png", "jpg", "jpeg", "webp", "gif", "bmp") is { } path)
            {
                file.Value = path;
            }
        }, "Browse for a background picture"));
        return (file, button);
    }

    /// <summary>Levels as text, with a button to choose them from a list.</summary>
    public static void Levels(this Form form, IDialogs dialogs, string label, Levels value, Action<Levels> keep)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(keep);
        var text = form.Text(label, LevelText.Write(value), t => keep(Read(t)), WhyNotLevels);
        var name = text.Name;
        form.Buttons(new ButtonAction("Choose…", async () =>
        {
            if (await ChooseLevelsAsync(dialogs, name, Read(text.Value)) is { } levels)
            {
                text.Value = LevelText.Write(levels);
            }
        }, $"Choose {Lower(name)}"));
    }

    /// <summary>The levels, or null when it was cancelled.</summary>
    public static async Task<Levels?> ChooseLevelsAsync(this IDialogs dialogs, string title, Levels levels)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        return await dialogs.ShowAsync(_ => Pages.Of(title, f => LevelsForm(f, levels, v => levels = v))) ? levels : null;
    }

    /// <summary>The name and levels of a new window, or null when it was cancelled.</summary>
    public static async Task<(string Name, Levels Levels)?> AskForWindowAsync(this IDialogs dialogs)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        var (name, levels) = ("", Core.Levels.None);
        return await dialogs.ShowAsync(_ => Pages.Of("New window", f =>
        {
            f.Text("_Name", "", v => name = v, Needed);
            LevelsForm(f, levels, v => levels = v);
        })) ? (name, levels) : null;
    }

    public static string? Needed(string text) => string.IsNullOrWhiteSpace(text) ? "This can't be blank" : null;

    /// <summary>For one word, which can't be left empty either.</summary>
    public static string? Word(string text) => string.IsNullOrEmpty(text) || text.Any(char.IsWhiteSpace) ? "Type one word, without spaces" : null;

    internal static string? Port(string text) => ushort.TryParse(text, out var port) && port > 0 ? null : "Type a port from 1 to 65535";

    /// <summary>The shortcut letters go to the first letter that no other label has.</summary>
    internal static string WithLetter(string label, HashSet<char> taken)
    {
        for (var i = 0; i < label.Length; i++)
        {
            if (char.IsAsciiLetter(label[i]) && taken.Add(char.ToUpperInvariant(label[i])))
            {
                return $"{Field.Escape(label[..i])}_{Field.Escape(label[i..])}";
            }
        }

        return Field.Escape(label);
    }

    internal static string? WhyNotLevels(string text)
    {
        var levels = Core.Levels.None;
        return LevelText.Change(text, ref levels) is { } wrong ? $"There is no level {wrong}" : null;
    }

    /// <summary>As much as is right of a text.</summary>
    private static Levels Read(string text)
    {
        var levels = Core.Levels.None;
        LevelText.Change(text, ref levels);
        return levels;
    }

    private static void LevelsForm(Form form, Levels levels, Action<Levels> keep)
    {
        var text = form.Text("_Levels", LevelText.Write(levels), t => keep(Read(t)), WhyNotLevels);
        var list = form.Add(new ListField("L_evels to choose"));
        void Fill(bool focuses) => list.Fill(LevelText.Each.Select(l => $"{LevelText.About(l)} ({LevelText.Name(l)}), {((Read(text.Value) & l) != 0 ? "on" : "off")}"), Math.Max(0, list.Selected), focuses);
        void Turn()
        {
            if (list.Selected >= 0)
            {
                text.Value = LevelText.Write(Read(text.Value) ^ LevelText.Each[list.Selected]);
                Fill(focuses: true);
            }
        }

        Fill(focuses: false);
        list.Toggled = Turn;
        list.Chosen = () =>
        {
            Turn();
            return Task.CompletedTask;
        };
        text.Changed += () => Fill(focuses: false);
    }

    /// <summary>A button for how something is put into words.</summary>
    /// <param name="inherited">What an empty one falls back to, for a network.</param>
    public static void Formats(this Form form, IDialogs dialogs, string label, FormatSet set, Func<SpeechFormats> read, Action<SpeechFormats> write, SpeechFormats? inherited = null)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(write);
        form.Buttons(new ButtonAction(label, async () =>
        {
            var formats = read().Copy();
            if (await dialogs.ShowAsync(_ => Pages.Of(Field.Plain(label).TrimEnd('…'), f => FormatsForm(f, set, formats, inherited))))
            {
                write(formats);
            }
        }));
    }

    /// <summary>
    /// The presets as a list right on the page, with the button to write one's own formats under it.
    /// Custom is what the user wrote, and brings that back.
    /// </summary>
    public static void Presets(this Form form, IDialogs dialogs, string label, string button, FormatSet set, Func<SpeechFormats> read, Action<SpeechFormats> write, SpeechFormats? inherited = null)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(write);
        var presets = set.Presets.ToList();
        string[] first = inherited is null ? ["Custom, from the button below"] : ["Custom, from the button below", "Same as in the settings"];
        var field = form.Choice(label, [.. first, .. presets.Select(p => p.Name)], 0);
        SpeechFormats? own = null;
        var isShowing = false;
        void Show()
        {
            var now = read();
            var at = inherited is not null && set.All.All(f => SpeechFormats.InUse(f, now, inherited) == SpeechFormats.InUse(f, new(), inherited)) ? 1
                : presets.FindIndex(p => SpeechFormats.Is(set, now, inherited, p.Formats)) is >= 0 and var preset ? preset + first.Length : 0;
            own = at == 0 ? now : own;
            isShowing = true;
            field.Value = at;
            isShowing = false;
        }

        SpeechFormats Chosen(SpeechFormats preset)
        {
            var chosen = new SpeechFormats();
            foreach (var format in set.All)
            {
                // What is the same anyway goes on following the settings.
                var text = SpeechFormats.InUse(format, preset);
                format.Write(chosen, text == SpeechFormats.InUse(format, new(), inherited) ? "" : text);
            }

            return chosen;
        }

        Show();
        field.Changed += () =>
        {
            if (!isShowing)
            {
                // Without formats of one's own, the last preset stays, to be changed with the button.
                write(field.Value >= first.Length ? Chosen(presets[field.Value - first.Length].Formats) : field.Value == 1 ? new() : own ?? read());
            }
        };
        form.Formats(dialogs, button, set, read, v =>
        {
            write(v);
            Show();
        }, inherited);
    }

    private static void FormatsForm(Form form, FormatSet set, SpeechFormats formats, SpeechFormats? inherited)
    {
        // A network can go by the settings, which is what blank ones do.
        List<(string Name, SpeechFormats Formats)> presets = inherited is null ? [.. set.Presets] : [("Same as in the settings", inherited), .. set.Presets];
        string[] names = [.. presets.Select(p => p.Name), "Custom"];
        int Now() => presets.FindIndex(p => SpeechFormats.Is(set, formats, inherited, p.Formats)) is >= 0 and var at ? at : names.Length - 1;

        // What is the same in the settings goes on following them.
        string Text(SpeechFormat format, SpeechFormats preset) => inherited is null ? format.Read(preset)
            : SpeechFormats.InUse(format, preset) is var text && text == SpeechFormats.InUse(format, inherited) ? "" : text;
        var preset = form.Choice("_Preset", names, Now());
        HashSet<char> letters = ['P', 'E'];
        var texts = set.All.Select(f => form.Text($"{WithLetter(f.Label, letters)} (blank for {Field.Escape(SpeechFormats.InUse(f, inherited))})", f.Read(formats), v => f.Write(formats, v), SpeechFormats.WhyNot)).ToList();
        form.Note("Use {nick}, {role}, {sign}, {channel}, {network}, {time}, {mention} and {message}. {mention} is the word mention, when a message is one. {sign} is the channel's sign for the role, such as @. "
            + "Text in [square brackets] is left out when its name has nothing to say. Type [[ and ]] for brackets that are always there.");
        var example = form.Add(new TextField("_Example", "") { HasLines = true, IsReadOnly = true });
        var isFilling = false;

        // Custom brings back what the user has, so that looking through the presets doesn't lose it.
        string[]? own = null;
        void Changed(bool isPicked = false)
        {
            if (isFilling)
            {
                return;
            }

            isFilling = true;
            foreach (var (format, text) in set.All.Zip(texts))
            {
                if (SpeechFormats.WhyNot(text.Trimmed) is null)
                {
                    format.Write(formats, text.Trimmed);
                }
            }

            // Two of the presets can come to the same, and the one that was picked stays.
            preset.Value = isPicked ? preset.Value : Now();
            if (preset.Value == presets.Count && texts.All(t => SpeechFormats.WhyNot(t.Trimmed) is null))
            {
                own = [.. texts.Select(t => t.Value)];
            }

            example.Value = SpeechFormats.Examples(set, formats, inherited);
            isFilling = false;
        }

        texts.ForEach(t => t.Changed += () => Changed());
        preset.Changed += () =>
        {
            var chosen = preset.Value < presets.Count ? [.. set.All.Select(f => Text(f, presets[preset.Value].Formats))] : own;
            if (!isFilling && chosen is not null)
            {
                isFilling = true;
                foreach (var (text, now) in texts.Zip(chosen))
                {
                    text.Value = now;
                }

                isFilling = false;
                Changed(isPicked: true);
            }
        };
        Changed();
    }

    /// <summary>A button that shows what can be in a text, such as $N.</summary>
    public static void Variables(this Form form, IDialogs dialogs, IReadOnlyList<Variable> all, bool hasPlace, string label = "_Variables")
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(dialogs);
        form.Buttons(new ButtonAction(label + "…", async () =>
        {
            var rows = all.Where(v => hasPlace || !v.NeedsPlace).ToList();
            if (await dialogs.PickAsync("Variables", "_Variables", [.. rows.Select(v => $"${v.Name}: {v.About}")]) is { } picked)
            {
                dialogs.Say($"Type ${rows[picked].Name} where you want it");
            }
        }));
    }

    public static string Lower(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length == 0 ? "" : char.ToLowerInvariant(text[0]) + text[1..];
    }

    /// <summary>The whole path of a folder, with a button to look for it.</summary>
    internal static void Folder(this Form form, IDialogs dialogs, string label, string value, Action<string> keep)
    {
        var text = form.Text(label, value, keep, static t => t.Length > 0 && !Path.IsPathFullyQualified(t) ? "Type the whole path of a folder" : null);
        var name = text.Name.Split(" (")[0];
        form.Buttons(new ButtonAction("Browse…", async () =>
        {
            if (await dialogs.OpenFolderAsync(name) is { } folder)
            {
                text.Value = folder;
            }
        }, "Browse for " + Lower(name)));
    }
}
