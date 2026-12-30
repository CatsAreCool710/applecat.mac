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

/// <summary>The menu bar, and menus that come up where the user is.</summary>
internal static class Menus
{
    /// <summary>What fills the menu of what is open. The menu itself doesn't hold on to it.</summary>
    private static Filler? _filler;

    /// <summary>
    /// Makes the menu bar. AppleCat's own menus are in it, together with what every Mac program has,
    /// such as copying and hiding.
    /// </summary>
    public static NSMenu Bar(ChatActions actions, Func<bool> isFree, Func<bool> isFront, Action present)
    {
        var use = new MenuUse(isFree, isFront, present);
        var bar = new NSMenu();
        var isFirst = true;
        foreach (var (title, entries) in actions.Menus)
        {
            var menu = new NSMenu(Field.Plain(title));
            if (title == ChatActions.BufferMenuTitle)
            {
                _filler = new Filler(actions, () => use.Allows("close"));
                menu.AutoEnablesItems = false;
                menu.Delegate = _filler;
                _filler.NeedsUpdate(menu);
                bar.AddItem(new NSMenuItem(menu.Title) { Submenu = menu });
                continue;
            }

            var own = entries.Where(e => e?.Id is not ("exit" or "about" or "copy_link" or "close_window")).ToList();
            if (isFirst)
            {
                AddProgram(menu, actions, own, use);
            }
            else
            {
                if (own.Exists(e => e?.Id == "bold"))
                {
                    AddEditing(menu, Item(actions.All.First(a => a.Id == "copy_link"), actions, use));
                }

                AddAll(menu, Items(own, actions, use));
                if (own.Exists(e => e?.Id == "full_screen"))
                {
                    // Keep the system's key as well as the one the user can change.
                    var full = System("Full Screen", "toggleFullScreen:", "f", NSEventModifierMask.ControlKeyMask | NSEventModifierMask.CommandKeyMask);
                    full.Hidden = true;
                    full.AllowsKeyEquivalentWhenHidden = true;
                    menu.AddItem(full);
                }
            }

            isFirst = false;
            bar.AddItem(new NSMenuItem(menu.Title) { Submenu = menu });
        }

        // Before the last, which is Help.
        var windows = new NSMenu("Window");
        var close = actions.All.First(a => a.Id == "close_window");
        var item = System(Field.Plain(actions.TitleOf(close)), "performClose:");
        if (actions.KeysOf(close) is { } keys)
        {
            (item.KeyEquivalent, item.KeyEquivalentModifierMask) = KeyNames.ToMenu(keys);
        }

        AddAll(windows, [item, null, System("Minimize", "performMiniaturize:", "m"), System("Zoom", "performZoom:"), null, System("Bring All to Front", "arrangeInFront:")]);
        bar.InsertItem(new NSMenuItem(windows.Title) { Submenu = windows }, bar.Count - 1);
        NSApplication.SharedApplication.WindowsMenu = windows;
        return bar;
    }

    /// <summary>A menu for what the user is at.</summary>
    public static NSMenu? Of(IReadOnlyList<MenuEntry> entries)
    {
        if (entries.Count == 0)
        {
            return null;
        }

        var menu = new NSMenu { AutoEnablesItems = false };
        Fill(menu, entries, isUsable: true);
        return menu;
    }

    private static void Fill(NSMenu menu, IReadOnlyList<MenuEntry> entries, bool isUsable) =>
        AddAll(menu, entries.Select(entry =>
        {
            if (entry == MenuEntry.Line)
            {
                return null;
            }

            var title = Field.Plain(entry.Title);
            if (entry.Entries is { } more)
            {
                var inner = new NSMenu(title) { AutoEnablesItems = false };
                Fill(inner, more, isUsable);
                return new NSMenuItem(title) { Submenu = inner };
            }

            // What was chosen runs when the menu is gone and the keyboard is back where it was.
            var item = new NSMenuItem(title, (_, _) => Views.Later(() => entry.Run?.Invoke()))
            {
                State = entry.IsOn == true ? NSCellStateValue.On : NSCellStateValue.Off,
                Enabled = isUsable && entry.CanRun,
            };
            if (entry.Keys is { } keys)
            {
                (item.KeyEquivalent, item.KeyEquivalentModifierMask) = KeyNames.ToMenu(keys);
            }

            return item;
        }));

    /// <summary>Makes the menu of what is open anew whenever macOS is about to use it.</summary>
    private sealed class Filler(ChatActions actions, Func<bool> isUsable) : NSMenuDelegate
    {
        public override void MenuWillHighlightItem(NSMenu menu, NSMenuItem item)
        {
        }

        public override void NeedsUpdate(NSMenu menu)
        {
            menu.RemoveAllItems();
            Fill(menu, actions.BufferMenu(), isUsable());
        }
    }

