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

using AppleCat.Forms;
using AppleCat.Mac;

namespace AppleCat.Tests;

[Collection(nameof(KeyStyleTests))]
public sealed class KeyTests
{
    [Fact]
    public void Full_screen_says_what_the_menu_will_do()
    {
        Assert.Equal("Enter Full Screen", KeyNames.FullScreenTitle(false));
        Assert.Equal("Exit Full Screen", KeyNames.FullScreenTitle(true));
    }

    [Fact]
    public void The_view_menu_also_has_the_system_key_for_full_screen()
    {
        var at = AppContext.BaseDirectory;
        while (at is not null && !Directory.Exists(Path.Combine(at, "applecat.core", "src")))
        {
            at = Path.GetDirectoryName(at);
        }

        Assert.SkipWhen(at is null, "The tests run without the files they were made from");
        var text = File.ReadAllText(Path.Combine(at!, "src", "AppleCat.Mac", "Menus.cs"));
        Assert.Contains("\"toggleFullScreen:\", \"f\", NSEventModifierMask.ControlKeyMask | NSEventModifierMask.CommandKeyMask", text, StringComparison.Ordinal);
        Assert.Contains("AllowsKeyEquivalentWhenHidden = true", text, StringComparison.Ordinal);
        Assert.Equal("Ctrl+Shift+F", KeyNames.Usual["full_screen"]);
    }

    [Theory]
    [InlineData(18, "&", "&", "1")]
    [InlineData(19, "é", "ë", "2")]
    [InlineData(20, "\"", "“", "3")]
    [InlineData(21, "'", "‘", "4")]
    [InlineData(23, "(", "(", "5")]
    [InlineData(22, "§", "¶", "6")]
    [InlineData(26, "7", "/", "7")]
    [InlineData(28, "!", "¡", "8")]
    [InlineData(25, "ç", "Ç", "9")]
    [InlineData(29, "à", "À", "0")]
    public void The_number_row_keeps_its_places_with_command_and_option(int place, string letter, string typed, string number)
    {
        var keys = KeyNames.From(place, letter, typed, KeyModifiers.Ctrl | KeyModifiers.Alt, hasControl: false);
        Assert.Equal("Ctrl+Alt+" + number, keys?.ToString());
        Assert.Null(KeyNames.From(place, letter, typed, KeyModifiers.Ctrl | KeyModifiers.Alt, hasControl: true));
    }

    [Theory]
    [InlineData("In the Shift+F4 window", "Command+F")]
    [InlineData("Buffers 11 to 20", "Command+Option+1 to Command+Option+0")]
    public void The_guide_names_the_keys_that_work_on_a_mac(string action, string shortcut)
    {
        var text = GuidePages.Chapters.Single(c => c.Title == "Keyboard shortcuts").Text;
        var row = text.Split('\n').Single(line => line.Contains(action, StringComparison.Ordinal));
        Assert.Contains(shortcut, row, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "a", "a", KeyModifiers.Ctrl | KeyModifiers.Shift, "Ctrl+Shift+A")]
    [InlineData(43, ",", ",", KeyModifiers.Ctrl, "Ctrl+Comma")]
    [InlineData(24, "=", "=", KeyModifiers.Ctrl, "Ctrl+Plus")]
    [InlineData(24, "=", "+", KeyModifiers.Ctrl | KeyModifiers.Shift, "Ctrl+Plus")]
    [InlineData(30, "+", "+", KeyModifiers.Ctrl, "Ctrl+Plus")]
    [InlineData(33, "[", "{", KeyModifiers.Ctrl | KeyModifiers.Shift, "Ctrl+Shift+Left bracket")]
    [InlineData(126, "\uF700", "\uF700", KeyModifiers.Alt, "Alt+Up")]
    [InlineData(97, "\uF709", "\uF709", KeyModifiers.Shift, "Shift+F6")]
    [InlineData(12, "q", "œ", KeyModifiers.Alt, "Alt+Q")]
    [InlineData(14, "e", "", KeyModifiers.Alt, "Alt+E")]
    public void Keys_have_the_names_they_have_everywhere(int place, string letter, string typed, KeyModifiers modifiers, string expected) =>
        Assert.Equal(expected, KeyNames.From(place, letter, typed, modifiers, hasControl: false)?.ToString());

    [Theory]
    [InlineData(37, "l", "@", KeyModifiers.Alt)]
    [InlineData(23, "5", "[", KeyModifiers.Alt)]
    [InlineData(26, "7", "\\", KeyModifiers.Alt | KeyModifiers.Shift)]
    public void Option_still_types_the_signs_that_only_it_can_type(int place, string letter, string typed, KeyModifiers modifiers) =>
        Assert.Null(KeyNames.From(place, letter, typed, modifiers, hasControl: false));

