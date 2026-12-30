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


using System.Globalization;
using AppleCat.Core;

namespace AppleCat.Forms;

/// <summary>Messages that go out at a time.</summary>
public static class LaterPages
{
    private const string TimeHint = "Type a time to come, such as 10m, 18:30, tomorrow 9:00 or friday 18:00";

    /// <param name="kept">The time that it has already, which can stay also when it is over.</param>
    private static (TextField Text, TextField When) Fields(ChatApp app, string text, string kept) =>
    (
        new("_Message", text) { WhyNot = Parts.Needed },
        new("_When, such as 10m, 18:30, tomorrow 9:00 or friday 18:00", kept)
        {
            WhyNot = t => (kept.Length == 0 || t != kept) && LaterMessages.ReadTime(t, app.Clock.GetUtcNow()) is null ? TimeHint : null,
        }
    );

    /// <summary>Asks for a message and when it goes out. Returns whether it is kept.</summary>
    public static Task<bool> AddAsync(IDialogs dialogs, ChatApp app, Conversation where, string text) =>
        AddAsync(dialogs, app, where, text, "");

    private static async Task<bool> AddAsync(IDialogs dialogs, ChatApp app, Conversation where, string text, string typed)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(where);
        while (true)
        {
            var (said, when) = Fields(app, text, "");
            when.Value = typed;
            if (!await dialogs.AskFieldsAsync($"Send later to {where.Title}", null, said, when))
            {
                return false;
            }

            // The time may have passed while the window was open.
            (text, typed) = (said.Trimmed, when.Trimmed);
            var now = app.Clock.GetUtcNow();
            var at = LaterMessages.ReadTime(typed, now);
            if ((at is { } its ? app.Later.Add(where, text, its) : TimeHint) is not { } problem)
            {
                dialogs.Say($"Goes to {where.Title} {Wording.Coming(at!.Value, now)}");
                return true;
            }

            await dialogs.TellAsync(problem);
        }
    }

    /// <summary>Those that wait.</summary>
    public static void Open(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        dialogs.Open(own => Make(own, app));
    }

    private static Pages Make(IDialogs dialogs, ChatApp app)
    {
        var list = new ListField("_Messages") { Empty = "No messages waiting" };
        Action look = () => { };
        var pages = Pages.Reading("Scheduled messages", f => look = Fill(f, list, dialogs, app));
        pages.StartField = list;

        // They go out by themselves.
        void Look() => look();
        app.Later.Changed += Look;
        pages.Closed += () => app.Later.Changed -= Look;
        return pages;
    }

    /// <summary>Gives what looks at the messages again.</summary>
    private static Action Fill(Form f, ListField list, IDialogs dialogs, ChatApp app)
    {
        f.Note("They go out at their time if AppleCat is running and connected then. One that couldn't stays here until you send, change or remove it.");
        f.Add(list);
        ButtonsField? buttons = null;
        List<LaterMessage> shown = [];
        LaterMessage? Its() => shown.ElementAtOrDefault(list.Selected);
        void Look()
        {
            // The one that the user is at stays selected wherever it goes. When it is gone, the next one is.
            var (its, at) = (Its(), list.Selected);
            shown = [.. app.Later.All];
            list.Fill(shown.Select(app.Later.Describe), its is not null && shown.IndexOf(its) is >= 0 and var now ? now : Math.Max(0, at), focuses: false);
            buttons?.Refresh();
        }

        void Back() => list.Fill(list.Rows, list.Selected, focuses: true);
        async Task EditAsync()
        {
            if (Its() is not { } message)
            {
                return;
            }

            var time = message.At.ToLocalTime().ToString("yyyy-MM-dd H:mm", CultureInfo.InvariantCulture);
            var (words, typed) = (message.Text, time);
            while (true)
            {
                var (text, when) = Fields(app, words, time);
                when.Value = typed;
                if (!await dialogs.AskFieldsAsync("Edit message", null, text, when))
                {
                    break;
                }

                (words, typed) = (text.Value, when.Value);
                if (!app.Later.All.Contains(message))
                {
                    // It can have gone out meanwhile. The user may still want the new text.
                    var where = app.Networks.FirstOrDefault(n => n.Config.Id == message.Network)?.Find(message.Name);
                    if (where is null)
                    {
                        await dialogs.TellAsync($"The message was sent or removed and the buffer was closed. You wrote:\n\n{words}");
                    }
                    else if (await dialogs.AgreesAsync($"The message was sent or removed. Schedule a new one to {where.Title}?\n\n{words}", yes: "Schedule"))
                    {
                        await AddAsync(dialogs, app, where, words, typed);
                    }

                    break;
                }

                var at = when.Trimmed == time ? message.At : LaterMessages.ReadTime(when.Trimmed, app.Clock.GetUtcNow());
                if ((at is null ? TimeHint : app.Later.Edit(message, text.Trimmed)) is { } problem)
                {
                    await dialogs.TellAsync(problem);
                    continue;
                }

                if (when.Trimmed != time && at is { } next)
                {
                    app.Later.Move(message, next);
                }

                break;
            }

            Back();
        }

        async Task SendAsync()
        {
            if (Its() is { } message)
            {
                dialogs.Say(await app.Later.SendAsync(message) ?? "Sent");
                Back();
            }
        }

        async Task RemoveAsync()
        {
            if (Its() is not { } message)
            {
                return;
            }

            var choice = (message.Network, message.Name, message.At, message.Text);
            if (!await dialogs.AgreesAsync($"Remove this scheduled message?\n\n{app.Later.Describe(message)}", isRisky: true, yes: "Remove"))
            {
                return;
            }

            if (choice != (message.Network, message.Name, message.At, message.Text))
            {
                dialogs.Say("The message changed and wasn't removed");
            }
            else
            {
                dialogs.Say(app.Later.Remove(message) ? "Removed" : "The message was sent or removed already");
            }

            Back();
        }

        list.Removed = () => _ = RemoveAsync();
        buttons = f.Buttons(
            new ButtonAction("_Edit…", EditAsync) { CanRun = () => shown.Count > 0 },
            new ButtonAction("_Send now", SendAsync) { CanRun = () => shown.Count > 0 },
            new ButtonAction("_Remove", RemoveAsync) { CanRun = () => shown.Count > 0 });
        Look();
        return Look;
    }
}
