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
using AppleCat.Core;
using Security;

namespace AppleCat.Mac;

/// <summary>
/// Keeps passwords in a file, encrypted with a key that is in the user's keychain. So there is one
/// thing in the keychain that macOS asks about, however many passwords there are.
/// </summary>
internal sealed class MacSecrets : SecretFile
{
    private const string Service = "AppleCat";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    private MacSecrets(string folder, byte[] key)
        : base(folder) => _key = key;

    /// <summary>
    /// Opens the passwords of a data folder. While none is saved, the keychain is left alone: macOS can
    /// ask the user about it, and AppleCat has no window until that is answered.
    /// </summary>
    public static ISecretStore Open(string folder) => File.Exists(Path.Combine(folder, "secrets.json")) ? OpenKey(folder) : new LateSecrets(() => OpenKey(folder));

    private static ISecretStore OpenKey(string folder)
    {
        var account = Path.GetFullPath(folder);
        using var query = new SecRecord(SecKind.GenericPassword) { Service = Service, Account = account };
        using var found = SecKeyChain.QueryAsData(query, false, out var status);
        if (status == SecStatusCode.Success && found?.ToArray() is { Length: 32 } known)
        {
            return new MacSecrets(folder, known);
        }

        if (status is not (SecStatusCode.Success or SecStatusCode.ItemNotFound))
        {
            // Locked, or the user said no. A new key would make what is saved useless.
            return new ForgetfulSecrets($"Your saved passwords can't be reached, because the keychain didn't give their key ({status}). Until it does, new ones are forgotten when AppleCat closes");
        }

        var key = RandomNumberGenerator.GetBytes(32);
        using var data = NSData.FromArray(key);
        using var record = new SecRecord(SecKind.GenericPassword) { Service = Service, Account = account, Label = "AppleCat: key for saved passwords", ValueData = data };
        status = SecKeyChain.Add(record);
        return status == SecStatusCode.Success ? new MacSecrets(folder, key)
            : new ForgetfulSecrets($"The keychain didn't take the key for saved passwords ({status}), so passwords are forgotten when AppleCat closes");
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
        if (secret.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("It is too short");
        }

        var plain = new byte[secret.Length - NonceSize - TagSize];
        using var cipher = new AesGcm(_key, TagSize);
        cipher.Decrypt(secret.AsSpan(0, NonceSize), secret.AsSpan(NonceSize + TagSize), secret.AsSpan(NonceSize, TagSize), plain, name);
        return plain;
    }

    /// <summary>For when nothing is saved yet. The first password opens the real ones.</summary>
    private sealed class LateSecrets(Func<ISecretStore> open) : ISecretStore
    {
        private readonly Lock _lock = new();
        private volatile ISecretStore? _real;

        public string? Problem => _real?.Problem;

        public IReadOnlyCollection<string> Names => _real?.Names ?? [];

        public string? Find(string name) => _real?.Find(name);

        public void Keep(string name, string? value)
        {
            if (_real is null && !string.IsNullOrEmpty(value))
            {
                lock (_lock)
                {
                    _real ??= open();
                }
            }

            _real?.Keep(name, value);
        }
    }

    /// <summary>For when the keychain can't be used. Nothing is written anywhere.</summary>
    private sealed class ForgetfulSecrets(string problem) : ISecretStore
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _secrets = new();

        public string? Problem => problem;

        public IReadOnlyCollection<string> Names => [.. _secrets.Keys];

        public string? Find(string name) => _secrets.GetValueOrDefault(name);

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
