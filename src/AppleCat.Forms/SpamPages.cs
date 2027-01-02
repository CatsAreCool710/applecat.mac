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

/// <summary>What spam protection caught, on every network, and a way to say that it wasn't spam.</summary>
public static class SpamPages
{
    public static void Open(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        dialogs.Open(own => Make(own, app));
    }

    private static Pages Make(IDialogs dialogs, ChatApp app)
    {
        var list = new ListField("_Messages") { Empty = CaughtSpam.Empty(app) };
        Action look = () => { };
        var pages = Pages.Reading("Caught spam", f => look = Fill(f, list, dialogs, app));
        pages.StartField = list;

        // Nothing tells when there is more.
        var second = new Pause(TimeSpan.FromSeconds(1));
        void Look()
        {
            look();
            second.Start(Look);
        }

        second.Start(Look);
        pages.Closed += second.Stop;
        return pages;
    }

    /// <summary>Gives what looks at the messages again.</summary>
    private static Action Fill(Form f, ListField list, IDialogs dialogs, ChatApp app)
    {
        f.Note(CaughtSpam.About);
        f.Add(list);
        ButtonsField? buttons = null;
        IReadOnlyList<CaughtMessage> shown = [];

        void Show(int selected, bool focuses)
        {
            shown = CaughtSpam.Of(app);
            list.Fill(shown.Select(m => m.Describe(app)), selected, focuses);
            buttons?.Refresh();
        }

        void Look()
        {
            var all = CaughtSpam.Of(app);
            if (!all.SequenceEqual(shown))
            {
                // More come above it. The one that the user is at stays selected.
                var at = list.Selected >= 0 ? shown[list.Selected] : null;
                var now = at is null ? -1 : all.ToList().IndexOf(at);
                Show(now >= 0 ? now : Math.Max(0, list.Selected), focuses: false);
            }
        }

        void Allow()
        {
            if (shown.ElementAtOrDefault(list.Selected) is { } caught)
            {
                var said = CaughtSpam.Allow(caught);
                Show(list.Selected, focuses: true);
                dialogs.Say(said);
            }
        }

        void Read()
        {
            if (shown.ElementAtOrDefault(list.Selected) is { Message: { } message })
            {
                dialogs.ShowText($"Message from {message.Nick}", message.Text);
            }
        }

        list.Chosen = () =>
        {
            Read();
            return Task.CompletedTask;
        };
        bool IsAny() => shown.Count > 0;
        buttons = f.Buttons(
            new ButtonAction("_It wasn't spam", Allow) { CanRun = IsAny },
            new ButtonAction("_View message", Read) { CanRun = IsAny },
            new ButtonAction("C_lear the list", () =>
            {
                CaughtSpam.Clear(app);
                Show(-1, focuses: true);
                dialogs.Say("The list is empty");
            })
            { CanRun = IsAny });
        Show(0, focuses: false);
        return Look;
    }
}
