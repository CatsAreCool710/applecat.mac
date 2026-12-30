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

/// <summary>The color of someone's nick on a network: a name, a number, or the automatic one.</summary>
public static class NickColorPages
{
    /// <summary>Asks for the color of a nick, and for the nick too when it is empty. Gives the nick, or null when it was cancelled.</summary>
    public static async Task<string?> ChangeAsync(IDialogs dialogs, ChatNetwork network, string nick)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(nick);
        var isNew = nick.Length == 0;
        TextField? who = null;
        TextField? color = null;
        if (!await dialogs.ShowAsync(own => Pages.Of(isNew ? "Add nick color" : $"Color of {nick}", f =>
        {
            who = isNew ? f.Text("_Nick", "", whyNot: NickColors.WhyNotNick) : null;
            color = f.Text("Color name or n_umber, such as purple or #8000FF" + (isNew ? "" : " (blank for automatic)"), network.ColorNameOf(nick) ?? "",
                whyNot: t => isNew && NickColors.IsNone(t) ? "Type a color, such as purple" : NickColors.WhyNot(t));
            var automatic = new ButtonAction("_Automatic", () =>
            {
                color.Value = "";
                own.Say("Automatic color");
            });
            f.Buttons([.. ColorFields.Choose(own, color, "C_hoose…", isNew ? "Nick color" : $"Color of {nick}"), .. isNew ? Array.Empty<ButtonAction>() : [automatic]]);
            var preferences = network.App.Preferences;
            var sample = f.Add(new SampleField(_ => [new("What it looks like", new(Shown(), IsBold: true))], preferences));
            color.Changed += sample.Refresh;
            who?.Changed += sample.Refresh;
            f.Note(Field.Escape($"This is for {network.Title}. It is made lighter or darker when it couldn't be read."));

            Rgb? Shown()
            {
                var window = WindowColors.Of(preferences, network.App.IsSystemDark);
                var its = who?.Trimmed ?? nick;
                return ColorFields.Read(color.Value) is { } typed ? new RowColors(preferences, window).Fit(typed)
                    : NickColors.Of(null, its, network.Names.Equals(its, network.Nick), preferences, window.Back, preferences.HasHighContrast ? ReadableColors.Strong : ReadableColors.Enough);
            }
        })))
        {
            return null;
        }

        nick = who?.Trimmed ?? nick;
        network.SetNickColor(nick, color!.Trimmed);
        return nick;
    }

    /// <summary>The same for a nick that is known, and says what came of it.</summary>
    public static async Task AskAsync(IDialogs dialogs, ChatNetwork network, string nick)
    {
        if (await ChangeAsync(dialogs, network, nick) is { } its)
        {
            dialogs.Say(SaidOf(network, its));
        }
    }

    /// <summary>"ann: purple".</summary>
    public static string SaidOf(ChatNetwork network, string nick)
    {
        ArgumentNullException.ThrowIfNull(network);
        return $"{nick}: {network.ColorNameOf(nick) ?? "automatic color"}";
    }
}

/// <summary>What goes with a text field for a color.</summary>
internal static class ColorFields
{
    /// <summary>The color that was typed, or null for none and for what isn't one.</summary>
    public static Rgb? Read(string text) => NickColors.IsNone(text) ? null : ChatColors.Parse(text);

    /// <summary>A button that finds a color in the system's own window, where there is one.</summary>
    public static ButtonAction[] Choose(IDialogs own, TextField color, string label, string title) => !own.HasColorPicker ? [] :
    [
        new(label, async () =>
        {
            if (await own.AskColorAsync(title, Read(color.Value) ?? Rgb.From(0x800080)) is { } picked)
            {
                // Focus isn't on the text, so nobody would hear of it.
                color.Value = ChatColors.Write(picked);
                own.Say($"{ColorWords.Of(picked)}, {color.Value}");
            }
        }),
    ];
}
