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

public sealed class UpdateDownloadTests
{
    private sealed class Heard : IProgress<int>
    {
        public TaskCompletionSource<int> First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Report(int value) => First.TrySetResult(value);
    }

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Two_requests_share_one_download_and_its_progress(bool cancels) => OneThread.Run(async () =>
    {
        var stop = TestContext.Current.CancellationToken;
        var pending = new UpdateDownload();
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        IProgress<int>? reporting = null;
        async Task Get(IProgress<int> progress, CancellationToken cancellation)
        {
            calls++;
            reporting = progress;
            await ready.Task.WaitAsync(Limit, cancellation);
        }

        using var first = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var (left, right) = (new Heard(), new Heard());
        var a = pending.GetAsync("2.0", Get, left, first.Token);
        var b = pending.GetAsync("2.0", Get, right, stop);
        try
        {
            Assert.Equal(1, calls);
            Assert.NotNull(reporting);
            reporting.Report(50);
            Assert.Equal(50, await left.First.Task.WaitAsync(Limit, stop));
            Assert.Equal(50, await right.First.Task.WaitAsync(Limit, stop));
            if (cancels)
            {
                first.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a.WaitAsync(Limit, stop));
                Assert.False(b.IsCompleted);
            }
        }
        finally
        {
            ready.TrySetResult();
        }

        if (!cancels)
        {
            await a.WaitAsync(Limit, stop);
        }

        await b.WaitAsync(Limit, stop);
        Assert.Equal(1, calls);
    });

    [Fact]
    public void A_new_try_waits_until_the_canceled_download_has_cleared_up() => OneThread.Run(async () =>
    {
        var stop = TestContext.Current.CancellationToken;
        var pending = new UpdateDownload();
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        async Task Get(IProgress<int> _, CancellationToken cancellation)
        {
            if (++calls == 1)
            {
                await finish.Task.WaitAsync(Limit, stop);
                cancellation.ThrowIfCancellationRequested();
            }
        }

        using var first = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var a = pending.GetAsync("2.0", Get, new Heard(), first.Token);
        first.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a.WaitAsync(Limit, stop));
        var b = pending.GetAsync("2.0", Get, new Heard(), stop);
        Assert.False(b.IsCompleted);
        Assert.Equal(1, calls);
        finish.SetResult();
        await b.WaitAsync(Limit, stop);
        Assert.Equal(2, calls);
    });

    [Fact]
    public void Only_the_last_to_give_up_stops_the_download() => OneThread.Run(async () =>
    {
        var stop = TestContext.Current.CancellationToken;
        var pending = new UpdateDownload();
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task Get(IProgress<int> _, CancellationToken cancellation)
        {
            using var registration = cancellation.Register(() => canceled.TrySetResult());
            await canceled.Task.WaitAsync(Limit, stop);
            cancellation.ThrowIfCancellationRequested();
        }

        using var first = CancellationTokenSource.CreateLinkedTokenSource(stop);
        using var second = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var a = pending.GetAsync("2.0", Get, new Heard(), first.Token);
        var b = pending.GetAsync("2.0", Get, new Heard(), second.Token);
        first.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a.WaitAsync(Limit, stop));
        Assert.False(canceled.Task.IsCompleted);
        second.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => b.WaitAsync(Limit, stop));
        await canceled.Task.WaitAsync(Limit, stop);
    });
}
