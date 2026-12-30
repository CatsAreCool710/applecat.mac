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
using AppleCat.Core.Extensions;

namespace AppleCat.Forms;

/// <summary>What some keys do: something from the menus, or a command.</summary>
/// <param name="Does">The name of an action, such as search, or a command with its slash. /bind takes the same.</param>
public sealed record Shortcut(string Keys, string Does, string Name, AppAction? Action)
{
    /// <summary>Whether it usually has other keys.</summary>
    public bool CanReset => Usual is { } usual && usual != Keys;

    /// <summary>The keys that it usually has, as they are kept, or null.</summary>
    public string? Usual => Action is null ? null : KeyChord.Parse(Action.UsualKeys)?.ToString();

    public override string ToString() => $"{Name}: {KeyStyle.In(Keys)}";
}

/// <summary>The shortcuts while they are being changed.</summary>
public sealed class ShortcutEdits(IReadOnlyList<AppAction> actions, Preferences preferences)
{
    /// <summary>The keys of actions that aren't the usual ones, by the names of those. The terminal has its own among them.</summary>
    public Dictionary<string, string> OfActions { get; } = preferences.Keys.ToDictionary(k => k.Key,
        k => !k.Key.StartsWith(Shortcuts.TerminalPrefix, StringComparison.Ordinal) && Shortcuts.Split(k.Value).Length > 1 ? "" : k.Value);

    /// <summary>Commands by their keys. Actions that were given several keys are among them.</summary>
    public Dictionary<string, string> OfCommands { get; } = CommandsOf(preferences);

    private static Dictionary<string, string> CommandsOf(Preferences preferences)
    {
        var commands = Shortcuts.CommandsFor(preferences, ClientKind.Gui);
        foreach (var (keys, command) in KeyMap.Longer(preferences.Keys))
        {
            commands.TryAdd(keys, command);
        }

        return commands;
    }

    private KeyMap Map => new(actions, OfActions, OfCommands.Keys);

    /// <summary>All that is bound: what the menus can do, in their order, and then commands by their keys.</summary>
    public IReadOnlyList<Shortcut> All
    {
        get
        {
            var map = Map;
            return
            [
                .. actions.Select(a => (Action: a, Keys: map.KeysOf(a))).Where(a => a.Keys is not null).Select(a => new Shortcut(a.Keys!.Value.ToString(), a.Action.Id, a.Action.Name, a.Action)),
                .. OfCommands.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => new Shortcut(k.Key, k.Value, NameOf(k.Value), null)),
            ];
        }
    }

    /// <summary>What to call an action, or a command. A command that is only the name of an action is called what that is.</summary>
    public string NameOf(string does)
    {
        ArgumentNullException.ThrowIfNull(does);
        return Commands.HasSecret(does) ? "A command with a password in it" : actions.FirstOrDefault(a => does.TrimStart('/').Equals(a.Id, StringComparison.OrdinalIgnoreCase))?.Name ?? does;
    }

    /// <summary>What someone typed, as it is kept: the name of an action, or a command. Null when it is neither.</summary>
    public string? Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        text = text.Trim();
        return text is ['/', not ' ', ..] ? text
            : (actions.FirstOrDefault(a => a.Id.Equals(text, StringComparison.OrdinalIgnoreCase)) ?? actions.FirstOrDefault(a => a.Name.Equals(text, StringComparison.OrdinalIgnoreCase)))?.Id;
    }

    /// <summary>What has these keys now, or null.</summary>
    public string? WhatHas(string keys) => Find(keys)?.Name ?? (OfCommands.TryGetValue(keys, out var command) ? NameOf(command) : KeyChord.Parse(Shortcuts.Split(keys)[0])?.ByNumber);

    /// <summary>
    /// A shortcut that starts with these keys, or that these start with. Only one of the two could ever
    /// be pressed. What <paramref name="old"/> has doesn't count.
    /// </summary>
    public string? Blocker(string keys, Shortcut? old) =>
        All.Select(s => s.Keys).Where(k => k != old?.Keys).FirstOrDefault(k => Shortcuts.IsStart(keys, k) || Shortcuts.IsStart(k, keys));

    /// <summary>Gives something keys, which nothing else has then. <paramref name="old"/> is the shortcut that this one was before.</summary>
    public void Bind(string does, string keys, Shortcut? old = null)
    {
        if (old is not null)
        {
            Remove(old);
        }

        if (Find(keys) is { } other)
        {
            OfActions[other.Id] = "";
        }

        OfCommands.Remove(keys);
        if (actions.FirstOrDefault(a => a.Id == does) is not { } action)
        {
            OfCommands[keys] = does;
        }
        else if (KeyChord.Parse(keys) is not { } chord || Map.KeysOf(action) is not null)
        {
            // Its first shortcut is in the menu. Any more, and those of two keys, are kept as those of a command, which every action is.
            OfCommands[keys] = "/" + action.Id;
        }
        else if (chord == KeyChord.Parse(action.UsualKeys))
        {
            OfActions.Remove(action.Id);
        }
        else
        {
            OfActions[action.Id] = keys;
        }
    }

    public void Remove(Shortcut its)
    {
        ArgumentNullException.ThrowIfNull(its);
        if (its.Action is { } action)
        {
            OfActions[action.Id] = "";
        }
        else
        {
            OfCommands.Remove(its.Keys);
        }
    }

    /// <summary>Gives every action its usual keys, unless a command has them.</summary>
    public void ResetAll()
    {
        foreach (var action in actions)
        {
            OfActions.Remove(action.Id);
        }

        foreach (var taken in OfCommands.Keys.Select(k => Find(Shortcuts.Split(k)[0])).OfType<AppAction>().ToList())
        {
            OfActions[taken.Id] = "";
        }
    }

    private AppAction? Find(string keys) => KeyChord.Parse(keys) is { } chord ? Map.Find(chord) : null;
}

