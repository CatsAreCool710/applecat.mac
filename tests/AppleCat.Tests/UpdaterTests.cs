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

using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Mac;
using Microsoft.Extensions.Time.Testing;

namespace AppleCat.Tests;

public sealed class UpdaterTests
{
    private static string Json(string tag, bool isPrerelease = false, bool isDraft = false, string digest = "\"sha256:ABCD\"", string file = "AppleCat-1-macos.zip", string address = "https://github.com/x/app.zip", string notes = "null") => $$"""
        { "tag_name": "{{tag}}", "prerelease": {{(isPrerelease ? "true" : "false")}}, "draft": {{(isDraft ? "true" : "false")}}, "html_url": "https://github.com/x", "body": {{notes}}, "other": 1,
          "assets": [ { "name": "SHA256SUMS", "browser_download_url": "https://github.com/x/sums", "size": 9, "digest": null },
                      { "name": "{{file}}", "browser_download_url": "{{address}}", "size": 5, "digest": {{digest}} } ] }
        """;

    private static ProgramRelease? Newest(string version, bool takesDev, params string[] all) =>
        Updater.Newest(JsonSerializer.Deserialize<List<Updater.GitHubRelease>>($"[{string.Join(',', all)}]")!, version, takesDev);

    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public void The_newest_of_the_chosen_kind_is_found()
    {
        string[] all = [Json("v0.3.0-dev.12", isPrerelease: true), Json("v0.3.0-dev.9", isPrerelease: true), Json("v0.2.0"), Json("v0.10.0", isDraft: true), Json("v0.1.0")];
        Assert.Equal("0.2.0", Newest("0.1.0", false, all)?.Version);
        Assert.Equal("0.3.0-dev.12", Newest("0.1.0", true, all)?.Version);
        Assert.Equal("0.3.0-dev.12", Newest("0.3.0-dev.9", true, all)?.Version);
        Assert.Null(Newest("0.2.0", false, all));

        // Someone who goes back to stable releases waits for the one that is newer than what they have.
        Assert.Null(Newest("0.3.0-dev.9", false, all));
        Assert.Equal(("ABCD", 5L, false), Newest("0.1.0", false, all) is { } r ? (r.Sha256, r.Size, r.IsDev) : default);
    }

    [Fact]
    public void New_versions_show_all_the_news_without_the_download_links()
    {
        const string Body = "## [0.4.0-dev.3] - 2026-12-30\n\n### Fixed\n\n- B\n\n## [0.4.0-dev.2] - 2026-12-29\n\n### Added\n\n- A";
        const string OfTheNewest = "## 0.4.0-dev.3, 2026-12-30\n\n### Fixed\n\n- B";
        var notes = JsonSerializer.Serialize("### Downloads\n\n- [App](https://example.org/file)\n\n---\n\n" + Body);
        var latest = Json("v0.4.0-dev.3", isPrerelease: true, notes: notes);
        Assert.Equal(OfTheNewest, Newest("0.4.0-dev.2", true, latest)?.Notes);
        Assert.Equal(OfTheNewest + "\n\n## 0.4.0-dev.2, 2026-12-29\n\n### Added\n\n- A\n\n## 0.3.0\n\nThree",
            Newest("0.2.0", true, latest, Json("v0.3.0", notes: "\"Three\""), Json("v0.2.0", notes: "\"Old\""))?.Notes);
    }

    [Fact]
    public void Everything_since_this_copy_is_new_to_its_user()
    {
        string[] all = [Json("v0.4.0-dev.1", isPrerelease: true, notes: "\"Dev\""), Json("v0.3.0", notes: "\"Three\""), Json("v0.10.0", isDraft: true, notes: "\"Draft\""), Json("v0.2.0", notes: "\"Two\""), Json("v0.1.0", notes: "\"One\"")];
        Assert.Equal("## 0.3.0\n\nThree", Newest("0.2.0", false, all)?.Notes);
        Assert.Equal("## 0.3.0\n\nThree\n\n## 0.2.0\n\nTwo", Newest("0.1.0", false, all)?.Notes);
    }

