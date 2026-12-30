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
using AppleCat.Forms;
using UniformTypeIdentifiers;

namespace AppleCat.Mac;

/// <summary>Questions that belong to a window. They come down from its top, as sheets.</summary>
internal class WindowDialogs(Func<NSWindow> owner, Action<string> say, Action<string>? show = null) : IDialogs
{
    public bool HasWebPages => true;

    public Task<bool> ShowAsync(Func<IDialogs, Pages> make) => new DialogWindow(Front, say, make, isApart: false).ShowAsync();

    public Task<bool> ShowApartAsync(Func<IDialogs, Pages> make) => new DialogWindow(Front, say, make, isApart: true).ShowAsync();

    /// <summary>What isn't a question has a window of its own.</summary>
    public void Open(Func<IDialogs, Pages> make) => _ = ShowApartAsync(make);

    /// <summary>Something was copied from one of our windows.</summary>
    public static event Action? Copied;

    private NSWindow Front => Views.FrontOf(owner());

    public async Task<bool> AgreesAsync(string question, bool isRisky = false, string yes = "")
    {
        using var alert = Make(question);
        var agree = alert.AddButton(yes.Length > 0 ? Field.Plain(yes) : "Yes");
        var no = alert.AddButton(yes.Length > 0 ? "Cancel" : "No");
        if (isRisky)
        {
            agree.HasDestructiveAction = true;
            if (agree.Title is "Delete" or "Remove" or "Replace" or "Reset" or "Quit anyway")
            {
                alert.AlertStyle = NSAlertStyle.Critical;
            }

            (agree.KeyEquivalent, no.KeyEquivalent) = ("", "\r");
        }
        else
        {
            no.KeyEquivalent = "\u001b";
        }

        // A button has one key, and with a risky question that of No is Return.
        using var escape = Views.OnKey(alert.Window, e =>
        {
            if (!isRisky || KeyNames.From(e) != new KeyChord("Escape", KeyModifiers.None))
            {
                return false;
            }

            no.PerformClick(alert);
            return true;
        });
        return await AskAsync(alert, cancel: 1) == (nint)(long)NSAlertButtonReturn.First;
    }

    public async Task<bool?> AskToSaveAsync(string question)
    {
        using var alert = Make(question);
        alert.AddButton("Save");
        alert.AddButton("Cancel").KeyEquivalent = "\u001b";
        alert.AddButton("Don't Save").HasDestructiveAction = true;
        return await AskAsync(alert, cancel: 1) switch
        {
            (nint)(long)NSAlertButtonReturn.First => true,
            (nint)(long)NSAlertButtonReturn.Third => false,
            _ => null,
        };
    }

    public async Task<bool?> ChooseAsync(string title, string question, string first, string second)
    {
        using var alert = Make(question);

        // Return alone does neither, and nor does Escape.
        alert.AddButton("Cancel");
        alert.AddButton(Field.Plain(second));
        alert.AddButton(Field.Plain(first));
        using var escape = Views.OnKey(alert.Window, e =>
        {
            if (KeyNames.From(e) != new KeyChord("Escape", KeyModifiers.None))
            {
                return false;
            }

            alert.Buttons[0].PerformClick(alert);
            return true;
        });
        return await AskAsync(alert) switch
        {
            (nint)(long)NSAlertButtonReturn.Third => true,
            (nint)(long)NSAlertButtonReturn.Second => false,
            _ => null,
        };
    }

    public async Task TellAsync(string problem)
    {
        using var alert = Make(problem);
        alert.AddButton("OK");
        await AskAsync(alert);
    }

    public string? WhyNotPicture(string file) => Pictures.Backdrops.WhyNot(file);

    public bool ReducesMotion => Moving.IsStill;

    public Task<string?> OpenFileAsync(string title, params string[] types)
    {
        var panel = NSOpenPanel.OpenPanel;
        (panel.CanChooseFiles, panel.CanChooseDirectories, panel.AllowsMultipleSelection) = (true, false, false);
        UTType[] known = [.. types.Select(t => UTType.CreateFromExtension(t.TrimStart('.'))).OfType<UTType>()];
        if (known.Length > 0)
        {
            panel.AllowedContentTypes = known;
        }

        return PickAsync(panel, title);
    }

