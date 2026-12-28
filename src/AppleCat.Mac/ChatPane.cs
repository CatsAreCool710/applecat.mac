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

namespace AppleCat.Mac;

/// <summary>
/// A conversation in a window: its topic, messages and message box, with what comes and goes around
/// them. The main window has one for each split. The window fills it, and does what is done in it.
/// </summary>
internal sealed class ChatPane
{
    private readonly NSTextField _title = Views.Label("", wraps: false);
    private readonly PaneTitle _header;
    private readonly NSStackView _column = Views.Column(2);

    /// <param name="paste">Pastes files or a picture. False when there are none.</param>
    /// <param name="dropped">Files were dropped on the message box.</param>
    public ChatPane(ChatApp app, IDialogs dialogs, Speaker speaker, Func<Task, Task> run, Func<bool> paste, Action<ChatPane, IReadOnlyList<string>> dropped)
    {
        Messages = new MessageList(() => Look);
        Box = new WriteBox(app, dialogs, speaker, run, paste, files => dropped(this, files), step => Messages.Page(step, app.Preferences.ScrollsHalfPages));
        (Topic, TopicPart) = Views.TextBox("Topic", "", isReadOnly: true, hasBorder: false);
        Topic.DoCommandBySelector = static (box, command) => FormView.LeavesWithTab(box, command);
        TopicHeight = TopicPart.HeightAnchor.ConstraintEqualTo(24);

        // Where several are below each other, there can be too little room for all of it.
        TopicHeight.Priority = Views.Bends;
        TopicHeight.Active = true;

        // The title is only seen: the parts have it in their names.
        _title.HideFromVoiceOver();
        _title.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Horizontal);
        Closer = NSButton.CreateButton(NSImage.GetSystemSymbol("xmark", null)!, () => ClosePressed?.Invoke());
        (Closer.Bordered, Closer.RefusesFirstResponder, Closer.ToolTip) = (false, true, "Close split");
        Closer.Name("Close split");
        Closer.AccessibilityHelp = "";
        _header = new PaneTitle(Views.Row(6, _title, Closer)) { Hidden = true };

