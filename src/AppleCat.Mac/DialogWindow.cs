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

using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>
/// Forms in a sheet, or in a window of their own when they are only to read: the categories in a
/// list at the side, and those within a category as tabs in one row.
/// </summary>
internal sealed class DialogWindow
{
    private readonly TaskCompletionSource<bool> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly NSWindow _owner;
    private readonly NSWindow _window;
    private readonly Pages _pages;
    private readonly WindowDialogs _dialogs;
    private readonly NSTextField _caption = Views.Label("");

    /// <summary>Those that were open so far. All of Settings at once would take a while.</summary>
    private readonly Page?[] _views;
    private readonly NSView _place = new() { TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly RowsView<string>? _categories;
    private readonly FormView? _above;
    private readonly FormView? _below;

    /// <summary>It stays beside the others. Otherwise it is a sheet, and what it comes down from waits.</summary>
    private readonly bool _isApart;
    private readonly bool _isSettings;
    private bool _isAsking;
    private bool _isAccepting;
    private readonly IDisposable _keys;
    private int _page;

    /// <summary>The size that it has by itself, and the one that it opened with. A height below 0 goes by what is in it.</summary>
    private readonly (int Width, int Height) _usual;
    private (int Width, int Height)? _opened;

    public DialogWindow(NSWindow owner, Action<string> say, Func<IDialogs, Pages> make, bool isApart)
    {
        _owner = owner;
        _window = Views.Window("", 520, 360);
        _caption.Hidden = true;
        _caption.HideFromVoiceOver();
        _dialogs = new WindowDialogs(() => _window, say, ShowAnswer);
        _pages = make(_dialogs);
        _window.Title = _pages.Title;
        _isApart = isApart || _pages.IsReading;
        _isSettings = _isApart && MenuUse.IsSettings(_pages);
        if (_isSettings)
        {
            _window.StyleMask &= ~NSWindowStyle.Miniaturizable;
        }

        var isLarge = _pages.All.Count > 1;

        _views = new Page?[_pages.All.Count];
        var cancel = Views.Button(_pages.IsReading ? Field.Plain(_pages.Leave) : "Cancel", () => _ = CloseAsync());
        cancel.KeyEquivalent = "\u001b";
        var buttons = Views.Row(8);
        foreach (var extra in _pages.Extras)
        {
            var button = Views.Button(extra.Label, () => _ = RunAsync(extra.Run()));
            buttons.AddArrangedSubview(button);
            void Update()
            {
                var hadFocus = _window.FirstResponder == button;
                button.Enabled = extra.CanRun?.Invoke() ?? true;
                if (hadFocus && !button.Enabled)
                {
                    _window.MakeFirstResponder(cancel);
                }

                Painting.Paint(button);
            }

            _pages.ExtrasRefreshed += Update;
            Update();
        }

        buttons.AddArrangedSubview(cancel);
        if (!_pages.IsReading)
        {
            var ok = Views.Button(_pages.Ok, Accept);
            ok.KeyEquivalent = "\r";
            buttons.AddArrangedSubview(ok);
        }

        var middle = _place;
        if (isLarge)
        {
            _categories = new RowsView<string>("Categories", static (cell, s) => cell.Show(s, s, new() { Indent = 4 }));
            _categories.Fill([.. _pages.All.Select(p => p.Title)]);
            _categories.SelectionChanged += () => Reveal(Math.Max(0, _categories.Index));
            var row = Views.Row(0, _categories.Scroll, _place);
            row.Alignment = NSLayoutAttribute.Top;
            NSLayoutConstraint.ActivateConstraints(
            [
                _categories.Scroll.WidthAnchor.ConstraintEqualTo(200),
                _categories.Scroll.HeightAnchor.ConstraintEqualTo(row.HeightAnchor),
                _place.HeightAnchor.ConstraintEqualTo(row.HeightAnchor),
                _place.TrailingAnchor.ConstraintEqualTo(row.TrailingAnchor),
            ]);
            middle = row;
        }

        // What is above and below the tabs takes its room from the window, and not from the tabs.
        NFloat beside = 0;
        FormView? Beside(Form? form)
        {
            if (form is null)
            {
                return null;
            }

            var view = new FormView(form, Accept, RunAsync);
            var height = NFloat.Min(view.Height + 8, 200);
            view.View.HeightAnchor.ConstraintEqualTo(height).Active = true;
            beside += height;
            return view;
        }

        (_above, _below) = (Beside(_pages.Above), Beside(_pages.Below));
        if (_above is not null || _below is not null)
        {
            var column = Views.Column(0);
            column.Distribution = NSStackViewDistribution.Fill;
            foreach (var view in new[] { _above?.View, middle, _below?.View }.OfType<NSView>())
            {
                column.AddWide(view);
            }

            middle.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Vertical);
            middle = column;
        }

        // A sheet shows no title of its own, so it goes on top. VoiceOver says it when the window opens.
        // A web page has it already.
        var heading = Views.Heading(_pages.Title);
        var hasTitle = _isApart || (_pages.All[0].Tabs[0] is { IsMade: true } only && only.Fields.FirstOrDefault() is WebField);
        heading.Hidden = hasTitle;
        if (_pages.Dropped is { } dropped)
        {
            _window.ContentView = new DropView { Dropped = (files, _) => dropped(files) };
        }

        var foot = Views.Column(8);
        foot.Alignment = NSLayoutAttribute.Trailing;
        foot.AddWide(_caption);
        foot.AddArrangedSubview(buttons);
        var content = _window.ContentView!;
        foreach (var view in new NSView[] { heading, middle, foot })
        {
            content.AddSubview(view);
        }

        NSLayoutConstraint.ActivateConstraints(
        [
            heading.TopAnchor.ConstraintEqualTo(content.TopAnchor, 12),
            heading.LeadingAnchor.ConstraintEqualTo(content.LeadingAnchor, 16),
            heading.TrailingAnchor.ConstraintLessThanOrEqualTo(content.TrailingAnchor, -16),
            middle.TopAnchor.ConstraintEqualTo(hasTitle ? content.TopAnchor : heading.BottomAnchor, hasTitle ? 0 : 8),
            middle.LeadingAnchor.ConstraintEqualTo(content.LeadingAnchor),
            middle.TrailingAnchor.ConstraintEqualTo(content.TrailingAnchor),
            foot.TopAnchor.ConstraintEqualTo(middle.BottomAnchor, 12),
            foot.LeadingAnchor.ConstraintEqualTo(content.LeadingAnchor, 16),
            foot.TrailingAnchor.ConstraintEqualTo(content.TrailingAnchor, -16),
            foot.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -12),
        ]);
        if (_pages.OpenForm is { } first)
        {
            Open(first);
        }
        else
        {
            Reveal(Math.Max(0, _pages.All.ToList().FindIndex(p => p.Title == _pages.Start)));
        }

