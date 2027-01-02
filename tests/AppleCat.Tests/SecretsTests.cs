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

using System.Security.Cryptography;
using System.Text.Json;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Mac;
using Microsoft.Extensions.Time.Testing;

namespace AppleCat.Tests;

/// <summary>Passwords and their key, in a data folder of the test. No keychain is asked for anything here.</summary>
public sealed class SecretsTests : IDisposable
{
    private readonly string _place = DataFolder.Real(Directory.CreateTempSubdirectory("applecat-secrets-").FullName);

    /// <summary>What was kept before AppleCat asked the system's tool.</summary>
    private readonly Dictionary<string, KeyAnswer> _old = [];
    private readonly List<string> _askedOld = [];
    private readonly FakeKeychain _keychain = new();

    private string Data => Path.Combine(_place, "data");

    private string SavedFile => Path.Combine(Data, "secrets.json");

    public SecretsTests() => Directory.CreateDirectory(Data);

    public void Dispose() => Directory.Delete(_place, recursive: true);

    private ISecretStore Open(string? ready = null, params IReadOnlyList<string> oldPaths) => MacSecrets.Open(ready ?? Data, Data, _keychain, path =>
    {
        _askedOld.Add(path);
        return _old.GetValueOrDefault(path);
    }, [Data, .. oldPaths]);

    /// <summary>Saves a password, and waits until the keychain has answered.</summary>
    private static void Save(ISecretStore secrets, string name, string value)
    {
        secrets.Keep(name, value);
        Assert.True(MacSecrets.SettledAsync(secrets).Wait(TimeSpan.FromSeconds(20)));
    }

    /// <summary>Saves a password as an AppleCat of before did, which kept its key elsewhere.</summary>
    private byte[] SaveOld(string path, string name = "one")
    {
        var before = new FakeKeychain();
        Save(MacSecrets.Open(Data, Data, before, _ => default), name, "secret");
        _old[path] = new(before.Keys[Data]);
        return before.Keys[Data];
    }

