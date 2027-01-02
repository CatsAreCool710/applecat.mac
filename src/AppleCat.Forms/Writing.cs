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
using System.Runtime.CompilerServices;
using AppleCat.Core;
using AppleCat.Irc.Session;
using AppleCat.Irc.Text;

namespace AppleCat.Forms;

/// <summary>The control that messages are typed in. Places are counted as .NET counts letters.</summary>
public interface ITextBox
{
    string Text { get; }

    int Caret { get; }

    /// <summary>What is selected, or an empty part at the caret.</summary>
    (int Start, int Length) Selection { get; }

    /// <summary>Puts other text there. This isn't typing, so nobody should hear what was there before.</summary>
    void Put(string text, int caret);

    /// <summary>
    /// Reads what was just put there, as far as the screen reader doesn't do that by itself. It is what the
    /// user wrote, so it isn't an answer: nothing shows it, keeps it or hands it to scripts.
    /// </summary>
    /// <param name="waits">Something more important is said in a moment, and this comes after it.</param>
    void Read(string text, bool waits = false);
}

/// <summary>The words to check when writing a message.</summary>
public sealed class SpellingCheck
{
    private readonly Func<Conversation?> _where;
    private readonly string _text;
    private readonly int _from;
    private HashSet<string>? _names;
    private string? _channel;

    public SpellingCheck(Preferences preferences, Func<Conversation?> where, string text)
    {
        ArgumentNullException.ThrowIfNull(where);
        ArgumentNullException.ThrowIfNull(text);
        (_where, _text) = (where, text);
        if (Commands.IsCommand(text, preferences))
        {
            // In an action the words after /me are part of the message.
            _from = text.AsSpan(1).StartsWith("me ", StringComparison.OrdinalIgnoreCase) ? 4 : text.Length;
        }
    }

    public bool HasWords => _from < _text.Length;

    /// <summary>What the dictionary marked wrong, except names. Count places as .NET does.</summary>
    public bool Includes(int start, int length)
    {
        if (start < _from || length <= 0 || start > _text.Length - length)
        {
            return false;
        }

        // Look up the people at most once in a pass, and only if the dictionary found a mistake.
        _names ??= Names();
        var word = _text.Substring(start, length);
        if (IsName(word))
        {
            return false;
        }

        return word.Length <= 2 || word[^2] is not ('\'' or '\u2019') || word[^1] is not ('s' or 'S') || !IsName(word[..^2]);

        // The Mac can give us the word in #cats without the #.
        bool IsName(string name) => _names.Contains(name) || (start > 0 && _channel is { Length: > 1 }
            && _text[start - 1] == _channel[0] && _names.Comparer.Equals(name, _channel[1..]));
    }

    private HashSet<string> Names()
    {
        if (_where() is not { } where)
        {
            return [];
        }

        _channel = where.Kind == ConversationKind.Channel ? where.Name : null;
        var names = new HashSet<string>(where.Network.Names) { where.Network.Nick, where.Name };
        foreach (var person in where.People)
        {
            names.Add(person.Nick);
        }

        return names;
    }
}

/// <summary>
/// What happens in the message box, whatever it is made of: sending, completing with Tab, what was
/// sent before, emoji and telling others that the user is typing. Each conversation keeps its own text.
/// </summary>
public sealed class Writing(ChatApp app, IDialogs dialogs, ITextBox box)
{
    /// <summary>What was pasted of the text that each conversation has waiting, in whichever window it was written.</summary>
    private static readonly ConditionalWeakTable<Conversation, PastedText.Kept> _drafts = [];

    private readonly PastedText _pasted = new();
    private readonly Dictionary<int, PastedText.Kept> _changed = [];
    private Conversation? _conversation;
    private Completion? _completion;
    private (string Text, int Caret)? _noMatchAt;
    private int _back;

    /// <summary>The command that was typed while there was no network at all, for Up.</summary>
    private string? _nowhere;
    private TypingState _told = TypingState.Done;
    private long _typedAt;

    /// <summary>Something is about to be sent. What it does comes before <see cref="Sent"/>.</summary>
    public event Action? Sending;

    /// <summary>Something was sent, in the conversation that is still shown.</summary>
    public event Action? Sent;

    /// <summary>When a command was sent last.</summary>
    private long? _commandedAt;