        bool Has(Func<Field, bool> what) => _pages.Made.Any(t => t.Fields.Any(what));
        _usual = isLarge || Has(f => f is CodeField or PictureField or WebField) ? (780, 600) : (Has(f => f is TextField { Fills: true }) ? 640 : 540, -1);
        var (width, height) = DialogSizes.Of(_pages, _usual);
        _window.SetContentSize(new CGSize(width, height > 0 ? height : NFloat.Min(NFloat.Clamp(FormAt(_page, 0).Height + 90, 160, 640) + beside, 740)));
        _keys = Views.OnKey(_window, e => KeyNames.From(e) is { } keys && OnKey(keys));
        Theme.Changed += Paint;
        Paint();
        _window.WillClose += (_, _) =>
        {
            Theme.Changed -= Paint;
            if (_opened is { } opened && !_window.IsZoomed && !_window.StyleMask.HasFlag(NSWindowStyle.FullScreenWindow))
            {
                DialogSizes.Keep(_pages, _usual, opened, SizeNow);
            }

            Finish(false);
            _pages.OnClosed();
            // Only the open category is in the window.
            foreach (var (view, _, _) in _views.OfType<Page>())
            {
                if (view.Superview is null)
                {
                    Views.Later(() => Views.LetGo(view));
                }
            }
        };
        _window.DidBecomeKey += (_, _) =>
        {
            if (!_pages.IsClosed)
            {
                _pages.Activated?.Invoke();
            }
        };
        _window.WindowShouldClose = window =>
        {
            if (_pages.MayClose is null || _answer.Task.IsCompleted)
            {
                return true;
            }

            _ = CloseAsync();
            return false;
        };
        _pages.FindFocus = FindFocus;
        _pages.Opening += Open;
        _pages.Closing += () => End(false);
        _pages.Agreeing += Accept;
        _pages.Going += field => GoTo(field);
        _pages.Rising += () => _window.MakeKeyAndOrderFront(null);
    }

    /// <summary>Shows it until the user agrees or cancels.</summary>
    public Task<bool> ShowAsync()
    {
        Views.Keep(_window);
        if (_isApart)
        {
            _window.Center();
            _window.MakeKeyAndOrderFront(null);
        }
        else
        {
            _owner.BeginSheet(_window, static _ => { });
        }

        // By then it has the size that there is room for.
        Views.Later(() => _opened ??= SizeNow);

        if (_categories is not null)
        {
            var start = _pages.All.ToList().FindIndex(p => p.Title == _pages.Start);
            _categories.Select(start >= 0 ? start : _page);
        }

        if (_pages.StartField is { } field)
        {
            GoTo(field);
        }
        else if (_categories is not null)
        {
            _categories.Focus();
        }
        else
        {
            FormAt(0, 0).Focus();
        }

        return _answer.Task;
    }

    /// <summary>A category, made when it is first opened. Its forms aren't in it yet.</summary>
    private Page PageAt(int index)
    {
        if (_views[index] is { } made)
        {
            return made;
        }

        var (title, forms) = _pages.All[index];
        if (forms.Count == 1)
        {
            var only = new FormView(forms[0], Accept, RunAsync);
            return Keep(new(only.View, null, [only]));
        }

        var tabs = new NSTabView { TranslatesAutoresizingMaskIntoConstraints = false };

        NSView group = tabs;
        NSPopUpButton? choice = null;
        if (Theme.Page.Scale > 1)
        {
            // AppKit's tab labels have room only for the system size. Keep the tabs for navigation.
            tabs.TabViewType = NSTabViewType.NSNoTabsNoBorder;
            choice = new NSPopUpButton(CGRect.Empty, false) { Font = Theme.Control, TranslatesAutoresizingMaskIntoConstraints = false };
            choice.Name(title);
            choice.Activated += (_, _) => tabs.SelectAt(choice.IndexOfSelectedItem);
            var column = Views.Column(8);
            column.AddWide(choice);
            column.AddWide(tabs);
            group = column;
        }
        else
        {
            // The user's font, in the size that the system's tabs are made for.
            tabs.Font = NSFontManager.SharedFontManager.ConvertFont(Theme.Control, NSFont.SystemFontSize) ?? Theme.Control;
        }

        tabs.Name(title);
        foreach (var form in forms)
        {
            var its = new NSTabViewItem { Label = form.Title, View = new NSView() };
            form.Retitled += () => its.Label = form.Title;
            if (choice is not null)
            {
                var item = new NSMenuItem(form.Title);
                choice.Menu!.AddItem(item);
                form.Retitled += () => item.Title = form.Title;
            }

            tabs.Add(its);
        }

        void ShowChoice()
        {
            if (choice is not null && tabs.Selected is { } open)
            {
                choice.SelectItem(tabs.IndexOf(open));
            }
        }

        ShowChoice();
        tabs.DidSelect += (_, _) =>
        {
            ShowChoice();
            FindOpenForm();
        };
        return Keep(new(group, tabs, new FormView?[forms.Count]));

        Page Keep(Page page)
        {
            _views[index] = page;
            Painting.Paint(page.View);
            return page;
        }
    }

    /// <summary>The form of a tab, made when it is first opened.</summary>
    private FormView FormAt(int page, int tab)
    {
        var (_, tabs, forms) = PageAt(page);
        if (forms[tab] is not { } form)
        {
            forms[tab] = form = new FormView(_pages.All[page].Tabs[tab], Accept, RunAsync);
            tabs!.Item(tab).View!.Fill(form.View);
            Painting.Paint(form.View);
        }

        return form;
    }

    private (int Width, int Height) SizeNow => _window.ContentView is { Frame.Size: var size } ? ((int)size.Width, (int)size.Height) : default;

    private void ShowAnswer(string text)
    {
        if (!_answer.Task.IsCompleted)
        {
            _caption.StringValue = text;
            _caption.ToolTip = text;
            _caption.Hidden = string.IsNullOrWhiteSpace(text);
        }
    }

    /// <summary>Those of the other categories aren't in the window.</summary>
    private void Paint()
    {
        Painting.Paint(_window);
        _above?.ShowFormatting();
        _below?.ShowFormatting();
        foreach (var page in _views.OfType<Page>())
        {
            Painting.Paint(page.View);
            foreach (var form in page.Forms)
            {
                form?.ShowFormatting();
            }
        }
        _categories?.Refresh();
    }

    private Field? FindFocus() => _views.OfType<Page>().SelectMany(v => v.Forms).Prepend(_above).Append(_below).Select(f => f?.Focused).FirstOrDefault(f => f is not null);

    /// <summary>Shows a form. The keyboard stays where it is, unless it was in the one that was open.</summary>
    private void Open(Form form)
    {
        for (var page = 0; page < _views.Length; page++)
        {
            if (_pages.All[page].Tabs.ToList().IndexOf(form) is not (>= 0 and var tab))
            {
                continue;
            }

            var hadFocus = _views[_page]?.Forms.Any(f => f?.Focused is not null) == true;
            Reveal(page, tab);
            _categories?.Select(page);
            if (hadFocus)
            {
                FormAt(page, tab).Focus();
            }
        }
    }

    /// <summary>The user closes it. Whatever could be lost is asked about first.</summary>
    private async Task CloseAsync()
    {
        if (_isAsking || _answer.Task.IsCompleted)
        {
            return;
        }

        _isAsking = true;
        try
        {
            if (_pages.MayClose is not { } may || await may())
            {
                End(false);
            }
        }
        finally
        {
            _isAsking = false;
        }
    }

    private bool OnKey(KeyChord keys) => _pages.Pressed?.Invoke(keys) == true || keys.ToString() switch
    {
        // Control+Tab, and Command+Shift with a bracket: both are for tabs in other programs.
        "Ctrl+Tab" or "Ctrl+Shift+Right bracket" => MoveTab(1),
        "Ctrl+Shift+Tab" or "Ctrl+Shift+Left bracket" => MoveTab(-1),
        "Ctrl+Page down" => _categories is null ? MoveTab(1) : MovePage(1),
        "Ctrl+Page up" => _categories is null ? MoveTab(-1) : MovePage(-1),
        "Ctrl+W" when _isApart => Leave(),

        // A page takes this key before the button that has it.
        "Escape" when FindFocus() is WebField => Cancel(),
        _ => false,
    };

    private bool Cancel()
    {
        _ = CloseAsync();
        return true;
    }

    private bool Leave()
    {
        _window.PerformClose(null);
        return true;
    }

    /// <summary>Goes to the next tab of this category, and from the last to the first.</summary>
    private bool MoveTab(int by)
    {
        if (PageAt(_page).Tabs is { } tabs)
        {
            var count = PageAt(_page).Forms.Length;
            GoTo(_page, ((int)tabs.IndexOf(tabs.Selected) + by + count) % count, isSamePage: true);
            return true;
        }

        return _categories is not null;
    }

    /// <summary>Goes to the next category, past the other tabs of this one.</summary>
    private bool MovePage(int by)
    {
        GoTo((_page + by + _views.Length) % _views.Length, tab: 0, isSamePage: false);
        return true;
    }

    private void GoTo(int page, int tab, bool isSamePage)
    {
        Reveal(page, tab);
        _categories?.Select(page);
        FormAt(page, tab).Focus();
        var title = _pages.All[page].Tabs[tab].Title;
        _dialogs.Say(title.Length == 0 ? _pages.All[page].Title : isSamePage ? title : $"{_pages.All[page].Title}, {title}");
    }

    private void Reveal(int page, int? tab = null)
    {
        var (view, tabs, _) = PageAt(page);
        if (view.Superview != _place)
        {
            _views[_page]?.View.RemoveFromSuperview();
            _place.Fill(view);
        }

        _page = page;
        if (tab is { } at)
        {
            tabs?.SelectAt(at);
        }

        FindOpenForm();
    }

    private void FindOpenForm()
    {
        var (title, tabs) = _pages.All[_page];
        if (_isSettings)
        {
            _window.Title = $"{title} — Settings";
        }

        var tab = PageAt(_page).Tabs is { Selected: { } open } view ? Math.Clamp((int)view.IndexOf(open), 0, tabs.Count - 1) : 0;
        FormAt(_page, tab);
        _pages.OpenForm = tabs[tab];
    }

    /// <summary>Opens the tab that a field is on, and gives it the keyboard.</summary>
    private bool GoTo(Field field)
    {
        for (var page = 0; page < _views.Length; page++)
        {
            var tab = _pages.All[page].Tabs.ToList().FindIndex(t => t.IsMade && t.Fields.Contains(field));
            if (tab >= 0)
            {
                Reveal(page, tab);
                _categories?.Select(page);
                return FormAt(page, tab).Focus(field);
            }
        }

        return _above?.Focus(field) == true || _below?.Focus(field) == true;
    }

    private async void Accept()
    {
        if (_answer.Task.IsCompleted || _pages.IsReading || _isAccepting)
        {
            return;
        }

        if (_pages.Check() is not { } problem)
        {
            if (_pages.MayAccept is { } may)
            {
                var isAgreed = false;
                async Task AskAsync() => isAgreed = await may();
                _isAccepting = true;
                await RunAsync(AskAsync());
                _isAccepting = false;
                if (!isAgreed || _answer.Task.IsCompleted)
                {
                    return;
                }
            }

            _pages.Accept();
            End(true);
            return;
        }

        GoTo(problem.Field);
        await _dialogs.TellAsync(problem.Text);
        GoTo(problem.Field);
    }

    private void End(bool isAgreed)
    {
        if (_window.SheetParent is { } parent)
        {
            parent.EndSheet(_window);
        }

        Finish(isAgreed);
        _window.Close();
    }

    private void Finish(bool isAgreed)
    {
        _keys.Dispose();
        _answer.TrySetResult(isAgreed);
    }

    /// <summary>What a button does can take a while, and can go wrong.</summary>
    private async Task RunAsync(Task task)
    {
        try
        {
            await task;
        }
#pragma warning disable CA1031 // The user is told, and the window goes on.
        catch (Exception e)
#pragma warning restore CA1031
        {
            Core.ErrorLog.Write(e);
            await _dialogs.TellAsync("Something went wrong: " + e.Message);
        }
    }

    /// <param name="Forms">Those of the tabs that were open so far.</param>
    private sealed record Page(NSView View, NSTabView? Tabs, FormView?[] Forms);
}
