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
using AppleCat.Core.Tests;
using AppleCat.Forms;

namespace AppleCat.Tests;

/// <summary>What scripts and plugins show in windows, ask, and add to menus.</summary>
public sealed class ScriptPagesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-scripts-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private (TestApp App, TestWindow Window, ChatActions Actions) Start(string script)
    {
        var app = new TestApp(folder: _folder);
        var window = new TestWindow(app.App);
        var actions = new ChatActions(app.App, window);
        app.App.Client = actions;
        app.App.Current = app.Network.OpenChat("ann");
        Directory.CreateDirectory(app.App.Extensions.ScriptFolder);
        File.WriteAllText(Path.Combine(app.App.Extensions.ScriptFolder, "own.js"), script);
        Assert.Null(app.App.Extensions.Load("own", isPlugin: false));
        return (app, window, actions);
    }

    private static Task<bool> Type(TestApp app, string text) => Commands.TypedAsync(app.App, app.App.Current!, text);

    private static string Last(TestApp app) => app.App.Current!.Lines[^1].PlainText;

    [Fact]
    public void The_example_of_a_text_has_the_values_of_the_scripts_own_variables() => OneThread.Run(async () =>
    {
        var (app, _, _) = Start("""
            applecat.variable("mood", "sleepy", "How you feel");
            applecat.setting("says", { default: "I am $mood", variables: true });
            applecat.conversationSetting("here", { default: "Here $mood", variables: true });
            """);
        await using (app)
        {
            static IEnumerable<string> Examples(Pages pages) => pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields).OfType<TextField>().Where(f => f.Name == "Example").Select(f => f.Value);
            Assert.Contains("I am sleepy", Examples(SettingsPages.Make(new(app.App, []), new Answers())));
            Assert.Equal(["Here sleepy"], Examples(ConversationPages.Make(new Answers(), app.App.Current!)));
        }
    });

    [Fact]
    public void Custom_brings_back_the_users_own_text() => OneThread.Run(async () =>
    {
        var (app, _, _) = Start("""
            // @file words.txt Words for games; https://example.org; CC0-1.0
            applecat.setting("says", { default: "mine", presets: { "Short": "hi", "Long": "hello there" } });
            """);
        await using (app)
        {
            Assert.Equal("Comes with words.txt: Words for games, from https://example.org, license CC0-1.0", "Comes with " + app.App.Extensions.InfoOf("own", isPlugin: false).Files.Single());
            var fields = SettingsPages.Make(new(app.App, []), new Answers()).All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields).ToList();
            var preset = fields.OfType<ChoiceField>().Single(f => f.Name.EndsWith(": preset", StringComparison.Ordinal));
            var text = fields.OfType<TextField>().Single(f => f.Value == "mine");
            Assert.Equal(2, preset.Value);
            preset.Value = 0;
            preset.Value = 1;
            Assert.Equal("hello there", text.Value);
            preset.Value = 2;
            Assert.Equal(("mine", 2), (text.Value, preset.Value));

            // What is typed over a preset is the user's own too.
            preset.Value = 0;
            text.Value = "hi you";
            Assert.Equal(2, preset.Value);
            preset.Value = 1;
            preset.Value = 2;
            Assert.Equal("hi you", text.Value);
        }
    });

    [Fact]
    public void A_list_can_be_searched_and_worked_on() => OneThread.Run(async () =>
    {
        var (app, window, _) = Start("""
            const list = applecat.list("Files", {
              filter: true, closed: () => applecat.print("closed"),
              buttons: {
                "_Get": row => applecat.print(row.name),
                "_Clear": { needsRow: false, run() { list.rows = []; } },
              },
            });
            applecat.command("files", { run() { list.show([{ key: 1, text: "one, 3 MB", name: "one" }, { key: 2, text: "two, 9 MB", name: "two" }]); } });
            """);
        await using (app)
        {
            await Type(app, "/files");
            var shown = window.LastPages!;
            var fields = shown.All.Single().Tabs.Single().Fields;
            var (list, filter, state) = (fields.OfType<ListField>().Single(), fields.OfType<TextField>().Single(), fields.OfType<NoteField>().Last());
            Assert.Equal(["one, 3 MB", "two, 9 MB"], list.Rows);
            Assert.Equal("2 rows", state.Text);
            filter.Value = "two";
            Assert.Equal(["two, 9 MB"], list.Rows);
            Assert.Equal("1 of 2", state.Text);
            await list.Chosen!();
            Assert.Equal("two", Last(app));
            var clear = fields.OfType<ButtonsField>().SelectMany(b => b.Buttons).Single(b => b.Label == "_Clear");
            await clear.Run();
            Assert.Empty(list.Rows);
            Assert.False(fields.OfType<ButtonsField>().SelectMany(b => b.Buttons).Single(b => b.Label == "_Get").CanRun!());
            shown.OnClosed();
            Assert.Equal("closed", Last(app));
        }
    });

    [Fact]
    public void A_question_has_a_field_for_each_answer() => OneThread.Run(async () =>
    {
        var (app, window, _) = Start("""
            applecat.command("who", { async run() {
              const given = await applecat.ask("Who?", { nick: { about: "Nick" }, isLoud: { default: false }, count: { default: 3, least: 1, most: 9 } }, { text: "Say who", yes: "Go" });
              applecat.print(given ? `${given.nick} ${given.isLoud} ${given.count + 1}` : "nobody");
            } });
            applecat.command("sure", { run: async () => { applecat.print(String(await applecat.confirm("Sure?"))); } });
            """);
        await using (app)
        {
            window.Next.Enqueue(pages =>
            {
                Assert.Equal(("Who?", "Go"), (pages.Title, pages.Ok));
                var fields = pages.All.Single().Tabs.Single().Fields;
                var texts = fields.OfType<TextField>().ToList();
                texts[1].Value = "10";
                Assert.NotNull(pages.Check());
                (texts[0].Value, texts[1].Value, fields.OfType<CheckField>().Single().Value) = ("bob", "7", true);
                return true;
            });
            await Type(app, "/who");
            Assert.Equal("bob true 8", Last(app));
            await Type(app, "/who");
            Assert.Equal("nobody", Last(app));
            window.Agrees.Enqueue(true);
            await Type(app, "/sure");
            Assert.Equal("true", Last(app));
        }
    });

    [Fact]
    public void Menus_have_what_scripts_add_and_extras_only_then() => OneThread.Run(async () =>
    {
        var (app, _, actions) = Start("""
            applecat.action("wide", { title: "_Wide", menu: "view", run() { applecat.print("wide"); } });
            applecat.action("dice", { title: "Roll _dice", menu: "extras", group: "Games", run() { applecat.print("dice"); } });
            """);
        await using (app)
        {
            Assert.Contains(actions.Menus, m => Field.Plain(m.Title) == "Extras");
            Assert.Contains(actions.Menus.First(m => Field.Plain(m.Title) == "View").Actions.OfType<AppAction>(), a => a.Id == "wide");
            app.App.Extensions.Unload(app.App.Extensions.Loaded.Single());
            Assert.DoesNotContain(actions.Menus, m => Field.Plain(m.Title) == "Extras");
        }
    });

    [Fact]
    public void A_picture_has_a_window_that_says_what_is_in_it() => OneThread.Run(async () =>
    {
        var (app, window, _) = Start("""
            applecat.command("card", { run: async () => { await applecat.picture("data:image/png;base64,iVBORw==", { title: "Your card", text: "Queen of hearts" }); } });
            """);
        await using (app)
        {
            await Type(app, "/card");
            Assert.Equal("Your card", window.LastPages!.Title);
            var fields = window.LastPages.All.Single().Tabs.Single().Fields;
            Assert.Equal("Queen of hearts", fields.OfType<NoteField>().First().Text);
            Assert.Equal(("Queen of hearts", 4), (fields.OfType<PictureField>().Single().Name, fields.OfType<PictureField>().Single().Image.Length));
        }
    });
}
