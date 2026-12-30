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
            using (var answered = new CancellationTokenSource())
            {
                if (await Task.WhenAny(opening, Task.Delay(Unsaid, clock, answered.Token)) != opening)
                {
                    waits();
                }

                await answered.CancelAsync();
            }

            var secrets = await opening;
            if (!MacSecrets.CanAskAgain(secrets) || !triesAgain(secrets.Problem!))
            {
                return secrets;
            }
        }
    }
}