    [Fact]
    public void What_cannot_be_checked_is_not_taken()
    {
        Assert.Null(Newest("0.1.0", true, Json("v0.2.0", digest: "null")));
        Assert.Null(Newest("0.1.0", true, Json("v0.2.0", digest: "\"md5:00\"")));
        Assert.Null(Newest("0.1.0", true, Json("v0.2.0", file: "AppleCat-1.zip")));
        Assert.Null(Newest("0.1.0", true, Json("v0.2.0", address: "http://github.com/x/app.zip")));
        Assert.Null(Newest("0.1.0", true, Json("v0.2.0", address: "https://github.com.cats.test/x/app.zip")));
        Assert.Null(Newest("0.1.0", true, Json("v0.2.0", address: "https://github.com@cats.test/x/app.zip")));
        Assert.Null(Newest("0.1.0", true, Json("v0.2.0", address: "https://github.com:8443/x/app.zip")));
        Assert.Null(Newest("0.1.0", true, Json("latest")));

        // A development build is one by its version, also when its page doesn't say so.
        Assert.Null(Newest("0.1.0", false, Json("v0.2.0-dev.3")));
        Assert.True(Newest("0.1.0", true, Json("v0.2.0-dev.3"))?.IsDev);
    }

    [Theory]
    [InlineData("0.2.0", "0.2.0", "0.2.0", null)]
    [InlineData("0.2.0", "140", "0.2.0-dev.140", null)]
    [InlineData("0.2.0", "139", "0.2.0-dev.140", "the download is version 0.2.0-dev.139 and not 0.2.0-dev.140")]
    [InlineData("0.2.0", "140", "0.2.0", "the download is version 0.2.0-dev.140 and not 0.2.0")]
    [InlineData("0.1.0", "0.1.0", "0.2.0", "the download is version 0.1.0 and not 0.2.0")]
    [InlineData("", "", "0.2.0", "the download doesn't say which version it is")]
    public void An_app_of_another_version_is_not_taken(string number, string build, string version, string? problem) =>
        Assert.Equal(problem, Updater.WhyNotVersion(number, build, version));

