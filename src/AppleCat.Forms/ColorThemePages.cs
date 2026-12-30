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

/// <summary>The color themes there are: to use one, change its colors, keep those of now as one, and give them to others.</summary>
public sealed class ColorThemePages
{
    private readonly IDialogs _dialogs;
    private readonly string _folder;
    private readonly Preferences _now;
    private readonly string _author;
    private readonly bool _isSystemDark;
    private readonly ListField _list;
    private readonly TextField _words = new("_What it looks like", "") { HasLines = true, IsReadOnly = true, IsShort = true };
    private readonly ThemeField _example;
    private readonly ButtonsField _buttons;
    private readonly Pages _pages;
    private List<ColorTheme> _all = [];
    private ColorTheme? _chosen;

    private ColorThemePages(IDialogs dialogs, string folder, Preferences preferences, string author, bool isSystemDark)
    {
        (_dialogs, _folder, _now, _author, _isSystemDark, _chosen) = (dialogs, folder, preferences, author, isSystemDark, preferences.ColorTheme);
        _example = new(() => LookOf(Selected));
        _list = new("Color _themes") { Signs = i => Swatches(_all[i]), Chosen = UseAsync, Removed = () => _ = RemoveAsync() };
        _pages = Pages.Reading("Color themes", f =>
        {
            f.Add(_list);
            f.Add(_words);
            f.Add(_example);
        });
        _buttons = _pages.All[0].Tabs[0].Buttons(
            new ButtonAction("_Use", UseAsync),
            new ButtonAction("C_hange colors…", ChangeAsync),
            new ButtonAction("_Save current colors as…", SaveAsync),
            new ButtonAction("_Add from file…", AddAsync),
            new ButtonAction("_Export…", ExportAsync),
            new ButtonAction("_Remove", RemoveAsync) { CanRun = () => Selected is { } its && !ColorThemes.IsOurs(its.Name) });
        _list.Changed += ShowSelected;
        Fill(_chosen?.Name, focuses: false);
        ShowSelected();
        _pages.StartField = _list;
    }

