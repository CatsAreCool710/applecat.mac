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
using AppleCat.Irc.Session;

namespace AppleCat.Forms;

/// <summary>Makes an account on a network, with the server itself or with NickServ, and has AppleCat log in to it.</summary>
public static class AccountPages
{
    private const int LongestPassword = 300;

    private static string? WhyNot(string password) => password.Length == 0 ? "Type a password"
        : password.Any(char.IsWhiteSpace) ? "A password can't have spaces in it" : password.Length > LongestPassword ? "That password is too long" : null;

    public static async Task RegisterAsync(IDialogs dialogs, ChatNetwork network)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(network);
        var isByServer = network.MakesAccounts;
        var title = $"Register an account on {network.Title}";
        TextField account = new("_Account name", network.Nick) { WhyNot = Parts.Word };
        TextField email = new(isByServer ? "_Email (some networks need one)" : "_Email (most networks need one)", "");
        TextField password = new("_Password", "") { IsSecret = true, WhyNot = WhyNot };
        if (!isByServer)
        {
            if (await dialogs.AskFieldsAsync(title, $"NickServ registers an account for your nick, {Field.Escape(network.Nick)}. AppleCat logs in to it from then on.", email, password))
            {
                dialogs.Say(await network.AskNickServForAccountAsync(email.Trimmed, password.Value)
                    ? "Sent. NickServ answers with a notice, which says what to do next" : "There is no connection");
            }

            return;
        }

        if (!await dialogs.AskFieldsAsync(title, "AppleCat logs in to the account from then on.", account, email, password))
        {
            return;
        }

        dialogs.Say("Registering");
        var answer = await network.MakeAccountAsync(account.Trimmed, email.Trimmed, password.Value);
        while (answer.NeedsCode)
        {
            TextField code = new("_Code you were sent", "") { WhyNot = Parts.Word };
            if (!await dialogs.AskFieldsAsync("Verify your account", Field.Escape(answer.Text), code))
            {
                return;
            }

            answer = await network.VerifyAccountAsync(account.Trimmed, code.Trimmed);
            if (!answer.IsDone && !answer.NeedsCode)
            {
                // A wrong code can be typed again.
                answer = answer with { NeedsCode = true };
            }
        }

        if (answer.IsDone)
        {
            network.KeepLogin(account.Trimmed, password.Value);
        }

        await dialogs.TellAsync(answer.IsDone ? $"The account {account.Trimmed} is yours. AppleCat logs in to it from now on." : answer.Text.TrimEnd('.') + ".");
    }
}

/// <summary>What keeps a conversation secret. It is all done with commands, which say what came of it.</summary>
public static class EncryptionPages
{
    public static async Task ShowAsync(IDialogs dialogs, Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(conversation);
        string? command = null;
        await dialogs.ShowAsync(own =>
        {
            Pages? pages = null;
            void Do(string what)
            {
                command = what;
                pages!.Close();
            }

            return pages = Pages.Reading($"Encryption of {conversation.Name}", f =>
            {
                if (conversation.Kind == ConversationKind.Chat && Otr.IsAvailable)
                {
                    AddOtr(f, own, conversation, Do);
                }

                var hasKey = conversation.Network.Fish.Has(conversation.Name);
                var key = f.Secret(hasKey ? "New _FiSH key" : "_FiSH key", "");
                var change = new ButtonAction(hasKey ? "Change _key" : "Encrypt with _key", async () =>
                {
                    if (key.Value.Length == 0)
                    {
                        await own.RefuseAsync(pages!, key, "Type the key first.");
                    }
                    else
                    {
                        Do($"/setkey {conversation.Name} {key.Value}");
                    }
                });
                f.Buttons(hasKey ? [change, new ButtonAction("Forget ke_y", () => Do("/delkey " + conversation.Name))] : [change]);
            });
        });
        if (command is not null)
        {
            await Commands.TypedAsync(conversation.Network.App, conversation, command);
        }
    }

    private static void AddOtr(Form f, IDialogs dialogs, Conversation conversation, Action<string> act)
    {
        var otr = conversation.Network.Otr;
        var nick = conversation.Name;
        var state = otr.StateOf(nick);
        var question = otr.QuestionOf(nick);
        f.Reading("_Off-the-Record", Commands.OtrInfo(conversation.Network, nick).Replace(". ", ".\n", StringComparison.Ordinal)
            + (question is null ? "" : question.Length > 0 ? $"\n{nick} asks: {question}" : $"\n{nick} asks for a secret that you both know"));
        List<ButtonAction> buttons = [];
        if (state is OtrState.Off or OtrState.Ended)
        {
            buttons.Add(new("_Start Off-the-Record", () => act("/otr init")));
        }

        if (state != OtrState.Off)
        {
            buttons.Add(new("_End Off-the-Record", () => act("/otr finish")));
        }

        if (state == OtrState.On)
        {
            if (question is not null)
            {
                buttons.Add(new("_Answer…", async () =>
                {
                    if (await dialogs.AskAsync("Answer " + nick, question.Length > 0 ? "_Answer to: " + Field.Escape(question) : "_Secret that you both know") is { Length: > 0 } answer)
                    {
                        act("/otr auth " + answer);
                    }
                }));
            }

            buttons.Add(new("_Verify with a question…", async () =>
            {
                if (await dialogs.AskAsync("Verify " + nick, "_Question that only the two of you can answer", "", "_Answer") is { First: { Length: > 0 } asked, Second: { Length: > 0 } answer })
                {
                    act($"/otr authq {asked.Replace("?", "", StringComparison.Ordinal).Trim()}? {answer}");
                }
            }));
            var isVerified = otr.KeyOf(nick) is { IsVerified: true };
            buttons.Add(new(isVerified ? "Re_move verification" : "_Mark key as verified", () => act(isVerified ? "/otr distrust" : "/otr trust")));
        }

        f.Buttons([.. buttons]);
    }
}
