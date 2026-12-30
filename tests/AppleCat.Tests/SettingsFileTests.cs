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
using AppleCat.Core.Tests;
using AppleCat.Forms;

namespace AppleCat.Tests;

public sealed class SettingsFileTests
{
    [Theory]
    [InlineData("settings.ini", "Try servers.ini")]
    [InlineData("servers.ini", "1 server couldn't be read")]
    public void Import_points_to_the_list_or_names_the_skipped_count(string file, string expected) => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var folder = Directory.CreateDirectory(t.App.DataFolder).FullName;
        File.WriteAllText(Path.Combine(folder, "settings.ini"), "[settings]\nnick=ann");
        File.WriteAllText(Path.Combine(folder, "servers.ini"), "[servers]\nn0=AlphaSERVER:alpha.example\nn1=BadSERVER:bad.example:6667x");
        var dialogs = new Answers();
        string? note = null;
        dialogs.Next.Enqueue(pages =>
        {
            note = string.Join(' ', pages.All.SelectMany(p => p.Tabs).SelectMany(tab => tab.Fields).OfType<NoteField>().Select(n => n.Text));
            return false;
        });
        Assert.Empty(await ImportPages.AskAsync(dialogs, t.App, [Path.Combine(folder, file)]));
        Assert.Contains(expected, note ?? Assert.Single(dialogs.Said), StringComparison.Ordinal);
        Assert.Single(t.App.Networks);
    });

    [Fact]
    public void A_message_time_can_show_just_the_hour() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        t.App.Preferences.TimeFormat = TimeFormat.Custom;
        var pages = SettingsPages.Make(new(t.App, []), new Answers());
        var field = pages.All.SelectMany(p => p.Tabs).Single(tab => tab.Title == "Timestamps").Fields
            .OfType<TextField>().Single(f => f.Name.StartsWith("Custom pattern", StringComparison.Ordinal));
        Assert.NotNull(field.WhyNot!("'"));
        field.Value = "H";
        Assert.Null(field.WhyNot(field.Value));
        Assert.Null(pages.Check());
        pages.Accept();
        Assert.Equal("H", t.App.Preferences.TimePattern);
        pages.OnClosed();
    });
}
