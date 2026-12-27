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

namespace AppleCat.Forms;

/// <summary>Files that go straight to people and come from them, and chats that do.</summary>
public sealed class FilePages
{
    private readonly ChatApp _app;
    private readonly IDialogs _dialogs;
    private readonly Pages _pages;
    private readonly ListField _list;
    private readonly ButtonsField _buttons;
    private List<object> _all = [];

    private FilePages(IDialogs dialogs, ChatApp app)
    {
        (_dialogs, _app) = (dialogs, app);
        var f = new Form();
        _list = f.Add(new ListField("_File transfers and direct chats"));
        _buttons = f.Buttons(
            new ButtonAction("_Accept", Accept) { CanRun = () => IsOffered },
            new ButtonAction("_Decline", Stop) { CanRun = () => IsGoing, LabelNow = () => IsOffered || !IsGoing ? "_Decline" : "_Stop" },
            new ButtonAction("Show in _folder", ShowFile) { CanRun = () => IsHere },
            new ButtonAction("_Clear finished", app.Files.Clear) { CanRun = () => app.Files.All.Any(t => t.IsOver) });
        _list.Changed += _buttons.Refresh;
        _list.Chosen = ChooseAsync;
        _list.Menu = Menu;
        _pages = new("File transfers and direct chats") { IsReading = true };
        _pages.Add("", f);
        app.Files.Changed += Refresh;
        app.DirectChats.Changed += Refresh;
        _pages.Closed += () =>
        {
            app.Files.Changed -= Refresh;
            app.DirectChats.Changed -= Refresh;
        };
        Refresh();
        _ = FollowAsync();
    }

    public static void Open(IDialogs dialogs, ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(app);
        dialogs.Open(own => new FilePages(own, app)._pages);
    }

    /// <summary>Asks for files and offers them to someone.</summary>
    public static async Task SendAsync(IDialogs dialogs, ChatNetwork network, string nick)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(network);
        foreach (var file in await dialogs.OpenFilesAsync($"Send files to {nick}"))
        {
            _ = network.App.Files.OfferAsync(network, nick, file);
        }
    }

    private object? Selected => _all.ElementAtOrDefault(_list.Selected);

    private bool IsOffered => Selected is FileTransfer { State: TransferState.Offered } or DirectChat { State: DirectChatState.Offered };

    private bool IsGoing => Selected is FileTransfer { IsOver: false } or DirectChat;

    private bool IsHere => Selected is FileTransfer { Path.Length: > 0 } transfer && (transfer.IsSending || transfer.State == TransferState.Done);

    /// <summary>How far they are, slowly, as a screen reader may read a row again each time that it changes.</summary>
    private async Task FollowAsync()
    {
        while (!_pages.IsClosed)
        {
            await Task.Delay(TimeSpan.FromSeconds(10));
            if (!_pages.IsClosed)
            {
                Refresh();
            }
        }
    }

    private void Refresh()
    {
        var before = Selected;
        _all = [.. _app.DirectChats.All.Reverse(), .. _app.Files.All.Reverse()];
        List<string> rows = [.. _all.Select(o => o.ToString()!)];
        if (!rows.SequenceEqual(_list.Rows))
        {
            _list.Fill(rows, before is not null && _all.IndexOf(before) is >= 0 and var at ? at : Math.Max(0, _list.Selected));
        }

        _buttons.Refresh();
    }

    private async Task Accept()
    {
        if (Selected is FileTransfer transfer)
        {
            // It goes on for as long as the file takes.
            _ = _app.Files.AcceptAsync(transfer);
        }
        else if (Selected is DirectChat chat)
        {
            await _app.DirectChats.AcceptAsync(chat);
        }
    }

    private void Stop()
    {
        if (Selected is FileTransfer transfer)
        {
            _app.Files.Stop(transfer);
        }
        else if (Selected is DirectChat chat)
        {
            _app.DirectChats.Close(chat);
        }
    }

    /// <summary>Shows the folder a file is in. What someone sent isn't opened from here.</summary>
    private void ShowFile()
    {
        if (Selected is FileTransfer transfer && Path.GetDirectoryName(transfer.Path) is { } folder)
        {
            _dialogs.OpenPath(folder);
        }
    }

    private async Task ChooseAsync()
    {
        if (IsOffered)
        {
            await Accept();
        }
        else if (Selected is DirectChat { State: DirectChatState.Open } open && open.Network.Find(open.Name) is { } where)
        {
            _pages.Close();
            _app.Current = where;
        }
        else if (IsHere)
        {
            ShowFile();
        }
    }

    private List<MenuEntry> Menu()
    {
        var menu = new List<MenuEntry>();
        if (IsOffered)
        {
            menu.Add(new("_Accept", () => _ = Accept()));
        }

        if (IsGoing)
        {
            menu.Add(new(IsOffered ? "_Decline" : "_Stop", Stop));
        }

        if (IsHere)
        {
            menu.Add(new("Show in _folder", ShowFile));
        }

        return menu;
    }
}
