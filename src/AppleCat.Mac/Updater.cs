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
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>
/// Finds newer versions of AppleCat on GitHub, and puts one in the place of this copy. The user
/// chooses between stable releases only and development builds too.
/// </summary>
/// <param name="app">What it is about, with the user's choice.</param>
/// <param name="version">The version of this copy.</param>
/// <param name="bundle">Where this copy is: a folder that ends in .app.</param>
/// <param name="restart">Ends AppleCat, and calls <see cref="Replace"/> once everything is saved.</param>
/// <param name="handler">What reaches GitHub, in place of the usual way.</param>
internal sealed partial class Updater(ChatApp app, string version, string bundle, Action restart, HttpMessageHandler? handler = null) : IProgramUpdates, IDisposable
{
    private const string Repository = "CatsAreCool710/applecat.mac";
    private const string AppName = "AppleCat.app";
    private const string FileName = "AppleCat.zip";
    private const string NoteName = "problem.txt";

    /// <summary>
    /// Waits for AppleCat to end, and puts the new one in its place. The new one is brought beside it first,
    /// which can take long when that is another disk. After that there are only two names to change, and
    /// when the second one can't be, the first is changed back. Whichever is there then starts.
    /// </summary>
    internal const string Swap =
        """
        pid=$1 new=$2 app=$3 note=$4
        shift 4
        tries=0
        while kill -0 "$pid" 2>/dev/null; do
            tries=$((tries + 1))
            [ "$tries" -lt 600 ] || { echo "AppleCat took too long to close" > "$note"; exit 1; }
            sleep 0.1
        done
        folder=$(dirname "$app")
        near=$folder/.AppleCat-new-$pid.app old=$folder/.AppleCat-old-$pid.app
        swap() {
            mv "$new" "$near" || return 1
            mv "$app" "$old" || return 1
            mv "$near" "$app" && return 0
            mv "$old" "$app"
            return 1
        }
        if said=$(swap 2>&1); then
            rm -rf "$old"
        else
            rm -rf "$near"
            printf '%s\n' "$said" > "$note"
        fi
        if [ $# -gt 0 ]; then
            "${APPLECAT_OPEN:-/usr/bin/open}" -n "$app" --args "$@"
        else
            "${APPLECAT_OPEN:-/usr/bin/open}" -n "$app"
        fi
        """;

    /// <summary>The system ends what a program started together with it, except in a group of its own.</summary>
    private const string Apart = "set -m; /bin/sh -c \"$0\" sh \"$@\" </dev/null >/dev/null 2>&1 &";

    private static readonly Uri _list = new($"https://api.github.com/repos/{Repository}/releases?per_page=30");

    private readonly HttpClient _web = Download.Client(handler ?? app.Web);

    /// <summary>Where it keeps a new version until the next start: a folder of its own with the user's data, as other copies have theirs.</summary>
    private readonly string _place = Place(app.DataFolder);
    private string _told = "";
    private string _why = "";
    private bool _isChecking;
    private bool _isOver;
    private DateTimeOffset _retryAt;

    /// <summary>A newer version was found without the user asking, who wants its window to open then.</summary>
    public event Action<ProgramRelease>? Arrived;

    public string Version => version;

    public ProgramRelease? Found { get; private set; }

    public string NoneNewer => app.Preferences.TakesDevBuilds ? $"AppleCat {version} is the newest version" : $"There is no stable release newer than AppleCat {version}";

    public string? WhyNot => ReasonAgainst(bundle);

    private static string Place(string dataFolder) => Path.Combine(dataFolder, "update");

    [GeneratedRegex("/bin/(Debug|Release)/")]
    private static partial Regex BuildFolder();

    /// <summary>Why a copy at this place can't be replaced, or null.</summary>
    internal static string? ReasonAgainst(string bundle) =>
        bundle.Contains("/AppTranslocation/", StringComparison.Ordinal) ? "To update itself, AppleCat has to be in the Applications folder. Move it there in the Finder and open it again"
        : !bundle.EndsWith(".app", StringComparison.Ordinal) || BuildFolder().IsMatch(bundle) ? "This copy was built from its source, so it can't update itself"
        : MayChange(Path.GetDirectoryName(bundle)!) ? null : "Your account may not change the folder that AppleCat is in, so it can't update itself";