    [Theory]
    [InlineData("Alt+L", "ł", true)]
    [InlineData("Alt+E", "€", true)]
    [InlineData("Alt+Shift+O", "Ø", true)]
    [InlineData("Alt+E", "", true)]
    [InlineData("Alt+1", "¡", false)]
    [InlineData("Alt+Up", "\uF700", false)]
    [InlineData("Ctrl+Alt+F", "ƒ", false)]
    [InlineData("Ctrl+L", "l", false)]
    public void Option_types_letters_in_a_text(string keys, string typed, bool expected) =>
        Assert.Equal(expected, KeyNames.CanType(KeyChord.Parse(keys)!.Value, typed));

    [Fact]
    public void Terminal_shortcuts_leave_option_for_typing()
    {
        var p = new Core.Preferences();
        var chord = new KeyChord("L", KeyModifiers.Alt);
        Assert.True(KeyNames.CanType(chord, "ł"));
        p.Keys["terminal/next_conversation"] = "Alt+L";
        p.CommandKeys["terminal/Alt+L, C"] = "/echo terminal";
        Assert.False(KeyNames.IsChosen(p, chord));
        p.Keys["bold"] = "Alt+L";
        Assert.True(KeyNames.IsChosen(p, chord));
        p.Keys["bold"] = "Alt+L, B";
        Assert.True(KeyNames.IsChosen(p, chord));
        p.Keys.Remove("bold");
        p.CommandKeys["Alt+L, C"] = "/echo mac";
        Assert.True(KeyNames.IsChosen(p, chord));
    }

    [Fact]
    public void Control_belongs_to_VoiceOver_except_with_Tab()
    {
        Assert.Null(KeyNames.From(0, "a", "\u0001", KeyModifiers.None, hasControl: true));
        Assert.Null(KeyNames.From(124, "\uF703", "\uF703", KeyModifiers.Alt, hasControl: true));
        Assert.Equal("Ctrl+Shift+Tab", KeyNames.From(48, "\t", "\t", KeyModifiers.Shift, hasControl: true)?.ToString());
    }

    [Fact]
    public void Command_g_finds_more_results_and_option_g_with_it_goes_to_a_buffer()
    {
        Assert.Equal("Ctrl+G", KeyNames.Usual["find_older"]);
        Assert.Equal("Ctrl+Shift+G", KeyNames.Usual["find_newer"]);
        Assert.Equal("Ctrl+Alt+G", KeyNames.Usual["go_to"]);
        Assert.Equal("", KeyNames.Usual["lag"]);
    }

    [Theory]
    [InlineData(36, "Return", "Enter")]
    [InlineData(51, "Delete", "Backspace")]
    [InlineData(117, "Forward Delete", "Delete")]
    public void Return_and_delete_match_the_keys_of_the_keyboard(int place, string shown, string kept)
    {
        var before = KeyStyle.Names;
        try
        {
            KeyStyle.Names = ("Command", "Option");
            var chord = KeyNames.From(place, "", "", KeyModifiers.Ctrl, hasControl: false)!.Value;
            Assert.Equal("Ctrl+" + kept, chord.ToString());
            Assert.Equal("Command+" + shown, chord.Shown);
            Assert.Equal(chord, KeyChord.Parse(chord.Shown));
        }
        finally
        {
            KeyStyle.Names = before;
        }
    }

    [Theory]
    [InlineData("Command+Grave")]
    [InlineData("Command+Shift+Grave")]
    [InlineData("Command+Option+H")]
    [InlineData("Command+Option+D")]
    [InlineData("Command+Option+F5")]
    [InlineData("Command+Option+Space")]
    public void The_keys_of_macOS_are_reserved_for_new_shortcuts(string keys)
    {
        var before = (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Kept, KeyStyle.HasAltGr);
        try
        {
            (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Kept, KeyStyle.HasAltGr) = (("Command", "Option"), KeyNames.Taken, KeyNames.Kept, false);
            var chord = KeyChord.Parse(keys)!.Value;
            Assert.Equal($"{keys} is reserved", chord.Problem);
            Assert.Null(KeyChord.Sequence(keys));
            var action = new AppAction("saved", "Saved", "F9", () => { });
            var map = new KeyMap([action], new Dictionary<string, string> { [action.Id] = chord.ToString() });
            Assert.Equal(chord, map.KeysOf(action));
        }
        finally
        {
            (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Kept, KeyStyle.HasAltGr) = before;
        }
    }

