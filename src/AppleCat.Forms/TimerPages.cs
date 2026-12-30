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

/// <summary>Commands that run after a time.</summary>
public static class TimerPages
{
    private static readonly (string Name, int Seconds)[] Units = [("seconds", 1), ("minutes", 60), ("hours", 3600)];

    public static void Open(IDialogs dialogs, ChatApp app, Conversation where)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        dialogs.Open(own => Make(own, app, where));
    }

    private static Pages Make(IDialogs dialogs, ChatApp app, Conversation where)
    {
        var list = new ListField("_Timers") { Empty = "No timers running" };
        Action look = () => { };
        var pages = Pages.Reading("Timers", f => look = Fill(f, list, dialogs, app, where));
        pages.StartField = list;

        // Those that have ended go away.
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

    /// <summary>Gives what looks at the timers again.</summary>
    private static Action Fill(Form f, ListField list, IDialogs dialogs, ChatApp app, Conversation where)
    {
        f.Note("A timer runs a command after a time, once or again and again. They end when AppleCat is closed.");
        f.Add(list);
        ButtonsField? buttons = null;
        List<CommandTimer> shown = [];
        static string Row(CommandTimer timer) => $"{timer.Spoken}, in {timer.Where.Title}";
        void Show(int selected, bool focuses)
        {
            shown = [.. app.Timers];
            list.Fill(shown.Select(Row), selected, focuses);
            buttons?.Refresh();
        }

        void Look()
        {
            var its = shown.ElementAtOrDefault(list.Selected);
            if (!app.Timers.Select(Row).SequenceEqual(list.Rows))
            {
                Show(its is not null && app.Timers.IndexOf(its) is >= 0 and var at ? at : Math.Max(0, list.Selected), focuses: false);
            }
        }

        async Task StopAsync()
        {
            if (shown.ElementAtOrDefault(list.Selected) is { } timer
                && await dialogs.AgreesAsync($"Stop timer {timer.Name}?", isRisky: true, yes: "Stop"))
            {
                var isStopped = app.Timers.Remove(timer);
                Show(list.Selected, focuses: true);
                dialogs.Say($"{timer.Name} {(isStopped ? "is stopped" : "has ended already")}");
            }
        }

        list.Removed = () => _ = StopAsync();
        buttons = f.Buttons(
            new ButtonAction("_Add…", async () =>
            {
                if (await AddAsync(dialogs, app, where))
                {
                    Show(app.Timers.Count - 1, focuses: true);
                }
            }),
            new ButtonAction("_Stop", StopAsync) { CanRun = () => shown.Count > 0 });
        Show(0, focuses: false);
        return Look;
    }

    private static async Task<bool> AddAsync(IDialogs dialogs, ChatApp app, Conversation where)
    {
        static Func<string, string?> Whole(int least) =>
            text => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= least && n <= 100_000 ? null : $"Type a number from {least} to 100000";
        static int Number(TextField field) => int.Parse(field.Trimmed, CultureInfo.InvariantCulture);
        var number = Enumerable.Range(1, app.Timers.Count + 1).First(n => app.Timers.TrueForAll(t => t.Name != $"timer{n}"));
        TextField text = new("_Command or message", "/speak Tea is ready") { WhyNot = Parts.Needed };
        TextField after = new("_After", "5") { WhyNot = Whole(1) };
        ChoiceField unit = new("_Unit", [.. Units.Select(u => u.Name)], 1);
        TextField times = new("How _often, or 0 until stopped", "1") { WhyNot = Whole(0) };
        TextField name = new("_Name", $"timer{number}")
        {
            // One with the same name would end the other without a word.
            WhyNot = n => Parts.Word(n) ?? (app.Timers.Exists(t => t.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) ? $"There is a timer {n} already. Type another name, or stop that one first" : null),
        };
        if (!await dialogs.AskFieldsAsync("Add timer", null, text, after, unit, times, name))
        {
            return false;
        }

        app.StartTimer(name.Trimmed, text.Trimmed, TimeSpan.FromSeconds(Number(after) * (double)Units[unit.Value].Seconds), Number(times), where);
        return true;
    }
}
