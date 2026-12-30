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

namespace AppleCat.Mac;

/// <summary>
/// What a key is called. Command counts as Ctrl and Option as Alt, so that shortcuts are where Mac
/// users expect them. Control itself belongs to the system and to VoiceOver.
/// </summary>
internal static partial class KeyNames
{
    /// <summary>Keys without a letter, by their place on the keyboard, which is the same on all of them.</summary>
    private static readonly Dictionary<int, string> Places = new (int Place, string Name)[]
    {
        (36, "Enter"), (76, "Enter"), (48, "Tab"), (49, "Space"), (51, "Backspace"), (53, "Escape"), (117, "Delete"), (115, "Home"),
        (119, "End"), (116, "Page up"), (121, "Page down"), (123, "Left"), (124, "Right"), (125, "Down"), (126, "Up"), (69, "Numpad plus"),
        (78, "Numpad minus"), (122, "F1"), (120, "F2"), (99, "F3"), (118, "F4"), (96, "F5"), (97, "F6"), (98, "F7"),
        (100, "F8"), (101, "F9"), (109, "F10"), (103, "F11"), (111, "F12"), (105, "F13"), (107, "F14"), (113, "F15"),
        (106, "F16"), (64, "F17"), (79, "F18"), (80, "F19"), (90, "F20"),
    }.ToDictionary(p => p.Place, p => p.Name);

    // The row from 1 to 0, including keyboards where a key on its own gives a sign.
    private static ReadOnlySpan<int> NumberRow => [18, 19, 20, 21, 23, 22, 26, 28, 25, 29];

    /// <summary>Reserved on the Mac now, but shortcuts saved before this change still work.</summary>
    public static IReadOnlySet<string> Kept { get; } = new HashSet<string>
    {
        "Ctrl+Semicolon", "Ctrl+Shift+Semicolon",
        "Ctrl+Grave", "Ctrl+Shift+Grave", "Ctrl+Alt+H", "Ctrl+Alt+D", "Ctrl+Alt+F5", "Ctrl+Alt+Space",
    };

    /// <summary>What belongs to the system, besides what is reserved everywhere. With Shift, 3, 4 and 5 take pictures of the screen. F5 turns VoiceOver on and off.</summary>
    public static IReadOnlySet<string> Taken { get; } = new HashSet<string>(Kept) { "Ctrl+Q", "Ctrl+H", "Ctrl+M", "Ctrl+Space", "Ctrl+Alt+Escape", "Ctrl+Shift+Q", "Ctrl+Shift+Slash", "Ctrl+F5", "Ctrl+Shift+3", "Ctrl+Shift+4", "Ctrl+Shift+5" };

    public static string FullScreenTitle(bool isOn) => isOn ? "Exit Full Screen" : "Enter Full Screen";

    /// <summary>The usual keys of others that the system's took.</summary>
    public static IReadOnlyDictionary<string, string> Usual { get; } = new Dictionary<string, string>
    {
        ["messages"] = "Ctrl+Shift+M",
        ["last_window"] = "Ctrl+Alt+K",
        ["full_screen"] = "Ctrl+Shift+F",
        ["channel_modes"] = "Ctrl+Alt+M",
        ["files"] = "Ctrl+Alt+F",
        ["commands"] = "Shift+F1",
        ["read_as_text"] = "Shift+F4", // Stickies makes a note with Command+Shift+Y.
        ["speech_background"] = "Alt+F5",
        ["find_older"] = "Ctrl+G",
        ["find_newer"] = "Ctrl+Shift+G",
        ["go_to"] = "Ctrl+Alt+G",
        ["lag"] = "",
    };

    /// <summary>The keys, or null for what no shortcut has.</summary>
    /// <param name="place">The key's number.</param>
    /// <param name="letter">What it types when nothing is held down.</param>
    /// <param name="typed">What it types with what is held down.</param>
    /// <param name="hasControl">Control is held down. With Tab it goes through conversations, as it goes through tabs elsewhere.</param>
    public static KeyChord? From(int place, string letter, string typed, KeyModifiers modifiers, bool hasControl)
    {
        var name = Places.GetValueOrDefault(place);
        if (hasControl)
        {
            return name == "Tab" && (modifiers & ~KeyModifiers.Shift) == 0 ? new("Tab", modifiers | KeyModifiers.Ctrl) : null;
        }

        if (name is not null)
        {
            return new(name, modifiers);
        }

        // On many keyboards, Option is the only way to type @, a bracket and the like. Those are for typing.
        if (modifiers is KeyModifiers.Alt or (KeyModifiers.Alt | KeyModifiers.Shift) && typed is [> ' ' and < '\u007f'] && !char.IsAsciiLetterOrDigit(typed[0]))
        {
            return null;
        }

        var number = NumberRow.IndexOf(place);
        if (number >= 0 && (modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0)
        {
            return new("1234567890"[number].ToString(), modifiers);
        }

        // Plus is with Shift on some keyboards and without on others.
        return letter is "=" or "+" ? new("Plus", modifiers & ~KeyModifiers.Shift)
            : letter.Length == 1 && KeyChord.Parse(letter) is { } key ? new(key.Key, modifiers) : null;
    }

    /// <summary>
    /// The key types something with Option: a letter that is on no key of its own, such as ł, a sign such
    /// as €, or an accent for the next letter, which types nothing yet. With numbers it goes to
    /// conversations and messages, as those signs are rarely wanted.
    /// </summary>
    public static bool CanType(KeyChord keys, string typed) =>
        (keys.Modifiers & ~KeyModifiers.Shift) == KeyModifiers.Alt && keys.Key.Length == 1 && char.IsAsciiLetter(keys.Key[0])
        && (typed.Length == 0 || typed[0] is > ' ' and not '\u007f' and not (>= '\uF700' and <= '\uF8FF'));

    /// <summary>Only a shortcut chosen for the window can take a letter from the message box.</summary>
    public static bool IsChosen(Preferences p, KeyChord keys)
    {
        var first = keys.ToString();
        bool Begins(string text) => text == first || Shortcuts.IsStart(first, text);
        return p.Keys.Any(k => !k.Key.StartsWith(Shortcuts.TerminalPrefix, StringComparison.Ordinal) && Begins(k.Value))
            || p.CommandKeys.Keys.Any(Begins);
    }

    /// <summary>AppKit has a letter of its own for every key.</summary>
    internal static string Letter(string key) => key switch
    {
        "Plus" => "+",
        "Minus" => "-",
        "Comma" => ",",
        "Period" => ".",
        "Semicolon" => ";",
        "Slash" => "/",
        "Backslash" => "\\",
        "Quote" => "'",
        "Grave" => "`",
        "Left bracket" => "[",
        "Right bracket" => "]",
        "Enter" => "\r",
        "Tab" => "\t",
        "Space" => " ",
        "Escape" => "\u001b",
        "Backspace" => "\b",
        "Up" => "\uF700",
        "Down" => "\uF701",
        "Left" => "\uF702",
        "Right" => "\uF703",
        "Delete" => "\uF728",
        "Home" => "\uF729",
        "End" => "\uF72B",
        "Page up" => "\uF72C",
        "Page down" => "\uF72D",
        _ when key.Length == 1 => key.ToLowerInvariant(),
        _ when key[0] == 'F' && int.TryParse(key.AsSpan(1), out var number) => ((char)(0xF703 + number)).ToString(),
        _ => "",
    };
}
