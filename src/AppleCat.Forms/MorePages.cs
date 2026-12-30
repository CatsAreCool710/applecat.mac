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
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Irc.Net;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;
using AppleCat.Irc.Text;

namespace AppleCat.Forms;

/// <summary>The windows besides settings and networks.</summary>
public static partial class MorePages
{
    /// <summary>What an address bar would show, and what the title of the window is.</summary>
    public static string TitleOf(Conversation? shown) => shown is null ? "AppleCat" : shown.IsTalk ? $"{shown.Name}, {shown.Network.Title}{(shown.IsPart ? " in " + shown.Buffer.Name : "")} - AppleCat" : $"{shown.Title}{(shown.Kind == ConversationKind.Server ? " status" : "")} - AppleCat";

    public static string StatusOf(ChatApp app, Conversation? shown)
    {
        ArgumentNullException.ThrowIfNull(app);
        return (shown is null ? "Not connected" : Wording.StateOf(shown.Network)) + (app.Quiet.IsOn ? ". " + app.Quiet.Text : "") + string.Concat(app.Extensions.StatusTexts.Select(t => ". " + t));
    }

    /// <summary>What to say of one that is opened. In a buffer with several, that is also which of them the user types to.</summary>
    public static string SpokenOf(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return conversation.IsPart ? $"{conversation.Buffer.Spoken}. To {conversation.TalkName}" : conversation.Spoken;
    }

    /// <summary>What a conversation is called in the list of them, without its number of unread messages.</summary>
    public static string NameOf(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        var c = conversation;
        return c.ListedName + (c.Kind == ConversationKind.Server ? c.Network.IsConnected ? "" : $" ({Wording.State(c.Network.State).ToLowerInvariant()})"
            : c.IsStatus ? c.Parts.Where(p => !p.Network.IsConnected).Select(p => p.Network.Title).ToList() is { Count: > 0 } away ? $" (not connected to {Wording.Names(away)})" : ""
            : (c.Kind == ConversationKind.Channel && !c.IsIn ? " (not joined)" : c.IsOnline == false ? " (offline)" : c.Away is not null ? " (away)" : "")
                + (c.Encryption is { Length: > 0 } encryption ? $" ({encryption})" : ""));
    }

    public static string UnreadOf(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return conversation.Unread == 0 ? "" : conversation.Mentions > 0 ? $"{conversation.Unread} @" : $"{conversation.Unread}";
    }

    /// <summary>How many messages wait: those that are for the user, and all in private chats.</summary>
    public static int WaitingIn(IEnumerable<Conversation> conversations) => conversations.Where(c => c.Parts.Count == 0 && !c.IsMuted).Sum(c => c.IsPrivate ? c.Unread : c.Mentions);