/// <summary>Something that a shortcut can be for.</summary>
/// <param name="Text">What goes into the field. It ends with a space when more has to be typed.</param>
public sealed record BindChoice(string Text, string Name, string Place, string Keys)
{
    private const string OfExtensions = "Scripts and plugins";

    public override string ToString() => $"{Name}, {Place}{(Keys.Length > 0 ? ", " + Keys : "")}";

    /// <summary>Everything there is: what is in each menu, what scripts and plugins add, and all commands.</summary>
    public static IReadOnlyList<BindChoice> All(SettingsHost host, ShortcutEdits edits)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(edits);
        var keys = edits.All.Where(s => s.Action is not null).ToDictionary(s => s.Does, s => KeyStyle.In(s.Keys));
        BindChoice Of(AppAction action, string place) => new(action.Id, action.Name, place, keys.GetValueOrDefault(action.Id, ""));
        var inMenus = host.Menus.SelectMany(m => m.Actions.OfType<AppAction>().Where(a => !a.IsAdded).Select(a => (Action: a, Place: Field.Plain(m.Title) + " menu"))).DistinctBy(a => a.Action.Id).ToList();
        return
        [
            .. inMenus.Select(a => Of(a.Action, a.Place)),
            .. host.Actions.Where(a => !a.IsAdded && !inMenus.Exists(m => m.Action.Id == a.Id)).Select(a => Of(a, "Not in the menu bar")),
            .. host.Actions.Where(a => a.IsAdded).Select(a => Of(a, OfExtensions)),

            // Those of a message or a nick are commands, about the last message or the nick that comes after.
            .. host.App.Extensions.Actions.Where(a => a.Place is ActionPlace.Message or ActionPlace.Nick)
                .Select(a => new BindChoice($"/{a.Name}{(a.Place == ActionPlace.Nick ? " " : "")}", $"/{a.Name}: {a.About}", OfExtensions, "")),
            .. Commands.ForKeys(host.App).Select(c => new BindChoice(c.Command, $"{c.Command.TrimEnd()}: {c.About}", c.From.Length > 0 ? c.From + " commands" : "Commands", "")),
        ];
    }
}

/// <summary>Adding and changing a shortcut: what it does, which can be typed or chosen from a list, and its keys.</summary>
internal static class ShortcutPages
{
    /// <summary>Asks for a shortcut and binds it. Gives its keys, or null when it was cancelled.</summary>
    public static async Task<string?> AskAsync(IDialogs dialogs, SettingsHost host, ShortcutEdits all, Shortcut? old)
    {
        var had = old is null ? "" : KeyStyle.In(old.Keys);
        var (does, keys) = (old?.Does ?? "", had);
        var isAgain = false;
        while (await dialogs.ShowAsync(own => Make(own, host, all, old, had, (does, keys), isAgain, (d, k) => (does, keys) = (d, k))))
        {
            var known = old is not null && keys == had ? old.Keys : KeyChord.Sequence(keys)!;
            if (known == old?.Keys || await MayTakeAsync(dialogs, all, known, all.NameOf(all.Read(does)!), old))
            {
                all.Bind(all.Read(does)!, known, old);
                return known;
            }

            // The user keeps what has these keys, so other ones are wanted.
            isAgain = true;
        }

        return null;
    }

