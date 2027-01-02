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
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AppleCat.Core;

namespace AppleCat.Mac;

/// <summary>
/// Keeps passwords in a file, encrypted with a key that is in the user's keychain. So there is one
/// thing in the keychain, however many passwords there are.
/// </summary>
internal sealed partial class MacSecrets : SecretFile
{
    private const string FileName = "secrets.json";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    private MacSecrets(string folder, byte[] key)
        : base(folder) => _key = key;

    /// <summary>
    /// Opens the passwords of a data folder. While none is saved, the keychain is left alone, as macOS can
    /// ask the user about it.
    /// </summary>
    /// <param name="folder">Where the file with them is.</param>
    /// <param name="owner">The data folder that they are for. A backup is made ready in another one first, and its key has to be that of the data folder.</param>
    /// <param name="keychain">Where the key is, by the path of the data folder.</param>
    /// <param name="old">Asks for a key where it was kept before, by the path that AppleCat was started with then.</param>
    /// <param name="oldPaths">The paths to ask for there.</param>
    public static ISecretStore Open(string folder, string owner, IKeychain keychain, Func<string, KeyAnswer> old, params IReadOnlyList<string> oldPaths) =>
        Saved(folder) is { Count: 0 } ? new LateSecrets(() => OpenKey(folder, owner, keychain, old, oldPaths), isAtOnce: folder != owner) : OpenKey(folder, owner, keychain, old, oldPaths);

    /// <summary>Calls something when the first password has the keychain asked, with what is over when it has answered.</summary>
    public static void OnAsked(ISecretStore secrets, Action<Task> asked)
    {
        if (secrets is LateSecrets late)
        {
            late.Asked += asked;
        }
    }

    /// <summary>Over when no password is on its way to the file any more.</summary>
    public static Task SettledAsync(ISecretStore secrets) => secrets is LateSecrets late ? late.Asking : Task.CompletedTask;

    /// <summary>The keychain didn't give the key, which can be another matter the next time.</summary>
    public static bool CanAskAgain(ISecretStore secrets) => secrets is ForgetfulSecrets { IsUnreachable: true };

    private static ISecretStore OpenKey(string folder, string owner, IKeychain keychain, Func<string, KeyAnswer> old, IReadOnlyList<string> oldPaths)
    {
        // Another key than the right one would make what is saved useless, so each shows first what it opens.
        var saved = Saved(owner);
        bool IsRight(byte[] key) => saved is not { Count: > 0 } || saved.Any(s => Opens(key, s.Key, s.Value));
        var (now, problem) = keychain.Find(owner);
        if (problem is not null)
        {
            return Unreachable(problem);
        }

        if (now is not null && IsRight(now))
        {
            return new MacSecrets(folder, now);
        }

        var key = now;
        if (saved is not { Count: 0 })
        {
            foreach (var path in oldPaths.Distinct())
            {
                (var before, problem) = old(path);
                if (problem is not null)
                {
                    return Unreachable(problem);
                }

                key ??= before;
                if (before is not null && IsRight(before))
                {
                    key = before;
                    break;
                }
            }

            if (key is null)
            {
                return new ForgetfulSecrets($"Your saved passwords can't be read, because their key isn't in the keychain. New ones are forgotten when AppleCat closes. The folder with AppleCat's data seems to have been moved, or to come from another computer. To save passwords again, take {FileName} out of {owner}. /backup create -password on the other computer takes them along");
            }
        }

        if (now is null)
        {
            var isNew = key is null;
            key ??= RandomNumberGenerator.GetBytes(32);
            if (Keep(owner, key, keychain) is { } trouble)
            {
                if (isNew)
                {
                    return new ForgetfulSecrets($"The keychain didn't take the key for saved passwords ({trouble}), so passwords are forgotten when AppleCat closes") { HasNone = true };
                }

                // The old one is still there, and does it until the next start.
                ErrorLog.Write($"The key for saved passwords couldn't be moved: {trouble}");
            }
        }

        return new MacSecrets(folder, key!);

        ForgetfulSecrets Unreachable(string why) =>
            new(saved is { Count: 0 } ? $"The keychain didn't give the key for saved passwords ({why}), so passwords are forgotten when AppleCat closes"
                : $"Your saved passwords can't be reached, because the keychain didn't give their key ({why}). Until it does, new ones are forgotten when AppleCat closes")
            { IsUnreachable = true };
    }

    /// <summary>Puts a key into the keychain. It only counts when the same one comes back.</summary>
    private static string? Keep(string owner, byte[] key, IKeychain keychain)
    {
        if (keychain.Add(owner, key) is { } problem)
        {
            return problem;
        }

        var (back, trouble) = keychain.Find(owner);
        return trouble ?? (back is not null && back.AsSpan().SequenceEqual(key) ? null : "it gave another one back");
    }

