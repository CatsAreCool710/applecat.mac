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
using AppleCat.Irc.Text;

namespace AppleCat.Forms;

/// <summary>Colors to choose: for what is written, and for everything that AppleCat shows.</summary>
public static class ColorPages
{
    /// <summary>Colors by name are in the list, so this is what a name looks like in a label.</summary>
    private const string Such = "such as orange or #FF8800";

    /// <summary>What was chosen last is where the next one starts.</summary>
    private static (int Text, int Back) _last;

    private static readonly (string Name, IReadOnlyList<ChatColor> Colors)[] Groups =
    [
        ("All", ChatColors.Every),
        ("Messages", ChatColors.All),
        ("Windows", ChatColors.Window),
        ("Colors in messages", ChatColors.Numbered),
    ];

    /// <summary>
    /// A color for what is written, and one for what is behind it: one of the 99 that every program
    /// has, or any other. Null when it was cancelled.
    /// </summary>
    /// <returns>The character that begins the color, what comes after it, and the color in words.</returns>
    public static async Task<(char Code, string Value, string Said)?> AskForTextAsync(IDialogs dialogs, Preferences preferences)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(preferences);
        (char Code, string Value, string Said) chosen = default;
        return await dialogs.ShowAsync(own => Pages.Of("Color", f =>
        {
            string[] names = [.. ColorNames.All.Select((name, number) => $"{name}, {number}")];
            Rgb Shown(int number) => ChatColors.Of(preferences, TextColor.Numbered(number));
            var text = f.Add(new ListField("_Text color") { Signs = n => [new(Shown(n))] });
            text.Fill(names, _last.Text);
            var back = f.Choice("_Background", [.. names.Prepend("None")], _last.Back);

            // Everyone sees these as they are, and the numbered ones as they have them.
            var look = new Preferences { ColorTheme = preferences.ColorTheme, Colors = preferences.Colors, HasHighContrast = preferences.HasHighContrast };
            var sample = f.Add(new SampleField(composer => composer.Written(chosen.Code + chosen.Value + "What it looks like"), look));
            static string? WhyNot(string typed) => typed.Length > 0 && ChatColors.Parse(typed) is null ? $"Type a color {Such}, or nothing" : null;
            var exactText = f.Text($"_Exact text color, {Such} (blank for the one in the list)", "", whyNot: WhyNot);
            var exactBack = f.Text("E_xact background (blank for the one above)", "", whyNot: WhyNot);
            f.Note("Not every program shows exact colors. Those in the list are shown nearly everywhere.");
            if (own.HasColorPicker)
            {
                async Task PickAsync(TextField to, string title, Rgb now)
                {
                    if (await own.AskColorAsync(title, now) is { } picked)
                    {
                        to.Value = ChatColors.Write(picked);
                    }
                }

                f.Buttons(
                    new("_Pick text color…", () => PickAsync(exactText, "Text color", ChatColors.Parse(exactText.Trimmed) ?? Shown(Math.Max(0, text.Selected)))),
                    new("Pick bac_kground…", () => PickAsync(exactBack, "Background", ChatColors.Parse(exactBack.Trimmed) ?? Shown(Math.Max(0, back.Value - 1)))));
            }

            void Update()
            {
                chosen = Compose(Math.Max(0, text.Selected), back.Value - 1, exactText.Trimmed, exactBack.Trimmed);
                sample.Refresh();
            }

            foreach (var field in new Field[] { text, back, exactText, exactBack })
            {
                field.Changed += Update;
            }

            Update();
            f.Keep(() => _last = (Math.Max(0, text.Selected), back.Value));
        })) ? chosen : null;
    }

    /// <summary>What to write for a color, as <see cref="AskForTextAsync"/> gives it.</summary>
    /// <param name="back">A number, or less than 0 for no background.</param>
    /// <param name="exactText">Goes before the number. When either is exact, both are written that way.</param>
    public static (char Code, string Value, string Said) Compose(int text, int back, string exactText, string exactBack)
    {
        var (front, behind) = (ChatColors.Parse(exactText), ChatColors.Parse(exactBack));
        static string Name(int number) => ColorNames.All[number];
        var said = (front is null ? Name(text) : exactText) + (behind is not null ? " on " + exactBack : back >= 0 ? " on " + Parts.Lower(Name(back)) : "");
        static Rgb From(int number) => ReadableColors.From(TextColor.Numbered(number));
        return front is null && behind is null ? ('\u0003', ColorNames.Code(text, back >= 0 ? back : null), said)
            : ('\u0004', ColorNames.Code(front ?? From(text), behind ?? (back >= 0 ? From(back) : null)), said);
    }

    /// <summary>The colors of messages, of windows, and of what people color. Null when it was cancelled.</summary>
    /// <param name="preferences">Those with the colors there are now. They stay as they are.</param>
    public static async Task<Dictionary<string, string>?> ChangeAsync(IDialogs dialogs, Preferences preferences, bool isSystemDark)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(preferences);

        // All goes by a copy, so that a color comes from the theme when the user has none.
        var now = new Settings { Preferences = preferences }.Copy().Preferences;
        var texts = now.Colors;
        return await dialogs.ShowAsync(own =>
        {
            var shown = Groups[0].Colors;
            Rgb NowOf(ChatColor color) => ChatColors.OwnOf(now, color.Name) ?? (WindowColors.Of(now, isSystemDark).IsDark ? color.Dark : color.Light);
            string RowOf(ChatColor color) => color.Label + ": " + (texts.TryGetValue(color.Name, out var text) ? ChatColors.Parse(text) is null ? "not a color" : text
                : now.ColorTheme?.Colors.ContainsKey(color.Name) == true ? "from the color theme" : "default");
            var list = new ListField("_Colors") { Signs = i => [new(NowOf(shown[i]))] };
            var typed = new TextField($"Color _name or number, {Such} (blank for default)", "");
            var isFilling = false;
            ChatColor? Selected() => shown.ElementAtOrDefault(list.Selected);
            void Fill(ChatColor? at)
            {
                isFilling = true;
                list.Fill(shown.Select(RowOf), Math.Max(0, shown.ToList().FindIndex(c => c == at)));
                typed.Value = Selected() is { } color ? texts.GetValueOrDefault(color.Name, "") : "";
                isFilling = false;
            }

            Fill(null);
            var pages = Pages.Of("Colors", f =>
            {
                var group = f.Choice("_Show", [.. Groups.Select(g => g.Name)], 0);
                group.Changed += () =>
                {
                    var at = Selected();
                    shown = Groups[group.Value].Colors;
                    Fill(at);
                };
                f.Add(list);
                f.Add(typed);
                List<ButtonAction> buttons = [];
                if (own.HasColorPicker)
                {
                    buttons.Add(new("C_hoose…", async () =>
                    {
                        if (Selected() is { } color && await own.AskColorAsync(color.Label, NowOf(color)) is { } picked)
                        {
                            typed.Value = ChatColors.Write(picked);
                            own.Say($"{color.Label}, {typed.Value}");
                        }
                    }));
                }

                buttons.Add(new("Reset to _default", () =>
                {
                    typed.Value = "";
                    own.Say(Selected() is { } color ? RowOf(color) : "");
                }));
                buttons.Add(new("Reset _all", () =>
                {
                    texts.Clear();
                    Fill(Selected());
                    own.Say(now.ColorTheme is { } theme ? $"All colors are those of {theme.Name}" : "All colors are the default ones");
                }));
                f.Buttons([.. buttons]);
                f.Note("A color that is hard to read on its background is made lighter or darker.");
            });
            list.Changed += () =>
            {
                if (!isFilling)
                {
                    isFilling = true;
                    typed.Value = Selected() is { } color ? texts.GetValueOrDefault(color.Name, "") : "";
                    isFilling = false;
                }
            };
            typed.Changed += () =>
            {
                if (isFilling || Selected() is not { } color)
                {
                    return;
                }

                if (typed.Trimmed.Length > 0)
                {
                    texts[color.Name] = typed.Trimmed;
                }
                else
                {
                    texts.Remove(color.Name);
                }

                isFilling = true;
                list.Fill(shown.Select(RowOf), list.Selected);
                isFilling = false;
            };
            pages.StartField = list;
            pages.WhyNot = () =>
            {
                // It can be in a group that isn't shown.
                if (ChatColors.Every.FirstOrDefault(c => texts.TryGetValue(c.Name, out var text) && ChatColors.Parse(text) is null) is not { } wrong)
                {
                    return null;
                }

                var text = texts[wrong.Name];
                ((ChoiceField)pages.All[0].Tabs[0].Fields[0]).Value = 0;
                Fill(wrong);
                return new(typed, $"{wrong.Label}: {ChatColors.Set(new Preferences(), wrong.Name, text)}");
            };
            return pages;
        }) ? texts.Where(t => ChatColors.Parse(t.Value) is not null).ToDictionary(t => t.Key, t => ChatColors.Write(ChatColors.Parse(t.Value)!.Value)) : null;
    }
}