    [Fact]
    public void A_password_is_there_again_and_its_key_is_asked_for_once()
    {
        var first = Open();
        Assert.Equal((0, null), (_keychain.Asked, first.Find("one")));
        Save(first, "one", "secret");
        _keychain.Asked = 0;
        var second = Open();
        Assert.Equal(("secret", 1), (second.Find("one"), _keychain.Asked));
        Assert.Null(second.Problem);
        Assert.Empty(_askedOld);
        Assert.DoesNotContain("secret", File.ReadAllText(SavedFile).Replace("secrets", "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    /// <summary>A key for Off-the-Record has any byte in it, each as a character.</summary>
    [Fact]
    public void Every_character_comes_back()
    {
        var bytes = string.Concat(Enumerable.Range(0, 256).Select(i => (char)i));
        Save(Open(), "otr/key", bytes);
        Assert.Equal(bytes, Open().Find("otr/key"));
    }

    [Fact]
    public void The_key_of_before_is_moved_once()
    {
        var key = SaveOld(Data);
        Assert.Equal("secret", Open().Find("one"));
        Assert.Equal(key, _keychain.Keys[Data]);
        Assert.Equal([Data], _askedOld);
        Assert.Equal("secret", Open().Find("one"));
        Assert.Single(_askedOld);
    }

    [Theory]
    [InlineData("it is locked", false)]
    [InlineData(null, true)]
    public void A_key_that_cannot_be_moved_still_works(string? trouble, bool givesAnother)
    {
        SaveOld(Data);
        (_keychain.WhyNotAdded, _keychain.GivesAnother) = (trouble, givesAnother);
        var secrets = Open();
        Assert.Equal(("secret", null), (secrets.Find("one"), secrets.Problem));
        Save(secrets, "two", "more");
        (_keychain.WhyNotAdded, _keychain.GivesAnother) = (null, false);

        // What came back was another key, and the old one is still asked for then.
        var next = Open();
        Assert.Equal(("secret", "more"), (next.Find("one"), next.Find("two")));
    }

    [Fact]
    public void A_locked_keychain_changes_nothing()
    {
        SaveOld(Data);
        var before = File.ReadAllText(SavedFile);
        _keychain.Problem = "it is locked";
        Forgets(Open(), "it is locked");
        Assert.Empty(_askedOld);

        // The new one has nothing, and the old one doesn't tell.
        _keychain.Problem = null;
        _old[Data] = new(null, "AuthFailed");
        Forgets(Open(), "AuthFailed");
        Assert.Equal(before, File.ReadAllText(SavedFile));
        Assert.Empty(_keychain.Keys);
    }

    [Fact]
    public void No_new_key_is_made_while_something_needs_the_old_one()
    {
        SaveOld(Data);
        _old.Clear();
        var before = File.ReadAllText(SavedFile);
        Forgets(Open(), "their key isn't in the keychain");
        File.WriteAllText(SavedFile, "{ broken");
        Forgets(Open(), "their key isn't in the keychain");
        Assert.Empty(_keychain.Keys);
        File.WriteAllText(SavedFile, before);

        // What the message says to do helps.
        File.Delete(SavedFile);
        Save(Open(), "two", "more");
        Assert.Equal("more", Open().Find("two"));
    }

    /// <summary>The keychain asks its user first, which takes as long as it takes.</summary>
    [Fact]
    public async Task What_AppleCat_waits_for_is_told_before_the_keychain_answers()
    {
        Save(Open(), "one", "secret");
        var clock = new FakeTimeProvider();
        using var answers = new ManualResetEventSlim();
        _keychain.Waits = answers;
        var told = 0;
        var opening = KeychainWait.OpenAsync(() => Open(), () => told++, _ => throw new InvalidOperationException("It worked"), clock);
        clock.Advance(TimeSpan.FromSeconds(0.9));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal((0, false), (told, opening.IsCompleted));
        clock.Advance(TimeSpan.FromSeconds(0.2));
        await Eventually(() => told == 1);
        clock.Advance(TimeSpan.FromSeconds(10));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal((1, false), (told, opening.IsCompleted));

        answers.Set();
        var secrets = await opening.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.Equal(("secret", null, 1), (secrets.Find("one"), secrets.Problem, told));

        // One that answers at once is nothing to tell of.
        secrets = await KeychainWait.OpenAsync(() => Open(), () => told++, _ => false, clock);
        Assert.Equal(("secret", 1), (secrets.Find("one"), told));
    }

    [Fact]
    public async Task A_keychain_that_does_not_answer_is_asked_again_when_the_user_wants_that()
    {
        Save(Open(), "one", "secret");
        var before = File.ReadAllText(SavedFile);
        _keychain.Problem = "it didn't answer in time";
        List<string> why = [];
        var secrets = await KeychainWait.OpenAsync(() => Open(), () => { }, problem =>
        {
            why.Add(problem);
            return why.Count < 3;
        }, TimeProvider.System);
        Assert.Equal(3, why.Count);
        Assert.All(why, w => Assert.Contains("it didn't answer in time", w, StringComparison.Ordinal));
        Forgets(secrets, "it didn't answer in time");
        Assert.Equal(before, File.ReadAllText(SavedFile));

        // The second time it works.
        secrets = await KeychainWait.OpenAsync(() => Open(), () => { }, _ =>
        {
            _keychain.Problem = null;
            return true;
        }, TimeProvider.System);
        Assert.Equal(("secret", null), (secrets.Find("one"), secrets.Problem));

        // A key that is gone doesn't come back by asking.
        _keychain.Keys.Clear();
        secrets = await KeychainWait.OpenAsync(() => Open(), () => { }, _ => throw new InvalidOperationException("Nothing to ask"), TimeProvider.System);
        Forgets(secrets, "their key isn't in the keychain");
    }

    [Fact]
    public async Task The_first_password_does_not_wait_for_the_keychain()
    {
        var clock = new FakeTimeProvider();
        using var answers = new ManualResetEventSlim();
        _keychain.Waits = answers;
        var secrets = Open();
        List<string> told = [];
        Task? telling = null;
        MacSecrets.OnAsked(secrets, asking => telling = KeychainWait.TellAsync(asking, () => secrets.Problem, told.Add, clock));
        secrets.Keep("one", "secret");
        secrets.Keep("two", "more");
        secrets.Keep("three", "gone");
        secrets.Keep("three", null);

        // They can be used at once, and nothing is said to be lost before that is known.
        Assert.Equal(("secret", "more", null, null), (secrets.Find("one"), secrets.Find("two"), secrets.Find("three"), secrets.Problem));
        Assert.Equal((true, true, false), (secrets.IsKept("one"), secrets.MayHave("two"), secrets.MayHave("otr/key")));
        Assert.False(File.Exists(SavedFile));
        Assert.Empty(told);
        clock.Advance(TimeSpan.FromSeconds(1.1));
        await Eventually(() => told.Count == 1);
        Assert.StartsWith("Waiting for the keychain. macOS may ask", told[0], StringComparison.Ordinal);

        answers.Set();
        await telling!.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.Equal("Your password is saved", told[1]);
        var next = Open();
        Assert.Equal(("secret", "more", null), (next.Find("one"), next.Find("two"), next.Find("three")));
    }

    [Fact]
    public void Another_password_asks_a_locked_keychain_again_and_keeps_them_all()
    {
        _keychain.Problem = "it is locked";
        var secrets = Open();
        Save(secrets, "one", "secret");
        Assert.Contains("it is locked", secrets.Problem, StringComparison.Ordinal);
        Assert.Equal(("secret", false), (secrets.Find("one"), secrets.IsKept("one")));

        // The same one again, as a server sends the key of a channel, is no reason to ask.
        var asked = _keychain.Asked;
        Save(secrets, "one", "secret");
        Assert.Equal(asked, _keychain.Asked);

        _keychain.Problem = null;
        Save(secrets, "two", "more");
        Assert.Equal((null, true, true), (secrets.Problem, secrets.IsKept("one"), secrets.IsKept("two")));
        Assert.Equal(("secret", "more"), (Open().Find("one"), Open().Find("two")));
    }

    private static async Task Eventually(Func<bool> isSo)
    {
        for (var i = 0; i < 400 && !isSo(); i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        Assert.True(isSo());
    }

    /// <summary>The core makes no key of its own while there may be one that can't be read.</summary>
    [Fact]
    public void Whether_there_may_be_passwords_from_before_is_known()
    {
        var first = Open();
        Assert.False(first.MayHave("otr/key"));
        Save(first, "one", "secret");
        Assert.Equal((true, true, false), (first.MayHave("one"), first.IsKept("one"), first.MayHave("otr/key")));
        _keychain.Problem = "it is locked";
        var locked = Open();
        Assert.True(locked.MayHave("otr/key"));
        locked.Keep("two", "more");
        Assert.False(locked.IsKept("two"));

        // Nothing was saved, and nothing can be.
        File.Delete(SavedFile);
        _keychain.Keys.Clear();
        (_keychain.Problem, _keychain.WhyNotAdded) = (null, "it is full");
        var none = Open();
        Save(none, "one", "secret");
        Assert.NotNull(none.Problem);
        Assert.Equal((false, true, false), (none.MayHave("otr/key"), none.MayHave("one"), none.IsKept("one")));
    }

    [Fact]
    public async Task Closing_does_not_leave_the_tool_waiting()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "It is a shell script");
        var tool = new SecurityTool(Tool("exec sleep 60"));
        var asking = Task.Run(() => tool.Find("/x"), TestContext.Current.CancellationToken);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        tool.Stop();
        Assert.NotNull((await asking.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).Problem);
        Assert.Equal("AppleCat is closing", tool.Find("/x").Problem);
    }

    private static void Forgets(ISecretStore secrets, string why)
    {
        Assert.Contains(why, secrets.Problem, StringComparison.Ordinal);
        Assert.Null(secrets.Find("one"));
        secrets.Keep("new", "forgotten");
        Assert.Equal("forgotten", secrets.Find("new"));
    }

    [Fact]
    public void A_new_key_that_does_not_come_back_is_not_used()
    {
        _keychain.GivesAnother = true;
        var secrets = Open();
        Save(secrets, "one", "secret");
        Assert.Contains("another one back", secrets.Problem, StringComparison.Ordinal);
        Assert.False(File.Exists(SavedFile));
    }

    [Fact]
    public void The_key_that_opens_them_is_found_among_the_old_ones()
    {
        // Restored passwords had the key of the folder that they were made ready in.
        var ready = Path.Combine(Data, "restore.new");
        var key = SaveOld(ready);
        _old[Data] = new(RandomNumberGenerator.GetBytes(32));
        Assert.Equal("secret", Open(null, ready).Find("one"));
        Assert.Equal(key, _keychain.Keys[Data]);
    }

    [Fact]
    public void Restored_passwords_are_there_after_the_next_start() => OneThread.Run(async () =>
    {
        var file = Path.Combine(_place, "backup.zip");
        await using (var from = new TestApp())
        {
            from.Secrets.Keep("one", "restored");
            await Backup.CreateAsync(from.App, file, hasHistory: false, "pass");
        }

        // With passwords there already, and with none.
        for (var time = 0; time < 2; time++)
        {
            if (time == 0)
            {
                Save(Open(), "two", "before");
            }
            else
            {
                Directory.Delete(Data, recursive: true);
                Directory.CreateDirectory(Data);
                _keychain.Keys.Clear();
            }

            await Backup.PrepareAsync(file, Data, "pass", ready => Open(ready));
            Backup.Finish(Data);
            Assert.Equal([Data], _keychain.Keys.Keys);
            var secrets = Open();
            Assert.Equal(("restored", null, null), (secrets.Find("one"), secrets.Find("two"), secrets.Problem));
        }
    });

    [Fact]
    public void Restoring_with_a_locked_keychain_changes_nothing() => OneThread.Run(async () =>
    {
        var file = Path.Combine(_place, "backup.zip");
        await using (var from = new TestApp())
        {
            from.Secrets.Keep("one", "restored");
            await Backup.CreateAsync(from.App, file, hasHistory: false, "pass");
        }

        Save(Open(), "two", "before");
        _keychain.Problem = "it is locked";
        await Assert.ThrowsAsync<IOException>(() => Backup.PrepareAsync(file, Data, "pass", ready => Open(ready)));
        _keychain.Problem = null;
        Backup.Finish(Data);
        Assert.Equal("before", Open().Find("two"));
    });

    [Fact]
    public void Every_way_to_a_folder_is_the_same_folder()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Links need rights there");
        var link = Path.Combine(_place, "link");
        Directory.CreateSymbolicLink(link, Data);
        Assert.Equal(Data, DataFolder.Real(link));
        Assert.Equal(Data, DataFolder.Real(Path.Combine(_place, "link", "..", "link") + "/"));
        if (OperatingSystem.IsMacOS())
        {
            Assert.Equal(Data, DataFolder.Real(Path.Combine(_place, "DATA")));
        }

        Assert.Equal(Path.Combine(_place, "none"), DataFolder.Real(Path.Combine(_place, "none")));
    }

    [Fact]
    public async Task A_second_start_by_a_link_to_the_folder_is_handed_over()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Links need rights there");
        var link = Path.Combine(_place, "link");
        Directory.CreateSymbolicLink(link, Data);
        using var first = SingleInstance.Start(Data, "")!;
        List<string> called = [];
        var listening = first.ListenAsync(called.Add);
        Assert.Null(SingleInstance.Start(link, "irc://irc.example.org", TimeSpan.FromSeconds(5)));

        // Without a text it comes to the front all the same.
        Assert.Null(SingleInstance.Start(link, "", TimeSpan.FromSeconds(5)));
        Assert.Equal(["irc://irc.example.org", ""], called);
        first.StopListening();
        await listening;
    }