    private static void AddProgram(NSMenu menu, ChatActions actions, List<AppAction?> entries, MenuUse use)
    {
        var about = actions.All.First(a => a.Id == "about");
        var settings = entries.First(a => a?.Id == "settings")!;
        entries.Remove(settings);
        var own = Items(entries, actions, use);
        var services = new NSMenu("Services");
        NSApplication.SharedApplication.ServicesMenu = services;
        AddAll(menu,
        [
            new NSMenuItem(Field.Plain(about.Title), (_, _) => about.Run()), null, Item(settings, actions, use), null, .. own, null,
            new NSMenuItem("Services") { Submenu = services }, null,
            System("Hide AppleCat", "hide:", "h"), System("Hide Others", "hideOtherApplications:", "h", NSEventModifierMask.CommandKeyMask | NSEventModifierMask.AlternateKeyMask),
            System("Show All", "unhideAllApplications:"), null,
            new NSMenuItem("Quit AppleCat", "q", (_, _) => actions.All.First(a => a.Id == "exit").Run()),
        ]);
    }

    /// <summary>Without these, the keys to copy, paste and undo do nothing in any box.</summary>
    /// <param name="link">Copies the link of the selected message.</param>
    private static void AddEditing(NSMenu menu, NSMenuItem link) => AddAll(menu,
    [
        System("Undo", "undo:", "z"), System("Redo", "redo:", "z", NSEventModifierMask.CommandKeyMask | NSEventModifierMask.ShiftKeyMask), null,
        System("Cut", "cut:", "x"), System("Copy", "copy:", "c"), link, System("Paste", "pasteAsPlainText:", "v"), System("Delete", "delete:"), System("Select All", "selectAll:", "a"), null,
        Group("Spelling and Grammar",
            System("Show Spelling and Grammar", "showGuessPanel:", ":"),
            System("Check Document Now", "checkSpelling:", ";"),
            System("Check Spelling While Typing", "toggleContinuousSpellChecking:"),
            System("Check Grammar With Spelling", "toggleGrammarChecking:")),
        Group("Substitutions",
            System("Show Substitutions", "orderFrontSubstitutionsPanel:"),
            System("Text Replacement", "toggleAutomaticTextReplacement:")),
        Group("Transformations",
            System("Make Upper Case", "uppercaseWord:"),
            System("Make Lower Case", "lowercaseWord:"),
            System("Capitalize", "capitalizeWord:")),
        Group("Speech",
            System("Start Speaking", "startSpeaking:"),
            System("Stop Speaking", "stopSpeaking:")),
    ]);

    private static NSMenuItem Group(string title, params NSMenuItem[] items)
    {
        var group = new NSMenu(title);
        AddAll(group, items);
        return new NSMenuItem(title) { Submenu = group };
    }

    /// <summary>The entries of a menu. Those of a group are together in one of its own.</summary>
    private static List<NSMenuItem?> Items(IReadOnlyList<AppAction?> own, ChatActions actions, MenuUse use)
    {
        List<NSMenuItem?> items = [];
        var (group, inner) = ("", (NSMenu?)null);
        foreach (var action in own)
        {
            if (action is null || action.Group.Length == 0)
            {
                (group, inner) = ("", null);
                items.Add(action is null ? null : Item(action, actions, use));
                continue;
            }

            if (inner is null || action.Group != group)
            {
                (group, inner) = (action.Group, new NSMenu(Field.Plain(action.Group)));
                items.Add(new NSMenuItem(inner.Title) { Submenu = inner });
            }

            inner.AddItem(Item(action, actions, use));
        }

        return items;
    }

    private static NSMenuItem Item(AppAction action, ChatActions actions, MenuUse use)
    {
        // The window looks at the keys before the menu does. Here they are mostly to be seen.
        var full = action.Id == "full_screen";
        var title = full ? KeyNames.FullScreenTitle(action.IsOn?.Invoke() == true) : Field.Plain(actions.TitleOf(action));
        var item = new NSMenuItem(title, "", (_, _) => Views.Later(() => use.Run(action.Id, () =>
        {
            if (action.CanRun())
            {
                action.Run();
            }
        })), item =>
        {
            var isOn = action.IsOn?.Invoke() == true;
            if (full)
            {
                item.Title = KeyNames.FullScreenTitle(isOn);
            }
            else
            {
                item.State = isOn ? NSCellStateValue.On : NSCellStateValue.Off;
            }

            var canRun = use.Allows(action.Id) && action.CanRun();

            // What a script has for other conversations would only be in the way here.
            item.Hidden = action.IsAdded && !canRun;
            return canRun;
        });
        if (actions.KeysOf(action) is { } keys)
        {
            (item.KeyEquivalent, item.KeyEquivalentModifierMask) = KeyNames.ToMenu(keys);
        }

        return item;
    }

    /// <summary>Something that whatever has the keyboard does itself.</summary>
    private static NSMenuItem System(string title, string command, string key = "", NSEventModifierMask held = NSEventModifierMask.CommandKeyMask) =>
        new(title, new Selector(command), key) { KeyEquivalentModifierMask = held };

    /// <summary>Adds entries. Null is a line, and there is never one at an end or two together.</summary>
    private static void AddAll(NSMenu menu, IEnumerable<NSMenuItem?> items)
    {
        var isLineWanted = menu.Count > 0 && !menu.ItemAt(menu.Count - 1)!.IsSeparatorItem;
        foreach (var item in items)
        {
            if (item is null)
            {
                isLineWanted = menu.Count > 0;
                continue;
            }

            if (isLineWanted)
            {
                menu.AddItem(NSMenuItem.SeparatorItem);
                isLineWanted = false;
            }

            menu.AddItem(item);
        }
    }
}
