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

using System.Globalization;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Mac;

/// <summary>
/// The messages with the buffer list and the nick list at their sides, and between them what makes the
/// lists wider. Where there is no room for a list it goes away, until the user goes to it with a key.
/// </summary>
internal sealed class SideArea : NSView
{
    private readonly ChatApp _app;
    private readonly Action<string> _say;
    private readonly SplitArea _area;
    private readonly List _tree;
    private readonly List _people;
    private bool _isLayWaiting;

    /// <summary>One that has no room, and that the user goes to anyway. It is there as long as they are in it.</summary>
    private List? _asked;

    /// <param name="widest">How wide the list would have to be for its longest name.</param>
    public SideArea(ChatApp app, Action<string> say, SplitArea area, (NSView Box, Func<double> Widest) tree, (NSView Box, Func<double> Widest) people)
    {
        (_app, _say, _area) = (app, say, area);
        TranslatesAutoresizingMaskIntoConstraints = false;
        _tree = new(this, tree.Box, tree.Widest, isTree: true);
        _people = new(this, people.Box, people.Widest, isTree: false);

        // VoiceOver goes through them in this order, with the edge of each list beside it.
        foreach (var part in new NSView[] { _tree.Box, _tree.Sizer, _area, _people.Sizer, _people.Box })
        {
            // Each is put in its place here.
            part.TranslatesAutoresizingMaskIntoConstraints = true;
            AddSubview(part);
        }
    }

    /// <summary>The first is at the top.</summary>
    public override bool IsFlipped => true;

    /// <summary>Tab goes the way of the work, wherever they are on the screen.</summary>
    public IReadOnlyList<NSView> Order => [_tree.Box, .. _area.Order, _people.Box];

    /// <summary>The lists that the user wants to see here, whether there is room for them or not.</summary>
    public (bool Tree, bool People) Wants
    {
        get => (_tree.IsWanted, _people.IsWanted);
        set => (_tree.IsWanted, _people.IsWanted) = value;
    }

    /// <summary>What the lists have of the width now, or 0 for one that isn't seen.</summary>
    public (int Tree, int People) Widths => (_tree.Given, _people.Given);

    /// <summary>Goes to a list with a key, also when it has no room. It stays until the user leaves it.</summary>
    public void BringOut(bool isTree, Action focus)
    {
        _asked = isTree ? _tree : _people;
        Lay();
        focus();
        _asked = null;
    }

    /// <summary>Makes the lists that the user wants as wide as their longest name. What to say then, or nothing when there are none.</summary>
    public string FitToNames()
    {
        List<string> said = [];
        foreach (var list in new[] { _tree, _people }.Where(l => l.IsWanted))
        {
            Sides.Keep(_app.Preferences, list.IsTree, WidestOf(list));
            Lay();
            said.Add($"{Sides.NameOf(list.IsTree)}, {Told(list)}");
        }

        _app.SaveSoon();
        return string.Join(". ", said);
    }

    /// <summary>Looks again how much room there is, as after the zoom changed.</summary>
    public void Lay()
    {
        var (tree, people) = Fit();
        _tree.Give(tree);
        _people.Give(people);
        NameSizers();
        NeedsLayout = true;
    }

    /// <summary>Once what is going on now is done.</summary>
    public void LaySoon()
    {
        if (!_isLayWaiting)
        {
            _isLayWaiting = true;
            Views.Later(() =>
            {
                _isLayWaiting = false;
                Lay();
            });
        }
    }

    public override void SetFrameSize(CGSize newSize)
    {
        base.SetFrameSize(newSize);
        NeedsLayout = true;
    }

