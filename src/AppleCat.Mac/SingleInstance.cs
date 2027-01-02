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
    private readonly string[] _sockets;
    private string? _socket;
    private readonly CancellationTokenSource _end = new();
    private bool _isDisposed;

    private SingleInstance(FileStream file, string[] sockets) => (_lock, _sockets) = (file, sockets);

    /// <summary>
    /// Starts, or gives null after handing over to the one that is running. One that is just ending
    /// doesn't answer, so that is waited for: two at once would spoil each other's files.
    /// </summary>
    /// <param name="folder">The data folder.</param>
    /// <param name="text">A link or a package to open there, what the options say, or empty.</param>
    /// <param name="patience">How long to wait without <paramref name="wait"/>.</param>
    /// <param name="wait">Shows the user that this waits, asks again and again whether it is over, and says whether it was.</param>
    /// <exception cref="OperationCanceledException">The user doesn't want to wait.</exception>
    public static SingleInstance? Start(string folder, string text, TimeSpan? patience = null, Func<Func<bool>, bool>? wait = null)
    {
        var started = Stopwatch.GetTimestamp();
        var sockets = SocketsFor(folder);
        SingleInstance? ours = null;
        bool IsSettled()
        {
            try
            {
                ours = new(new FileStream(Path.Combine(folder, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None), sockets);
                return true;
            }
            catch (IOException) when (File.Exists(Path.Combine(folder, "lock")))
            {
                return Array.Exists(sockets, s => Call(s, text));
            }
        }

        while (!IsSettled())
        {
            var waited = Stopwatch.GetElapsedTime(started);
            if (wait is not null && waited > BeforeTelling)
            {
                return wait(IsSettled) ? ours : throw new OperationCanceledException();
            }

            if (waited > (patience ?? TimeSpan.FromSeconds(20)))
            {
                throw new IOException("AppleCat is already running with that data folder, but doesn't answer.");
            }

            Thread.Sleep(200);
        }

        return ours;
    }

    /// <summary>One that is just ending is mostly gone by then.</summary>
    private static readonly TimeSpan BeforeTelling = TimeSpan.FromSeconds(3);

    /// <summary>Lets the next one wait for us to end, instead of handing over to us.</summary>
    public void StopListening() => _end.Cancel();

    /// <summary>Takes calls from others that start, for as long as this one runs.</summary>
    public async Task ListenAsync(Action<string> called)
    {
        ArgumentNullException.ThrowIfNull(called);
        try
        {
            using var listener = Listen();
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
                    var isQuestion = BitConverter.ToInt32(head) == -1;
                    if (isQuestion)
                    {
                        await stream.ReadExactlyAsync(head, limit.Token);
                    }

                    // All of it is read in any case: closing with something unread would take the answer away.
                    var text = new byte[Math.Clamp(BitConverter.ToInt32(head), 0, 65536)];
                    await stream.ReadExactlyAsync(text, limit.Token);
                    if (!isQuestion)
                    {
                        called(Encoding.UTF8.GetString(text));
                    }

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

    private Socket Listen()
    {
        for (var at = 0; ; at++)
        {
            var (path, socket) = (_sockets[at], new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified));
            try
            {
                // One left by a crash. We have the lock, so it is nobody's.
                File.Delete(path);
                socket.Bind(new UnixDomainSocketEndPoint(path));
                _socket = path;
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                socket.Listen(4);
                return socket;
            }
            catch (Exception e) when (at + 1 < _sockets.Length && e is IOException or SocketException or UnauthorizedAccessException or ArgumentException)
            {
                // The path can be too long for a socket, with a long user name.
                socket.Dispose();
            }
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
            if (_socket is not null)
            {
                File.Delete(_socket);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
        }

        _lock.Dispose();
        _end.Dispose();
    }

    /// <summary>What applecat-cli is asked first: who it is. A number that can't be the length of a text comes before it.</summary>
    private static readonly byte[] Who = Framed("""{"ask":"who"}""");

    private static byte[] Framed(string text) => [.. BitConverter.GetBytes(-1), .. BitConverter.GetBytes(Encoding.UTF8.GetByteCount(text)), .. Encoding.UTF8.GetBytes(text)];

    /// <summary>Hands over to the app that is running. False when nobody answers.</summary>
    /// <exception cref="IOException">It isn't the app.</exception>
    private static bool Call(string path, string text)
    {
        // The app answers with a single 1. Older ones take the question for an empty text, which does no harm.
        return Ask(path, Who) switch
        {
            1 => Ask(path, [.. BitConverter.GetBytes(Encoding.UTF8.GetByteCount(text)), .. Encoding.UTF8.GetBytes(text)]) == 1,
            null => false,
            _ => throw new IOException("AppleCat for the terminal, applecat-cli, is running with this data folder. Two at once would spoil each other's files. Close it there first, or give one of them a folder of its own with --data."),
        };
    }

    /// <summary>The first byte of the answer.</summary>
    private static byte? Ask(string path, byte[] question)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { ReceiveTimeout = 3000, SendTimeout = 3000 };
            socket.Connect(new UnixDomainSocketEndPoint(path));
            socket.Send(question);
            var answer = new byte[1];
            return socket.Receive(answer) == 1 ? answer[0] : null;
        }
        catch (Exception e) when (e is SocketException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Where the app listens, the best first. applecat-cli looks in the same places, and older apps only have the
    /// temporary folder. Paths of sockets have to be short, so the data folder is only in it as a number.
    /// </summary>
    private static string[] SocketsFor(string folder)
    {
        var name = "applecat-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(DataFolder.Real(folder))), 0, 8);
        var caches = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Caches");
        return [.. new[] { caches, Path.GetTempPath() }.Where(Directory.Exists).Select(place => Path.Combine(place, name))];
    }
}
