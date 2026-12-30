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

using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace AppleCat.Mac;

/// <summary>The key that a keychain has, or why it didn't give it. Neither means that there is none.</summary>
internal readonly record struct KeyAnswer(byte[]? Key, string? Problem = null);

/// <summary>Where the key for the passwords of a data folder is.</summary>
internal interface IKeychain
{
    KeyAnswer Find(string account);

    /// <summary>Puts a new key there, and never one in place of another. Gives what went wrong, or null.</summary>
    string? Add(string account, byte[] key);
}

/// <summary>
/// The keychain, by way of the system's own tool for it. macOS remembers which program may have
/// something, and without a certificate each new version of AppleCat is another program. The tool
/// stays the same. What it costs is that other programs of the user can ask the tool too.
/// </summary>
/// <param name="tool">Another program in its place, for tests.</param>
/// <param name="keychain">The file of a keychain, or null for the user's own.</param>
/// <param name="patience">How long it may take. When the keychain is locked, macOS asks the user for its password in that time.</param>
internal sealed class SecurityTool(string tool = "/usr/bin/security", string? keychain = null, TimeSpan? patience = null) : IKeychain
{
    private const int KeyLength = 32;
    private const int Missing = 44;

    /// <summary>By hand it takes some seconds, but AppleCat connects to nothing until then and must not wait forever.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(2);

    private readonly Lock _lock = new();
    private Process? _running;
    private bool _isOver;

    /// <summary>AppleCat ends. What was asked is asked no longer, and nothing is asked any more.</summary>
    public void Stop()
    {
        lock (_lock)
        {
            _isOver = true;
            try
            {
                _running?.Kill();
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException)
            {
                // It has just ended by itself.
            }
        }
    }

    public KeyAnswer Find(string account)
    {
        var (code, text, problem) = Run(["find-generic-password", "-a", account, "-s", SavedPlaces.KeychainKey, "-w", .. keychain is null ? [] : new[] { keychain }]);
        if (problem is not null)
        {
            return new(null, problem);
        }

        if (code != 0)
        {
            return new(null, code == Missing ? null : Reason(code));
        }

        text = text.Trim();
        return text.Length == 2 * KeyLength && text.All(char.IsAsciiHexDigit) ? new(Convert.FromHexString(text)) : new(null, "what it has isn't a key");
    }

    public string? Add(string account, byte[] key)
    {
        if (account.Any(char.IsControl))
        {
            return "the name of the data folder can't be used there";
        }

        // Everyone can see what a program is started with, so the key goes in as a line to read.
        var line = $"add-generic-password -a {Quote(account)} -s {Quote(SavedPlaces.KeychainKey)} -l {Quote("AppleCat: key for saved passwords")} -w {Convert.ToHexString(key)}{(keychain is null ? "" : " " + Quote(keychain))}\n";
        var (code, _, problem) = Run(["-i"], line);
        return problem ?? (code == 0 ? null : Reason(code));
    }

    /// <summary>The tool reads a line as a shell would, but knows nothing special apart from the quote and the backslash.</summary>
    private static string Quote(string text) => $"\"{text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

    /// <summary>It ends with the last byte of the system's own number.</summary>
    private static string Reason(int code) => code switch
    {
        36 or 51 => "it is locked",
        128 => "its password wasn't given",
        _ => $"error {code}",
    };

    private Process? Begin(ProcessStartInfo start)
    {
        lock (_lock)
        {
            return _isOver ? null : _running = Process.Start(start);
        }
    }

    private (int Code, string Text, string? Problem) Run(IEnumerable<string> arguments, string input = "")
    {
        var start = new ProcessStartInfo(tool, arguments)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
        };
        try
        {
            using var process = Begin(start);
            if (process is null)
            {
                return (0, "", "AppleCat is closing");
            }

            try
            {
                var text = process.StandardOutput.ReadToEndAsync();

                // What it complains about could have the line in it, so that isn't kept.
                var complaint = process.StandardError.ReadToEndAsync();
                process.StandardInput.Write(input);
                process.StandardInput.Close();
                if (!process.WaitForExit(patience ?? Patience) || !Task.WaitAll([text, complaint], TimeSpan.FromSeconds(5)))
                {
                    return (0, "", "it didn't answer in time");
                }

                return (process.ExitCode, text.Result, null);
            }
            finally
            {
                lock (_lock)
                {
                    _running = null;
                }

                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or AggregateException)
        {
            return (0, "", e.GetBaseException().Message);
        }
    }
}