    /// <summary>Shows them until the user has chosen one or closes the window. Gives the theme to use then, or null for the usual colors.</summary>
    /// <param name="folder">That of the user's settings, where their own themes are kept.</param>
    /// <param name="preferences">Those with the colors there are. They stay as they are.</param>
    /// <param name="author">Who a theme that is saved is by.</param>
    public static async Task<ColorTheme?> ManageAsync(IDialogs dialogs, string folder, Preferences preferences, string author, bool isSystemDark)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(preferences);
        ColorThemePages? pages = null;
        await dialogs.ShowAsync(own => (pages = new(own, folder, preferences, author, isSystemDark))._pages);
        return pages!._chosen;
    }

    /// <summary>Asks for a name and keeps the colors of some preferences as a theme. Null when they weren't kept.</summary>
    public static async Task<ColorTheme?> SaveAsAsync(IDialogs dialogs, string folder, Preferences look, string author, bool isSystemDark, string title = "Save colors as a theme", string name = "")
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(look);
        return await dialogs.AskAsync(title, "_Name", name, ColorThemes.WhyNot) is { Length: > 0 } typed
            && (ColorThemes.Find(folder, typed) is null || await dialogs.AgreesAsync($"There is a color theme {typed} already. Replace it?", isRisky: true, yes: "Replace"))
            ? await KeepAsync(dialogs, folder, look, typed, author, "", isSystemDark) : null;
    }

    /// <summary>Some colors of a theme, to know it by in a list.</summary>
    internal static IReadOnlyList<RowSign> Swatches(ColorTheme its)
    {
        var c = WindowColors.Of(new Preferences { ColorTheme = its }, isSystemDark: false);
        return [new(c.Back), new(c.Text), new(c.Accent)];
    }

    private static async Task<ColorTheme?> KeepAsync(IDialogs dialogs, string folder, Preferences look, string name, string author, string description, bool isSystemDark)
    {
        var theme = ColorThemes.Of(look, name, author, WindowColors.Of(look, isSystemDark).IsDark);
        theme.Description = description;
        return await TryAsync(dialogs, () =>
        {
            ColorThemes.Save(folder, theme);
            dialogs.Say($"{name} saved");
        }) ? theme : null;
    }

    private static async Task<bool> TryAsync(IDialogs dialogs, Action act)
    {
        try
        {
            act();
            return true;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            await dialogs.TellAsync(e.Message.TrimEnd('.') + ".");
            return false;
        }
    }

    private static bool IsSame(string name, string? other) => name.Equals(other, StringComparison.OrdinalIgnoreCase);

    private ColorTheme? Selected => _all.ElementAtOrDefault(_list.Selected);

    /// <summary>The user's settings with this theme, and none of their own colors, which would hide some of its.</summary>
    private Preferences LookOf(ColorTheme? theme)
    {
        var look = new Settings { Preferences = _now }.Copy().Preferences;
        look.Colors.Clear();
        look.FollowsSystemAccent = false;
        look.ColorTheme = theme;
        return look;
    }

    private void Fill(string? to, bool focuses)
    {
        // One that is in use stays when its file is gone, or it came from another computer.
        _all = [.. ColorThemes.List(_folder)];
        if (_chosen is { } used && !_all.Exists(t => IsSame(t.Name, used.Name)))
        {
            _all.Add(used);
        }

        _list.Fill(_all.Select(t => t.Spoken + (IsSame(t.Name, _chosen?.Name) ? ", in use" : "")), Math.Max(0, _all.FindIndex(t => IsSame(t.Name, to))), focuses);
    }

    private void ShowSelected()
    {
        _words.Value = ColorThemeExample.Words(LookOf(Selected), _isSystemDark);
        _example.Refresh();
        _buttons.Refresh();
    }

    private Task UseAsync()
    {
        if (Selected is { } theme)
        {
            _chosen = theme;
            _pages.Close();
        }

        return Task.CompletedTask;
    }

    /// <summary>Changes the colors of a theme of the user's, or makes a new one from one that comes with AppleCat.</summary>
    private async Task ChangeAsync()
    {
        if (Selected is not { } theme || await ColorPages.ChangeAsync(_dialogs, LookOf(theme), _isSystemDark, "Colors of " + theme.Name) is not { } look)
        {
            return;
        }

        Put(ColorThemes.IsOurs(theme.Name)
            ? await SaveAsAsync(_dialogs, _folder, look, _author, _isSystemDark, "Save as a theme of your own", theme.Name + " 2")
            : await KeepAsync(_dialogs, _folder, look, theme.Name, theme.Author, theme.Description, _isSystemDark));
    }

    private async Task SaveAsync() => Put(await SaveAsAsync(_dialogs, _folder, _now, _author, _isSystemDark));

    private async Task AddAsync()
    {
        if (await _dialogs.OpenFileAsync("Add a color theme", "json") is { } file)
        {
            ColorTheme? added = null;
            await TryAsync(_dialogs, () =>
            {
                added = ColorThemes.Add(_folder, file);
                _dialogs.Say($"{added.Name} added");
            });
            Put(added);
        }
    }

    private async Task ExportAsync()
    {
        if (Selected is { } given
            && await _dialogs.SaveFileAsync("Export " + given.Name, string.Concat(given.Name.Split(Path.GetInvalidFileNameChars())) + ".json") is { } path)
        {
            await TryAsync(_dialogs, () =>
            {
                ColorThemes.Write(given, path);
                _dialogs.Say($"{given.Name} exported");
            });
        }
    }

    private async Task RemoveAsync()
    {
        if (Selected is not { } gone || ColorThemes.IsOurs(gone.Name))
        {
            _dialogs.Say("Only your own color themes can be removed");
        }
        else if (await _dialogs.AgreesAsync($"Remove the color theme {gone.Name}?", isRisky: true, yes: "Remove"))
        {
            await TryAsync(_dialogs, () =>
            {
                ColorThemes.Remove(_folder, gone.Name);
                var wasUsed = IsSame(gone.Name, _chosen?.Name);
                _chosen = wasUsed ? null : _chosen;
                var next = _all.ElementAtOrDefault(_list.Selected + 1) ?? _all.ElementAtOrDefault(_list.Selected - 1);
                Fill(next?.Name, focuses: true);
                _dialogs.Say($"{gone.Name} removed{(wasUsed ? ". The usual colors" : "")}");
            });
        }
    }

    /// <summary>Selects one that was saved or added.</summary>
    private void Put(ColorTheme? theme)
    {
        if (theme is not null)
        {
            // It is used as it is now.
            _chosen = IsSame(theme.Name, _chosen?.Name) ? theme : _chosen;
            Fill(theme.Name, focuses: true);
            ShowSelected();
        }
    }
}
