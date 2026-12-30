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
/// Colors and fonts. The controls look as the system has them until the user has a color theme,
/// colors of their own or high contrast, and then all of the window follows those. The messages
/// always have colors of their own, so that what is written on them can be read for certain.
/// </summary>
internal static partial class Theme
{
    private static bool _hasLargeTargets;
    private static bool _isCompact;
    private static string? _look;

    /// <summary>What the controls look like is new.</summary>
    public static event Action? Changed;

    /// <summary>What everything is drawn with that the system doesn't draw.</summary>
    public static WindowColors Colors { get; private set; } = WindowColors.Light;

    /// <summary>The controls have the user's colors too, and not those of the system.</summary>
    public static bool IsPainted { get; private set; }

    /// <summary>The colors of conversations and people in lists.</summary>
    public static RowColors Rows { get; private set; } = RowsOf(new(), WindowColors.Light, isPainted: false);

    /// <summary>What shows that someone wants the user.</summary>
    public static Rgb Attention => IsPainted ? Colors.Accent : Colors.IsDark ? new(0xFF, 0x9D, 0x5C) : new(0xB3, 0x47, 0x00);

    /// <summary>How wide the outline is around what has the keyboard, where AppKit draws none.</summary>
    public static NFloat OutlineWidth { get; private set; } = 2;

    /// <summary>The bar on a selected row without the keyboard.</summary>
    public static NFloat SelectionWidth { get; private set; } = 4;

    /// <summary>Leave room for the wider bar even when no row is selected, so nothing moves.</summary>
    public const int SelectionSpace = 7;

    /// <summary>The space above and below a message.</summary>
    public static NFloat MessageSpace { get; private set; } = 3;

    /// <summary>How high a row of a list is at least.</summary>
    public static NFloat RowHeight => NFloat.Max(RowWith(1), _hasLargeTargets ? 44 : 0);

    /// <summary>The same, for a list whose text has a size of its own in percent.</summary>
    public static NFloat RowHeightOf(int percent) => NFloat.Max(RowHeight, RowWith(percent / (NFloat)100));

    /// <summary>The space above and below the text of a row.</summary>
    public static NFloat RowSpace => _isCompact ? 1 : 3;

    /// <summary>How high a line of the font of lists is. Some fonts are far higher than their size says.</summary>
    public static NFloat LineHeight { get; private set; } = 16;

    private static NFloat RowWith(NFloat scale) =>
        NFloat.Max((Control.PointSize * scale) + (_isCompact ? 5 : 11), NFloat.Ceiling(LineHeight * scale) + (2 * RowSpace));

    public static NSControlSize ButtonSize => _hasLargeTargets ? NSControlSize.Large : NSControlSize.Regular;

    /// <summary>What to go by where the user goes by the system. While AppleCat has a look of its own, only the settings of the system say it.</summary>
    public static bool IsSystemDark => NSApplication.SharedApplication is { Appearance: null } app
        ? app.EffectiveAppearance.FindBestMatch([NSAppearance.NameAqua, NSAppearance.NameDarkAqua]) == NSAppearance.NameDarkAqua
        : NSUserDefaults.StandardUserDefaults.StringForKey("AppleInterfaceStyle") == "Dark";

    /// <summary>The accent color that is chosen in the settings of the system.</summary>
    private static Rgb? SystemAccent
    {
        get
        {
            if (NSColor.ControlAccent.UsingColorSpace(NSColorSpace.SRGBColorSpace) is not { } color)
            {
                return null;
            }

            static byte Of(NFloat part) => (byte)Math.Round(Math.Clamp((double)part, 0, 1) * 255);
            color.GetRgba(out var red, out var green, out var blue, out _);
            return new(Of(red), Of(green), Of(blue));
        }
    }

    /// <summary>What a title bar has in the colors of the theme, or null when it is left to the system.</summary>
    public static TitleBarColors? TitleBar { get; private set; }

    /// <summary>What web pages go by.</summary>
    public static PageLook Page { get; private set; } = new(WindowColors.Light, "", 1);

    /// <summary>The font of labels and lists.</summary>
    public static NSFont Control { get; private set; } = NSFont.SystemFontOfSize(NSFont.SystemFontSize)!;

    /// <summary>The font of the message box.</summary>
    public static NSFont Box { get; private set; } = Control;

    /// <summary>The font of messages, plain and bold.</summary>
    public static (NSFont Plain, NSFont Bold) Messages { get; private set; } = (Control, NSFont.BoldSystemFontOfSize(NSFont.SystemFontSize)!);

    /// <summary>A message by itself, on the background of a text box.</summary>
    public static LineComposer Written { get; private set; } = new(new(), hasColors: true, WindowColors.Light.Back);

