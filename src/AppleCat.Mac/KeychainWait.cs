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
using AppleCat.Core;

namespace AppleCat.Mac;

/// <summary>
/// Opens the saved passwords at the start without holding up AppleCat. macOS can ask the user about the keychain first,
/// and AppleCat has to be able to say what it waits for meanwhile.
/// </summary>
internal static class KeychainWait
{
    public const string Waiting = "Waiting for the keychain";
    public const string Why = "macOS may ask whether AppleCat's key may be used, or want the password of the keychain.";

    /// <summary>For so long nothing is said. Usually the answer is there sooner.</summary>
    internal static readonly TimeSpan Unsaid = TimeSpan.FromSeconds(1);

    /// <param name="open">Opens them, on another thread. Each time it asks the keychain again.</param>
    /// <param name="waits">Tells the user what AppleCat waits for. Called once for each time that it takes long.</param>
    /// <param name="triesAgain">Asks whether to ask the keychain again, with the reason why it didn't give the key.</param>
    public static async Task<ISecretStore> OpenAsync(Func<ISecretStore> open, Action waits, Func<string, bool> triesAgain, TimeProvider clock)
    {
        while (true)
        {
            var opening = Task.Run(open);
            if (await TakesLongAsync(opening, clock))
            {
                waits();
            }

            var secrets = await opening;
            if (!MacSecrets.CanAskAgain(secrets) || !triesAgain(secrets.Problem!))
            {
                return secrets;
            }
        }
    }

    /// <summary>Tells the user what AppleCat waits for while the first password is saved, when that takes long.</summary>
    /// <param name="opening">Over when the keychain has answered.</param>
    /// <param name="problem">Why the password wasn't saved, or null. That is told elsewhere.</param>
    public static async Task TellAsync(Task opening, Func<string?> problem, Action<string> tell, TimeProvider clock)
    {
        if (await TakesLongAsync(opening, clock))
        {
            tell($"{Waiting}. {Why} Your password is saved when that is answered");
            await opening;
            if (problem() is null)
            {
                tell("Your password is saved");
            }
        }
    }

    private static async Task<bool> TakesLongAsync(Task opening, TimeProvider clock)
    {
        using var answered = new CancellationTokenSource();
        var isLong = await Task.WhenAny(opening, Task.Delay(Unsaid, clock, answered.Token)) != opening;
        await answered.CancelAsync();
        return isLong;
    }
}
