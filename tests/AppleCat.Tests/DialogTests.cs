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
using AppleCat.Core.Tests;
using AppleCat.Forms;

namespace AppleCat.Tests;

/// <summary>What the windows with fields refuse, tell and keep, made without showing them.</summary>
public sealed class DialogTests
{
    [Fact]
    public void The_window_asks_about_quitting()
    {
        var quit = MessageActionTests.Read("MainWindow.Actions.cs");
        Assert.Contains("AgreesAsync(\"Quit AppleCat?\", yes: \"Quit\")", quit, StringComparison.Ordinal);
    }

    [Fact]
    public void Return_does_not_confirm_a_destructive_action()
    {
        var questions = MessageActionTests.Read("WindowDialogs.cs");
        Assert.Contains("agree.HasDestructiveAction = true", questions, StringComparison.Ordinal);
        Assert.Contains("(agree.KeyEquivalent, no.KeyEquivalent) = (\"\", \"\\r\")", questions, StringComparison.Ordinal);
        Assert.Contains("alert.AddButton(\"Don't Save\").HasDestructiveAction = true", questions, StringComparison.Ordinal);
    }

    [Fact]
    public void Choosing_a_second_color_keeps_its_own_panel_and_editor()
    {
        var color = MessageActionTests.Read("ColorPicker.cs");
        var editor = color.IndexOf("WeakDelegate", StringComparison.Ordinal);
        Assert.InRange(editor, 0, color.IndexOf("owner.MakeFirstResponder(null)", StringComparison.Ordinal));
        var current = color.IndexOf("if (_stop == stop)", StringComparison.Ordinal);
        Assert.InRange(current, 0, color.IndexOf("panel.OrderOut", StringComparison.Ordinal));
        Assert.Contains("owner.MakeFirstResponder(before)", color[current..], StringComparison.Ordinal);
    }

    [Fact]
    public void Choosing_a_shortcut_has_a_cancel_button_and_leaves_voiceover_alone()
    {
        var code = MessageActionTests.Read("WindowDialogs.cs");
        var keys = code[code.IndexOf("AskKeysAsync", StringComparison.Ordinal)..code.IndexOf("HasColorPicker", StringComparison.Ordinal)];
        Assert.Contains("Views.Button(\"Cancel\", () => End(null))", keys, StringComparison.Ordinal);
        Assert.Contains("cancel.RefusesFirstResponder = true", keys, StringComparison.Ordinal);
        Assert.Contains("window.WindowShouldClose", keys, StringComparison.Ordinal);
        Assert.DoesNotContain("cancel.KeyEquivalent", keys, StringComparison.Ordinal);
        Assert.Contains("NSEventModifierMask.ControlKeyMask | NSEventModifierMask.AlternateKeyMask", keys, StringComparison.Ordinal);
        Assert.Contains("These keys can't be used", keys, StringComparison.Ordinal);
    }

    [Fact]
    public void The_mac_gets_the_purpose_of_name_and_email_fields()
    {
        var form = MessageActionTests.Read("FormView.cs");
        Assert.Contains("field.Purpose == TextPurpose.UserName", form, StringComparison.Ordinal);
        Assert.Contains("box.ContentType = NSTextContentType.Username", form, StringComparison.Ordinal);
        Assert.Contains("field.Purpose == TextPurpose.Email", form, StringComparison.Ordinal);
        Assert.Contains("box.ContentType = NSTextContentType.EmailAddress", form, StringComparison.Ordinal);
    }

    [Fact]
    public void Larger_type_reaches_the_tabs_and_questions()
    {
        var tabs = MessageActionTests.Read("DialogWindow.cs");
        Assert.Contains("Theme.Page.Scale > 1", tabs, StringComparison.Ordinal);
        Assert.Contains("NSTabViewType.NSNoTabsNoBorder", tabs, StringComparison.Ordinal);
        Assert.Contains("tabs.SelectAt(choice.IndexOfSelectedItem)", tabs, StringComparison.Ordinal);
        Assert.Contains("choice.SelectItem(tabs.IndexOf(open))", tabs, StringComparison.Ordinal);
        var questions = MessageActionTests.Read("WindowDialogs.cs");
        Assert.Contains("LargeQuestionAsync(alert, cancel)", questions, StringComparison.Ordinal);
        Assert.Contains("button.HasDestructiveAction = original.HasDestructiveAction", questions, StringComparison.Ordinal);
    }

