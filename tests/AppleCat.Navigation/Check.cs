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

using AppKit;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Mac;
using AppleCat.Tests;
using Foundation;

namespace AppleCat.Navigation;

/// <summary>Ask AppKit itself about the order in a window that never comes on screen.</summary>
internal static class Check
{
    public static void Main()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw new PlatformNotSupportedException("This test needs AppKit.");
        }

        RunOnMac();
    }

    private static void RunOnMac()
    {
        NSApplication.Init();
        _ = NSApplication.SharedApplication;
        OneThread.Run(OffScreenAsync);
    }

    private static async Task OffScreenAsync()
    {
        await using var t = new TestApp(new NetworkConfig { Name = "Net", Host = "server.test", Nick = "ann", ConnectAtStart = false });
        var host = new TestWindow(t.App);
        using var speaker = new Speaker();
        using var actions = new ChatActions(t.App, host);
        CheckMenus(actions);
        CheckLongText();
        using var window = (OrderedWindow)Views.Window("Test", 1400, 1000);
        using var area = new SplitArea(t.App, _ => { });
        using var tree = Views.Button("Buffers", () => { });
        using var people = Views.Button("People", () => { });
        using var sides = new SideArea(t.App, _ => { }, area, (tree, () => 150), (people, () => 150)) { Wants = (true, true) };
        var content = window.ContentView!;
        content.Fill(sides);
        window.Parts = () => sides.Order;
        window.Panes = () => area.Seen;
        var one = Make();
        var two = Make();
        try
        {
            Compare([one]);
            one.ShowNick(new OwnNick("ann", "You are ann"));
            Compare([one]);
            one.ShowNick(new OwnNick("ann (away)", "You are ann (away)"));
            Require(one.Nick.AccessibilityLabel == "Your nick, ann (away)", "The name must include the away state.");
            one.ReplyBar.Hidden = false;
            one.FormatBar.View.Hidden = false;
            two.ShowNick(new OwnNick("bob", "You are bob"));
            Compare([one, two]);
            t.App.Preferences.NickListSide = Side.Left;
            one.ShowNick(null);
            Compare([one, two]);
            two.ShowNick(null);
            Compare([one, two]);
            one.ShowNick(new OwnNick("ann", "You are ann"));
            Compare([one]);

            // What comes and goes by itself is in the order on the next turn, and only then.
            bool HasReply() => OrderOf().Any(o => (o is NSCell cell ? cell.ControlView : o as NSView)?.IsDescendantOf(one.ReplyBar) == true);
            one.ReplyText.StringValue = "Replying to bob: hi";
            one.ReplyBar.Show(false, window);
            Turn();
            Require(!HasReply(), "What is hidden must not stay in the order.");
            one.ReplyBar.Show(true, window);
            Require(!HasReply(), "The order must wait for the next turn.");
            Turn();
            Require(HasReply(), "VoiceOver must reach Cancel reply as soon as it is shown.");
            CheckOrder(window, one);
            one.Typing.Tell("bob is typing");
            Turn();
            Require(OrderOf().Any(o => o == one.Typing || o == one.Typing.Cell), "VoiceOver must reach the line that says who is typing.");
            one.Typing.Tell("");
            Turn();
            Require(!OrderOf().Any(o => o == one.Typing || o == one.Typing.Cell), "An empty line must not stay in the order.");
        }
        finally
        {
            one.Close();
            two.Close();
        }

        ChatPane Make()
        {
            var pane = new ChatPane(t.App, host, speaker, task => task, _ => false, pane => new FileDrop(_ => pane, _ => { }, (_, _, _) => { }))
            {
                Look = new MessageLook(t.App.Preferences, WindowColors.Light, _ => null),
            };
            pane.Build(actions, run => run(), () => { }, _ => { });
            return pane;
        }

        List<NSObject> OrderOf()
        {
            using var array = window.ValueForKey(OrderedWindow.OrderKey) as NSArray;
            return (array is null ? ((INSAccessibility)window).AccessibilityChildren! : NSArray.ArrayFromHandle<NSObject>(array.Handle)!).OfType<NSObject>().ToList();
        }

        // Nothing else lets AppKit do what was left for later here.
        static void Turn() => NSRunLoop.Main.RunUntil(NSDate.FromTimeIntervalSinceNow(0.05));

        // VoiceOver finds the edge of each list beside it, and not after everything else.
        void CheckEdges()
        {
            var order = OrderOf();
            int EdgeOf(bool isTree) => order.FindIndex(o => o is SplitSizer sizer && sizer.AccessibilityLabel == Sides.NameOf(isTree));
            int At(NSButton list) => order.FindIndex(o => o == list || o == list.Cell);
            Require(At(tree) >= 0 && EdgeOf(isTree: true) == At(tree) + 1, "The edge of the buffer list must come after it.");
            Require(At(people) >= 0 && EdgeOf(isTree: false) == At(people) - 1, "The edge of the nick list must come before it.");
        }

        void Compare(ChatPane[] panes)
        {
            area.Show(panes, one);
            foreach (var pane in panes)
            {
                var name = panes.Length == 1 ? "" : pane == one ? "First" : "Second";
                pane.Call(name, name, pane == one);
            }

            sides.Lay();
            content.LayoutSubtreeIfNeeded();
            area.Lay();
            content.LayoutSubtreeIfNeeded();
            Turn();
            Require(!window.IsVisible && area.Seen.SequenceEqual(panes), "The splits must fit without showing the window.");
            Require(sides.Order.SequenceEqual([tree, .. panes.Select(p => p.View), people]), "The nick list must follow the panes on either side.");
            CheckEdges();
            foreach (var pane in panes)
            {
                Require(pane.Nick.RefusesFirstResponder && pane.Closer.RefusesFirstResponder, "Tab must pass both buttons by.");
                Require(pane.Closer.AccessibilityLabel == SplitLook.Name("Close split", pane.Called), "The close button must say which split it closes.");
                var messages = pane.Around;
                var box = pane.Box.Scroll;
                Require(messages.Superview is NSStackView column && box.Superview is NSStackView row && row.Superview == column
                    && Array.IndexOf(column.ArrangedSubviews, messages) < Array.IndexOf(column.ArrangedSubviews, row), "The messages must come before the box.");
                CheckOrder(window, pane);
            }
        }
    }

    private static void CheckMenus(ChatActions actions)
    {
        var free = true;
        using var bar = Menus.Bar(actions, () => free, () => false, static () => { });
        var app = bar.Items[0].Submenu!;
        var windows = bar.ItemWithTitle("Window")!.Submenu!;
        var close = windows.Items[0];
        Require(close.Target is null && close.Action?.Name == "performClose:", "Close Window must go to the front window.");
        var settings = app.Items.Where(i => !i.IsSeparatorItem).ElementAt(1);
        var networks = app.ItemWithTitle("Networks…")!;
        var help = bar.ItemWithTitle("Help")!.Submenu!;
        var guide = help.ItemWithTitle("AppleCat help")!;
        Require(settings.Title == "Settings…", "About must be followed by Settings.");
        app.Update();
        help.Update();
        Require(settings.Enabled && networks.Enabled && guide.Enabled, "App menus must stay available from other windows.");
        free = false;
        app.Update();
        help.Update();
        Require(!settings.Enabled && !networks.Enabled && !guide.Enabled, "A sheet must be answered before opening another.");
    }

    private static void CheckLongText()
    {
        const string words = "\U0001F408 five six";
        var (view, scroll) = TextWindow.ForReading("Text", words);
        using (view)
        using (scroll)
        {
            Require(view.UsesFindBar && view.IsIncrementalSearchingEnabled && view.Editable, "Long text needs a caret and a find bar.");
            view.SetSelectedRange(new NSRange(3, 4));
            view.Format(words, AppleCat.Irc.Text.FormattedText.Parse("\U0001F408 \u001efive\u001e six"));
            var marks = view.TextStorage!;
            bool Struck(int at) => marks.GetAttribute(NSStringAttributeKey.StrikethroughStyle, at, out _) is NSNumber { Int32Value: > 0 };
            Require(!Struck(2) && Struck(3) && Struck(6) && !Struck(7), "Only five should be struck out after the emoji.");
            Require(view.SelectedRange is { Location: 3, Length: 4 } && view.Value == words && !view.RichText, "Formatting must keep the selected plain text.");
        }
    }

    private static void CheckOrder(OrderedWindow window, ChatPane pane)
    {
        var nick = pane.Nick;
        int found = 0;
        int closers = 0;
        HashSet<NSObject> seen = [];
        Visit(window);
        Require(found == (nick.Hidden ? 0 : 1), "The nick should be found exactly once while shown, and never while hidden.");

        Require(closers == (pane.Called.Length == 0 ? 0 : 1), "Only visible splits need a close button.");

        void Visit(NSObject parent)
        {
            if (!seen.Add(parent))
            {
                return;
            }

            if (parent is not INSAccessibility { AccessibilityChildren: { } children })
            {
                return;
            }

            var hasNick = children.Any(c => c == nick || c == nick.Cell);
            var hasCloser = children.Any(c => c == pane.Closer || c == pane.Closer.Cell);
            if (hasNick || hasCloser)
            {
                using var array = parent.ValueForKey(OrderedWindow.OrderKey) as NSArray;
                var order = array is null ? [] : NSArray.ArrayFromHandle<NSObject>(array.Handle)!;
                Require(order.Length == children.Length && order.Distinct().Count() == children.Length && order.ToHashSet().SetEquals(children),
                    "Navigation must keep all the children exactly once.");
                if (hasNick)
                {
                    found++;
                    Require(nick.AccessibilityRole == NSAccessibilityRoles.MenuButtonRole && nick.AccessibilityLabel == $"Your nick, {nick.Title}",
                        "The nick must be a named menu button.");
                    var at = Array.FindIndex(order, c => c == nick || c == nick.Cell);
                    Require(at > 0 && order[at - 1] is NSView box && (box == pane.Box.Scroll || box.IsDescendantOf(pane.Box.Scroll)),
                        "VoiceOver must reach the nick immediately after the message box.");
                }

                if (hasCloser)
                {
                    closers++;
                    var at = Array.FindIndex(order, c => c == pane.Closer || c == pane.Closer.Cell);
                    bool InPane(NSObject? part) => (part is NSCell cell ? cell.ControlView : part as NSView)?.IsDescendantOf(pane.View) == true;
                    Require(at > 0 && InPane(order[at - 1]) && !order.Skip(at + 1).Any(InPane),
                        "VoiceOver must reach Close split after the last part of its split.");
                }
            }

            foreach (var child in children)
            {
                Visit(child);
            }
        }
    }

    private static void Require(bool condition, string reason)
    {
        if (!condition)
        {
            throw new InvalidOperationException(reason);
        }
    }
}