    /// <summary>A command was sent a moment ago, so what is answered now is most likely about it.</summary>
    public bool WasCommanded => _commandedAt is { } at && Stopwatch.GetElapsedTime(at) < TimeSpan.FromSeconds(15);

    /// <summary>What can come next, to be shown beside the box.</summary>
    public Suggestions Suggestions { get; } = new(app);

    public SpellingCheck SpellingFor(string text) => new(app.Preferences, () => _conversation, text);

    /// <summary>What the suggestions are for.</summary>
    private (string Text, int Caret) _suggestedFor;

    /// <summary>A pane has gone away, or is about to show a different conversation.</summary>
    public void Stop()
    {
        if (_conversation is { } old)
        {
            old.TextWaiting -= TakeWaiting;
        }
    }

    public void Show(Conversation? conversation)
    {
        Stop();
        if (conversation is not null)
        {
            conversation.TextWaiting += TakeWaiting;
        }

        if (_conversation is { } other && conversation is not null && conversation != other && conversation.Buffer == other.Buffer)
        {
            // Another channel to type to, with the same messages above. What is written goes there then.
            Tell(TypingState.Done);
            other.Draft = "";
            _drafts.Remove(other);
            _conversation = conversation;
            var before = box.Text;
            if (conversation.Draft is { Length: > 0 } waiting)
            {
                if (box.Text.Length == 0)
                {
                    PutBack(waiting, _drafts.TryGetValue(conversation, out var saved) ? saved : PastedText.Kept.Unknown(waiting));
                }
                else
                {
                    Add(waiting);
                }

                conversation.Draft = "";
            }

            TakeWaiting();
            if (box.Text != before)
            {
                box.Read(box.Text, waits: true);
            }
            return;
        }

        Keep();
        _conversation = conversation;
        _back = 0;
        _changed.Clear();
        PutBack(conversation?.Draft ?? "", conversation is null ? PastedText.Kept.Nothing
            : _drafts.TryGetValue(conversation, out var kept) ? kept : PastedText.Kept.Unknown(conversation.Draft));
        TakeWaiting();
        if (box.Text.Length > 0)
        {
            box.Read(box.Text, waits: true);
        }
    }

    /// <summary>Something can wait for this one alone, such as the link of an upload, while another of the same buffer is typed to.</summary>
    private void TakeWaiting()
    {
        if (_conversation?.TakeWaiting() is { Length: > 0 } waiting)
        {
            Add(waiting);
        }
    }

    private void Add(string waiting)
    {
        var text = Appended(box.Text, waiting);
        Put(text, box.Text.Length == 0 ? text.Length : box.Caret);
        _completion = null;
    }