    [Fact]
    public void Settings_call_the_key_return_and_offer_a_choice_for_the_main_window() => Core.Tests.OneThread.Run(async () =>
    {
        var before = KeyStyle.Names;
        try
        {
            KeyStyle.Names = ("Command", "Option");
            await using var app = new Core.Tests.TestApp();
            using var actions = new ChatActions(app.App, new TestWindow(app.App));
            var answers = new Answers();
            answers.Next.Enqueue(pages =>
            {
                var fields = pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields).ToList();
                var choices = fields.OfType<ChoiceField>();
                Assert.Equal(["Return", "Command+Return, and Return starts a new line"], choices.Single(f => f.Name == "Send messages with").Choices);
                Assert.Contains(fields, f => f.Name == "Return uses the first suggestion");
                choices.Single(f => f.Name == "Command+W in the main window closes").Value = 1;
                return true;
            });
            await MorePages.ShowSettingsAsync(answers, new SettingsHost(app.App, actions.All) { Menus = actions.Menus }, "");
            Assert.Equal("Command+W", actions.KeysOf(actions.All.Single(a => a.Id == "close_window"))?.Shown);
        }
        finally
        {
            KeyStyle.Names = before;
        }
    });

    [Fact]
    public void A_saved_command_can_be_removed_but_not_replaced_on_a_reserved_key() => Core.Tests.OneThread.Run(async () =>
    {
        var before = (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Kept);
        try
        {
            (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Kept) = (("Command", "Option"), KeyNames.Taken, KeyNames.Kept);
            await using var app = new Core.Tests.TestApp();
            app.App.Preferences.CommandKeys["Ctrl+Grave"] = "/say hello";
            using var actions = new ChatActions(app.App, new TestWindow(app.App));
            app.App.Client = actions;
            Assert.False(await Core.Commands.TypedAsync(app.App, app.Network.Server, "/bind Command+Grave send"));
            Assert.Equal("/say hello", app.App.Preferences.CommandKeys["Ctrl+Grave"]);
            Assert.True(await Core.Commands.TypedAsync(app.App, app.Network.Server, "/bind -delete Command+Grave"));
            Assert.Empty(app.App.Preferences.CommandKeys);
        }
        finally
        {
            (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Kept) = before;
        }
    });

    [Fact]
    public void Edit_leaves_the_spelling_keys_to_the_system()
    {
        var source = MessageActionTests.Read("Menus.cs");
        Assert.Contains("\"checkSpelling:\", \";\"", source, StringComparison.Ordinal);
        Assert.Contains("\"showGuessPanel:\", \":\"", source, StringComparison.Ordinal);
        Assert.Contains("toggleAutomaticTextReplacement:", source, StringComparison.Ordinal);
        Assert.Contains("uppercaseWord:", source, StringComparison.Ordinal);
        Assert.Contains("startSpeaking:", source, StringComparison.Ordinal);
        Assert.Contains("\"delete:\"", source, StringComparison.Ordinal);
        Assert.Contains("Ctrl+Semicolon", KeyNames.Taken);
        Assert.Contains("Ctrl+Shift+Semicolon", KeyNames.Taken);
    }

    [Fact]
    public void Every_usual_shortcut_is_free_and_can_be_shown() => Core.Tests.OneThread.Run(async () =>
    {
        var before = (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Usual);
        try
        {
            (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Usual) = (("Command", "Option"), KeyNames.Taken, KeyNames.Usual);
            await using var app = new Core.Tests.TestApp();
            var actions = new ChatActions(app.App, new TestWindow(app.App));
            var all = actions.All.Select(a => actions.KeysOf(a)).OfType<KeyChord>().ToList();
            Assert.Equal(all.Count, all.Distinct().Count());
            Assert.All(all, keys => Assert.DoesNotContain(keys.ToString(), KeyNames.Taken));
            Assert.All(all, keys => Assert.NotEmpty(KeyNames.Letter(keys.Key)));
            Assert.Equal("", string.Join('\n', GuideTests.WrongKeys(actions)));
            Assert.All(KeyNames.Usual, usual => Assert.Contains(actions.All, a => a.Id == usual.Key && (actions.KeysOf(a)?.ToString() ?? "") == usual.Value));
        }
        finally
        {
            (KeyStyle.Names, KeyStyle.Taken, KeyStyle.Usual) = before;
        }
    });

    /// <summary>They would never get to AppleCat.</summary>
    [Fact]
    public void Keys_for_pictures_of_the_screen_belong_to_the_system() =>
        Assert.All(["Ctrl+Shift+3", "Ctrl+Shift+4", "Ctrl+Shift+5", "Ctrl+M"], keys => Assert.Contains(keys, KeyNames.Taken));

    [Fact]
    public void Function_keys_have_AppKits_letters()
    {
        Assert.Equal("\uF704", KeyNames.Letter("F1"));
        Assert.Equal("\uF70F", KeyNames.Letter("F12"));
    }
}
