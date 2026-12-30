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

using AppleCat.Core.Tests;
using AppleCat.Mac;

namespace AppleCat.Tests;

public sealed class OlderMessagesTests
{
    [Theory]
    [InlineData(2, "2 older messages")]
    [InlineData(0, "No older messages")]
    [InlineData(-1, "Older messages can't be read")]
    public void A_request_during_an_automatic_load_gets_its_answer(int count, string answer) => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var chat = t.Network.OpenChat("ann");
        var older = new OlderMessages();
        var done = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var said = new List<string>();
        var first = older.LoadAsync(chat, false, () => done.Task, said.Add);
        await older.LoadAsync(chat, false, Again, said.Add);
        Assert.Empty(said);
        await older.LoadAsync(chat, true, Again, said.Add);
        Assert.Equal("Still loading older messages", Assert.Single(said));
        done.SetResult(count);
        await first;
        Assert.Equal(["Still loading older messages", answer], said);
        await older.LoadAsync(chat, false, () => Task.FromResult(count), said.Add);
        Assert.Equal(2, said.Count);

        static Task<int> Again() => throw new InvalidOperationException("Another load");
    });

    [Fact]
    public void A_different_chat_in_the_pane_can_load_its_own_messages() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var older = new OlderMessages();
        var said = new List<string>();
        var done = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = older.LoadAsync(t.Network.OpenChat("ann"), false, () => done.Task, said.Add);
        var loaded = false;
        await older.LoadAsync(t.Network.OpenChat("bob"), true, () =>
        {
            loaded = true;
            return Task.FromResult(3);
        }, said.Add);
        done.SetResult(1);
        await first;
        Assert.True(loaded);
        Assert.Empty(said);
    });
}
