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

using System.Text.Json;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Forms;

namespace AppleCat.Tests;

/// <summary>A page of the settings is made when it is opened, so that the window is there at once.</summary>
public sealed class SettingsOpeningTests
{
    private static string Saved(ChatApp app) => JsonSerializer.Serialize(app.Preferences);

    private static Pages Settings(TestApp app)
    {
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        return SettingsPages.Make(new(app.App, actions.All) { Menus = actions.Menus }, window);
    }

    private static Form At(Pages pages, string tab) => pages.All.SelectMany(p => p.Tabs).Single(t => t.Title == tab);

    private static T Find<T>(Pages pages, string tab, string name)
        where T : Field => At(pages, tab).Fields.OfType<T>().Single(f => f.Name == name);

    [Fact]
    public void Nothing_is_made_ahead_and_a_page_that_was_only_looked_at_changes_nothing() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        (app.App.Preferences.LineHeight, app.App.Preferences.HistoryDays, app.App.Preferences.SoundVolume) = (115, 3, 33);

        // On a Mac the usual keys for this are only offered with the names of the Mac's keys, which tests don't have.
        if (OperatingSystem.IsMacOS())
        {
            app.App.Preferences.MoreConversationKeys = NumberKeys.None;
        }
        app.App.ApplyPreferences();
        var before = Saved(app.App);
        var pages = Settings(app);
        Assert.Empty(pages.Made);
        Assert.Null(pages.Check());
        Assert.True(await pages.MayAccept!());
        pages.Accept();
        Assert.Empty(pages.Made);
        Assert.Equal(before, Saved(app.App));

        var count = pages.All.Sum(p => p.Tabs.Count);
        for (var at = 0; at < count; at++)
        {
            var its = Settings(app);
            var form = its.All.SelectMany(p => p.Tabs).ElementAt(at);
            form.Make();
            Assert.NotEmpty(form.Fields);

            // One that it needs comes with it, and no others.
            Assert.InRange(its.Made.Count(), 1, 2);
            Assert.Null(its.Check());
            Assert.True(await its.MayAccept!());
            its.Accept();
            Assert.True(before == Saved(app.App), $"{form.Title} changed something");
        }
    });

    [Fact]
    public void Pages_that_belong_together_follow_each_other_whichever_is_opened_first() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var preferences = app.App.Preferences;

        // The zoom is on two pages.
        var pages = Settings(app);
        Find<ChoiceField>(pages, "Vision", "Zoom").Value = 0;
        Assert.Equal(0, Find<ChoiceField>(pages, "Window", "Zoom").Value);
        pages.Accept();
        Assert.Equal(0.8, preferences.TextScale);

        // How much room everything has is on one page, and what is behind it on two.
        pages = Settings(app);
        Find<ChoiceField>(pages, "Window", "Space").Value = (int)Density.Relaxed;
        pages.Accept();
        var relaxed = new Preferences();
        Densities.Apply(relaxed, Density.Relaxed);
        Assert.Equal((relaxed.Spacing, relaxed.LineHeight, relaxed.IsCompact), (preferences.Spacing, preferences.LineHeight, preferences.IsCompact));
        pages = Settings(app);
        Find<ChoiceField>(pages, "Message list", "Spacing").Value = (int)MessageSpacing.Tight;
        Assert.Equal((int)Density.Custom, Find<ChoiceField>(pages, "Window", "Space").Value);

        // So are the names of sounds.
        var shows = preferences.ShowsSounds;
        pages = Settings(app);
        Find<CheckField>(pages, "When playing", "Show sound names in the status bar").Value = !shows;
        Assert.Equal(!shows, Find<CheckField>(pages, "Hearing", "Show sound names in the status bar").Value);
        pages.Accept();
        Assert.Equal(!shows, preferences.ShowsSounds);

        // A profile is kept without looking at its sounds.
        pages = Settings(app);
        var profiles = Find<ListField>(pages, "Profiles", "Sound profile");
        profiles.Selected = profiles.Selected == 0 ? 1 : 0;
        var chosen = profiles.Rows[profiles.Selected];
        Assert.False(At(pages, "Events").IsMade);
        pages.Accept();
        profiles = Find<ListField>(Settings(app), "Profiles", "Sound profile");
        Assert.Equal(chosen, profiles.Rows[profiles.Selected]);
    });

    [Fact]
    public void What_the_key_closes_is_kept_with_and_without_the_page_of_shortcuts() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        foreach (var opensShortcuts in new[] { false, true })
        {
            var pages = Settings(app);
            var closing = At(pages, "Reading").Fields.OfType<ChoiceField>().Single(f => f.Choices.Contains("The window"));
            var wanted = closing.Value == 0 ? 1 : 0;
            closing.Value = wanted;
            if (opensShortcuts)
            {
                At(pages, "Shortcuts").Make();
            }

            pages.Accept();
            Assert.Equal(wanted, (int)app.App.Preferences.CloseKey);
        }
    });

    [Fact]
    public void The_search_looks_at_every_page() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var pages = Settings(app);
        Assert.Contains(FoundField.In(pages), f => f.Name == "Largest history (megabytes, 0 for no limit)");
        Assert.All(pages.All.SelectMany(p => p.Tabs), t => Assert.True(t.IsMade));
        Assert.Null(pages.Check());
    });

    [Fact]
    public void The_page_of_a_script_can_be_opened_after_the_script_is_gone() => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-scripts-").FullName;
        await using (var app = new TestApp(folder: folder))
        {
            Directory.CreateDirectory(app.App.Extensions.ScriptFolder);
            await File.WriteAllTextAsync(Path.Combine(app.App.Extensions.ScriptFolder, "own.js"), "applecat.setting(\"says\", { default: \"mine\" });", TestContext.Current.CancellationToken);
            Assert.Null(app.App.Extensions.Load("own", isPlugin: false));
            var pages = Settings(app);
            var form = pages.All[^1].Tabs.Single();
            Assert.Equal(("Settings", false), (form.Title, form.IsMade));
            app.App.Extensions.Unload(app.App.Extensions.Loaded.Single(e => e.OwnSettings.Count > 0));
            Assert.Equal("mine", form.Fields.OfType<TextField>().Single().Value);
            pages.Accept();
        }

        Directory.Delete(folder, recursive: true);
    });
}
