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

using System.Xml;
using System.Xml.Linq;

namespace AppleCat.Tests;

public sealed class BundleTests
{
    /// <summary>What the app's Info.plist has under a name.</summary>
    private static XElement? After(string name)
    {
        using var text = new StringReader(MessageActionTests.Read("Info.plist"));
        using var reader = XmlReader.Create(text, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        return XDocument.Load(reader).Root!.Element("dict")!.Elements("key").SingleOrDefault(key => key.Value == name)?.ElementsAfterSelf().FirstOrDefault();
    }

    [Fact]
    public void The_system_can_tell_that_AppleCat_is_in_English()
    {
        Assert.Equal("en", After("CFBundleDevelopmentRegion")?.Value);
        var languages = After("CFBundleLocalizations");
        Assert.Equal("array", languages?.Name.LocalName);
        Assert.Contains(languages!.Elements("string"), language => language.Value == "en");
    }

    /// <summary>Without these, the system asks the user for a permission and doesn't say what it is for.</summary>
    [Theory]
    [InlineData("NSLocalNetworkUsageDescription", "your own network")]
    [InlineData("NSAppleEventsUsageDescription", "plugins")]
    public void The_system_can_tell_what_a_permission_is_for(string name, string about) =>
        Assert.Contains(about, After(name)?.Value, StringComparison.Ordinal);
}
