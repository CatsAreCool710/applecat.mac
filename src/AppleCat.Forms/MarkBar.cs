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

using System.Collections.Immutable;
using AppleCat.Core;

namespace AppleCat.Forms;

/// <summary>
/// Marks beside the scroll bar of the messages: a line across for the first unread one, at the left
/// a dash for what was found, then a dot for a mention, and at the right a ribbon for a bookmark.
/// The keyboard has commands for all of them, so this is only for the mouse and the eyes.
/// </summary>
/// <param name="later">Does something once after a time, on the same thread.</param>
/// <param name="draw">Draws them again.</param>
public sealed class MarkBar(Action<TimeSpan, Action> later, Action draw) : IDisposable
{
    /// <summary>How wide it is.</summary>
    public const int Width = 16;

    /// <summary>How far from a mark, up or down, the mouse still means it.</summary>
    private const double Near = 6;

    /// <summary>How many of them the tip tells about.</summary>
    private const int MostTold = 5;

    /// <summary>The ribbon of a bookmark, around the height of its mark.</summary>
    public static readonly ImmutableArray<(double X, double Y)> Ribbon = [(11.5, -4), (16, -4), (16, 4), (13.75, 1.5), (11.5, 4)];

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(200);

    private ScrollMarks? _marks;
    private Conversation? _where;
    private ImmutableArray<ScrollMark> _shown = [];
    private bool _isWaiting;

    /// <summary>The user wants them.</summary>
    public bool IsOn
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                Show(_where);
            }
        }
    }

    /// <summary>Has the marks of a conversation from now on.</summary>
    public void Show(Conversation? where)
    {
        Dispose();
        _where = where;
        if (where is not null && IsOn)
        {
            _marks = new ScrollMarks(where);
            _marks.Changed += Soon;
        }

        Look();
    }

    /// <summary>Lets go of the conversation.</summary>
    public void Dispose()
    {
        _marks?.Dispose();
        _marks = null;
    }

    /// <summary>Once for however many messages come in a moment.</summary>
    private void Soon()
    {
        if (!_isWaiting)
        {
            _isWaiting = true;
            later(Pause, () =>
            {
                _isWaiting = false;
                Look();
            });
        }
    }

    private void Look()
    {
        _shown = _marks?.List() ?? [];
        draw();
    }

    /// <summary>What to draw, and how high. Many can be in one place, where only one can be seen.</summary>
    /// <param name="top">Where the scroll bar's own track begins.</param>
    /// <param name="height">How long that is.</param>
    public IEnumerable<(ScrollMarkKind Kind, double Y)> Drawn(double top, double height) =>
        _shown.Select(m => (m.Kind, Y: Math.Round(top + (m.At * height)))).Distinct();

    /// <summary>The marks near a height, the nearest first.</summary>
    public IReadOnlyList<ScrollMark> At(double y, double top, double height) =>
        [.. _shown.Select(m => (Mark: m, Away: Math.Abs(top + (m.At * height) - y))).Where(m => m.Away <= Near).OrderBy(m => m.Away).Select(m => m.Mark)];

    /// <summary>What to say about the marks near the mouse, or null when there are none.</summary>
    public static string? TipOf(IReadOnlyList<ScrollMark> near)
    {
        ArgumentNullException.ThrowIfNull(near);
        return near.Count == 0 ? null : string.Join('\n', near.Take(MostTold).Select(m => m.Text)) + (near.Count > MostTold ? $"\nand {near.Count - MostTold} more" : "");
    }

    /// <summary>The message that a click goes to. Null when there is none, or when it is gone by now.</summary>
    public ChatLine? ToGoTo(double y, double top, double height) => At(y, top, height) is [var mark, ..] && _where?.Lines.Contains(mark.Line) == true ? mark.Line : null;

    /// <summary>The color of a kind of mark, as far from the background as one that isn't text has to be.</summary>
    public static Rgb ColorOf(ScrollMarkKind kind, Preferences p, WindowColors colors)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(colors);
        var name = ScrollMark.ColorOf(kind);
        var color = name switch
        {
            "accent" => colors.Accent,
            "found" => colors.Found,
            _ => ChatColors.Of(p, ChatColors.All.First(c => c.Name == name), colors.IsDark, colors.Back),
        };
        return ReadableColors.On(colors.Back, color, p.HasHighContrast ? ReadableColors.Strong : ReadableColors.Mark);
    }
}