    [Fact]
    public void Another_one_that_does_not_answer_is_waited_for_in_sight_of_the_user()
    {
        var first = SingleInstance.Start(Data, "")!;
        var asked = 0;
        using (var second = SingleInstance.Start(Data, "", wait: isSettled =>
        {
            Assert.False(isSettled());
            asked++;
            first.Dispose();
            return isSettled();
        }))
        {
            Assert.NotNull(second);
            Assert.Throws<OperationCanceledException>(() => SingleInstance.Start(Data, "", wait: _ => false));
        }

        Assert.Equal(1, asked);
    }

    [Fact]
    public void Links_go_to_the_folder_that_was_chosen_for_them()
    {
        var (usual, none) = (Path.Combine(_place, "usual"), Path.Combine(_place, "none"));
        Assert.Null(DataFolder.ForLinks(Data, null, usual));
        Directory.CreateDirectory(usual);
        Assert.Equal(usual, DataFolder.ForLinks(Data, null, usual));
        Assert.Null(DataFolder.ForLinks(usual, null, usual));
        Assert.Equal(Data, DataFolder.ForLinks(usual, Data, usual));
        Assert.Null(DataFolder.ForLinks(Data, Data, usual));
        Assert.Null(DataFolder.ForLinks(usual, none, usual));
    }