    public static void Use(Preferences p)
    {
        var app = NSApplication.SharedApplication;
        Accents.System = SystemAccent;
        var before = (Colors, IsPainted, TitleBar, Page);
        (_hasLargeTargets, _isCompact) = (p.HasLargeTargets, p.IsCompact);
        MessageSpace = p.Spacing switch { MessageSpacing.Tight => _isCompact ? 0 : 1, MessageSpacing.Relaxed => 7, _ => 3 };
        OutlineWidth = (p.HasHighContrast ? 3 : 2) * (p.HasThickFocus ? 2 : 1);
        SelectionWidth = p.HasThickFocus ? 6 : 4;
        (Colors, IsPainted) = (ColorsOf(p), Follows(p));
        var shown = Shown(p);
        Rows = RowsOf(shown, Colors, IsPainted);
        Written = new(shown, hasColors: true, Colors.Back);

        // With the colors of the system, the title bar has them already.
        TitleBar = IsPainted ? TitleBarColors.Of(p, Colors, isContrast: false) : null;
        var look = !IsPainted && p.Theme == ThemeChoice.System ? null : (Colors.IsDark, p.HasHighContrast) switch
        {
            // AppKit has its own look with strong contrast, for every control.
            (true, true) => NSAppearance.NameAccessibilityHighContrastDarkAqua,
            (true, _) => NSAppearance.NameDarkAqua,
            (_, true) => NSAppearance.NameAccessibilityHighContrastAqua,
            _ => NSAppearance.NameAqua,
        };
        if (look?.ToString() != _look)
        {
            // Setting even the same one tells everyone who listens that it is new, and they come here again.
            _look = look?.ToString();
            app.Appearance = look is null ? null : NSAppearance.GetAppearance(look);
        }

        var size = NSFont.SystemFontSize * (NFloat)p.TextScale;
        Control = FontOf(p.WindowFont, size);
        using (var layout = new NSLayoutManager())
        {
            LineHeight = layout.GetDefaultLineHeight(Control);
        }

        Box = FontOf(p.WindowFont, size * p.BoxSize / 100);
        Messages = FontsOf(p);
        Page = new(Colors, p.WindowFont, p.TextScale);
        if (before != (Colors, IsPainted, TitleBar, Page))
        {
            Changed?.Invoke();
        }
    }

    /// <summary>The colors of some preferences, which needn't be in use.</summary>
    public static WindowColors ColorsOf(Preferences p) => WindowColors.Of(Shown(p), IsSystemDark);

    /// <summary>The preferences as they are shown. Whoever has the system increase the contrast has more of it in the messages too.</summary>
    public static Preferences Shown(Preferences p)
    {
        if (p.HasHighContrast || !NSWorkspace.SharedWorkspace.AccessibilityDisplayShouldIncreaseContrast)
        {
            return p;
        }

        var shown = new Settings { Preferences = p }.Copy().Preferences;
        shown.HasHighContrast = true;
        return shown;
    }

    /// <summary>The font of messages with some preferences, plain and bold.</summary>
    public static (NSFont Plain, NSFont Bold) FontsOf(Preferences p)
    {
        var size = NSFont.SystemFontSize * (NFloat)p.TextScale * p.MessageSize / 100;
        var plain = FontOf(p.Font, size);
        return (plain, Bold(plain));
    }

    /// <summary>A font by its name, or that of the system where there is no such font, or no name.</summary>
    private static NSFont FontOf(string name, NFloat size) =>
        (name.Length == 0 ? null : NSFontManager.SharedFontManager.FontWithFamily(name, default, 5, size)) ?? NSFont.SystemFontOfSize(size)!;

    /// <summary>
    /// How solid a window is, from 0 to 1. Whoever has the system put more contrast into everything, or
    /// have nothing shine through, has solid ones.
    /// </summary>
    public static NFloat OpacityOf(Preferences p) =>
        WindowOpacity.Of(p, Shown(p).HasHighContrast || NSWorkspace.SharedWorkspace.AccessibilityDisplayShouldReduceTransparency) / (NFloat)100;

    /// <summary>The same font in bold, or as it is when it has no bold.</summary>
    public static NSFont Bold(NSFont font) => NSFontManager.SharedFontManager.ConvertFont(font, NSFontTraitMask.Bold) ?? font;

    /// <summary>The same font in italics, or null when it has none.</summary>
    public static NSFont? Italic(NSFont font) =>
        NSFontManager.SharedFontManager.ConvertFont(font, NSFontTraitMask.Italic) is { } italic && NSFontManager.SharedFontManager.TraitsOfFont(italic).HasFlag(NSFontTraitMask.Italic) ? italic : null;

    public static NSColor ToColor(this Rgb color) => NSColor.FromSrgb(color.R / (NFloat)255, color.G / (NFloat)255, color.B / (NFloat)255, 1);
}