    [Fact]
    public void The_heading_role_also_has_its_earlier_name()
    {
        var heading = MessageActionTests.Read("Views.cs");
        Assert.Contains("NSAccessibilityRoles.HeadingRole", heading, StringComparison.Ordinal);
        Assert.Contains("new NSString(\"AXHeading\")", heading, StringComparison.Ordinal);
    }

    private static IEnumerable<Field> FieldsOf(Pages pages) => pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields);

    private static T Find<T>(Pages pages, string name)
        where T : Field => FieldsOf(pages).OfType<T>().First(f => f.Name.StartsWith(name, StringComparison.Ordinal));

    private static ButtonAction Button(Pages pages, string name) =>
        FieldsOf(pages).OfType<ButtonsField>().SelectMany(b => b.Buttons).First(b => Field.Plain(b.LabelNow?.Invoke() ?? b.Label) == name);

    /// <summary>A button on the page of a field, as others have the same name.</summary>
    private static Task Press(Pages pages, Field near, string name) => pages.All.SelectMany(p => p.Tabs).First(t => t.Fields.Contains(near))
        .Fields.OfType<ButtonsField>().SelectMany(b => b.Buttons).First(b => Field.Plain(b.LabelNow?.Invoke() ?? b.Label) == name).Run();

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Another_topic_while_the_question_is_open_stays_unless_replaced(bool edits, bool agrees) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #cats");
        await server.Send(":me!u@h JOIN #cats", ":s 332 me #cats :Tea", ":s 353 me = #cats :@me", ":s 366 me #cats :End");
        await app.Until(() => app.Network.Find("#cats") is { Topic: "Tea", IsOperator: true }, "the topic is there");
        app.App.Current = app.Conversation("#cats");
        var window = new TestWindow(app.App);
        using var actions = new ChatActions(app.App, window);
        window.Next.Enqueue(dialog =>
        {
            var topic = Find<TextField>(dialog, "Topic");
            if (edits)
            {
                topic.Value = "Fresh coffee";
            }

            app.Network.Handle(new AppleCat.Irc.Session.TopicEvent("#cats", "Cake", "ann", true));
            return true;
        });
        bool? startsOnNo = null;
        window.WhenAsked = risky =>
        {
            startsOnNo = risky;
            return Task.CompletedTask;
        };
        window.Agrees.Enqueue(agrees);
        Assert.True(actions.Press(KeyChord.Parse("F2")!.Value));
        var sent = await server.Rest(app);
        if (agrees)
        {
            Assert.Contains("TOPIC #cats :Fresh coffee", sent);
        }
        else
        {
            Assert.DoesNotContain(sent, line => line.StartsWith("TOPIC #cats ", StringComparison.Ordinal));
        }

        Assert.Equal(edits ? 2 : 1, window.Asked.Count);
        if (edits)
        {
            Assert.True(startsOnNo);
            Assert.Equal("Replace", Assert.Single(window.Agreements));
            Assert.Contains("Cake", window.Asked[1], StringComparison.Ordinal);
        }
    });

    [Fact]
    public void A_topic_keeps_its_colors_and_follows_those_that_others_set() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #cats");
        await server.Send(":me!u@h JOIN #cats", ":s 332 me #cats :\u0002Tea\u0002 at \u00034four", ":s 353 me = #cats :@me", ":s 366 me #cats :End");
        await app.Until(() => app.Network.Find("#cats") is { Topic: "Tea at four" }, "the topic is there");
        var dialogs = new Answers();
        ChannelPages.Open(dialogs, app.Conversation("#cats"));
        var pages = Assert.Single(dialogs.Opened);
        var topic = Find<TextField>(pages, "Topic");
        Assert.Equal("\u0002Tea\u0002 at \u00034four", topic.Value);
        await Button(pages, "Set topic").Run();
        Assert.Contains("The topic is the same as before", dialogs.Said);

        await server.Send(":ann!u@h TOPIC #cats :\u0002Cake\u0002 at four");
        await app.Until(() => topic.Value == "\u0002Cake\u0002 at four", "the field has the new topic");
        topic.Value = "\u0002Cake\u0002 at five";
        await server.Send(":ann!u@h TOPIC #cats :No cake");
        await app.Until(() => app.Conversation("#cats").Topic == "No cake", "the next topic is there");
        Assert.Equal("\u0002Cake\u0002 at five", topic.Value);
        await Button(pages, "Set topic").Run();
        await server.Expect("TOPIC #cats :\u0002Cake\u0002 at five");
        pages.OnClosed();
    });

    [Fact]
    public void A_name_that_is_taken_is_refused() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Settings.Aliases = new() { ["hi"] = "/me waves", ["tea"] = "/me drinks tea" };
        app.App.StartTimer("tea", "/speak Tea", TimeSpan.FromHours(1), 1, app.Network.Server);
        var dialogs = new Answers();
        string? problem = null;
        void Ask(string field, string typed) => dialogs.Next.Enqueue(asked =>
        {
            Find<TextField>(asked, "Command").Value = "/me waves";
            Find<TextField>(asked, field).Value = typed;
            problem = asked.Check()?.Text;
            return problem is null;
        });

        var settings = SettingsPages.Make(new(app.App, []), dialogs);
        var aliases = Find<ListField>(settings, "Aliases");
        Ask("Name", "/HI");
        await Press(settings, aliases, "Add…");
        Assert.StartsWith("There is an alias hi already", problem, StringComparison.Ordinal);
        Ask("Name", "Tea");
        aliases.Selected = 1;
        await aliases.Chosen!();
        Assert.Null(problem);
        Assert.Equal(2, aliases.Rows.Count);

        TimerPages.Open(dialogs, app.App, app.Network.Server);
        var timers = dialogs.Opened[^1];
        Ask("Name", "TEA");
        await Button(timers, "Add…").Run();
        Assert.StartsWith("There is a timer TEA already", problem, StringComparison.Ordinal);
        Assert.Equal("/speak Tea", Assert.Single(app.App.Timers).Text);
        timers.OnClosed();

        app.Network.Config.Channels = [new() { Name = "#cats" }, new() { Name = "#dogs" }];
        dialogs.Next.Enqueue(network =>
        {
            var channels = Find<ListField>(network, "Channels");
            Ask("Channel", "#CATS");
            Press(network, channels, "Add…").Wait();
            Assert.StartsWith("#cats is in the list already", problem, StringComparison.Ordinal);
            Ask("Channel", "#Cats");
            channels.Selected = 0;
            channels.Chosen!().Wait();
            Assert.Null(problem);
            Assert.Equal(2, channels.Rows.Count);
            return false;
        });
        await NetworkPages.EditAsync(dialogs, app.App, app.Network);
        Assert.Empty(dialogs.Next);
    });

    [Fact]
    public async Task Variables_are_listed_as_they_are_typed()
    {
        var (dialogs, form) = (new Answers(), new Form());
        form.Variables(dialogs, [new Variable("me", "Your nick")], hasPlace: true);
        dialogs.Next.Enqueue(asked =>
        {
            Assert.Equal(["$me: Your nick"], Find<ListField>(asked, "Variables").Rows);
            return true;
        });
        await form.Fields.OfType<ButtonsField>().Single().Buttons[0].Run();
        Assert.Equal(["Type $me where you want it"], dialogs.Said);
    }

    [Fact]
    public void A_conversation_has_a_number_a_pin_and_a_log_of_its_own() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "Test", Host = "irc.example.org", Channels = [new() { Name = "#cats" }], LogName = "{network}/all" });
        app.App.Preferences.HidesIdleTraffic = false;
        var cats = app.Conversation("#cats");
        var dialogs = new Answers();
        var pages = ConversationPages.Make(dialogs, cats);
        var (number, name) = (Find<TextField>(pages, "Buffer number"), Find<TextField>(pages, "Log file name pattern"));
        var notes = pages.All.SelectMany(g => g.Tabs).SelectMany(f => f.Fields).OfType<NoteField>();
        Assert.Contains(notes, n => n.Text.Contains("/21", StringComparison.Ordinal));
        Assert.Equal("{network}/all", name.Value);
        pages.Accept();
        Assert.Null(cats.Config?.LogName);
        number.Value = "1000";
        Assert.Same(number, pages.Check()?.Field);
        number.Value = "7";
        name.Value = "{nonsense}";
        Assert.Same(name, pages.Check()?.Field);
        name.Value = "{network}/cats";
        Find<CheckField>(pages, "Pin above").Value = true;
        Find<CheckField>(pages, "Hide all of these from inactive").Value = true;
        Assert.Null(pages.Check());
        pages.Accept();
        Assert.Equal((7, "{network}/cats", true, true), (cats.Number, cats.LogName, cats.IsPinned, cats.HidesIdleTraffic));
        Assert.Contains(FieldsOf(pages).OfType<NoteField>(), n => n.Text.Contains("Alt+1 to Alt+0 go to 1 to 10", StringComparison.Ordinal));
    });

    [Fact]
    public void Settings_have_the_other_format_and_the_profile_of_the_sounds() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var dialogs = new Answers();
        var pages = SettingsPages.Make(new(app.App, []), dialogs);
        var (other, own) = (Find<ChoiceField>(pages, "The other format"), Find<TextField>(pages, "Custom other format"));
        Assert.False(own.IsShown);
        other.Value = other.Choices.Count - 1;
        Assert.True(own.IsShown);
        own.Value = "{message}!";
        pages.Accept();
        Assert.Equal(("", "{message}!"), (app.App.Preferences.CopyFormat, app.App.Preferences.OtherCopyFormat));

        var sounds = Find<ListField>(pages, "Sound events");
        var profile = pages.All.SelectMany(p => p.Tabs).First(t => t.Fields.Contains(sounds)).Fields.OfType<NoteField>().First(n => n.Text.StartsWith("Profile: ", StringComparison.Ordinal));
        var before = profile.Text;
        sounds.Toggled!();
        Assert.NotEqual(before, profile.Text);
        Assert.Equal([profile.Text], dialogs.Said);
        dialogs.Said.Clear();
        await Press(pages, sounds, "Turn on or off");
        Assert.Contains(sounds.Rows[sounds.Selected].Split(',')[0], Assert.Single(dialogs.Said), StringComparison.Ordinal);
    });

    [Fact]
    public void Usual_keys_that_start_another_shortcut_are_not_given_back() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        app.App.Preferences.Keys["search"] = "F9";
        app.App.Preferences.CommandKeys["Ctrl+F, C"] = "/clear";
        var pages = SettingsPages.Make(new(app.App, actions.All) { Menus = actions.Menus }, window);
        var list = Find<ListField>(pages, "Keyboard shortcuts");
        list.Selected = list.Rows.ToList().FindIndex(r => r.EndsWith(": F9", StringComparison.Ordinal));
        await Press(pages, list, "Reset to default");
        Assert.Equal("Ctrl+F, C is a shortcut, so Ctrl+F can't be one.", window.Said[^1]);
        Assert.EndsWith(": F9", list.Rows[list.Selected], StringComparison.Ordinal);
    });

    [Fact]
    public async Task Formats_of_a_network_can_go_by_the_settings_again()
    {
        var settings = new SpeechFormats { Message = "{nick} said {message}" };
        var formats = new SpeechFormats { Message = "{message}, by {nick}" };
        var (dialogs, form) = (new Answers(), new Form("Speech"));
        form.Formats(dialogs, "_Formats…", SpeechFormats.Speech, () => formats, f => formats = f, settings);
        dialogs.Next.Enqueue(asked =>
        {
            var preset = Find<ChoiceField>(asked, "Preset");
            Assert.Equal(("Same as in the settings", preset.Choices.Count - 1), (preset.Choices[0], preset.Value));

            // One of AppleCat's own is that, and not what the settings have.
            preset.Value = 1;
            Assert.Equal(1, preset.Value);
            var first = FieldsOf(asked).OfType<TextField>().First();
            Assert.Equal(SpeechFormats.InUse(SpeechFormats.Speech.All[0], SpeechFormats.Speech.Presets[0].Formats), first.Value);
            preset.Value = 0;
            Assert.All(FieldsOf(asked).OfType<TextField>().Where(t => !t.IsReadOnly), t => Assert.Empty(t.Value));

            // Every field can be reached by a letter of its own.
            var letters = FieldsOf(asked).Where(f => f is TextField or ChoiceField).Select(f => char.ToUpperInvariant(f.Label[f.Label.IndexOf('_', StringComparison.Ordinal) + 1])).ToList();
            Assert.Equal(letters.Distinct(), letters);
            Assert.Contains(FieldsOf(asked).OfType<NoteField>(), n => n.Text.Contains("[square brackets]", StringComparison.Ordinal));
            return true;
        });
        await form.Fields.OfType<ButtonsField>().Single().Buttons[0].Run();
        Assert.Equal("", formats.Message);
    }

    [Fact]
    public void The_first_start_asks_about_updates_of_scripts_and_plugins() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(checksForUpdates: true);
        app.App.Preferences.ExtensionCheck = UpdateCheck.Weekly;
        var pages = SettingsPages.FirstSteps(new(app.App, []), new Answers());
        var checks = Find<ChoiceField>(pages, "Check for updates");
        Assert.Equal(2, checks.Value);
        pages.Accept();
        Assert.Equal(UpdateCheck.Weekly, app.App.Preferences.ExtensionCheck);
        checks.Value = 0;
        pages.Accept();
        Assert.Equal(UpdateCheck.Never, app.App.Preferences.ExtensionCheck);
    });
}