    /// <summary>Whether keys can be had. Asks when something else has them.</summary>
    /// <param name="old">The shortcut that gets them, whose own keys don't count.</param>
    public static async Task<bool> MayTakeAsync(IDialogs dialogs, ShortcutEdits all, string keys, string what, Shortcut? old)
    {
        if (all.Blocker(keys, old) is { } blocker)
        {
            await dialogs.TellAsync($"{KeyStyle.In(blocker)} is a shortcut, so {KeyStyle.In(keys)} can't be one.");
            return false;
        }

        return all.WhatHas(keys) is not { } had || await dialogs.AgreesAsync($"{KeyStyle.In(keys)} is the shortcut for {had}. Use it for {what} instead?", yes: "Use shortcut");
    }

    private static Pages Make(IDialogs dialogs, SettingsHost host, ShortcutEdits all, Shortcut? old, string had, (string Does, string Keys) now, bool startsAtKeys, Action<string, string> keep)
    {
        var f = new Form();
        var pages = new Pages(old is null ? "Add shortcut" : "Change shortcut");
        var does = f.Text("_Action, or a command such as /away Lunch", now.Does, null, t => t.Length == 0 ? "Type a command, or choose something from the list"
            : all.Read(t) is null ? $"There is no action {t}. A command starts with a slash, such as /away Lunch" : null);
        TextField? keys = null;
        f.Buttons(new ButtonAction("Choose from a _list…", async () =>
        {
            if (await ChooseAsync(dialogs, BindChoice.All(host, all)) is { } chosen)
            {
                // The rest of a command is still to be typed.
                does.Value = chosen.Text;
                pages.GoTo(chosen.Text.EndsWith(' ') ? does : keys!);
            }
        }));
        keys = f.Text(KeyStyle.In("_Shortcut, such as Ctrl+Shift+A or Ctrl+S, C"), now.Keys, null, t => t.Length == 0 ? "Type a shortcut, or press it"
            : old is not null && t == had ? null
            : KeyChord.WhyNot(t) ?? (all.Blocker(KeyChord.Sequence(t)!, old) is { } blocker ? $"{KeyStyle.In(blocker)} is a shortcut, so {t} can't be one" : null));
        f.Buttons(new ButtonAction("_Press it…", async () =>
        {
            if (await dialogs.AskKeysAsync("Press the shortcut") is { } pressed)
            {
                keys.Value = pressed.Shown;
                pages.GoTo(keys);
            }
        }));
        f.Keep(() => keep(does.Trimmed, keys.Trimmed));
        pages.Add("", f);
        pages.StartField = startsAtKeys ? keys : does;
        return pages;
    }

    /// <summary>Everything that can have a shortcut, to find by its name or by where it is. Null when it was cancelled.</summary>
    private static async Task<BindChoice?> ChooseAsync(IDialogs dialogs, IReadOnlyList<BindChoice> all)
    {
        List<BindChoice> found = [];
        ListField? list = null;
        Pause? pause = null;
        var isAgreed = await dialogs.ShowAsync(own => Pages.Of("Choose what it does", f =>
        {
            var text = f.Text("_Find", "");
            var place = f.Choice("_Show", ["Everything", .. all.Select(c => c.Place).Distinct()], 0);
            list = text.Finds = f.Add(new ListField("_Actions and commands") { Empty = "Nothing found" });
            void Fill()
            {
                found = [.. FoundField.Matching(all.Where(c => place.Value == 0 || c.Place == place.Choices[place.Value]), text.Trimmed, c => $"{c.Text} {c.Name}", c => c.Place)];
                list.Fill(found.Select(c => c.ToString()), 0);
            }

            text.Changed += Fill;
            pause = Pause.Saying(text, own, () => Pause.First(list.Rows));
            place.Changed += Fill;
            Fill();
        }, "_Choose"));
        pause?.Stop();
        return isAgreed ? found.ElementAtOrDefault(list!.Selected) : null;
    }
}