    public Task<IReadOnlyList<string>> OpenFilesAsync(string title)
    {
        var panel = NSOpenPanel.OpenPanel;
        (panel.CanChooseFiles, panel.CanChooseDirectories, panel.AllowsMultipleSelection) = (true, false, true);
        var answer = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        (panel.Title, panel.Message) = (title, title);
        panel.BeginSheet(Front, result => answer.SetResult(result == (nint)(long)NSModalResponse.OK ? [.. panel.Urls.Select(u => u.Path).OfType<string>()] : []));
        return answer.Task;
    }

    public Task<string?> SaveFileAsync(string title, string name)
    {
        var panel = NSSavePanel.SavePanel;
        panel.NameFieldStringValue = name;
        return PickAsync(panel, title);
    }

    public Task<string?> OpenFolderAsync(string title)
    {
        var panel = NSOpenPanel.OpenPanel;
        (panel.CanChooseFiles, panel.CanChooseDirectories, panel.CanCreateDirectories, panel.AllowsMultipleSelection) = (false, true, true, false);
        return PickAsync(panel, title);
    }

    public Task<KeyChord?> AskKeysAsync(string title)
    {
        var answer = new TaskCompletionSource<KeyChord?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var parent = Front;
        var window = Views.Window(title, 500, Theme.Page.Scale > 1 ? 290 : 180, isResizable: false);
        var text = Views.Label($"{title}\n\nPress the new keys. Escape cancels.");
        IDisposable? listener = null;
        void End(KeyChord? keys)
        {
            if (answer.TrySetResult(keys))
            {
                listener?.Dispose();
                parent.EndSheet(window);
                window.Close();
            }
        }

        window.WindowShouldClose = _ =>
        {
            End(null);
            return false;
        };
        var cancel = Views.Button("Cancel", () => End(null));
        cancel.RefusesFirstResponder = true;
        var body = Views.Column(12);
        body.AddWide(text);
        body.AddArrangedSubview(cancel);
        window.ContentView!.Fill(body, 20);

        listener = Views.OnKey(window, e =>
        {
            if (KeyNames.From(e) is not { } keys)
            {
                // Pass VoiceOver's own keys on in silence.
                const NSEventModifierMask VoiceOver = NSEventModifierMask.ControlKeyMask | NSEventModifierMask.AlternateKeyMask;
                if ((e.ModifierFlags & VoiceOver) != VoiceOver)
                {
                    text.StringValue = "These keys can't be used. Press other keys, or Escape to cancel.";
                    say(text.StringValue);
                }

                return false;
            }

            if (keys == new KeyChord("Escape", KeyModifiers.None))
            {
                End(null);
            }
            else if (keys.Problem is { } problem)
            {
                text.StringValue = problem + ". Press other keys, or Escape to cancel.";
                say(problem);
            }
            else
            {
                End(keys);
            }

            return true;
        });
        Views.Keep(window);
        parent.BeginSheet(window, static _ => { });
        say(text.StringValue);
        return answer.Task;
    }

    public bool HasColorPicker => true;

    public Task<Rgb?> AskColorAsync(string title, Rgb now) => ColorPicker.AskAsync(Front, title, now);

    public void Say(string text)
    {
        show?.Invoke(text);
        say(text);
    }

    public void Copy(string text, string said)
    {
        var board = NSPasteboard.GeneralPasteboard;
        board.ClearContents();
        board.SetStringForType(text, NSPasteboardType.String.GetConstant()!);
        Say(said);
        Copied?.Invoke();
    }

    public bool CopyPicture(ReadOnlyMemory<byte> picture, string said)
    {
        if (Pictures.Read(picture) is not { } image)
        {
            return false;
        }

        var board = NSPasteboard.GeneralPasteboard;
        board.ClearContents();
        if (!board.WriteObjects([image]))
        {
            return false;
        }

        Say(said);
        Copied?.Invoke();
        return true;
    }

