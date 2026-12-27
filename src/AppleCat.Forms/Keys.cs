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

namespace AppleCat.Forms;

[Flags]
public enum KeyModifiers
{
    None = 0,
    Ctrl = 1,
    Alt = 2,
    Shift = 4,
}

/// <summary>What is different about the keys of this system. A program sets it once, when it starts.</summary>
public static class KeyStyle
{
    /// <summary>What the keys that count as Ctrl and Alt are called.</summary>
    public static (string Ctrl, string Alt) Names { get; set; } = ("Ctrl", "Alt");

    /// <summary>Keys that belong to the system besides the reserved ones, as they are saved.</summary>
    public static IReadOnlySet<string> Taken { get; set; } = new HashSet<string>();

    /// <summary>Usual keys that are others here, by the id of what they do. Empty for none.</summary>
    public static IReadOnlyDictionary<string, string> Usual { get; set; } = new Dictionary<string, string>();

    /// <summary>Changes the names in a text that has shortcuts in it.</summary>
    public static string In(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Replace("Ctrl", Names.Ctrl, StringComparison.Ordinal).Replace("Alt", Names.Alt, StringComparison.Ordinal);
    }
}

/// <summary>
/// A key with what is held down with it, such as Ctrl+Shift+A. The names are those of the Windows
/// version, so that settings can go from one system to another. On a Mac, Ctrl stands for Command.
/// </summary>
public readonly record struct KeyChord(string Key, KeyModifiers Modifiers)
{
    /// <summary>The names of keys that aren't a letter, digit or F key, and other ways to write them.</summary>
    private static readonly (string Name, string[] Others)[] _names =
    [
        ("Plus", ["+", "="]), ("Minus", ["-"]), ("Comma", [","]), ("Period", ["."]), ("Semicolon", [";"]), ("Slash", ["/"]), ("Backslash", ["\\"]),
        ("Quote", ["'"]), ("Grave", ["`"]), ("Left bracket", ["["]), ("Right bracket", ["]"]), ("Page up", ["PageUp"]), ("Page down", ["PageDown"]),
        ("Escape", ["Esc"]), ("Enter", ["Return"]), ("Backspace", ["Back"]), ("Tab", []), ("Space", []), ("Delete", []), ("Home", []), ("End", []),
        ("Up", []), ("Down", []), ("Left", []), ("Right", []), ("Numpad plus", ["Numpad +"]), ("Numpad minus", ["Numpad -"]),
    ];

    /// <summary>Alt with one of these goes to a conversation, in this order.</summary>
    private const string LettersByRow = "1234567890QWERTYUIOPASDFGHJKL";

    /// <summary>The conversation that the keys go to, from 1, or 0.</summary>
    public int ConversationNumber => Modifiers != KeyModifiers.Alt ? 0
        : Key == "Semicolon" ? 30 : Key.Length == 1 ? LettersByRow.IndexOf(Key[0], StringComparison.Ordinal) + 1 : 0;

    /// <summary>The message that the keys say, from 1 for the newest, or 0.</summary>
    public int MessageNumber => Modifiers == KeyModifiers.Ctrl && Key.Length == 1 && char.IsAsciiDigit(Key[0]) ? Key == "0" ? 10 : Key[0] - '0' : 0;

    /// <summary>These always do the same, in every program or in this one.</summary>
    public bool IsReserved => ConversationNumber > 0 || MessageNumber > 0
        || (Modifiers == KeyModifiers.Ctrl && Key is "A" or "C" or "V" or "X" or "Z" or "Y")
        || (Modifiers == KeyModifiers.Alt && Key is "F4" or "Tab" or "Space") || KeyStyle.Taken.Contains(ToString());

    /// <summary>Whether the user can choose them. A letter alone is for typing, and Ctrl with Alt types letters on many keyboards.</summary>
    public bool IsUsable => !IsReserved && !(Modifiers.HasFlag(KeyModifiers.Ctrl) && Modifiers.HasFlag(KeyModifiers.Alt))
        && (IsFunctionKey ? Key != "F10" : (Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0);

    /// <summary>As the user knows the keys. <see cref="ToString"/> is the same on every system.</summary>
    public string Shown => KeyStyle.In(ToString());

    /// <summary>What to tell someone who chose keys that can't be a shortcut, or null.</summary>
    public string? Problem => IsUsable ? null : IsReserved ? $"{Shown} is reserved" : $"{Shown} can't be a shortcut. {KeyStyle.In("Use Ctrl or Alt, but not both, or an F key")}";

    private bool IsFunctionKey => Key.Length > 1 && Key[0] == 'F' && int.TryParse(Key.AsSpan(1), out _);

    public static KeyChord? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var modifiers = KeyModifiers.None;
        text = text.Trim();
        while (text.IndexOf('+', StringComparison.Ordinal) is > 0 and var plus)
        {
            var modifier = text[..plus].Trim().ToUpperInvariant() switch
            {
                "CTRL" or "COMMAND" or "CMD" => KeyModifiers.Ctrl,
                "ALT" or "OPTION" => KeyModifiers.Alt,
                "SHIFT" => KeyModifiers.Shift,
                _ => KeyModifiers.None,
            };
            if (modifier == KeyModifiers.None)
            {
                break;
            }

            modifiers |= modifier;
            text = text[(plus + 1)..].Trim();
        }

        return KeyOf(text) is { } key ? new KeyChord(key, modifiers) : null;
    }

    public override string ToString() => (Modifiers.HasFlag(KeyModifiers.Ctrl) ? "Ctrl+" : "") + (Modifiers.HasFlag(KeyModifiers.Alt) ? "Alt+" : "")
        + (Modifiers.HasFlag(KeyModifiers.Shift) ? "Shift+" : "") + Key;

    private static string? KeyOf(string text)
    {
        if (Array.Find(_names, n => n.Name.Equals(text, StringComparison.OrdinalIgnoreCase) || n.Others.Contains(text, StringComparer.OrdinalIgnoreCase)) is { Name: { } name })
        {
            return name;
        }

        var upper = text.ToUpperInvariant();
        return upper is [(>= 'A' and <= 'Z') or (>= '0' and <= '9')] || (upper is ['F', _, ..] && int.TryParse(upper.AsSpan(1), out var number) && number is >= 1 and <= 24) ? upper : null;
    }
}

