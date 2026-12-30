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

namespace AppleCat.Mac;

/// <summary>The command and the window share one transfer, on the thread of the window.</summary>
internal sealed class UpdateDownload
{
    private sealed class Transfer(string version) : IDisposable
    {
        public string Version { get; } = version;
        public List<IProgress<int>> Waiting { get; } = [];
        public CancellationTokenSource Stop { get; } = new();
        public Task? Work { get; set; }
        public TaskCompletionSource Cleared { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Dispose() => Stop.Dispose();
    }

    private Transfer? _current;

    public async Task GetAsync(string version, Func<IProgress<int>, CancellationToken, Task> get, IProgress<int> progress, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        // An earlier try may still be clearing the folder after its last caller canceled.
        while (_current is { Stop.IsCancellationRequested: true } earlier)
        {
            await earlier.Cleared.Task.WaitAsync(cancellation);
        }

        var current = _current ??= new Transfer(version);
        if (current.Version != version)
        {
            throw new IOException($"AppleCat {current.Version} is still downloading");
        }

        current.Waiting.Add(progress);
        try
        {
            current.Work ??= RunAsync(current, get);
            await current.Work.WaitAsync(cancellation);
        }
        finally
        {
            current.Waiting.Remove(progress);
            if (current.Waiting.Count == 0 && _current == current)
            {
                current.Stop.Cancel();
            }
        }
    }

    private async Task RunAsync(Transfer current, Func<IProgress<int>, CancellationToken, Task> get)
    {
        try
        {
            var report = new Progress<int>(p => current.Waiting.ForEach(listener => listener.Report(p)));
            await get(report, current.Stop.Token);
        }
        finally
        {
            _current = null;
            current.Dispose();
            current.Cleared.SetResult();
        }
    }
}
