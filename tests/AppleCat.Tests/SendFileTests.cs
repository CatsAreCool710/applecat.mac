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


using System.Net;
using System.Text;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Forms;

namespace AppleCat.Tests;

/// <summary>What is asked before a file goes out, and what can be done where the talk is encrypted.</summary>
public sealed class SendFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-send-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Takes files, and answers with a link.</summary>
    private sealed class Site : HttpMessageHandler
    {
        public List<string> Got { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Got.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("https://paste.example/x1") };
        }
    }

    private async Task WithAppAsync(Func<TestApp, ScriptedServer, Site, TestWindow, ChatActions, Task> test)
    {
        using var server = new ScriptedServer();
        using var site = new Site();
        await using var app = new TestApp(server.Config("#cats"), folder: _folder, web: site) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept("message-tags");
        await server.Send(":me!u@h JOIN #cats");
        await app.Until(() => app.Network.Find("#cats")?.IsIn == true, "in #cats");
        app.App.Preferences.UploadSite = "https://paste.example/";
        app.App.Current = app.Conversation("#cats");
        var window = new TestWindow(app.App);
        await test(app, server, site, window, new ChatActions(app.App, window));
    }

    private async Task<string> FileAsync(string name, string content)
    {
        var path = Path.Combine(_folder, name);
        await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
        return path;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_picture_that_can_not_be_cleaned_goes_only_after_a_question(bool agrees) => OneThread.Run(() => WithAppAsync(async (app, server, site, window, actions) =>
    {
        // Two at once, and one that has nothing hidden. The questions come one after the other.
        window.Files = [await FileAsync("cat.avif", "a cat"), await FileAsync("notes.txt", "about cats"), await FileAsync("dog.avif", "a dog")];
        window.Next.Enqueue(_ => true);
        window.Agrees.Enqueue(agrees);
        window.Agrees.Enqueue(false);
        actions.All.Single(a => a.Id == "send_file").Run();
        await app.Until(() => window.Risky.Count == 2 && site.Got.Count >= (agrees ? 2 : 1), "it was asked");
        Assert.All(window.Risky, q => Assert.EndsWith("avif as it is?\n\nAppleCat can't look for hidden data in this kind of picture.", q, StringComparison.Ordinal));
        Assert.Single(window.Risky, q => q.StartsWith("Send cat.avif", StringComparison.Ordinal));
        Assert.Single(site.Got, g => g.Contains("about cats", StringComparison.Ordinal));
        Assert.Equal(agrees ? 1 : 0, site.Got.Count(g => g.Contains("a cat", StringComparison.Ordinal) || g.Contains("a dog", StringComparison.Ordinal)));
    }));

    [Fact]
    public void In_an_encrypted_chat_it_is_said_that_the_file_is_not() => OneThread.Run(() => WithAppAsync(async (app, server, site, window, actions) =>
    {
        const string Words = "The file itself isn't encrypted, and the site can see it.";
        var file = await FileAsync("notes.txt", "about cats");
        await actions.OfferAsync([file]);
        Assert.DoesNotContain(Words, Assert.Single(window.Asked), StringComparison.Ordinal);
        Assert.Empty(window.Risky);

        Assert.True(await Commands.TypedAsync(app.App, app.Conversation("#cats"), "/setkey #cats meow-meow"));
        await actions.OfferAsync([file]);
        window.Next.Enqueue(pages =>
        {
            Assert.Contains(Words, Assert.Single(Fields<NoteField>(pages)).Text, StringComparison.Ordinal);
            return true;
        });
        await actions.OfferPictureAsync([1, 2, 3]);
        Assert.Equal(2, window.Risky.Count);

        // Also when it was chosen in the window for files.
        window.Files = [file];
        actions.All.Single(a => a.Id == "send_file").Run();
        await app.Until(() => window.Risky.Count == 3, "it was asked");
        Assert.All(window.Risky, q => Assert.EndsWith(Words, q, StringComparison.Ordinal));
        Assert.Empty(site.Got);
    }));

    private static IEnumerable<T> Fields<T>(Pages pages) => pages.All[0].Tabs[0].Fields.OfType<T>();

    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    [Theory]
    [InlineData("Two cats\non a mat", "Two cats on a mat https://paste.example/x1")]
    [InlineData("", "https://paste.example/x1")]
    public void What_a_pasted_picture_shows_goes_before_its_link(string description, string expected) => OneThread.Run(() => WithAppAsync(async (app, server, site, window, actions) =>
    {
        var sent = new List<string>();
        app.App.Uploads.Finished += (_, line) => sent.Add(line);
        window.Next.Enqueue(pages =>
        {
            Assert.Equal("Send", Field.Plain(pages.Ok));

            // The question is where the keyboard starts, so that it is heard and Enter alone sends.
            var question = Assert.IsType<NoteField>(pages.StartField);
            Assert.StartsWith("Send the picture, ", question.Text, StringComparison.Ordinal);
            Assert.Contains("Anyone who has the link can see it.", question.Text, StringComparison.Ordinal);
            var field = Assert.Single(Fields<TextField>(pages));
            Assert.Equal("Description, for people who can't see it (optional)", field.Name);
            field.Value = description;
            return true;
        });
        await actions.OfferPictureAsync(Png);
        Assert.Equal([expected], sent);
        Assert.Single(site.Got);
        Assert.Empty(window.Risky);
        await actions.OfferPictureAsync(Png);
        Assert.Single(sent);
    }));

    [Fact]
    public void Several_pictures_are_asked_about_at_once_each_with_its_description() => OneThread.Run(() => WithAppAsync(async (app, server, site, window, actions) =>
    {
        foreach (var name in new[] { "my_cat.png", "dog.png" })
        {
            await File.WriteAllBytesAsync(Path.Combine(_folder, name), Png, TestContext.Current.CancellationToken);
        }

        List<string> sent = [];
        app.App.Uploads.Finished += (_, line) => sent.Add(line);
        window.Next.Enqueue(pages =>
        {
            var fields = Fields<TextField>(pages).ToList();
            Assert.Equal(["Description of my_cat.png, for people who can't see it (optional)", "Description of dog.png, for people who can't see it (optional)"], fields.Select(f => f.Name));
            fields[0].Value = "A cat";
            return true;
        });
        await actions.OfferAsync([Path.Combine(_folder, "my_cat.png"), await FileAsync("notes.txt", "about cats"), Path.Combine(_folder, "dog.png")]);
        await app.Until(() => sent.Count == 3, "all were sent");
        Assert.Single(sent, "A cat https://paste.example/x1");
        Assert.Equal(2, sent.Count(line => line == "https://paste.example/x1"));
        Assert.Equal(["Send pictures"], window.Asked);

        // Chosen in the window for files, a text goes without a question, and a picture doesn't.
        window.Files = [Path.Combine(_folder, "dog.png")];
        actions.All.Single(a => a.Id == "send_file").Run();
        await app.Until(() => window.Asked.Count == 2, "it was asked");
        Assert.Equal("Send picture", window.Asked[1]);
        Assert.Equal(3, site.Got.Count);
    }));

    [Fact]
    public void It_is_said_too_while_a_private_chat_is_only_about_to_be_encrypted() => OneThread.Run(() => WithAppAsync(async (app, server, site, window, actions) =>
    {
        Assert.SkipUnless(Otr.IsAvailable, "This computer has no libotr for it");
        var file = await FileAsync("notes.txt", "about cats");
        app.App.Current = app.Network.OpenChat("ann");
        Assert.True(await Commands.TypedAsync(app.App, app.App.Current, "/otr start"));
        await app.Until(() => Uploads.IsEncryptedChat(app.App.Current), "it was asked for");
        Assert.False(app.App.Current.IsEncrypted);
        await actions.OfferAsync([file]);
        Assert.EndsWith(Uploads.NotEncrypted + ".", Assert.Single(window.Risky), StringComparison.Ordinal);
        Assert.Empty(site.Got);
    }));

    [Fact]
    public void Nobody_is_offered_to_react_where_the_talk_is_encrypted() => OneThread.Run(() => WithAppAsync(async (app, server, site, window, actions) =>
    {
        var cats = app.Conversation("#cats");
        await server.Send("@msgid=a1 :bob!u@h PRIVMSG #cats :hello");
        await app.Until(() => cats.Lines.Any(l => l.MessageId == "a1"), "the message is there");
        window.Selected = cats.Lines.Single(l => l.MessageId == "a1");
        var react = actions.All.Single(a => a.Id == "react");
        Assert.True(react.CanRun());
        Assert.True(await Commands.TypedAsync(app.App, cats, "/setkey #cats meow-meow"));
        Assert.False(react.CanRun());
    }));
}
