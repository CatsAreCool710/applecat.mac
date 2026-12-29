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

namespace AppleCat.Tests;

/// <summary>The fonts that come with AppleCat.</summary>
public class FontFilesTests
{
    [Fact]
    public void Every_font_of_AppleCat_has_its_four_files_beside_the_program() => Assert.Equal(4 * OwnFonts.All.Count, FontFiles.All.Count);

    [Fact]
    public void A_page_brings_the_font_that_it_needs_and_no_other()
    {
        var field = new WebField("Cats", "<p>Hi</p>", _ => { });
        foreach (var name in OwnFonts.All)
        {
            var page = field.Html(new(WindowColors.Dark, name, 1));
            Assert.Equal(2, page.Split("@font-face{").Length - 1);
            Assert.Contains($"font-family:\"{name}\";font-weight:400;src:url(data:font/", page, StringComparison.Ordinal);
            Assert.Contains($"font-family:\"{name}\";font-weight:700;src:url(data:font/", page, StringComparison.Ordinal);
            Assert.Contains($"font:16px/1.5 \"{name}\",", page, StringComparison.Ordinal);
            Assert.Contains("font-src data:", page, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("@font-face", field.Html(new(WindowColors.Dark, "Some other font", 1)), StringComparison.Ordinal);
    }

    [Fact]
    public void Every_font_of_AppleCat_has_a_license_that_names_its_maker()
    {
        var licenses = Path.Combine(AppContext.BaseDirectory, "Licenses");
        Assert.Contains("Braille Institute", File.ReadAllText(Path.Combine(licenses, "OFL-1.1-Atkinson-Hyperlegible.txt")), StringComparison.Ordinal);
        Assert.Contains("Abbie Gonzalez", File.ReadAllText(Path.Combine(licenses, "OFL-1.1-OpenDyslexic.txt")), StringComparison.Ordinal);
    }
}