    /// <summary>The icons of someone's roles for the nick list, and the color of each. None when the user wants signs, words or nothing.</summary>
    public static IReadOnlyList<(string Icon, string Color)> RoleIconsOf(Person person, Preferences preferences)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(preferences);
        return preferences.NickListRoles != RoleStyle.Icons ? []
            : [.. RoleMark.Of(person.Status, person.Member.User.IsServerOperator, person.Member.User.IsBot).Select(r => (Icons.Of(r.Role), r.Color))];
    }

    /// <summary>What the nick list shows for someone.</summary>
    public static string TextOf(Person person, Preferences preferences) => PartsOf(person, preferences) is var (before, nick, after) ? before + nick + after : "";

    /// <summary>The same in parts, for a nick with a color of its own. The shape goes with the nick.</summary>
    public static (string Before, string Nick, string After) PartsOf(Person person, Preferences preferences)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(preferences);
        var user = person.Member.User;
        var roles = RoleMark.Of(person.Status, user.IsServerOperator, user.IsBot);
        var hasSigns = preferences.NickListRoles == RoleStyle.Signs;
        var words = preferences.NickListRoles == RoleStyle.Words ? roles.Select(r => r.Name) : hasSigns ? roles.Where(r => r.Sign.Length == 0).Select(r => r.Name) : [];
        var more = string.Join(", ", user.IsAway ? words.Append(person.Away) : words);
        return (hasSigns ? string.Concat(roles.Select(r => r.Sign)) : "", (preferences.ShowsNickShapes ? ReadableColors.ShapeOf(person.Nick) + " " : "") + person.Nick, more.Length > 0 ? $" ({more})" : "");
    }

    /// <summary>What helps to find out what goes wrong, to send to whoever looks into it.</summary>
    public static void ShowDebugReport(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        var report = DebugReport.Of(app);
        dialogs.Open(own => Pages.Reading("Debug report", f =>
        {
            f.Reading("_Report", report, fills: true);
            f.Buttons(new ButtonAction("Co_py", () => own.Copy(report, "Copied")));
        }));
    }

    /// <summary>
    /// Says so when this is another version than the last time, and gives what changed since then. Null when
    /// it is the same, or nothing is known about it.
    /// </summary>
    public static string? NewsAfterUpdate(ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var (before, now) = (app.Settings.LastVersion, ProgramVersion.Of(typeof(MorePages).Assembly));
        if (before == now)
        {
            return null;
        }

        app.Settings.LastVersion = now;
        app.SaveSoon();
        if (before.Length == 0)
        {
            return null;
        }

        app.Inform($"This is AppleCat {now}. You had {before} before");
        return app.Preferences.ShowsWhatIsNew && Changelog.Since(Changelog.Read(WhatIsNew(app)), before) is { Length: > 0 } news ? news : null;
    }

    /// <summary>The same as <see cref="WhatIsNew"/> to show in a window, where the title already says what it is.</summary>
    public static string AllNews(ChatApp app) =>
        Changelog.Join(Changelog.Read(WhatIsNew(app)));

    /// <summary>What changed in this program in each version, newest first, as Markdown.</summary>
    public static string WhatIsNew(ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        using var stream = typeof(MorePages).Assembly.GetManifestResourceStream("CHANGELOG.md")!;
        using var reader = new StreamReader(stream);
        return ChangesFor(app.Kind, reader.ReadToEnd());
    }

    /// <summary>
    /// The changelog without what is only about the other program, and without the headings that nothing is
    /// left under, for a kind of change or a whole build. Such a line begins with "Desktop: " or "Terminal: ", which isn't shown.
    /// </summary>
    public static string ChangesFor(ClientKind kind, string changelog)
    {
        ArgumentNullException.ThrowIfNull(changelog);
        var (mine, other) = kind == ClientKind.Cli ? ("- Terminal: ", "- Desktop: ") : ("- Desktop: ", "- Terminal: ");
        var lines = changelog.ReplaceLineEndings("\n").Split('\n').Where(l => !l.StartsWith(other, StringComparison.Ordinal))
            .Select(l => l.StartsWith(mine, StringComparison.Ordinal) ? "- " + l[mine.Length..] : l);
        return EmptyVersions().Replace(EmptyKinds().Replace(string.Join('\n', lines), ""), "");
    }

    [GeneratedRegex(@"^### [^\n]*\n+(?=##|\z)", RegexOptions.Multiline)]
    private static partial Regex EmptyKinds();

    [GeneratedRegex(@"^## \[[^\n]*\n+(?=## |\z)", RegexOptions.Multiline)]
    private static partial Regex EmptyVersions();

    [GeneratedRegex("^#{1,6} +", RegexOptions.Multiline)]
    private static partial Regex HeadingMarks();

    /// <summary>Markdown to read as text, without the signs that would only be in the way.</summary>
    public static string TextOf(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        return HeadingMarks().Replace(markdown, "").Replace("**", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal).Trim();
    }

    // ---- Lists to look something up in.

    /// <summary>Looks through the history, and gives the message to go to, or null.</summary>
    public static async Task<ChatLine?> SearchAsync(IDialogs dialogs, ChatApp app, Conversation where, string start)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(where);
        const int Most = 500;
        FoundLine[] found = [];
        var words = start;
        var list = new ListField("_Messages");

        // The number of the newest search. What an older one finds is no longer asked for.
        var search = 0;
        Pages? pages = null;
        var isAgreed = await dialogs.ShowApartAsync(own => pages = Pages.Of("Search history", f =>
        {
            var text = f.Text("Search _for", start);
            var sender = f.Text("_Nick (blank for all)", "");
            string[] places = where.IsTalk ? [where.Name, where.Network.Title, "Everywhere"] : [where.Network.Title, "Everywhere"];
            var place = f.Choice("_In", places, 0);
            var asks = f.Check("What the _bouncer keeps, too", false);
            asks.IsShown = app.Finding.CanAskBouncer(null);
            var state = new NoteField("");
            text.Finds = sender.Finds = list;
            void Tell(string what)
            {
                state.Text = what;
                own.Say(what);
            }

            async Task FindAsync()
            {
                if (text.Trimmed.Length + sender.Trimmed.Length == 0)
                {
                    own.Say("Type what to search for");
                    return;
                }

                if (app.Finding.Read(text.Trimmed).Problem is { } problem)
                {
                    Tell(problem);
                    return;
                }

                var its = ++search;
                var from = pages?.FindFocus?.Invoke() ?? text;
                var sought = text.Trimmed;
                var fromNick = sender.Trimmed;
                var selected = place.Value;
                var scope = selected + (where.IsTalk ? 0 : 1);
                var network = scope < 2 ? where.Network : null;
                var asksBouncer = asks.Value && sought.Length > 0;
                if (asksBouncer && app.Finding.CanAskBouncer(network))
                {
                    Tell("Asking the bouncer…");
                }
                else if (asksBouncer)
                {
                    own.Say("This bouncer can't search");
                }

                FoundLine[] now = [.. await app.Finding.SearchAsync(sought, network, scope == 0 ? where.Name : null, fromNick.Length > 0 ? fromNick : null, asksBouncer, Most)];
                if (its != search || pages?.IsClosed == true)
                {
                    return;
                }

                (found, words) = (now, sought);
                list.Empty = "Nothing found";
                var same = text.Trimmed == sought && sender.Trimmed == fromNick && place.Value == selected;
                list.Fill(found.Select(o => RowOf(app, o)), 0, focuses: found.Length > 0 && same && pages?.IsStillAt(from, list) != false);
                Tell(found.Length == 0 ? "Nothing found" : (found.Length == Most ? "The newest " : "") + Wording.Count(found.Length, "message found", "messages found"));
            }

            f.Buttons(new ButtonAction("_Search", FindAsync));
            f.Add(list);
            f.Add(state);
            text.Entered = FindAsync;
            sender.Entered = FindAsync;
            if (start.Length > 0)
            {
                _ = FindAsync();
            }
        }, "_Go to message"));
        if (!isAgreed || list.Selected < 0)
        {
            return null;
        }

        if (await app.OpenAsync(found[list.Selected], app.Ask()) is { } opened)
        {
            // The next older and newer ones are found with the keys for that.
            Finding.Start(opened.Where, words, opened.Line);
            return opened.Went ? opened.Line : null;
        }

        dialogs.Say("That message isn't there any more");
        return null;
    }

    internal static string RowOf(ChatApp app, FoundLine one)
    {
        var network = app.Networks.Count > 1 ? app.Networks.FirstOrDefault(n => n.Config.Id == one.NetworkId)?.Title : null;
        return $"{one.Line.Sender}{(one.Line.Kind == LineKind.Action ? " " : ": ")}{FormattedText.Strip(one.Line.Text)}, {one.Conversation}{(network is null ? "" : " on " + network)}, {Wording.Moment(one.Line.Time)}";
    }

    /// <summary>The channels of a network. The one that is chosen is joined.</summary>
    public static async Task ListChannelsAsync(IDialogs dialogs, ChatNetwork network, string start)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(network);
        var app = network.App;
        List<ListedChannelEvent> found = [];
        var list = new ListField("Cha_nnels");
        Action<ChatNetwork>? listen = null;
        Pause? pause = null;
        var isAgreed = await dialogs.ShowApartAsync(own => Pages.Of($"Channels on {network.Title}", f =>
        {
            var text = f.Text("_Text", start);
            var isByName = f.Choice("_Sort by", ["Number of users", "Name"], 0);
            var state = new NoteField("");
            var isLoading = false;
            string? selected = null;
            text.Finds = list;
            void Tell(string what)
            {
                list.Empty = state.Text = what;
                own.Say(what);
            }

            void Fill()
            {
                // The server sends them one by one, so there is no list to look in before the last.
                if (!isLoading)
                {
                    found = [.. network.FindChannels(text.Trimmed, isByName.Value == 1)];
                    var at = selected is null ? 0 : found.FindIndex(c => network.Names.Equals(c.Channel, selected));
                    selected = null;
                    list.Empty = "Nothing found";
                    list.Fill(found.Select(c => $"{c.Channel}, {Wording.Count(c.Users, "user", "users")}{(c.Topic.Length > 0 ? ": " + c.Topic : "")}"), Math.Max(0, at));
                    state.Text = Wording.Count(found.Count, "channel", "channels");
                }
            }

            async Task LoadAsync()
            {
                if (!isLoading)
                {
                    selected = found.ElementAtOrDefault(list.Selected)?.Channel;
                }

                isLoading = true;
                found.Clear();
                list.Fill([], 0);
                Tell("Loading channels");
                if (!await network.ListChannelsAsync())
                {
                    isLoading = false;
                    Tell("Not connected");
                }
            }

            listen = listed =>
            {
                if (listed == network && isLoading)
                {
                    isLoading = false;
                    Fill();
                    own.Say(state.Text);
                }
            };
            app.ChannelsListed += listen;
            text.Changed += Fill;
            pause = Pause.Saying(text, own, () => state.Text);
            isByName.Changed += Fill;
            f.Add(list);
            f.Add(state);
            f.Buttons(new ButtonAction("_Refresh", LoadAsync));
            _ = LoadAsync();
        }, "_Join").Needs(list, "No channel selected"));
        app.ChannelsListed -= listen;
        pause?.Stop();
        if (isAgreed && list.Selected >= 0)
        {
            await app.JoinAsync(network, found[list.Selected].Channel);
        }
    }

    /// <summary>Every command by category, with how it is used and examples.</summary>
    public static Pages CommandHelp(ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var pages = new Pages("Commands") { IsReading = true };
        void Add(string title, IEnumerable<string> intro, IEnumerable<(string Row, IEnumerable<string> About)> all)
        {
            var entries = all.ToList();
            if (entries.Count == 0)
            {
                return;
            }

            var form = new Form();
            foreach (var text in intro)
            {
                form.Note(Field.Escape(text));
            }

            var list = form.Add(new ListField(Field.Escape(title)));
            var about = form.Add(new TextField("_About it", "") { HasLines = true, IsReadOnly = true });
            list.Changed += () => about.Value = list.Selected < 0 ? "" : string.Join('\n', entries[list.Selected].About);
            list.Fill(entries.Select(e => e.Row), 0);
            pages.Add(title, form);
        }

        static string Row(Command c) => $"/{c.Name}: {c.About}";
        static IEnumerable<string> About(Command c, HelpSection? section) =>
        [
            $"/{c.Name} {c.Usage}".TrimEnd(),
            c.About + ".",
            .. c.Aliases.Length > 0 ? [$"Also /{string.Join(", /", c.Aliases)}."] : Array.Empty<string>(),
            .. Text(section),
        ];
        static IEnumerable<string> Text(HelpSection? section) => section is null ? [] :
        [
            .. section.Paragraphs,
            .. section.Examples.Select(e => $"{e.Text}: {e.About}"),
            .. section.SeeAlso.IsEmpty ? Array.Empty<string>() : [$"See also {string.Join(", ", section.SeeAlso)}"],
        ];
        foreach (var category in Help.Offered(app))
        {
            Add(category.Name, category.Paragraphs, category.Sections.Select(s => (s.Command is { } c ? Row(c) : s.Title, s.Command is { } same ? About(same, s) : Text(s))));
        }

        Add("From scripts and plugins", [], app.Extensions.Loaded.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .SelectMany(e => e.Commands.Select(c => (Row(c.Command), About(c.Command, null)))
                .Prepend((e.Title, (IEnumerable<string>)[new WebField(e.Title, HelpPage.Of(e, null), static _ => { }).Text]))));
        Add("Aliases", [], app.Settings.Aliases.OrderBy(a => a.Key, StringComparer.OrdinalIgnoreCase)
            .Select(a => ($"/{a.Key}", (IEnumerable<string>)[Commands.HasSecret(a.Value) ? "It has a password in it" : a.Value])));
        return pages;
    }

    // ---- Backups.

    public static string BackupName(DateTimeOffset now) => string.Create(CultureInfo.InvariantCulture, $"AppleCat backup {now:yyyy-MM-dd}.zip");

    public static async Task BackUpAsync(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        CheckField? history = null;
        TextField? password = null;
        if (!await dialogs.ShowAsync(_ =>
        {
            TextField? again = null;
            var pages = Pages.Of("Back up", f =>
            {
                f.Note("Settings and scripts are always in the backup.");
                history = f.Check("_History (not encrypted in the backup)", true);
                f.Note("Saved passwords and encryption keys are only in the backup when you type a password for it. You need that password to restore them.");
                password = f.Secret("_Password (blank to leave them out)", "");
                again = f.Secret("Password _again", "");
            }, "_Back up…");
            pages.WhyNot = () => password!.Value == again!.Value ? null : new(again, "The two passwords are not the same");
            return pages;
        }) || await dialogs.SaveFileAsync("Back up", BackupName(app.Clock.GetLocalNow())) is not { } path)
        {
            return;
        }

        dialogs.Say("Backing up");
        try
        {
            var (_, leftOut) = await Backup.CreateWithReportAsync(app, path, history!.Value, password!.Value);
            dialogs.Say($"Backup saved{(password.Value.Length > 0 ? ", with your saved passwords" : ", without saved passwords")}{leftOut}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            await dialogs.TellAsync("The backup couldn't be made: " + e.Message);
        }
    }

    /// <summary>Gets a backup ready to be restored. True when AppleCat has to start again to do it.</summary>
    /// <param name="open">Opens the place where passwords are kept, in a folder.</param>
    public static async Task<bool> RestoreAsync(IDialogs dialogs, string folder, Func<string, ISecretStore> open, HistoryLimits? current = null)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        if (await dialogs.OpenFileAsync("Restore a backup", "zip") is not { } path)
        {
            return false;
        }

        var problem = "";
        while (true)
        {
            try
            {
                var contents = Backup.Look(path);
                TextField? password = null;
                if (!await dialogs.ShowAsync(_ => Pages.Of("Restore a backup", f =>
                {
                    if (problem.Length > 0)
                    {
                        f.Note(Field.Escape(problem));
                    }

                    f.Note(Field.Escape(contents.Replaces) + " AppleCat restarts to do it.");
                    if (contents.HasPasswords)
                    {
                        password = f.Secret("_Password of the backup (blank to leave saved passwords as they are)", "");
                    }
                    else
                    {
                        f.Note("There are no saved passwords in this backup.");
                    }
                }, "_Restore")))
                {
                    return false;
                }

                dialogs.Say("Restoring");
                await Backup.PrepareAsync(path, folder, password?.Value ?? "", open, current);
                return true;
            }
            catch (WrongPasswordException)
            {
                problem = "That isn't the password of this backup.";
                dialogs.Say(problem);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                ErrorLog.Write(e);
                await dialogs.TellAsync("The backup can't be used, and nothing was changed: " + e.Message);
                return false;
            }
        }
    }

    // ---- Others.

    /// <summary>Asks whether to trust a certificate, and connects again if so.</summary>
    public static async Task AskAsync(IDialogs dialogs, CertificateQuestion question)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(question);
        var (network, certificate) = question;
        if (!network.App.Networks.Contains(network) || network.IsConnected)
        {
            return;
        }

        if (network.Config.AcceptedCertificates.Contains(certificate.Fingerprint))
        {
            // Trusted meanwhile, with another network at the same place.
            if (network.State == ConnectionState.Disconnected)
            {
                await network.ConnectAsync();
            }

            return;
        }

        if (await dialogs.AgreesAsync(
            $"The certificate of {network.Title} can't be trusted: {certificate.Problems}\n\n"
            + $"Someone could be listening in, or the server made its own certificate. It says it is for {InOneLine(certificate.Subject)}.\n\n"
            + $"SHA-256 fingerprint: {certificate.Fingerprint}\n\nTrust this certificate from now on?", isRisky: true, "_Trust"))
        {
            await network.AcceptCertificateAsync(certificate.Fingerprint);
        }
    }

    /// <summary>What someone else wrote, for a place in a sentence of ours. It mustn't look like more than that.</summary>
    public static string InOneLine(string text) =>
        string.Concat((text ?? "").Select(c => char.GetUnicodeCategory(c) switch
        {
            UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator => " ",
            UnicodeCategory.Format => "", // Such as the ones that turn the letters after them around.
            _ => c.ToString(),
        }));

    /// <summary>Asks what matters most at the start. Leaving it out is fine: it is all in the settings too.</summary>
    public static async Task SetUpAsync(IDialogs dialogs, SettingsHost host)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(host);
        host.App.Settings.IsSetUp = true;
        Pages? pages = null;
        var old = host.App.UsualNick;
        if (await dialogs.ShowAsync(own => pages = SettingsPages.FirstSteps(host, own)))
        {
            host.App.ApplyPreferences();
            var nick = host.App.UsualNick;
            if (nick != old)
            {
                dialogs.Say($"Your nick is {nick}{(host.App.Networks.Any(n => n.IsConnected) ? " the next time you connect" : "")}");
            }
        }

        host.App.SaveSoon();
        await TellProblemsAsync(dialogs, pages!);
    }

    private static async Task TellProblemsAsync(IDialogs dialogs, Pages pages)
    {
        if (pages.Problems.Count > 0)
        {
            await dialogs.TellAsync(string.Join("\n\n", pages.Problems));
        }
    }

    // Keep titles for this run only. Settings can also be opened from another chat window.
    private sealed class Visit
    {
        public Pages? Open { get; set; }
        public string Page { get; set; } = "";
        public string Tab { get; set; } = "";
    }

    private static readonly ConditionalWeakTable<ChatApp, Visit> Visits = new();

    /// <summary>Whether a link coming from outside could get in the way of changing the settings.</summary>
    public static bool HasSettingsOpen(ChatApp app) => Visits.TryGetValue(app, out var visit) && visit.Open is { IsClosed: false };

    public static async Task ShowSettingsAsync(IDialogs dialogs, SettingsHost host, string page, bool isApart = false)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(host);
        var visit = Visits.GetValue(host.App, static _ => new());
        if (visit.Open is { IsClosed: false } existing)
        {
            existing.BringUp();
            if (page.Length > 0 && existing.All.FirstOrDefault(g => g.Title == page).Tabs is [var first, ..])
            {
                existing.Open(first);
            }

            return;
        }

        while (true)
        {
            string? reset = null;
            Pages? pages = null;
            Pages Make(IDialogs own)
            {
                pages = SettingsPages.Make(host, own, page.Length == 0 ? visit.Page : page, section => reset = section);
                if (page.Length == 0 && visit.Page.Length > 0)
                {
                    pages.OpenForm = pages.All.FirstOrDefault(g => g.Title == visit.Page).Tabs?.FirstOrDefault(t => t.Title == visit.Tab);
                }

                return visit.Open = pages;
            }

            bool accepted;
            try
            {
                accepted = await (isApart ? dialogs.ShowApartAsync(Make) : dialogs.ShowAsync(Make));
            }
            finally
            {
                if (pages?.OpenForm is { } last && pages.All.FirstOrDefault(g => g.Tabs.Contains(last)).Title is { } title)
                {
                    (visit.Page, visit.Tab) = (title, last.Title);
                }

                if (visit.Open == pages)
                {
                    visit.Open = null;
                }
            }

            if (!accepted)
            {
                return;
            }

            var changed = reset is null ? [] : SettingSections.Reset(host.App, host.App.Preferences, reset);
            host.App.ApplyPreferences();
            await TellProblemsAsync(dialogs, pages!);
            if (reset is null)
            {
                return;
            }

            // Back to the settings, which show what they are now.
            dialogs.Say($"{Wording.Count(changed.Length, "setting", "settings")} put back");
            page = "";
        }
    }
}