    public override void Layout()
    {
        base.Layout();
        var (tree, people) = Fit();
        if ((int)tree != _tree.Given || (int)people != _people.Given)
        {
            // What is shown can't change while AppKit gives everything its place.
            LaySoon();
        }

        var at = Sides.Lay((int)Bounds.Width, _tree.Given, _people.Given, _app.Preferences.TreeSide, _app.Preferences.NickListSide);
        Put(_area, at.AreaAt, at.Area);
        foreach (var (list, x, size, edge) in new[] { (_tree, at.TreeAt, at.Tree, at.TreeSizerAt), (_people, at.PeopleAt, at.People, at.PeopleSizerAt) })
        {
            if (size > 0)
            {
                Put(list.Box, x, size);
                Put(list.Sizer, edge, SplitLook.Between);
            }
        }

        Window?.RecalculateKeyViewLoop();

        void Put(NSView part, int x, int size) => part.Frame = new(x, 0, size, Bounds.Height);
    }

    private (double Tree, double People) Fit()
    {
        var p = _app.Preferences;
        double Wanted(List list) => !list.IsWanted ? 0 : list.Dragged ?? (list.IsTree ? p.TreeWidth : p.NickListWidth);
        bool Keeps(List list) => list.IsWanted && (_asked == list || list.HasFocus);
        return Sides.Fit(Bounds.Width, Wanted(_tree), Wanted(_people), SplitLook.LeastWidth * p.TextScale, p.TextScale, p.HidesListsWhenNarrow, Keeps(_tree), Keeps(_people));
    }

    /// <summary>Never more than half of the window.</summary>
    private double WidestOf(List list) => Bounds.Width > 0 ? Math.Min(list.Widest(), Bounds.Width / 2) : list.Widest();

    private static string Told(List list) => list.Given.ToString(CultureInfo.CurrentCulture);

    private void Resize(List list, double width)
    {
        Sides.Keep(_app.Preferences, list.IsTree, width);
        _app.SaveSoon();
        Lay();
        _say(Told(list));
    }

    private void NameSizers()
    {
        foreach (var list in new[] { _tree, _people })
        {
            list.Sizer.Say(Sides.NameOf(list.IsTree), Told(list));
        }
    }

    /// <summary>A list, and what is between it and the messages.</summary>
    private sealed class List
    {
        private readonly SideArea _owner;

        /// <summary>Its width when the mouse took hold of its edge.</summary>
        private int _before;

        public List(SideArea owner, NSView box, Func<double> widest, bool isTree)
        {
            (_owner, Box, Widest, IsTree) = (owner, box, widest, isTree);
            Box.Hidden = Sizer.Hidden = true;
            Sizer.Turn(isBelow: false);
            Sizer.Stepped += by => owner.Resize(this, Sides.Step(Given, by, Side));
            Sizer.Entered += () => owner.Resize(this, owner.WidestOf(this));
            Sizer.DragBegan += () => _before = Given;
            Sizer.Dragged += by =>
            {
                // It can be moved as far as the messages have what they need.
                Dragged = Math.Max(isTree ? Sides.LeastTree : Sides.LeastPeople, _before + (Side == Side.Left ? by.X : -by.X));
                owner.Lay();
                owner.LayoutSubtreeIfNeeded();
            };
            Sizer.DragEnded += () =>
            {
                if (Dragged is not null)
                {
                    Sides.Keep(owner._app.Preferences, isTree, Given);
                    owner._app.SaveSoon();
                }

                Dragged = null;
                owner.Lay();
            };
        }

        public NSView Box { get; }

        public SplitSizer Sizer { get; } = new();

        public Func<double> Widest { get; }

        public bool IsTree { get; }

        public bool IsWanted { get; set; }

        public int Given { get; private set; }

        /// <summary>Its width while the mouse moves its edge.</summary>
        public double? Dragged { get; private set; }

        /// <summary>The keyboard is in it.</summary>
        public bool HasFocus => Box.Window?.FirstResponder is NSView at && at.IsDescendantOf(Box);

        private Side Side => Sides.SideOf(_owner._app.Preferences, IsTree);

        public void Give(double width)
        {
            Given = (int)width;
            Box.Show(width > 0, _owner.Window);
            Sizer.Show(width > 0, _owner.Window);
        }
    }
}