    /// <summary>A program in place of the system's tool, which notes what it was started with and was told.</summary>
    [Fact]
    public void The_key_is_told_and_never_shown()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "It is a shell script");
        var key = RandomNumberGenerator.GetBytes(32);
        var tool = Tool("""echo "$@" >> "$0.args"; if [ "$1" = -i ]; then cat > "$0.in"; else sed 's/.* -w \([0-9A-F]*\).*/\1/' "$0.in"; fi""");
        var keychain = new SecurityTool(tool, "/a b/my.keychain");
        Assert.Null(keychain.Add("""/Users/ann/it's "my" \ folder 😺""", key));
        Assert.Equal(key, keychain.Find("/x").Key);
        var said = File.ReadAllText(tool + ".in");
        Assert.StartsWith("""add-generic-password -a "/Users/ann/it's \"my\" \\ folder 😺" -s "AppleCat passwords" """, said, StringComparison.Ordinal);
        Assert.EndsWith(" \"/a b/my.keychain\"\n", said, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToHexString(key), File.ReadAllText(tool + ".args"), StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(keychain.Add("/a\nb", key));
    }

    [Theory]
    [InlineData("exit 44", null)]
    [InlineData("exit 36", "it is locked")]
    [InlineData("exit 128", "its password wasn't given")]
    [InlineData("exit 3", "error 3")]
    [InlineData("echo no key", "what it has isn't a key")]
    [InlineData("exec sleep 20", "it didn't answer in time")]
    public void What_the_tool_says_is_told(string script, string? problem)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "It is a shell script");
        var answer = new SecurityTool(Tool(script), patience: TimeSpan.FromSeconds(script.StartsWith("exec", StringComparison.Ordinal) ? 1 : 10)).Find("/x");
        Assert.Equal((null, problem), (answer.Key, answer.Problem));
    }

    [Fact]
    public void Without_the_tool_there_is_a_reason() => Assert.NotNull(new SecurityTool(Path.Combine(_place, "none")).Find("/x").Problem);

    private string Tool(string script)
    {
        var path = Path.Combine(_place, "tool");
        File.WriteAllText(path, "#!/bin/sh\n" + script + "\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return path;
    }

    private sealed class FakeKeychain : IKeychain
    {
        public Dictionary<string, byte[]> Keys { get; } = [];

        public int Asked { get; set; }

        public string? Problem { get; set; }

        public string? WhyNotAdded { get; set; }

        public bool GivesAnother { get; set; }

        /// <summary>It answers when this is set.</summary>
        public ManualResetEventSlim? Waits { get; set; }

        public KeyAnswer Find(string account)
        {
            Asked++;
            Waits?.Wait(TimeSpan.FromSeconds(30));
            return Problem is not null ? new(null, Problem) : new(Keys.GetValueOrDefault(account));
        }

        public string? Add(string account, byte[] key)
        {
            if ((Problem ?? WhyNotAdded) is { } why)
            {
                return why;
            }

            Keys.Add(account, GivesAnother ? new byte[32] : key);
            return null;
        }
    }
}