    private static bool MayChange(string folder)
    {
        try
        {
            using var file = new FileStream(Path.Combine(folder, $".applecat-{Guid.NewGuid():N}"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public string Skip(ProgramRelease release)
    {
        app.Settings.SkippedVersion = release.Version;
        app.SaveSoon();
        return $"You won't be told of {release.Version} again. Check for updates still has it";
    }

    public async Task<string?> CheckAsync()
    {
        try
        {
            var all = await _web.GetFromJsonAsync(_list, GitHubJson.Default.ListGitHubRelease) ?? [];
            Found = Newest(all, version, app.Preferences.TakesDevBuilds);
            app.Settings.ProgramCheckedAt = app.Clock.GetUtcNow();
            app.Settings.ProgramTrouble.Worked();
            app.SaveSoon();
            return null;
        }
        catch (Exception e) when (Download.IsTrouble(e))
        {
            _why = Download.WordsOf(e);
            return "Updates can't be looked for: " + _why;
        }
    }

    internal static ProgramRelease? Newest(IReadOnlyList<GitHubRelease> all, string version, bool takesDev)
    {
        ProgramRelease? newest = null;
        foreach (var release in all.Where(r => !r.IsDraft && (takesDev || !(r.IsPrerelease || IsDev(r.Tag)))))
        {
            // The digest is how GitHub says what the file should be. Without it, it isn't taken.
            var its = release.Tag.TrimStart('v');
            if (ProgramVersion.IsNewer(its, newest?.Version ?? version)
                && release.Assets.FirstOrDefault(a => a.Name.EndsWith("-macos.zip", StringComparison.Ordinal)) is { Digest: { } digest, Size: > 0 } file
                && digest.StartsWith("sha256:", StringComparison.Ordinal)
                && IsOnGitHub(release.Page) && IsOnGitHub(file.Address))
            {
                newest = new(its, release.IsPrerelease || IsDev(its), release.Notes ?? "", release.Page, file.Address, file.Size, digest["sha256:".Length..]);
            }
        }

        // Stable versions between this copy and the newest are new to the user too. A development build
        // tells of those before it by itself.
        return newest is null ? null : newest with
        {
            Notes = Changelog.Join(all.Select(r => (Release: r, Version: r.Tag.TrimStart('v')))
                .Where(r => r.Version == newest.Version || (r.Release is { IsDraft: false, IsPrerelease: false } && ProgramVersion.IsNewer(newest.Version, r.Version)))
                .SelectMany(r => Changelog.OfRelease(r.Version, r.Release.Notes ?? ""))
                .Where(s => ProgramVersion.IsNewer(s.Version, version)).DistinctBy(s => s.Version)
                .OrderByDescending(s => s, Comparer<ChangelogSection>.Create((a, b) => ProgramVersion.IsNewer(a.Version, b.Version) ? 1 : ProgramVersion.IsNewer(b.Version, a.Version) ? -1 : 0))),
        };
    }

    /// <summary>A version with something after its three numbers isn't a stable one, whatever its page says.</summary>
    private static bool IsDev(string version) => version.Contains('-', StringComparison.Ordinal);

    private static bool IsOnGitHub(Uri address) => address is { IsAbsoluteUri: true, IsDefaultPort: true, UserInfo: "" } && address.Scheme == Uri.UriSchemeHttps && address.Host == "github.com";

    /// <summary>
    /// Why an app isn't the version that it should be, or null when it says that it is. One of an older version,
    /// put there by mistake or on purpose, would take fixes away.
    /// </summary>
    /// <param name="number">The three numbers in its Info.plist.</param>
    /// <param name="build">The build there: the number of a development build, or the three numbers again.</param>
    internal static string? WhyNotVersion(string number, string build, string version)
    {
        var its = build == number ? number : $"{number}-dev.{build}";
        return number.Length == 0 || build.Length == 0 ? "the download doesn't say which version it is"
            : its != version ? $"the download is version {its} and not {version}" : null;
    }

    private readonly UpdateDownload _download = new();

    public Task GetAsync(ProgramRelease release, IProgress<int> progress, CancellationToken cancellation) =>
        _download.GetAsync(release.Version, (report, stop) => GetVersionAsync(release, report, stop), progress, cancellation);

    private async Task GetVersionAsync(ProgramRelease release, IProgress<int> progress, CancellationToken cancellation)
    {
        Discard(_place);
        var path = Path.Combine(Directory.CreateDirectory(_place).FullName, FileName);
        try
        {
            await using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await Download.ToAsync(_web, release.File, file, release.Size, release.Sha256, progress, cancellation);
            }

            // The Mac's own tools keep what belongs to the signature, which has to fit what is in the app.
            await RunAsync("/usr/bin/ditto", ["-x", "-k", path, _place], cancellation);
            File.Delete(path);
            var app = Path.Combine(_place, AppName);
            await RunAsync("/usr/bin/codesign", ["--verify", "--deep", "--strict", app], cancellation);
            Task<string> ReadAsync(string name) => RunAsync("/usr/bin/plutil", ["-extract", name, "raw", "-o", "-", Path.Combine(app, "Contents", "Info.plist")], cancellation);
            if (WhyNotVersion(await ReadAsync("CFBundleShortVersionString"), await ReadAsync("CFBundleVersion"), release.Version) is { } problem)
            {
                throw new InvalidDataException(problem);
            }
        }
        catch
        {
            Discard(_place);
            throw;
        }
    }

    /// <summary>Runs one of the system's programs, which doesn't outlive the wish for what it does. Gives what it writes.</summary>
    internal static async Task<string> RunAsync(string program, string[] arguments, CancellationToken stop)
    {
        var start = new ProcessStartInfo(program, arguments) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using var running = Process.Start(start) ?? throw new IOException($"{program} didn't start");
        string text, said;
        try
        {
            var writing = running.StandardOutput.ReadToEndAsync(stop);
            said = await running.StandardError.ReadToEndAsync(stop);
            text = await writing;
            await running.WaitForExitAsync(stop);
        }
        catch (OperationCanceledException)
        {
            // It would go on writing into a folder that is about to be deleted, or used for the next try.
            running.Kill(entireProcessTree: true);
            await running.WaitForExitAsync(CancellationToken.None);
            throw;
        }

        if (running.ExitCode != 0)
        {
            throw new InvalidDataException($"The download can't be used ({said.Trim()})");
        }

        return text.Trim();
    }

    public Func<bool>? AnotherCopy { get; init; }

    public string? WhyNotInstall => AnotherCopy?.Invoke() == true
        ? "Another AppleCat is open from the same app. Close it, and then update" : null;

    internal static bool InUse(string bundle, int process, IEnumerable<(string? Path, int Process)> running)
    {
        var here = DataFolder.Real(bundle);
        return running.Any(other => other.Process != process && other.Path is { Length: > 0 } path && DataFolder.Real(path) == here);
    }

    public void Install() => restart();

    /// <summary>Has the new version take the place of this one as soon as this process has ended, and start.</summary>
    /// <param name="arguments">What it is started with.</param>
    /// <param name="process">What to wait for. Usually this process.</param>
    /// <param name="opens">What opens it, in place of the system's own way.</param>
    public void Replace(IReadOnlyList<string> arguments, int? process = null, string? opens = null)
    {
        var start = new ProcessStartInfo("/bin/sh",
            ["-c", Apart, Swap, (process ?? Environment.ProcessId).ToString(System.Globalization.CultureInfo.InvariantCulture), Path.Combine(_place, AppName), bundle, Path.Combine(_place, NoteName), .. arguments])
        { UseShellExecute = false };
        if (opens is not null)
        {
            start.Environment["APPLECAT_OPEN"] = opens;
        }

        using var _ = Process.Start(start);
    }

    /// <summary>After a start: deletes what the last update left. Gives what to tell the user when it didn't work.</summary>
    public static string? Clean(string dataFolder)
    {
        var (place, note) = (Place(dataFolder), Path.Combine(Place(dataFolder), NoteName));
        string? problem = null;
        try
        {
            problem = File.Exists(note) ? File.ReadAllText(note).Trim() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
        }

        Discard(place);
        return problem is null ? null
            : "AppleCat couldn't be updated\n\nThe version you had is still here. If macOS said that AppleCat was prevented from changing apps, you can allow it in System Settings, Privacy & Security, App Management, or download the new version from its web page. "
                + problem;
    }

    private static void Discard(string place)
    {
        try
        {
            if (Directory.Exists(place))
            {
                Directory.Delete(place, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The next start tries again.
            ErrorLog.Write(e);
        }
    }

    /// <summary>Asks as often as the user wants, and tells once of each version.</summary>
    public async void Tick()
    {
        if (_isChecking || !app.IsTimeToCheck(app.Settings.ProgramCheckedAt, app.Preferences.UpdateCheck) || app.Clock.GetUtcNow() < _retryAt)
        {
            return;
        }

        _isChecking = true;
        try
        {
            var cannot = WhyNot is not null;
            if (cannot || await CheckAsync() is not null)
            {
                // Nobody asked, so once isn't worth a word. An hour from now is soon enough.
                _retryAt = app.Clock.GetUtcNow() + TimeSpan.FromHours(1);
                if (!cannot && !_isOver)
                {
                    app.UpdateCheckFailed(app.Settings.ProgramTrouble, "AppleCat", _why, "/update");
                }
            }
            else if (Found is { } found && found.Version != _told && found.Version != app.Settings.SkippedVersion)
            {
                _told = found.Version;
                app.Inform($"AppleCat {found.Version} is available. To update, choose Check for updates in the Help menu, or type /update");
                if (app.Preferences.OpensUpdates)
                {
                    Arrived?.Invoke(found);
                }
            }
        }
#pragma warning disable CA1031 // Nothing waits for this, so nobody else could catch it.
        catch (Exception e)
#pragma warning restore CA1031
        {
            ErrorLog.Write(e);
        }
        finally
        {
            _isChecking = false;
        }
    }

    public void Dispose()
    {
        _isOver = true;
        _web.Dispose();
    }

    /// <summary>Reads what GitHub says with code that is made in advance, as nothing may be left out of an app for the Mac unseen.</summary>
    [JsonSerializable(typeof(List<GitHubRelease>))]
    private sealed partial class GitHubJson : JsonSerializerContext;

    /// <summary>What GitHub says about a release, as far as it matters here.</summary>
    internal sealed record GitHubRelease(
        [property: JsonPropertyName("tag_name")] string Tag,
        [property: JsonPropertyName("prerelease")] bool IsPrerelease,
        [property: JsonPropertyName("draft")] bool IsDraft,
        [property: JsonPropertyName("html_url")] Uri Page,
        [property: JsonPropertyName("body")] string? Notes,
        [property: JsonPropertyName("assets")] IReadOnlyList<GitHubFile> Assets);

    internal sealed record GitHubFile(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("browser_download_url")] Uri Address,
        [property: JsonPropertyName("size")] long Size,
        [property: JsonPropertyName("digest")] string? Digest);
}
