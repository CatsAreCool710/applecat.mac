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
/// The system's own window for colors. It opens with its sliders and the boxes for numbers, which are
/// names and values for VoiceOver, where the wheel is only a picture. It has no buttons to agree or to
/// cancel, so those are added below.
/// </summary>
internal static class ColorPicker
{
    private static Action? _stop;

    /// <summary>The color, or null when it was cancelled.</summary>
    /// <param name="owner">The window that gets the keyboard back.</param>
    public static async Task<Rgb?> AskAsync(NSWindow owner, string title, Rgb now)
    {
        // There is only one such window in a program.
        _stop?.Invoke();
        var answer = new TaskCompletionSource<Rgb?>(TaskCreationOptions.RunContinuationsAsynchronously);
        NSColorPanel.SetPickerMode(NSColorPanelMode.RGB);
        var panel = NSColorPanel.SharedColorPanel;

        // It tells whatever text has the keyboard about each color, and that would get it.
        // The field editor is shared. Ask whose it is while it is still in that field.
        var before = owner.FirstResponder;
        before = (before as NSTextView)?.WeakDelegate as NSView ?? before;
        owner.MakeFirstResponder(null);
        var cancel = Views.Button("Cancel", () => answer.TrySetResult(null));
        var ok = Views.Button("OK", () =>
        {
            // What is still being typed into one of its boxes counts too.
            panel.MakeFirstResponder(null);
            answer.TrySetResult(From(panel.Color));
        });
        (cancel.KeyEquivalent, ok.KeyEquivalent) = ("\u001b", "\r");
        var buttons = Views.Row(8, cancel, ok);
        buttons.EdgeInsets = new NSEdgeInsets(8, 12, 12, 12);
        buttons.TranslatesAutoresizingMaskIntoConstraints = true;
        buttons.SetFrameSize(buttons.FittingSize);
        (panel.ShowsAlpha, panel.Title, panel.AccessoryView, panel.Color) = (false, title, buttons, now.ToColor());
        void Closed(object? sender, EventArgs e) => answer.TrySetResult(null);
        panel.WillClose += Closed;
        Action stop = () => answer.TrySetResult(null);
        _stop = stop;
        panel.MakeKeyAndOrderFront(null);
        try
        {
            return await answer.Task;
        }
        finally
        {
            panel.WillClose -= Closed;
            if (_stop == stop)
            {
                _stop = null;
                panel.OrderOut(null);
                panel.AccessoryView = null!;
                owner.MakeKeyAndOrderFront(null);
                owner.MakeFirstResponder(before);
            }
        }
    }

    private static Rgb? From(NSColor color)
    {
        static byte Part(NFloat value) => (byte)Math.Round(Math.Clamp((double)value, 0, 1) * 255);
        return color.UsingColorSpace(NSColorSpace.SRGBColorSpace) is { } its ? new(Part(its.RedComponent), Part(its.GreenComponent), Part(its.BlueComponent)) : null;
    }
}
