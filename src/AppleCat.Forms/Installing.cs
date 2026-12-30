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
using AppleCat.Core.Extensions;

namespace AppleCat.Forms;

/// <summary>What the windows with scripts and plugins have in common when they install something.</summary>
internal static class Installing
{
    /// <summary>
    /// Asks before one from the site takes the place of something that the user made or changed. False when they
    /// want to keep theirs, and null when there is nothing to ask.
    /// </summary>
    public static async Task<bool?> MayReplaceAsync(IDialogs dialogs, ChatApp app, CatalogItem item) =>
        app.Catalog.WhyAsk(item) is not { } why ? null : await dialogs.AgreesAsync($"Replace your {item.Info.Name} with the one from AppleCat's site?\n\n{why}.", isRisky: true, "_Replace");

    /// <summary>Which ones "Update all" leaves alone, or nothing when there are none.</summary>
    public static string Stay(ChatApp app)
    {
        var own = app.Catalog.UpdatesToAsk;
        return own.Count == 0 ? "" : $"{Wording.Names([.. own.Select(i => i.Info.Name)])} {(own.Count == 1 ? "was" : "were")} made or changed here, so Update all leaves {(own.Count == 1 ? "it" : "them")} alone";
    }

    /// <summary>Installs updates one after the other, until all are there or it is stopped. Gives how many came, and what went wrong.</summary>
    public static async Task<(int Count, List<string> Problems)> UpdateAsync(ChatApp app, IReadOnlyList<CatalogItem> items, bool replaces, CancellationToken stop)
    {
        var (count, problems) = (0, new List<string>());
        foreach (var item in items)
        {
            var problem = await app.Catalog.InstallAsync(item, loads: false, replaces, stop);
            if (problem is null)
            {
                count++;
            }
            else if (!stop.IsCancellationRequested)
            {
                problems.Add(problem);
            }

            if (stop.IsCancellationRequested)
            {
                break;
            }
        }

        return (count, problems);
    }

    /// <summary>What to say after that.</summary>
    /// <param name="isAll">It was for all of them, so the ones that were left out are told as well.</param>
    public static string Updated(ChatApp app, IReadOnlyList<CatalogItem> items, int count, bool isAll, bool wasStopped)
    {
        var said = wasStopped && count < items.Count ? $"Canceled. {(count == 0 ? "Nothing was installed" : $"{count} of {items.Count} updates installed")}"
            : items.Count == 1 && count == 1 ? $"{items[0].Info.Name} updated to {items[0].Info.Version}"
            : Wording.Count(count, "update installed", "updates installed");
        return isAll && Stay(app) is { Length: > 0 } stay ? $"{said}. {stay}" : said;
    }

    /// <summary>Shows what is being done, with a button that stops it, until it is done.</summary>
    /// <param name="work">Gives what went wrong, or null.</param>
    /// <returns>What went wrong, and whether that is only because the user stopped it.</returns>
    public static async Task<(string? Problem, bool WasStopped)> ShowWhileAsync(IDialogs dialogs, string title, string text, Func<CancellationToken, Task<string?>> work)
    {
        using var stop = new CancellationTokenSource();
        var done = work(stop.Token);
        if (done.IsCompleted)
        {
            return (await done, false);
        }

        var form = new Form();
        form.Note(Field.Escape(text));
        var pages = new Pages(title) { IsReading = true, Leave = "Cancel" };
        pages.Add("", form);
        var isDone = false;
        pages.Closed += () =>
        {
            if (!isDone)
            {
                stop.Cancel();
            }
        };
        var shown = dialogs.ShowAsync(_ => pages);
        string? problem;
        try
        {
            problem = await done;
        }
        finally
        {
            isDone = true;
            pages.Close();
            await shown;
        }

        return (problem, problem is not null && stop.IsCancellationRequested);
    }
}
