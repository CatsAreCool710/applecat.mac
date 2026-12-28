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


using System.Text.RegularExpressions;
using AppleCat.Core;

namespace AppleCat.Tests;

public sealed partial class EverySettingTests
{
    /// <summary>Those that aren't in the forms, and why.</summary>
    private static readonly Dictionary<string, string> Elsewhere = new()
    {
        ["TreeWidth"] = "dragged with the mouse",
        ["NickListWidth"] = "dragged with the mouse",
        ["Bridges"] = "the menu of a nick",
        ["TrustedSenders"] = "the People window, through SetTrustedSender",
        ["Number"] = "/window number",
        ["UnwantedCapabilities"] = "Server features of a network, through ServerCapabilities",
        ["SpeaksOtherChannels"] = "Also read messages from, as SpokenPlaces",
        ["SpeaksServerWindows"] = "Also read messages from, as SpokenPlaces",
        ["UpdateCheck"] = "the system updates AppleCat",
        ["OpensUpdates"] = "the system updates AppleCat",
        ["ShowsLinkPictures"] = "pictures open in a window, and aren't in the list",
        ["ShowsPictures"] = "as ShowsLinkPictures",
        ["LinkPictureWidth"] = "as ShowsLinkPictures",
        ["ShowsIcons"] = "events have no icons here",
        ["ShowsSuggestions"] = "Tab completes, and nothing pops up while typing",
        ["SpeaksSuggestions"] = "as ShowsSuggestions",
        ["TellsSuggestionKeys"] = "as ShowsSuggestions",
        ["EnterTakesSuggestion"] = "as ShowsSuggestions",
        ["ExecShell"] = "only Windows has more than one",
    };

    /// <summary>Where all of AppleCat is, which the tests run somewhere below.</summary>
    private static string? Folder()
    {
        var at = AppContext.BaseDirectory;
        while (at is not null && !Directory.Exists(Path.Combine(at, "applecat.core", "src")))
        {
            at = Path.GetDirectoryName(at);
        }

        return at;
    }

    [GeneratedRegex("""\b(?:Switch|Number|Text|Choice|List|Of)(?:<(?<of>\w+)[^>(]*>)?\(\s*"(?<name>[a-z_]+)"[^\n]*?=> !?(?:\w+\()?[a-z]\.(?<property>\w+(?:\.\w+)?)""")]
    private static partial Regex Setting();

    [Fact]
    public void Every_setting_is_in_a_window()
    {
        var folder = Folder();
        Assert.SkipWhen(folder is null, "The tests run without the files they were made from");
        var core = Path.Combine(folder!, "applecat.core", "src", "AppleCat.Core", "Options.cs");
        string Forms(string files) => string.Concat(Directory.EnumerateFiles(Path.Combine(folder!, "src", "AppleCat.Forms"), files).Select(File.ReadAllText));
        var (forms, network) = (Forms("*.cs"), Forms("NetworkPages.cs"));
        var all = Setting().Matches(File.ReadAllText(core)).Select(m => (Of: m.Groups["of"].Value, Name: m.Groups["name"].Value, Property: m.Groups["property"].Value)).ToList();
        Assert.True(all.Count > 200, $"Only {all.Count} settings were found");
        var missing = all.Where(s => !Elsewhere.ContainsKey(s.Property) && !Regex.IsMatch(forms, $@"\b{Regex.Escape(s.Property)}\b[^=;\n]*\) = |\b{Regex.Escape(s.Property)} = (?!=)"))
            .Select(s => $"{s.Of} {s.Name} ({s.Property})").Concat(Options.Overridable.Where(o => !network.Contains($"\"{o.Name}\"", StringComparison.Ordinal)
                && all.Find(s => s.Name == o.Name) is var known && !network.Contains($".{known.Property}", StringComparison.Ordinal)).Select(o => $"network's own {o.Name}")).ToList();
        Assert.True(missing.Count == 0, $"Not in a window:\n{string.Join('\n', missing)}");
    }
}
