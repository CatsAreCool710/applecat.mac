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

namespace AppleCat.Mac;

/// <summary>Between AppKit and the names of keys. The other part is tested without a Mac.</summary>
internal static partial class KeyNames
{
    public static KeyChord? From(NSEvent pressed)
    {
        var flags = pressed.ModifierFlags;
        return From(pressed.KeyCode, LetterOf(pressed), pressed.Characters ?? "",
            (flags.HasFlag(NSEventModifierMask.CommandKeyMask) ? KeyModifiers.Ctrl : 0)
            | (flags.HasFlag(NSEventModifierMask.AlternateKeyMask) ? KeyModifiers.Alt : 0)
            | (flags.HasFlag(NSEventModifierMask.ShiftKeyMask) ? KeyModifiers.Shift : 0),
            flags.HasFlag(NSEventModifierMask.ControlKeyMask));
    }

    /// <summary>
    /// The letter on the key. Some keyboards have other letters while Command is held down: Latin ones
    /// where the alphabet is another, or those of the usual places.
    /// </summary>
    private static string LetterOf(NSEvent pressed)
    {
        var letter = pressed.ModifierFlags.HasFlag(NSEventModifierMask.CommandKeyMask) ? "" : pressed.GetCharacters(0) ?? "";
        return letter is [<= '\u007f' or >= '\uF700'] ? letter : pressed.GetCharacters(NSEventModifierFlags.Command) is { Length: > 0 } held ? held : letter;
    }

    /// <summary>What a menu shows for the keys: a letter, and what is held down.</summary>
    public static (string Letter, NSEventModifierMask Held) ToMenu(KeyChord keys)
    {
        // Command and Tab goes to other programs, so this one is with Control.
        var held = (!keys.Modifiers.HasFlag(KeyModifiers.Ctrl) ? 0 : keys.Key == "Tab" ? NSEventModifierMask.ControlKeyMask : NSEventModifierMask.CommandKeyMask)
            | (keys.Modifiers.HasFlag(KeyModifiers.Alt) ? NSEventModifierMask.AlternateKeyMask : 0)
            | (keys.Modifiers.HasFlag(KeyModifiers.Shift) ? NSEventModifierMask.ShiftKeyMask : 0);
        return (Letter(keys.Key), held);
    }
}
