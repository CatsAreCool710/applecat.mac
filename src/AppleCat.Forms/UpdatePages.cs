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

/// <summary>A version of AppleCat that can take the place of this one.</summary>
/// <param name="Sha256">What the download has to be.</param>
public sealed record ProgramRelease(string Version, bool IsDev, string Notes, Uri Page, Uri File, long Size, string Sha256);

/// <summary>Newer versions of AppleCat itself, where the system doesn't bring them.</summary>
public interface IProgramUpdates
{
    /// <summary>The version of this copy.</summary>
    string Version { get; }

    /// <summary>The newest one that the user wants, or null when this copy is as new, or nobody asked yet.</summary>
    ProgramRelease? Found { get; }

    /// <summary>What to say when nothing newer was found.</summary>
    string NoneNewer { get; }

    /// <summary>Why this copy can't be replaced, or null when it can.</summary>
    string? WhyNot { get; }

    /// <summary>Why a downloaded version has to wait, or null if it can be installed now.</summary>
    string? WhyNotInstall => null;

    /// <summary>Looks for newer versions. Gives what went wrong, or null.</summary>
    Task<string?> CheckAsync();

    /// <summary>Doesn't tell of a version again. Gives what to say about that.</summary>
    string Skip(ProgramRelease release);

    /// <summary>Gets a version and makes sure that it is the right one. Throws what <see cref="Download.IsTrouble"/> knows.</summary>
    Task GetAsync(ProgramRelease release, IProgress<int> progress, CancellationToken cancellation);

    /// <summary>Ends AppleCat, puts what was gotten in its place, and starts that.</summary>
    void Install();
}

/// <summary>Tells what is new in a version of AppleCat, and gets and installs it if the user wants that.</summary>
public static class UpdatePages
{
    /// <summary>Looks for a newer AppleCat because the user asked, and shows it or says that there is none.</summary>
    /// <param name="open">Opens the target of a link.</param>
    public static async Task CheckAsync(IDialogs dialogs, IProgramUpdates updates, Action<string> open, ChatApp? app = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(updates);
        dialogs.Say("Checking for updates");
        if (await updates.CheckAsync() is { } problem)
        {
            dialogs.Say(problem);
        }
        else if (updates.Found is { } found)
        {
            Show(dialogs, updates, found, open, app);
        }
        else
        {
            dialogs.Say(updates.NoneNewer);
        }
    }

    public static void Show(IDialogs dialogs, IProgramUpdates updates, ProgramRelease release, Action<string> open, ChatApp? app = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        dialogs.Open(own => Make(own, updates, release, open, app));
    }

    /// <summary>What is known of a version before it is installed, as Markdown.</summary>
    private static string About(IProgramUpdates updates, ProgramRelease release) =>
        $"You have {updates.Version}." + (release.IsDev ? " This is a development build, which may have bugs." : "")
        + (updates.WhyNot is { } reason ? $" {reason}." : "") + $"\n\n{(release.Notes.Length > 0 ? release.Notes : "Nobody has written what is new.")}";

    internal static async Task<string?> BeforeInstallingAsync(IDialogs dialogs, IProgramUpdates updates, ChatApp? app)
    {
        if (updates.WhyNotInstall is { } reason)
        {
            return reason;
        }

        return await ScriptEditor.MayCloseAllAsync(dialogs, static () => { }, app)
            ? updates.WhyNotInstall : "AppleCat isn't updated yet. The new version is ready";
    }

    private static Pages Make(IDialogs own, IProgramUpdates updates, ProgramRelease release, Action<string> open, ChatApp? app)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(updates);
        ArgumentNullException.ThrowIfNull(release);
        var stop = new CancellationTokenSource();
        var isBusy = false;
        NoteField? progress = null;
        Pages? pages = null;
        var title = $"AppleCat {release.Version} is available";
        pages = Pages.Reading(title, f =>
        {
            if (own.HasWebPages)
            {
                f.Add(new WebField(title, WebPages.HtmlOf(About(updates, release)), open));
            }
            else
            {
                f.Reading("_What's new", MorePages.TextOf(About(updates, release)), fills: true);
            }

            progress = f.Note("");
            progress.IsShown = false;
        });

        // Beside the one that closes it, and not at the end of what there is to read.
        pages.Extras.AddRange(
        [
            new ButtonAction("_Update and restart", UpdateAsync) { CanRun = () => !isBusy && updates.WhyNot is null },
            new ButtonAction("_Skip this version", () =>
            {
                own.Say(updates.Skip(release));
                pages.Close();
            }),
            new ButtonAction("Open web _page", () => open(release.Page.AbsoluteUri)),
        ]);
        pages.Closed += () =>
        {
            stop.Cancel();
            stop.Dispose();
        };
        return pages;

        async Task UpdateAsync()
        {
            var token = stop.Token;
            isBusy = true;
            progress!.IsShown = true;
            progress.Text = $"Downloading AppleCat {release.Version}";
            own.Say(progress.Text);
            pages!.RefreshExtras();
            var downloading = true;
            var report = new Progress<int>(p =>
            {
                // A last report can arrive after the answer, or even during a second try.
                if (downloading && !token.IsCancellationRequested)
                {
                    progress.Text = $"Downloading AppleCat {release.Version}, {p} percent";
                }
            });
            try
            {
                await updates.GetAsync(release, report, token);
                downloading = false;
                token.ThrowIfCancellationRequested();
                var reason = await BeforeInstallingAsync(own, updates, app);
                token.ThrowIfCancellationRequested();
                if (reason is not null)
                {
                    isBusy = false;
                    progress.Text = reason;
                    pages!.RefreshExtras();
                    own.Say(reason);
                    return;
                }

                pages!.Close();
                updates.Install();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The window was closed.
                own.Say("Update canceled");
            }
            catch (Exception e) when (Download.IsTrouble(e))
            {
                downloading = false;
                isBusy = false;
                progress.IsShown = false;
                pages!.RefreshExtras();
                await own.TellAsync($"AppleCat couldn't be updated: {Download.WordsOf(e)}.");
            }
        }
    }
}