/// <summary>
/// Something the user can do from a menu or by a key. The title has its access key, and the id
/// is what a changed key is saved under.
/// </summary>
public sealed record AppAction(string Id, string Title, string UsualKeys, Action Run)
{
    public Func<bool> CanRun { get; init; } = () => true;

    /// <summary>It comes from a script or plugin.</summary>
    public bool IsAdded { get; init; }

    /// <summary>For something that is on or off.</summary>
    public Func<bool>? IsOn { get; init; }

    public string Name => Field.Plain(Title).TrimEnd('…');
}

/// <summary>Which keys do what: the usual ones, and those the user changed.</summary>
public sealed class KeyMap
{
    private readonly Dictionary<KeyChord, AppAction> _byKeys = [];

    public KeyMap(IReadOnlyList<AppAction> actions, IReadOnlyDictionary<string, string> changed)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(changed);

        // What the user chose goes before what is usual.
        bool IsChanged(AppAction action) => changed.TryGetValue(action.Id, out var text) && (KeyChord.Parse(text) is not { } chosen || chosen.IsUsable);
        foreach (var action in actions.OrderByDescending(IsChanged))
        {
            if (KeyChord.Parse(IsChanged(action) ? changed[action.Id] : action.UsualKeys) is { } keys)
            {
                _byKeys.TryAdd(keys, action);
            }
        }
    }

    public AppAction? Find(KeyChord keys) => _byKeys.GetValueOrDefault(keys);

    /// <summary>The keys for something, or null for none.</summary>
    public KeyChord? KeysOf(AppAction action) => _byKeys.FirstOrDefault(k => k.Value == action) is { Value: not null } found ? found.Key : null;
}