    /// <summary>The Finder selects it. What someone sent isn't opened.</summary>
    public void ShowFile(string path)
    {
        if (File.Exists(path))
        {
            NSWorkspace.SharedWorkspace.ActivateFileViewer([NSUrl.CreateFileUrl(path, false, null)]);
        }
        else if (Path.GetDirectoryName(path) is { } folder)
        {
            OpenPath(folder);
        }
    }

    public void Browse(string address)
    {
        // An address comes from others. Only what is on a site or goes to a person is opened, and never a program or a file.
        if (!Uri.TryCreate(address, UriKind.Absolute, out var page) || page.Scheme is not ("http" or "https" or "mailto" or "ftp" or "gemini"))
        {
            Say("That link can't be opened");
            return;
        }

        if (NSUrl.FromString(page.AbsoluteUri) is not { } url || !NSWorkspace.SharedWorkspace.OpenUrl(url))
        {
            Say(page.Scheme is "http" or "https" ? "The browser didn't open" : "No program on this Mac opened the link");
        }
    }

    public void OpenPath(string folder)
    {
        if (!Directory.Exists(folder))
        {
            Say("That folder isn't there any more");
        }
        else if (!NSWorkspace.SharedWorkspace.OpenUrl(NSUrl.CreateFileUrl(folder, true, null)))
        {
            Say("The Finder didn't open");
        }
    }

    private static NSAlert Make(string text)
    {
        // The first line is the question, and the rest explains it.
        var end = text.IndexOf("\n\n", StringComparison.Ordinal);
        return new NSAlert { MessageText = end < 0 ? text : text[..end], InformativeText = end < 0 ? "" : text[(end + 2)..] };
    }

    private Task<nint> AskAsync(NSAlert alert, int cancel = 0)
    {
        if (Theme.Page.Scale > 1 && (alert.InformativeText.Length > 0 || alert.MessageText.Contains('\n')
            || Views.Label(alert.MessageText, wraps: false).FittingSize.Width > 520))
        {
            return LargeQuestionAsync(alert, cancel);
        }

        var answer = new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
        alert.BeginSheetForResponse(Front, answer.SetResult);
        return answer.Task;
    }

    private async Task<nint> LargeQuestionAsync(NSAlert alert, int cancel)
    {
        var parent = Front;
        var window = Views.Window(alert.MessageText, 560, 360, isResizable: false);
        var answer = new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
        void End(int index) => answer.TrySetResult((nint)(long)NSAlertButtonReturn.First + index);

        var text = Views.Column(10);
        if (alert.AlertStyle == NSAlertStyle.Critical)
        {
            text.AddWide(Views.Heading("Caution"));
        }

        text.AddWide(Views.Heading(alert.MessageText));
        if (alert.InformativeText.Length > 0)
        {
            text.AddWide(Views.Label(alert.InformativeText));
        }

        var body = Views.Column(12);
        body.AddWide(Views.ScrolledStack(text));
        foreach (var (index, original) in alert.Buttons.Index())
        {
            var button = Views.Button(original.Title, () => End(index));
            button.KeyEquivalent = original.KeyEquivalent;
            button.HasDestructiveAction = original.HasDestructiveAction;
            body.AddWide(button);
        }

        window.ContentView!.Fill(body, 20);
        using var escape = Views.OnKey(window, e =>
        {
            if (KeyNames.From(e) != new KeyChord("Escape", KeyModifiers.None))
            {
                return false;
            }

            End(cancel);
            return true;
        });
        window.WindowShouldClose = _ =>
        {
            End(cancel);
            return false;
        };
        Views.Keep(window);
        parent.BeginSheet(window, static _ => { });
        try
        {
            return await answer.Task;
        }
        finally
        {
            parent.EndSheet(window);
            window.Close();
        }
    }

    private Task<string?> PickAsync(NSSavePanel panel, string title)
    {
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        (panel.Title, panel.Message) = (title, title);
        panel.BeginSheet(Front, result => answer.SetResult(result == (nint)(long)NSModalResponse.OK ? panel.Url?.Path : null));
        return answer.Task;
    }
}
