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

    internal static bool OnMac => Names.Ctrl == "Command";

    /// <summary>Keys that belong to the system besides the reserved ones, as they are saved.</summary>
    public static IReadOnlySet<string> Taken { get; set; } = new HashSet<string>();

    /// <summary>Keys reserved since an earlier version. What people already gave them stays.</summary>
    public static IReadOnlySet<string> Kept { get; set; } = new HashSet<string>();

    /// <summary>Usual keys that are others here, by the id of what they do. Empty for none.</summary>
    public static IReadOnlyDictionary<string, string> Usual { get; set; } = new Dictionary<string, string>();

    /// <summary>Ctrl and Alt together type letters on many keyboards, so nobody can choose them. On a Mac they don't.</summary>
    public static bool HasAltGr { get; set; } = true;

    /// <summary>What is held with a number to go to a conversation, to read a message, and for more of those.</summary>
    public static (NumberKeys Conversations, NumberKeys Messages, NumberKeys Others) Numbers { get; set; } = (NumberKeys.Alt, NumberKeys.Ctrl, NumberKeys.CtrlShift);

    /// <summary>Such as "Ctrl+1 to Ctrl+0", or null when the numbers do nothing.</summary>
    public static string? Range(NumberKeys keys) => Held(keys) is { } held ? In($"{new KeyChord("1", held)} to {new KeyChord("0", held)}") : null;

    internal static KeyModifiers? Held(NumberKeys keys) => keys switch
    {
        NumberKeys.Alt => KeyModifiers.Alt,
        NumberKeys.Ctrl => KeyModifiers.Ctrl,
        NumberKeys.AltShift => KeyModifiers.Alt | KeyModifiers.Shift,
        NumberKeys.CtrlShift => KeyModifiers.Ctrl | KeyModifiers.Shift,
        _ => null,
    };

    /// <summary>Changes the names in a text that has shortcuts in it.</summary>
    public static string In(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return OnMac ? Shortcuts.OnMac(text) : text.Replace("Ctrl", Names.Ctrl, StringComparison.Ordinal).Replace("Alt", Names.Alt, StringComparison.Ordinal);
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
        ("Escape", ["Esc"]), ("Enter", ["Return"]), ("Backspace", ["Back"]), ("Tab", []), ("Space", []), ("Insert", []), ("Delete", []), ("Home", []), ("End", []),
        ("Up", []), ("Down", []), ("Left", []), ("Right", []), ("Numpad plus", ["Numpad +"]), ("Numpad minus", ["Numpad -"]),
    ];

    /// <summary>Alt with one of these goes to a conversation, in this order.</summary>
    private const string LettersByRow = "1234567890QWERTYUIOPASDFGHJKL";

    /// <summary>The conversation that the keys go to, from 1, or 0.</summary>
    public int ConversationNumber => Modifiers == KeyStyle.Held(KeyStyle.Numbers.Conversations) && Number > 0 ? Number
        : Modifiers != KeyModifiers.Alt ? 0
        : Key == "Semicolon" ? 30 : Key.Length == 1 && !char.IsAsciiDigit(Key[0]) ? LettersByRow.IndexOf(Key[0], StringComparison.Ordinal) + 1 : 0;

    /// <summary>The message that the keys are about, from 1 for the newest, or 0.</summary>
    public int MessageNumber => ConversationNumber == 0 && (Modifiers == KeyStyle.Held(KeyStyle.Numbers.Messages) || IsOther) ? Number : 0;

    /// <summary>The number is with the other keys, usually Ctrl+Shift, which do more with those messages.</summary>
    public bool IsOther => Modifiers == KeyStyle.Held(KeyStyle.Numbers.Others) && Modifiers != KeyStyle.Held(KeyStyle.Numbers.Messages);

    /// <summary>1 to 10 for the digits, in the order of the keyboard, or 0.</summary>
    private int Number => Key.Length == 1 && char.IsAsciiDigit(Key[0]) ? Key == "0" ? 10 : Key[0] - '0' : 0;

    /// <summary>What the keys do by number, as long as the user has nothing else on them, or null.</summary>
    public string? ByNumber => ConversationNumber > 0 ? $"going to buffer {ConversationNumber}" : MessageNumber > 0 ? $"message {MessageNumber} from the end" : null;

    /// <summary>These always do the same, in every program.</summary>
    public bool IsReserved => (Modifiers == KeyModifiers.Ctrl && Key is "A" or "C" or "V" or "X" or "Z" or "Y")
        || (Key == "Insert" && (KeyStyle.OnMac || Modifiers is KeyModifiers.None or KeyModifiers.Ctrl or KeyModifiers.Shift))
        || (Modifiers == KeyModifiers.Alt && Key is "F4" or "Tab" or "Space") || KeyStyle.Taken.Contains(ToString());

    /// <summary>Whether the user can choose them. A letter alone is for typing.</summary>
    public bool IsUsable => !IsReserved && !(KeyStyle.HasAltGr && Modifiers.HasFlag(KeyModifiers.Ctrl) && Modifiers.HasFlag(KeyModifiers.Alt))
        && (IsFunctionKey ? Key != "F10" : (Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0);

    internal bool CanKeep => IsUsable || KeyStyle.Kept.Contains(ToString());

    /// <summary>As the user knows the keys. <see cref="ToString"/> is the same on every system.</summary>
    public string Shown => KeyStyle.In(ToString());

    /// <summary>What to tell someone who chose keys that can't be a shortcut, or null.</summary>
    public string? Problem => IsUsable ? null : IsReserved ? $"{Shown} is reserved" : $"{Shown} can't be a shortcut. {KeyStyle.In(KeyStyle.HasAltGr ? "Use Ctrl or Alt, but not both, or an F key" : "Use Ctrl, Alt or an F key")}";

    private bool IsFunctionKey => Key.Length > 1 && Key[0] == 'F' && int.TryParse(Key.AsSpan(1), out _);

    /// <summary>
    /// A shortcut as it is saved, which can have more keys, as in Ctrl+K, C. Null for what isn't one.
    /// </summary>
    public static string? Sequence(string text) => Sequence(text, saved: false);

    internal static string? Sequence(string text, bool saved, bool keep = false)
    {
        var parts = Shortcuts.Split(text).Select(p => Parse(p, saved)).ToList();
        return parts.TrueForAll(p => p is not null) && parts[0] is { } first && (keep ? first.CanKeep : first.IsUsable)
            && BadEnding(parts, keep) is null ? string.Join(", ", parts) : null;
    }

    /// <summary>Why a text can't be a shortcut, or null when it can.</summary>
    public static string? WhyNot(string text)
    {
        var parts = Shortcuts.Split(text).Select(Parse).ToList();
        return parts.Contains(null) ? $"{text} isn't a shortcut. {KeyStyle.In("Type it as in Ctrl+Shift+A, F9 or Ctrl+S, C")}" : parts[0]!.Value.Problem ?? BadEnding(parts);
    }

    private static string? BadEnding(List<KeyChord?> parts, bool keep = false) =>
        parts.Skip(1).FirstOrDefault(k => k is { Key: "Escape" } || (k is { IsReserved: true } bad && !(keep && bad.CanKeep))) is { } ending
            ? $"{ending.Shown} can't come after other keys" : null;

    public static KeyChord? Parse(string text) => Parse(text, saved: false);

    private static KeyChord? Parse(string text, bool saved)
    {
        ArgumentNullException.ThrowIfNull(text);
        var modifiers = KeyModifiers.None;
        var hasControl = false;
        text = text.Trim();
        while (text.IndexOf('+', StringComparison.Ordinal) is > 0 and var plus)
        {
            hasControl |= text[..plus].Trim().Equals("Control", StringComparison.OrdinalIgnoreCase);
            var name = text[..plus].Trim().ToUpperInvariant();
            // Ctrl and Alt are what a saved shortcut uses, even on a Mac.
            saved |= name is "CTRL" or "ALT";
            var modifier = name switch
            {
                "CTRL" or "CONTROL" or "COMMAND" or "CMD" => KeyModifiers.Ctrl,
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

        if (KeyStyle.OnMac)
        {
            if (text.Equals("Forward Delete", StringComparison.OrdinalIgnoreCase))
            {
                text = "Delete";
            }
            else if (!saved && text.Equals("Delete", StringComparison.OrdinalIgnoreCase))
            {
                text = "Backspace";
            }
        }

        // On a Mac, Control isn't Command, except where this one is shown so.
        if (KeyOf(text) is not { } key || (hasControl && KeyStyle.OnMac && key != "Tab"))
        {
            return null;
        }

        // Shift types the plus on many keyboards. The key event has no Shift there.
        return new KeyChord(key, key == "Plus" ? modifiers & ~KeyModifiers.Shift : modifiers);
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

    /// <summary>The menu that something of a script or plugin is in.</summary>
    public ActionPlace Place { get; init; }

    /// <summary>For something that is on or off.</summary>
    public Func<bool>? IsOn { get; init; }

    /// <summary>The menu within the menu that it is in, or empty.</summary>
    public string Group { get; init; } = "";

    /// <summary>Keys that do it already wherever it can be done, such as Ctrl+C. They are only shown.</summary>
    public string Gesture { get; init; } = "";

    public string Name => Field.Plain(Title).TrimEnd('…');
}

/// <summary>Which keys do what: the usual ones, and those the user changed.</summary>
public sealed class KeyMap
{
    private readonly Dictionary<KeyChord, AppAction> _byKeys = [];

    /// <param name="changed">The keys that the user chose, by the names of actions.</param>
    /// <param name="commands">The keys of commands. One of several keys also needs the first of them.</param>
    public KeyMap(IReadOnlyList<AppAction> actions, IReadOnlyDictionary<string, string> changed, IEnumerable<string>? commands = null)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(changed);

        // What the user chose goes before what is usual.
        bool IsChanged(AppAction action) => changed.TryGetValue(action.Id, out var text) && (KeyChord.Parse(text) is not { } chosen || chosen.CanKeep);
        var taken = (commands ?? []).Concat(Longer(changed).Select(k => k.Keys)).Select(k => Shortcuts.Split(k)[0]).Concat(KeyStyle.Taken).ToHashSet();
        foreach (var action in actions.OrderByDescending(IsChanged))
        {
            if (KeyChord.Parse(IsChanged(action) ? changed[action.Id] : action.UsualKeys) is { } keys && (IsChanged(action) || !taken.Contains(keys.ToString())))
            {
                _byKeys.TryAdd(keys, action);
            }
        }
    }

    /// <summary>Actions that were given several keys, as other versions of AppleCat save them. Here these are kept as commands.</summary>
    public static IEnumerable<(string Keys, string Command)> Longer(IReadOnlyDictionary<string, string> changed) =>
        changed.Where(k => !k.Key.StartsWith(Shortcuts.TerminalPrefix, StringComparison.Ordinal) && Shortcuts.Split(k.Value).Length > 1).Select(k => (KeyChord.Sequence(k.Value, saved: true, keep: true), "/" + k.Key)).Where(k => k.Item1 is not null)!;

    public AppAction? Find(KeyChord keys) => _byKeys.GetValueOrDefault(keys);

    /// <summary>The keys for something, or null for none.</summary>
    public KeyChord? KeysOf(AppAction action) => _byKeys.FirstOrDefault(k => k.Value == action) is { Value: not null } found ? found.Key : null;
}
