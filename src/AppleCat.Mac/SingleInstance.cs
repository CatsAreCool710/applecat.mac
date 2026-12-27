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

using System.Diagnostics;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using AppleCat.Core;

namespace AppleCat.Mac;

/// <summary>
/// One AppleCat for each data folder, in a window or in a terminal. A second one hands over what it was
/// asked to open. The lock goes away by itself, however the program ends.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly FileStream _lock;
    private readonly string _socket;
    private readonly CancellationTokenSource _end = new();
    private bool _isDisposed;

    private SingleInstance(FileStream file, string socket) => (_lock, _socket) = (file, socket);

    /// <summary>
    /// Starts, or gives null after handing over to the one that is running. One that is just ending
    /// doesn't answer, so that is waited for: two at once would spoil each other's files.
    /// </summary>
    public static SingleInstance? Start(string folder, string text, TimeSpan? patience = null)
    {
        var started = Stopwatch.GetTimestamp();
        var socket = SocketFor(folder);
        while (true)
        {
            try
            {
                return new(new FileStream(Path.Combine(folder, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None), socket);
            }
            catch (IOException) when (File.Exists(Path.Combine(folder, "lock")))
            {
                if (Call(socket, text))
                {
                    return null;
                }
            }

            if (Stopwatch.GetElapsedTime(started) > (patience ?? TimeSpan.FromSeconds(20)))
            {
                throw new IOException("AppleCat is already running with that data folder, but doesn't answer.");
            }

            Thread.Sleep(200);
        }
    }

    /// <summary>Lets the next one wait for us to end, instead of handing over to us.</summary>
    public void StopListening() => _end.Cancel();

    /// <summary>Takes calls from others that start, for as long as this one runs.</summary>
    public async Task ListenAsync(Action<string> called)
    {
        ArgumentNullException.ThrowIfNull(called);
        try
        {
            // One left by a crash. We have the lock, so it is nobody's.
            File.Delete(_socket);
            using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(_socket));
            File.SetUnixFileMode(_socket, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            listener.Listen(4);
            while (true)
            {
                using var other = await listener.AcceptAsync(_end.Token);
                try
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
                    limit.CancelAfter(TimeSpan.FromSeconds(3));
                    using var stream = new NetworkStream(other);
                    var head = new byte[4];
                    await stream.ReadExactlyAsync(head, limit.Token);
                    var text = new byte[Math.Clamp(BitConverter.ToInt32(head), 0, 65536)];
                    await stream.ReadExactlyAsync(text, limit.Token);
                    called(Encoding.UTF8.GetString(text));
                    await stream.WriteAsync(new byte[] { 1 }, limit.Token);
                }
                catch (Exception e) when (e is IOException or SocketException || (e is OperationCanceledException && !_end.IsCancellationRequested))
                {
                    // Whoever called said nothing, or went away.
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Closing.
        }
        catch (Exception e) when (e is IOException or SocketException or UnauthorizedAccessException or ArgumentException)
        {
            // It runs well without. Only a second start can't be handed over.
            ErrorLog.Write(e);
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            // By now the socket can be another's.
            return;
        }

        _isDisposed = true;
        _end.Cancel();
        try
        {
            File.Delete(_socket);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
        }

        _lock.Dispose();
        _end.Dispose();
    }

    private static bool Call(string path, string text)
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { ReceiveTimeout = 3000, SendTimeout = 3000 };
            socket.Connect(new UnixDomainSocketEndPoint(path));
            var bytes = Encoding.UTF8.GetBytes(text);
            socket.Send([.. BitConverter.GetBytes(bytes.Length), .. bytes]);
            return socket.Receive(new byte[1]) == 1;
        }
        catch (Exception e) when (e is SocketException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>In the user's own temporary folder. Paths of sockets have to be short, so the data folder is only in it as a number.</summary>
    private static string SocketFor(string folder) =>
        Path.Combine(Path.GetTempPath(), "applecat-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(folder))), 0, 8));
}