    /// <summary>What is saved in a folder, still encrypted, or null when that can't be told.</summary>
    private static Dictionary<string, string>? Saved(string folder)
    {
        var path = Path.Combine(folder, FileName);
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), Json.Default.DictionaryStringString) ?? [] : [];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Whoever reads it next tells the user.
            return null;
        }
    }

    private static bool Opens(byte[] key, string name, string secret)
    {
        try
        {
            Decrypt(key, Convert.FromBase64String(secret), Encoding.UTF8.GetBytes(name));
            return true;
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return false;
        }
    }

    protected override byte[] Protect(byte[] secret, byte[] name)
    {
        ArgumentNullException.ThrowIfNull(secret);
        var whole = new byte[NonceSize + TagSize + secret.Length];
        RandomNumberGenerator.Fill(whole.AsSpan(0, NonceSize));
        using var cipher = new AesGcm(_key, TagSize);
        cipher.Encrypt(whole.AsSpan(0, NonceSize), secret, whole.AsSpan(NonceSize + TagSize), whole.AsSpan(NonceSize, TagSize), name);
        return whole;
    }

    protected override byte[] Unprotect(byte[] secret, byte[] name)
    {
        ArgumentNullException.ThrowIfNull(secret);
        return Decrypt(_key, secret, name);
    }

    private static byte[] Decrypt(byte[] key, byte[] secret, byte[] name)
    {
        if (secret.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("It is too short");
        }

        var plain = new byte[secret.Length - NonceSize - TagSize];
        using var cipher = new AesGcm(key, TagSize);
        cipher.Decrypt(secret.AsSpan(0, NonceSize), secret.AsSpan(NonceSize + TagSize), secret.AsSpan(NonceSize, TagSize), plain, name);
        return plain;
    }

    [JsonSerializable(typeof(Dictionary<string, string>))]
    private sealed partial class Json : JsonSerializerContext;

    /// <summary>
    /// For when nothing is saved yet. The first password has the keychain asked, on another thread, as macOS
    /// can want its password first. Until it answers, passwords are kept here, and AppleCat goes on.
    /// </summary>
    /// <param name="isAtOnce">Whoever keeps one waits for the keychain on a thread of their own, and has to know how it went.</param>
    private sealed class LateSecrets(Func<ISecretStore> open, bool isAtOnce) : ISecretStore
    {
        private readonly Lock _lock = new();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _waiting = new();
        private volatile ISecretStore? _real;
        private volatile string? _problem;
        private volatile bool _isAsking;

        /// <summary>The keychain is being asked, until this is over.</summary>
        public event Action<Task>? Asked;

        /// <summary>What was asked of the keychain last.</summary>
        public Task Asking { get; private set; } = Task.CompletedTask;

        public string? Problem => _real is { } real ? real.Problem : _problem;

        public IReadOnlyCollection<string> Names => _real?.Names ?? [.. _waiting.Keys];

        public string? Find(string name) => _real is { } real ? real.Find(name) : _waiting.GetValueOrDefault(name);

        /// <summary>The file was read before, and has none.</summary>
        public bool MayHave(string name) => _real?.MayHave(name) ?? _waiting.ContainsKey(name);

        /// <summary>One that is on its way counts. If it isn't kept after all, <see cref="Problem"/> tells.</summary>
        public bool IsKept(string name) => _real?.IsKept(name) ?? (_isAsking && _waiting.ContainsKey(name));

        public void Keep(string name, string? value)
        {
            Task asking;
            lock (_lock)
            {
                if (_real is { } real)
                {
                    real.Keep(name, value);
                    return;
                }

                if (string.IsNullOrEmpty(value))
                {
                    _waiting.TryRemove(name, out _);
                    return;
                }

                // After a no, only another password is a reason to ask again.
                var isNew = _waiting.GetValueOrDefault(name) != value;
                _waiting[name] = value;
                if (isAtOnce && _problem is null)
                {
                    Open();
                }

                if (isAtOnce || _isAsking || !isNew)
                {
                    return;
                }

                _isAsking = true;
                Asking = asking = Task.Run(Open);
            }

            Asked?.Invoke(asking);
        }

        private void Open()
        {
            ISecretStore secrets;
            try
            {
                secrets = open();
            }
#pragma warning disable CA1031 // Nobody else would tell the user.
            catch (Exception e)
#pragma warning restore CA1031
            {
                ErrorLog.Write(e);
                secrets = new ForgetfulSecrets($"Passwords can't be saved ({e.Message}), so they are forgotten when AppleCat closes");
            }

            lock (_lock)
            {
                if (secrets is ForgetfulSecrets)
                {
                    _problem = secrets.Problem + (isAtOnce ? "" : ". Saving another one asks the keychain again, and then keeps them all");
                }
                else
                {
                    foreach (var (name, value) in _waiting)
                    {
                        secrets.Keep(name, value);
                    }

                    _real = secrets;
                }

                _isAsking = false;
            }
        }
    }

    /// <summary>For when the keychain can't be used. Nothing is written anywhere.</summary>
    private sealed class ForgetfulSecrets(string problem) : ISecretStore
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _secrets = new();

        /// <summary>None were saved before. Otherwise there are some that can't be read now, and nobody can tell which.</summary>
        public bool HasNone { get; init; }

        /// <summary>The keychain didn't answer, or said no.</summary>
        public bool IsUnreachable { get; init; }

        public string? Problem => problem;

        public IReadOnlyCollection<string> Names => [.. _secrets.Keys];

        public string? Find(string name) => _secrets.GetValueOrDefault(name);

        public bool MayHave(string name) => !HasNone || _secrets.ContainsKey(name);

        public bool IsKept(string name) => false;

        public void Keep(string name, string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                _secrets.TryRemove(name, out _);
            }
            else
            {
                _secrets[name] = value;
            }
        }
    }
}