    [Fact]
    public void A_copy_knows_whether_it_can_be_replaced()
    {
        using var place = new Place();
        Assert.Null(Updater.ReasonAgainst(Path.Combine(place.Path, "AppleCat.app")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(place.Path));
        Assert.Contains("Applications folder", Updater.ReasonAgainst("/private/var/folders/x/AppTranslocation/1/d/AppleCat.app"), StringComparison.Ordinal);
        Assert.Contains("built from its source", Updater.ReasonAgainst("/Users/ann/applecat.mac/src/AppleCat.Mac/bin/Release/net11.0-macos/AppleCat.app"), StringComparison.Ordinal);
        Assert.Contains("may not change", Updater.ReasonAgainst(Path.Combine(place.Path, "missing", "AppleCat.app")), StringComparison.Ordinal);
    }

    [Fact]
    public void Github_is_asked_and_mistakes_are_words() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        using var good = new Updater(t.App, "0.1.0", "", () => { }, new Answer(Encoding.UTF8.GetBytes($"[{Json("v0.2.0")}]")));
        Assert.Null(await good.CheckAsync());
        Assert.Equal("0.2.0", good.Found?.Version);
        using var bad = new Updater(t.App, "0.1.0", "", () => { }, new Answer("<html>"u8.ToArray()));
        Assert.Equal("Updates can't be looked for: the site's answer can't be read", await bad.CheckAsync());
        Assert.Null(bad.Found);
    });

    /// <summary>Whoever gets no updates for weeks should know, and nobody hears of one day without a network.</summary>
    [Fact]
    public void Weeks_without_an_answer_are_told_once() => OneThread.Run(async () =>
    {
        using var place = new Place();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config(), clock: clock, checksForUpdates: true);
        var bundle = Path.Combine(place.Path, "AppleCat.app");
        var (nothing, stable) = (Encoding.UTF8.GetBytes("<html>"), Encoding.UTF8.GetBytes($"[{Json("v0.2.0")}]"));
        var answer = new Answer(nothing);
        using var updater = new Updater(t.App, "0.2.0", bundle, () => { }, answer);
        using var built = new Updater(t.App, "0.2.0", "/x/bin/Release/AppleCat.app", () => { }, answer);
        string[] Told() => [.. t.Listener.Said.Where(s => s.StartsWith("Looking for updates", StringComparison.Ordinal))];

        async Task PassAsync(Updater its, int days)
        {
            for (var day = 0; day < days; day++)
            {
                clock.Advance(TimeSpan.FromHours(25));
                its.Tick();
                await Task.Delay(5, Stop);
            }
        }

        // Without a connection it is no wonder, and a copy that can't be updated at all never says it.
        await PassAsync(updater, 20);
        var accepting = server.Accept();
        await t.Network.ConnectAsync();
        await accepting;
        await t.Until(() => t.Network.IsConnected, "it is connected");
        await PassAsync(built, 20);
        Assert.Null(t.App.Settings.ProgramTrouble.Since);

        await PassAsync(updater, 13);
        Assert.Empty(Told());
        await PassAsync(updater, 40);
        Assert.StartsWith("Looking for updates of AppleCat hasn't worked since ", Assert.Single(Told()), StringComparison.Ordinal);
        Assert.EndsWith(": the site's answer can't be read. /update tries it again", Told()[0], StringComparison.Ordinal);

        // A good answer ends it.
        answer.What = stable;
        await PassAsync(updater, 1);
        Assert.Null(t.App.Settings.ProgramTrouble.Since);
    });

    [Fact]
    public void Another_file_than_the_right_one_does_not_stay() => OneThread.Run(async () =>
    {
        using var place = new Place();
        await using var t = new TestApp(folder: place.Path);
        using var updater = new Updater(t.App, "0.1.0", "", () => { }, new Answer("other"u8.ToArray()));
        await Assert.ThrowsAsync<InvalidDataException>(() => updater.GetAsync(Release(new byte[5]), new Progress<int>(), Stop));
        Assert.False(Directory.Exists(Path.Combine(place.Path, "update")));
    });

    /// <summary>With an app that only a Mac can pack and sign, and that is never opened.</summary>
    [Fact]
    public void A_signed_app_is_unpacked_and_a_changed_one_refused() => OneThread.Run(async () =>
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only a Mac has the tools for this");
        using var place = new Place();
        var app = MakeApp(place, "made", "new");
        await RunAsync("/usr/bin/codesign", "--force", "--sign", "-", app);
        var zip = Path.Combine(place.Path, "app.zip");
        await RunAsync("/usr/bin/ditto", "-c", "-k", "--keepParent", app, zip);
        await using var t = new TestApp(folder: place.Path);
        var bytes = await File.ReadAllBytesAsync(zip, Stop);
        using var updater = new Updater(t.App, "0.1.0", "", () => { }, new Answer(bytes));
        await updater.GetAsync(Release(bytes), new Progress<int>(), Stop);
        Assert.Equal([Path.Combine(place.Path, "update", "AppleCat.app")], Directory.EnumerateFileSystemEntries(Path.Combine(place.Path, "update")));

        // One that says it is another version goes at once.
        using var older = new Updater(t.App, "0.1.0", "", () => { }, new Answer(bytes));
        Assert.Equal("the download is version 0.2.0 and not 0.3.0", (await Assert.ThrowsAsync<InvalidDataException>(() => older.GetAsync(Release(bytes) with { Version = "0.3.0" }, new Progress<int>(), Stop))).Message);
        Assert.False(Directory.Exists(Path.Combine(place.Path, "update")));

        // The sum is right, but what is in it isn't what was signed.
        await File.WriteAllTextAsync(Path.Combine(app, "Contents", "MacOS", "AppleCat"), "#!/bin/sh\nexit 1\n", Stop);
        File.Delete(zip);
        await RunAsync("/usr/bin/ditto", "-c", "-k", "--keepParent", app, zip);
        bytes = await File.ReadAllBytesAsync(zip, Stop);
        using var other = new Updater(t.App, "0.1.0", "", () => { }, new Answer(bytes));
        await Assert.ThrowsAsync<InvalidDataException>(() => other.GetAsync(Release(bytes), new Progress<int>(), Stop));
        Assert.False(Directory.Exists(Path.Combine(place.Path, "update")));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_new_one_takes_the_place_of_the_old_one_once_that_has_ended(bool isThere) => OneThread.Run(async () =>
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "It is done by a shell");
        using var place = new Place();
        await using var t = new TestApp(folder: place.Path);
        var app = MakeApp(place, "my apps", "old");
        if (isThere)
        {
            Directory.Move(MakeApp(place, "made", "new"), Path.Combine(Directory.CreateDirectory(Path.Combine(place.Path, "update")).FullName, "AppleCat.app"));
        }
        else
        {
            Directory.CreateDirectory(Path.Combine(place.Path, "update"));
        }

        // What opens the app writes down what it is told.
        var (opener, told) = (Path.Combine(place.Path, "open.sh"), Path.Combine(place.Path, "told.txt"));
        await File.WriteAllTextAsync(opener, $"#!/bin/sh\nprintf '%s\\n' \"$@\" > '{told}.new'\nmv '{told}.new' '{told}'\n", Stop);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(opener, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        using var updater = new Updater(t.App, "0.1.0", app, () => { });
        using var running = Process.Start("/bin/sleep", "30");
        updater.Replace(["--data", "/a folder/it's"], running.Id, opener);
        await Task.Delay(500, Stop);
        Assert.False(File.Exists(told));
        Assert.Equal("old", Which(app));
        running.Kill();
        await running.WaitForExitAsync(Stop);
        for (var i = 0; i < 100 && !File.Exists(told); i++)
        {
            await Task.Delay(100, Stop);
        }

        Assert.Equal(["-n", app, "--args", "--data", "/a folder/it's"], await File.ReadAllLinesAsync(told, Stop));
        Assert.Equal(isThere ? "new" : "old", Which(app));
        Assert.Equal([app], Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(app)!));
        Assert.Equal(!isThere, Updater.Clean(place.Path)?.StartsWith("AppleCat couldn't be updated\n\n", StringComparison.Ordinal) ?? false);
        Assert.False(Directory.Exists(Path.Combine(place.Path, "update")));
        Assert.Null(Updater.Clean(place.Path));
    });

    private static ProgramRelease Release(byte[] what) =>
        new("0.2.0", false, "", new("https://github.com/x"), new("https://github.com/x/app.zip"), what.Length, Convert.ToHexString(SHA256.HashData(what)));

    private static string Which(string app) => File.ReadAllText(Path.Combine(app, "Contents", "Resources", "which.txt"));

    private static string MakeApp(Place place, string folder, string which)
    {
        var app = Path.Combine(place.Path, folder, "AppleCat.app");
        foreach (var part in new[] { "MacOS", "Resources" })
        {
            Directory.CreateDirectory(Path.Combine(app, "Contents", part));
        }

        File.WriteAllText(Path.Combine(app, "Contents", "Resources", "which.txt"), which);
        File.WriteAllText(Path.Combine(app, "Contents", "MacOS", "AppleCat"), "#!/bin/sh\nexit 0\n");
        File.WriteAllText(Path.Combine(app, "Contents", "Info.plist"), """
            <?xml version="1.0" encoding="UTF-8"?>
            <plist version="1.0"><dict><key>CFBundleExecutable</key><string>AppleCat</string><key>CFBundleIdentifier</key><string>org.example.test</string><key>CFBundleShortVersionString</key><string>0.2.0</string><key>CFBundleVersion</key><string>0.2.0</string></dict></plist>
            """);
        return app;
    }

    private static async Task RunAsync(string program, params string[] arguments)
    {
        using var running = Process.Start(program, arguments);
        await running.WaitForExitAsync(Stop);
        Assert.Equal(0, running.ExitCode);
    }

    private sealed class Place : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("applecat-tests-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    /// <summary>GitHub, without the web.</summary>
    private sealed class Answer(byte[] what) : HttpMessageHandler
    {
        public byte[] What { get; set; } = what;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(What) });
    }

    [Fact]
    public async Task A_program_ends_when_nobody_wants_it_any_more()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only a Mac has the tools for this");
        using var place = new Place();
        var mark = Path.Combine(place.Path, "mark");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Stop);
        var running = Updater.RunAsync("/bin/sh", ["-c", "touch \"$0\"; sleep 3; rm \"$0\"", mark], stop.Token);
        while (!File.Exists(mark))
        {
            await Task.Delay(20, Stop);
        }

        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        await Task.Delay(3500, Stop);
        Assert.True(File.Exists(mark));
    }
}