        _column.Distribution = NSStackViewDistribution.Fill;
        _column.SetHuggingPriority(1, NSLayoutConstraintOrientation.Horizontal);
        _column.AddWide(_header);
        View.Fill(_column);
    }

    /// <summary>Its place is given by <see cref="SplitArea"/>.</summary>
    public NSView View { get; } = new();

    /// <summary>What the core has of it. None in a window for one conversation.</summary>
    public Split? Split { get; set; }

    public Conversation? Shown { get; set; }

    public ChatNetwork? ShownNetwork { get; set; }

    /// <summary>How its messages look. The window gives it, and again when the settings change.</summary>
    public MessageLook Look { get; set; } = null!;

    public NSTextView Topic { get; }

    public NSScrollView TopicPart { get; }

    public NSLayoutConstraint TopicHeight { get; }

    public MessageList Messages { get; }

    /// <summary>The messages with their marks and buttons, and the picture behind them.</summary>
    public MessagePane Around { get; private set; } = null!;

    public NSTextField Typing { get; } = Views.Label("", wraps: false);

    public NSTextField ReplyText { get; } = Views.Label("", wraps: false);

    public NSStackView ReplyBar { get; private set; } = null!;

    public WriteBox Box { get; }

    public FormatBar FormatBar { get; private set; } = null!;

    /// <summary>How what is in the message box will look.</summary>
    public SampleView Preview { get; } = new() { Hidden = true };

    public NSButton ToUnread { get; private set; } = null!;

    public NSButton ToLatest { get; private set; } = null!;

    /// <summary>Older messages are on their way.</summary>
    public bool IsLoadingOlder { get; set; }

    /// <summary>Takes it out of the window, for the mouse. Keys and commands do the same, so Tab passes it by.</summary>
    public NSButton Closer { get; }

    public event Action? ClosePressed;

    /// <summary>What it is called while there are others beside it, or empty. Its parts have that in their names.</summary>
    public string Called { get; private set; } = "";

    /// <summary>Puts the parts under each other.</summary>
    /// <param name="use">Does something as if the user were in this pane.</param>
    /// <param name="tell">Tells the user what went wrong.</param>
    public void Build(ChatActions actions, Action<Action> use, Action toLatest, Action<string> tell)
    {
        Around = new MessagePane(Messages, () => actions, () => Look, tell);
        FormatBar = new FormatBar(Box, actions, use);
        ReplyBar = Views.Row(8, ReplyText, Views.Button("Cancel reply", () => use(actions.CancelReply)));
        ReplyBar.EdgeInsets = new NSEdgeInsets(2, 8, 2, 8);
        ReplyBar.Hidden = true;
        ToUnread = Views.Button("Jump to first unread", () => use(actions.GoToFirstUnread));
        ToLatest = Views.Button("Jump to latest", () => use(toLatest));
        (ToUnread.Hidden, ToLatest.Hidden) = (true, true);
        foreach (var label in new[] { Typing, ReplyText })
        {
            label.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Horizontal);
        }

        // The buttons are in a line that is always there, so that the messages don't jump themselves.
        foreach (var view in new NSView[] { TopicPart, Around, Views.Row(8, Typing, ToUnread, ToLatest), ReplyBar, Preview, Box.Scroll })
        {
            _column.AddWide(view);
        }

        // As wide as its buttons. All of the middle would like to be that too, but the messages need the room.
        _column.AddArrangedSubview(FormatBar.View);
        FormatBar.View.LeadingAnchor.ConstraintEqualTo(_column.LeadingAnchor, 8).Active = true;

        // The messages get what room is left.
        Around.SetContentHuggingPriorityForOrientation(1, NSLayoutConstraintOrientation.Vertical);
        var least = Around.HeightAnchor.ConstraintGreaterThanOrEqualTo(60);
        least.Priority = Views.Bends - 1;
        least.Active = true;
    }

    /// <summary>Lets go of everything that it listens to.</summary>
    public void Close()
    {
        Around.Close();
        Messages.Close();
    }

    /// <summary>Takes the fonts and colors that the user has now.</summary>
    public void Use()
    {
        (Box.View.Font, Topic.Font) = (Theme.Box, Theme.Control);
        foreach (var label in new[] { Typing, ReplyText })
        {
            label.Font = Theme.Control;
        }

        foreach (var button in new[] { ToUnread, ToLatest }.Concat(ReplyBar.ArrangedSubviews.OfType<NSButton>()))
        {
            (button.Font, button.ControlSize) = (Theme.Control, Theme.ButtonSize);
        }

        Painting.Paint(View);
        Typing.TextColor = Theme.IsPainted ? Theme.Colors.Dim.ToColor() : NSColor.SecondaryLabel;
        Closer.ContentTintColor = Theme.IsPainted ? Theme.Colors.Text.ToColor() : null;
        ShowTitle();
    }

    /// <param name="whole">What the title says, also where the names are shorter.</param>
    /// <param name="isHere">The user is in it.</param>
    public void Call(string called, string whole, bool isHere)
    {
        _header.Hidden = called.Length == 0;
        _title.StringValue = whole;
        _header.IsHere = isHere;
        ShowTitle();
        if (called != Called)
        {
            Called = called;
            Topic.Name(SplitLook.Name("Topic", called));
            FormatBar.Called = called;
            Messages.Called = called;
        }

        NameBox();
    }

    /// <summary>The message box is called by what is written in it.</summary>
    public void NameBox() => Box.View.Name(SplitLook.Name(Shown?.ReplyingTo is { } line ? $"Reply to {line.Sender}" : "Message", Called));

    /// <summary>The bar at the side and the bold title tell which one the user is in, and not only a color.</summary>
    private void ShowTitle()
    {
        _title.Font = _header.IsHere ? Theme.Bold(Theme.Control) : Theme.Control;
        _title.TextColor = (_header.IsHere, Theme.IsPainted) switch
        {
            (true, true) => Theme.Colors.Text.ToColor(),
            (true, _) => NSColor.Label,
            (_, true) => Theme.Colors.Dim.ToColor(),
            _ => NSColor.SecondaryLabel,
        };
        _header.NeedsDisplay = true;
    }

    /// <summary>What is behind the title.</summary>
    private sealed class PaneTitle : NSView
    {
        public PaneTitle(NSStackView inside)
        {
            TranslatesAutoresizingMaskIntoConstraints = false;
            inside.EdgeInsets = new NSEdgeInsets(3, 10, 3, 6);
            this.Fill(inside);
        }

        public bool IsHere { get; set; }

        public override void DrawRect(CGRect dirtyRect)
        {
            if (IsHere)
            {
                (Theme.IsPainted ? Theme.Colors.Shade.ToColor() : NSColor.ControlBackground).SetFill();
                NSGraphics.RectFill(Bounds);
                (Theme.IsPainted ? Theme.Colors.Accent.ToColor() : NSColor.ControlAccent).SetFill();
                NSGraphics.RectFill(new CGRect(0, 0, 4, Bounds.Height));
            }

            (Theme.IsPainted ? Theme.Colors.Line.ToColor() : NSColor.Separator).SetFill();
            NSGraphics.RectFill(new CGRect(0, 0, Bounds.Width, 1));
        }
    }
}
