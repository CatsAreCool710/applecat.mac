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

    /// <summary>
    /// The color manager: the colors of messages, of windows, and of what people color, with an example of
    /// what they look like together. Null when it was cancelled.
    /// </summary>
    /// <param name="preferences">Those with the colors there are now. They stay as they are.</param>
    /// <param name="title">What the window is called, when these are the colors of a theme.</param>
    /// <param name="save">Keeps the colors as a theme, given the preferences that have them. Without it there is no button for that.</param>
    /// <returns>Preferences with the colors that were chosen.</returns>
    public static async Task<Preferences?> ChangeAsync(IDialogs dialogs, Preferences preferences, bool isSystemDark, string title = "Color manager", Func<IDialogs, Preferences, Task>? save = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(preferences);

        // All goes by a copy, so that a color comes from the theme when the user has none.
        var now = new Settings { Preferences = preferences }.Copy().Preferences;
        if (!await dialogs.ShowAsync(own => new Manager(own, now, isSystemDark, title, save).Pages))
        {
            return null;
        }

        now.Colors = now.Colors.Where(t => ChatColors.Parse(t.Value) is not null).ToDictionary(t => t.Key, t => ChatColors.Write(ChatColors.Parse(t.Value)!.Value));
        return now;
    }

    /// <summary>What a color is now, and how well it stands out, in words.</summary>
    internal static string About(ChatColor color, Preferences now, bool isSystemDark)
    {
        ArgumentNullException.ThrowIfNull(color);
        var window = WindowColors.Of(now, isSystemDark);
        var its = NowOf(color, now, window);
        var said = $"{color.Label}: {ColorWords.Of(its)}, {ChatColors.Write(its)}. ";

        // What was chosen for these can give way to the text on it, so this is about what is shown.
        Rgb? behind = color.Name switch
        {
            "background" => window.Back,
            "selected" => window.Selected,
            "mention_background" => window.Mention,
            "shade" => window.Shade,
            "found" => window.Found,
            _ => null,
        };
        if (behind is { } shown)
        {
            return $"{said}The text on it stands out {ColorWords.Contrast(color.Name == "found" ? window.FoundText : window.Text, shown)}";
        }

        said += $"It stands out {ColorWords.Contrast(its, window.Back)} from the background";
        return color.Name == "lines" || ReadableColors.Contrast(its, window.Back) >= (now.HasHighContrast ? ReadableColors.Strong : ReadableColors.Enough) ? said
            : said + ", which is too little to read, so AppleCat shows it lighter or darker";
    }

    private static Rgb NowOf(ChatColor color, Preferences now, WindowColors window) => ChatColors.OwnOf(now, color.Name) ?? (window.IsDark ? color.Dark : color.Light);

    private sealed class Manager
    {
        private readonly IDialogs _own;
        private readonly Preferences _now;
        private readonly bool _isSystemDark;
        private readonly ThemeField _example;
        private readonly ChoiceField _group;
        private readonly ListField _list;
        private readonly TextField _typed = new($"Color _name or number, {Such} (blank for default)", "");
        private readonly TextField _about;
        private IReadOnlyList<ChatColor> _shown = Groups[0].Colors;
        private bool _isFilling;

        public Manager(IDialogs own, Preferences now, bool isSystemDark, string title, Func<IDialogs, Preferences, Task>? save)
        {
            (_own, _now, _isSystemDark) = (own, now, isSystemDark);
            var f = new Form();
            _example = f.Add(new ThemeField(Readable));
            _group = f.Choice("_Show", [.. Groups.Select(g => g.Name)], 0);
            _list = f.Add(new ListField("_Colors") { Empty = "Nothing found", Signs = i => [new(NowOf(_shown[i], _now, WindowColors.Of(_now, _isSystemDark)))] });
            f.Add(_typed);
            List<ButtonAction> buttons = [];
            if (own.HasColorPicker)
            {
                buttons.Add(new("C_hoose…", ChooseAsync));
            }

            buttons.AddRange(
            [
                new("_Lighter", () => Mix(Rgb.White)),
                new("_Darker", () => Mix(Rgb.Black)),
                new("_Reset to default", () =>
                {
                    if (_typed.Value.Length == 0)
                    {
                        Take();
                    }
                    else
                    {
                        _typed.Value = "";
                    }

                    _own.Say(Selected is { } color ? RowOf(color, WindowColors.Of(_now, _isSystemDark)) : "");
                }),
                new("Reset _all", () =>
                {
                    _now.Colors.Clear();
                    _now.FollowsSystemAccent = false;
                    Fill(Selected);
                    _own.Say(ChatColors.WhichAreAll(_now));
                }),
            ]);
            if (save is not null)
            {
                buttons.Add(new("Save as a _theme…", async () =>
                {
                    if (WhyNot() is { } wrong)
                    {
                        await _own.TellAsync(wrong.Text + ".");
                        Pages!.GoTo(wrong.Field);
                        return;
                    }

                    await save(_own, _now);
                }));
            }

            f.Buttons([.. buttons]);
            _about = f.Add(new TextField("The selected color, in _words", "") { HasLines = true, IsReadOnly = true, IsShort = true });
            f.Note("A color that is hard to read on its background is made lighter or darker.");
            Fill(null);
            _group.Changed += () =>
            {
                var at = Selected;
                _shown = Groups[_group.Value].Colors;
                Fill(at);
            };
            _list.Changed += () =>
            {
                if (!_isFilling)
                {
                    ShowSelected();
                }
            };
            _typed.Changed += Take;
            Pages = new(title) { StartField = _list, WhyNot = WhyNot };
            Pages.Add("", f);
        }

        public Pages Pages { get; }

        private ChatColor? Selected => _shown.ElementAtOrDefault(_list.Selected);

        /// <summary>Without what isn't a color yet, while it is being typed.</summary>
        private Preferences Readable()
        {
            var look = new Settings { Preferences = _now }.Copy().Preferences;
            look.Colors = look.Colors.Where(c => ChatColors.Parse(c.Value) is not null).ToDictionary();
            return look;
        }

        private string RowOf(ChatColor color, WindowColors window)
        {
            var its = ColorWords.Of(NowOf(color, _now, window));
            return color.Label + ": " + (_now.Colors.TryGetValue(color.Name, out var text) ? ChatColors.Parse(text) is null ? "not a color" : $"{text}, {its}"
                : color.Name == "accent" && _now.FollowsSystemAccent && Accents.System is not null ? $"that of the system, {its}"
                : _now.ColorTheme?.Colors.ContainsKey(color.Name) == true ? $"{its}, from the color theme" : $"{its}, default");
        }

        /// <summary>Shows the rows as they are now, with one of them selected.</summary>
        private void Fill(ChatColor? at)
        {
            _isFilling = true;
            var window = WindowColors.Of(_now, _isSystemDark);
            _list.Fill(_shown.Select(c => RowOf(c, window)), Math.Max(0, _shown.ToList().FindIndex(c => c == at)));
            _isFilling = false;
            ShowSelected();
        }

        private void ShowSelected()
        {
            _isFilling = true;
            if (Selected is { } color)
            {
                _typed.Value = _now.Colors.GetValueOrDefault(color.Name, "");
                _about.Value = About(color, _now, _isSystemDark);
            }

            _isFilling = false;
            _example.Refresh();
        }

        /// <summary>What was typed is the color from now on.</summary>
        private void Take()
        {
            if (_isFilling || Selected is not { } color)
            {
                return;
            }

            if (_typed.Trimmed.Length > 0)
            {
                _now.Colors[color.Name] = _typed.Trimmed;
            }
            else
            {
                _now.Colors.Remove(color.Name);
            }

            // Resetting the accent color gives that of the theme, whatever it was before.
            _now.FollowsSystemAccent &= color.Name != "accent";
            _isFilling = true;
            var window = WindowColors.Of(_now, _isSystemDark);
            _list.Fill(_shown.Select(c => RowOf(c, window)), _list.Selected);
            _about.Value = About(color, _now, _isSystemDark);
            _isFilling = false;
            _example.Refresh();
        }

        private async Task ChooseAsync()
        {
            if (Selected is { } color && await _own.AskColorAsync(color.Label, NowOf(color, _now, WindowColors.Of(_now, _isSystemDark))) is { } picked)
            {
                _typed.Value = ChatColors.Write(picked);
                _own.Say($"{color.Label}, {ColorWords.Of(picked)}, {_typed.Value}");
            }
        }

        /// <summary>Brings the selected color a step nearer to white or black.</summary>
        private void Mix(Rgb towards)
        {
            if (Selected is { } color)
            {
                var mixed = ReadableColors.Mix(NowOf(color, _now, WindowColors.Of(_now, _isSystemDark)), towards, 0.12);
                _typed.Value = ChatColors.Write(mixed);
                _own.Say($"{ColorWords.Of(mixed)}, {_typed.Value}");
            }
        }

        private FieldProblem? WhyNot()
        {
            // It can be in a group that isn't shown.
            if (ChatColors.Every.FirstOrDefault(c => _now.Colors.TryGetValue(c.Name, out var text) && ChatColors.Parse(text) is null) is not { } wrong)
            {
                return null;
            }

            var problem = ChatColors.Set(new Preferences(), wrong.Name, _now.Colors[wrong.Name]);
            _group.Value = 0;
            Fill(wrong);
            return new(_typed, $"{wrong.Label}: {problem}");
        }
    }
}