    /// <summary>Leaves the text that was already there, including any spaces at the end.</summary>
    public static string Appended(string text, string more)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length == 0 || char.IsWhiteSpace(text[^1]) ? text + more : $"{text} {more}";
    }

    /// <summary>Puts a link after the text of the conversation where the upload began.</summary>
    public static void AddTo(Conversation where, string text)
    {
        ArgumentNullException.ThrowIfNull(where);
        where.Give(Appended(where.TakeWaiting(), text + " "));
    }

    /// <summary>Keeps what was typed with its conversation.</summary>
    public void Keep()
    {
        if (_conversation is { } old)
        {
            old.Draft = box.Text;
            _drafts.AddOrUpdate(old, Kept());
            Tell(TypingState.Done);
        }
    }

    /// <summary>The user changed the text.</summary>
    /// <param name="isTyped">By a single letter, and not by pasting or deleting.</param>
    public void Changed(bool isTyped)
    {
        _completion = null;
        Follow();
        if (isTyped && app.Preferences.WritesEmoji && _conversation is { } here && !Commands.HasSecret(app, here, box.Text)
            && Emoji.Finish(box.Text, box.Caret, app.Preferences.SkinTone) is { } finished)
        {
            Put(finished.Text, finished.Caret);
            app.Announcer.Answer(finished.Emoji.Name);
        }

        _suggestedFor = (box.Text, box.Caret);
        Suggestions.Show(app.Preferences.ShowsSuggestions && _conversation is { } open ? Completion.Suggest(open, box.Text, box.Caret) : null);
        Tell(box.Text.Length == 0 || IsCommand(box.Text) ? TypingState.Done : TypingState.Active);
    }

    /// <summary>To be called when the caret moved. What was suggested is for where it was.</summary>
    public void Moved()
    {
        if (Suggestions.IsOpen && _suggestedFor != (box.Text, box.Caret))
        {
            Suggestions.Hide();
        }
    }

    /// <summary>Puts a suggestion in: the one given, or else the chosen or first one. Tab goes on to the next from there.</summary>
    public bool TakeSuggestion(int? index = null)
    {
        if (Suggestions.Shown is not { } shown)
        {
            return false;
        }

        shown.Choose(index ?? Math.Max(0, Suggestions.Chosen));
        Put(shown.Text, shown.Caret, isFinished: true);
        _completion = shown;
        app.Announcer.Answer(shown.Chosen);
        return true;
    }

    /// <summary>
    /// Enter was pressed. It uses the suggestion that the arrows went to. Without one it sends, unless the
    /// user has it use the first, and that is more than what is there already.
    /// </summary>
    public bool EnterTakesSuggestion()
    {
        if (Suggestions.Shown is not { } shown)
        {
            return false;
        }

        if (Suggestions.Chosen < 0)
        {
            if (!app.Preferences.EnterTakesSuggestion)
            {
                return false;
            }

            shown.Choose(0);
            if (shown.Text.TrimEnd() == box.Text.TrimEnd())
            {
                return false;
            }
        }

        return TakeSuggestion();
    }

    /// <summary>To be called when something came from the clipboard or was dropped here, and it is in the text from one place to another.</summary>
    public void WasPasted(int start, int end)
    {
        Follow();
        _pasted.Add(start, end);
    }

    /// <summary>The same where nobody says from where to where: all that is new was pasted. To be called before <see cref="Changed"/>.</summary>
    public void WasPasted()
    {
        var (start, end) = _pasted.Follow(box.Text, box.Caret);
        _pasted.Add(start, end);
    }

    /// <summary>To be called when something was undone or done again, before <see cref="Changed"/>.</summary>
    public void WasBroughtBack() => _pasted.BringBack(box.Text, box.Caret);

    /// <summary>Whatever is new in the box and wasn't pasted, was typed.</summary>
    private void Follow() => _pasted.Follow(box.Text, box.Caret);

    /// <summary>What is in the box now, with what was pasted of it.</summary>
    private PastedText.Kept Kept()
    {
        Follow();
        return _pasted.Now;
    }

    /// <summary>To be called every second or so.</summary>
    public void Tick()
    {
        if (_told == TypingState.Active && Stopwatch.GetElapsedTime(_typedAt) > TimeSpan.FromSeconds(5))
        {
            Tell(TypingState.Paused);
        }
    }

    /// <summary>Puts something else in the box, with the caret at its end.</summary>
    public void Put(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Put(text, text.Length);
        _completion = null;
    }

    /// <summary>What the user didn't type needs no suggestions.</summary>
    /// <param name="isFinished">It is the rest of what was there, as with Tab.</param>
    private void Put(string text, int caret, bool isFinished = false)
    {
        Suggestions.Hide();
        Follow();
        box.Put(text, caret);
        _pasted.Follow(text, caret, isFinished);

        // The box can't undo past this.
        _pasted.Forget();
    }

    /// <summary>Puts a text in the box that was kept, or one that was made from it.</summary>
    private void PutBack(string text, PastedText.Kept kept)
    {
        Suggestions.Hide();
        _completion = null;
        box.Put(text, text.Length);
        _pasted.Start(kept);
        _pasted.Follow(text, text.Length);
        _pasted.Forget();
    }

    /// <summary>Sends what is in the box.</summary>
    public async Task SendAsync()
    {
        var text = box.Text;
        if (text.Trim().Length == 0)
        {
            return;
        }

        // Without a conversation open there is still much to do, such as adding a network.
        if ((_conversation ?? (IsCommand(text) ? app.Networks.FirstOrDefault()?.Server : null)) is not { } here)
        {
            app.Announcer.Answer("Connect to a network first");
            if (IsCommand(text))
            {
                // As anywhere else, it leaves the box, and Up brings it back.
                _nowhere = Commands.HasSecret(text) ? null : text;
                Put("");
            }

            return;
        }

        // It stays in the box until all is answered.
        var kept = Kept();
        if (IsCommand(text) && _pasted.HasFirstWord && app.Preferences.AsksAboutPastedCommands)
        {
            switch (await dialogs.ChooseAsync("Pasted command", $"{(_pasted.IsOld ? "This command was left here before, and may be pasted" : "You pasted this command")}:\n\n{Wording.Shorten(text, 300)}", "_Run it", "_Send it as a message"))
            {
                case true:
                    break;
                case false:
                    text = text[0] == '/' ? "/" + text : "/say " + text;
                    break;
                default:
                    return;
            }
        }

        if (PasteGuard.Asks(here, text) is { } count)
        {
            if (PasteGuard.Usual(here, text) is not { } choice)
            {
                var choices = PasteGuard.Choices(here, text);
                if (await dialogs.PickAsync(PasteGuard.Question(here, text, count), "_How", [.. choices.Select(c => c.Text)]) is not { } picked)
                {
                    return;
                }

                choice = choices[picked].Choice;
            }

            switch (choice)
            {
                case PasteChoice.Upload or PasteChoice.Site:
                    await UploadAsync(here, text, choice, kept);
                    return;
                case PasteChoice.InOneLine:
                    text = Uploads.JoinLines(text);
                    break;
            }
        }

        // Gone at once, so that what is typed next isn't mixed with it. While a question was open,
        // another conversation can have come up, and its text stays.
        var replyTo = here.ReplyingTo;
        Sending?.Invoke();
        if (IsAt(here))
        {
            Put("");
            _back = 0;
            _changed.Clear();
        }
        else
        {
            Leave(here, "", PastedText.Kept.Nothing);
        }

        _commandedAt = IsCommand(text) ? Stopwatch.GetTimestamp() : null;
        _told = TypingState.Done; // The message itself says so.
        app.WasSent(here, text);
        var isDone = false;
        try
        {
            isDone = await Commands.TypedAsync(app, here, text, replyTo);
        }
        finally
        {
            // A message that couldn't be sent comes back, unless something else is there by now. A
            // command doesn't: what was wrong is told, and Up brings it back to be mended.
            isDone |= IsCommand(text);
            if (!isDone && IsAt(here) && box.Text.Length == 0)
            {
                PutBack(text, kept);
            }
            else if (!isDone && !IsAt(here) && here.Draft.Length == 0)
            {
                Leave(here, text, kept);
            }
        }

        if (isDone)
        {
            if (here.ReplyingTo == replyTo && !IsCommand(text))
            {
                here.ReplyingTo = null;
            }

            // A command can have gone to another conversation, where nothing was written yet.
            if (IsAt(here))
            {
                Sent?.Invoke();
            }
        }
    }

    /// <summary>Tab, or Shift+Tab with -1. False when the key should do what it does elsewhere.</summary>
    public bool Complete(int by)
    {
        if (!app.Preferences.TabCompletes || _conversation is null || box.Selection.Length > 0)
        {
            return false;
        }

        // Going on with the last one only counts while the caret is still where that put it.
        var here = (box.Text, box.Caret);
        var known = _completion is { } last && last.Text == here.Text && last.Caret == here.Caret ? last : null;
        if ((known is null && by < 0) || _noMatchAt == here)
        {
            // Or the user has heard that there is nothing, and wants to leave.
            (_noMatchAt, _completion) = (null, null);
            return false;
        }

        var wasFinished = known is not null;
        known = known is null ? Completion.Start(_conversation, here.Text, here.Caret) : known.HasNext ? Completion.Start(_conversation, here.Text, here.Caret) : known.Count == 1 ? null : known;
        if (known is null)
        {
            // Nothing to finish. After a word, or what Tab finished, that is said once, and the next Tab goes on
            // as it always does.
            _completion = null;
            if (by < 0 || here.Caret == 0 || (!wasFinished && char.IsWhiteSpace(here.Text[here.Caret - 1])))
            {
                return false;
            }

            _noMatchAt = here;
            app.Announcer.Answer(wasFinished ? "No more matches" : "No match");
            return true;
        }

        known.Move(by);
        Put(known.Text, known.Caret, isFinished: true);
        (_completion, _noMatchAt) = (known, null);
        app.Announcer.Answer(known.Chosen);
        return true;
    }

    /// <summary>Another conversation is open by now, so this one gets its text when it is opened again.</summary>
    private static void Leave(Conversation where, string text, PastedText.Kept kept)
    {
        where.Draft = text;
        _drafts.AddOrUpdate(where, kept);
    }

    /// <summary>Sends a long text as a file. When that didn't work, it comes back or waits for the Up key.</summary>
    private async Task UploadAsync(Conversation here, string text, PasteChoice where, PastedText.Kept kept)
    {
        if (IsAt(here))
        {
            Put("");
        }
        else
        {
            Leave(here, "", PastedText.Kept.Nothing);
        }

        await SendLongAsync(here, text, where, () => Restore(here, text, kept));
    }

    /// <summary>The text comes back after a failure, even one while handling the answer.</summary>
    public static async Task SendLongAsync(Conversation here, string text, PasteChoice where, Action restore)
    {
        ArgumentNullException.ThrowIfNull(here);
        ArgumentNullException.ThrowIfNull(restore);
        var uploads = here.Network.App.Uploads;
        var sent = false;
        try
        {
            sent = await (where == PasteChoice.Site ? uploads.PasteAsync(here, text) : uploads.SendTextAsync(here, text));
        }
        finally
        {
            if (!sent)
            {
                restore();
            }
        }
    }

    /// <summary>Asks when files, uploads or direct chats would be cut off. False to stay open.</summary>
    public static async Task<bool> MayLeaveAsync(ChatApp app, Func<string, Task<bool>> ask)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(ask);
        return app.WhatClosingCutsOff() is not { } question || await ask(question);
    }

    private void Restore(Conversation here, string text, PastedText.Kept kept)
    {
        if (IsAt(here) && box.Text.Length == 0)
        {
            PutBack(text, kept);
        }
        else if (!IsAt(here) && !here.IsClosed && here.Draft.Length == 0)
        {
            Leave(here, text, kept);
        }
        else
        {
            // Something else was begun there meanwhile.
            app.KeepUnsent(here, text);
        }
    }

    /// <summary>Goes through what was sent before: 1 for older, -1 for newer. False when there is no more.</summary>
    public bool GoBack(int by)
    {
        if (app.Networks.Count == 0)
        {
            if (by != 1 || _nowhere is not { } last || box.Text == last)
            {
                return false;
            }

            PutBack(last, new(last, []));
            box.Read(last);
            return true;
        }

        if (_conversation is null || app.SentFrom(_conversation) is not { Count: > 0 } sent || _back + by < 0 || _back + by > sent.Count)
        {
            return false;
        }

        // What was changed on the way is still there on the way back.
        _changed[_back] = Kept();
        _back += by;
        var there = _changed.GetValueOrDefault(_back) ?? new(_back == 0 ? "" : sent[^_back], []);
        PutBack(there.Text, there);
        box.Read(box.Text);
        return true;
    }

    /// <summary>Puts a nick or channel at the caret, with spaces around it where they are needed.</summary>
    public void InsertName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var (before, _, after) = Parts();
        if (before.Length == 0 && !IsCommand(name) && _conversation?.Network.Rules.IsChannel(name) != true)
        {
            name += app.Preferences.NickSuffix is { Length: > 0 } suffix ? suffix : ":";
        }
        else if (before.Length > 0 && !char.IsWhiteSpace(before[^1]))
        {
            name = " " + name;
        }

        name += after.StartsWith(' ') ? "" : " ";
        Put(before + name + after, before.Length + name.Length);
        box.Read(name.Trim());
    }

    /// <summary>Puts text at the caret as it is, but apart from the words around it.</summary>
    public void InsertText(string text)
    {
        var (before, selected, after) = Parts();
        text = (before.Length > 0 && !char.IsWhiteSpace(before[^1]) ? " " : "") + text + " ";
        Put(before + text + selected + after, before.Length + text.Length);
        box.Read(text.Trim());
    }

    /// <summary>Goes on with what was typed elsewhere, as if it had been typed here.</summary>
    public void GoOnWith(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var (before, _, after) = Parts();
        Put(before + text + after, before.Length + text.Length);
        if (text.Length > 1)
        {
            box.Read(text.Trim());
        }

        Changed(isTyped: true);
    }

    /// <summary>
    /// Puts a formatting code at the caret, or around what is selected. A selection that has the code
    /// around it already loses it.
    /// </summary>
    public void Format(char code, string name, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var (before, selected, after) = Parts();
        string text;
        var isOff = false;
        if (selected.Length == 0)
        {
            text = code + value + (value.Length > 0 ? Apart(after) : "");

            // The same code again ends it, unless plain text did that before.
            isOff = "\u0002\u001d\u001f\u001e\u0011\u0016".Contains(code, StringComparison.Ordinal) && before[(before.LastIndexOf('\u000f') + 1)..].Count(l => l == code) % 2 == 1;
        }
        else if (value.Length == 0 && Without(selected, code) is { } plain)
        {
            (text, isOff) = (plain, true);
        }
        else
        {
            // A color ends with its code alone, and the others with the same code again.
            text = code + value + (value.Length > 0 ? Apart(selected) : "") + selected + code + (value.Length > 0 ? Apart(after) : "");
        }

        Put(before + text + after, before.Length + text.Length);
        app.Announcer.Answer(isOff ? name + " off" : name);
    }

    /// <summary>Says how the next letter will look, also just after a code that begins or ends something.</summary>
    public void SayFormatting()
    {
        const char Letter = '\ufffc';
        var said = Wording.DescribeFormatting(box.Text[..box.Caret] + Letter);
        var style = said[(said.LastIndexOf(Letter) + 1)..].Trim();
        app.Announcer.Answer(style.Length == 0 ? "Plain text" : style);
    }

    /// <summary>How text looks that is typed at the caret, or how all of what is selected looks.</summary>
    public TextStyle StyleNow
    {
        get
        {
            var (before, selected, _) = Parts();
            if (FormattedText.Strip(selected).Length == 0)
            {
                // The letter stands for what is typed next.
                return FormattedText.Parse(before + selected + "x")[^1].Style;
            }

            var skipped = FormattedText.Strip(before).Length;
            TextStyle? all = null;
            foreach (var span in FormattedText.Parse(before + selected))
            {
                skipped -= span.Text.Length;
                if (skipped < 0)
                {
                    all = all is not { } its ? span.Style : new(its.Bold && span.Style.Bold, its.Italic && span.Style.Italic, its.Underline && span.Style.Underline,
                        its.Strikethrough && span.Style.Strikethrough, its.Monospace && span.Style.Monospace, its.Reversed && span.Style.Reversed);
                }
            }

            return all ?? default;
        }
    }

    /// <summary>Two codes that do nothing together, where what follows a color would be read as a part of it.</summary>
    private static string Apart(string next) => next.Length > 0 && (char.IsAsciiHexDigit(next[0]) || next[0] == ',') ? "\u0002\u0002" : "";

    /// <summary>A text without a code that is on both its ends, among others there. Null when it isn't.</summary>
    private static string? Without(string text, char code)
    {
        static bool IsStyle(char c) => c is '\u0002' or '\u0011' or '\u0016' or '\u001d' or '\u001e' or '\u001f';
        var (first, last) = (0, text.Length - 1);
        while (first < text.Length && IsStyle(text[first]) && text[first] != code)
        {
            first++;
        }

        while (last > first && IsStyle(text[last]) && text[last] != code)
        {
            last--;
        }

        return last > first && text[first] == code && text[last] == code ? text[..first] + text[(first + 1)..last] + text[(last + 1)..] : null;
    }

    private bool IsCommand(string text) => Commands.IsCommand(text, app.Preferences);

    private bool IsAt(Conversation where) => _conversation is null || _conversation == where;

    private (string Before, string Selected, string After) Parts()
    {
        var (start, length) = box.Selection;
        return (box.Text[..start], box.Text.Substring(start, length), box.Text[(start + length)..]);
    }

    private void Tell(TypingState state)
    {
        _typedAt = Stopwatch.GetTimestamp();

        // The library keeps "typing" from going out too often.
        if (_conversation is not { } here || (state == _told && state != TypingState.Active) || (state == TypingState.Paused && _told == TypingState.Done))
        {
            return;
        }

        _told = state;
        _ = here.Network.TypingAsync(here, state);
    }
}
