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

/// <summary>Colors and fonts. The controls look as the system has them, and only the messages have colors of their own.</summary>
internal static class Theme
{
    private static readonly Rgb Light = Rgb.White;
    private static readonly Rgb Dark = new(0x1E, 0x1E, 0x1E);

    private static bool _hasFullContrast;
    private static bool _hasLargeTargets;
    private static bool _isCompact;
    private static string? _look;

    public static bool IsDark { get; private set; }

    /// <summary>What messages are written on.</summary>
    public static Rgb Background => !IsDark ? Light : HasHighContrast ? Rgb.Black : Dark;

    public static bool HasHighContrast { get; private set; }

    /// <summary>Times and other details, which are less important than the rest.</summary>
    public static Rgb Dim => _hasFullContrast || HasHighContrast ? Text : IsDark ? new(0xA8, 0xA8, 0xA8) : new(0x5C, 0x5C, 0x5C);

    /// <summary>What shows that someone wants the user.</summary>
    public static Rgb Mention => IsDark ? new(0xFF, 0x9D, 0x5C) : new(0xB3, 0x47, 0x00);

    /// <summary>The space above and below a message.</summary>
    public static NFloat MessageSpace { get; private set; } = 3;

    /// <summary>How high a row of a list is at least.</summary>
    public static NFloat RowHeight => NFloat.Max(Control.PointSize + (_isCompact ? 5 : 11), _hasLargeTargets ? 44 : 0);

    /// <summary>The same, for a list whose text has a size of its own in percent.</summary>
    public static NFloat RowHeightOf(int percent) => NFloat.Max(RowHeight, (Control.PointSize * percent / 100) + (_isCompact ? 5 : 11));

    public static NSControlSize ButtonSize => _hasLargeTargets ? NSControlSize.Large : NSControlSize.Regular;

    public static Rgb Text => IsDark ? Rgb.White : Rgb.Black;

    public static Rgb Selection => IsDark ? new(0x26, 0x4F, 0x78) : new(0xCC, 0xE4, 0xF7);

    public static Rgb Shade => IsDark ? new(0x2A, 0x2A, 0x2A) : new(0xF3, 0xF3, 0xF3);

    /// <summary>The user has the whole system dark.</summary>
    private static bool IsSystemDark => NSUserDefaults.StandardUserDefaults.StringForKey("AppleInterfaceStyle") == "Dark";

    /// <summary>The font of labels and lists.</summary>
    public static NSFont Control { get; private set; } = NSFont.SystemFontOfSize(NSFont.SystemFontSize)!;

    /// <summary>The font of the message box.</summary>
    public static NSFont Box { get; private set; } = Control;

    /// <summary>The font of messages, plain and bold.</summary>
    public static (NSFont Plain, NSFont Bold) Messages { get; private set; } = (Control, NSFont.BoldSystemFontOfSize(NSFont.SystemFontSize)!);

    public static void Use(Preferences p)
    {
        var app = NSApplication.SharedApplication;
        (HasHighContrast, _hasFullContrast, _hasLargeTargets, _isCompact) = (p.HasHighContrast, p.HasFullContrast, p.HasLargeTargets, p.IsCompact);
        MessageSpace = p.Spacing switch { MessageSpacing.Tight => _isCompact ? 0 : 1, MessageSpacing.Relaxed => 7, _ => 3 };
        var look = p.Theme switch
        {
            ThemeChoice.Light => NameOf(isDark: false),
            ThemeChoice.Dark => NameOf(isDark: true),
            _ when p.HasHighContrast => NameOf(IsSystemDark),
            _ => null,
        };
        if (look?.ToString() != _look)
        {
            // Setting even the same one tells everyone who listens that it is new, and they come here again.
            _look = look?.ToString();
            app.Appearance = look is null ? null : NSAppearance.GetAppearance(look);
        }

        IsDark = app.EffectiveAppearance.FindBestMatch([NSAppearance.NameAqua, NSAppearance.NameDarkAqua]) == NSAppearance.NameDarkAqua;

        // AppKit has its own look with strong contrast, for every control.
        NSString NameOf(bool isDark) => (isDark, p.HasHighContrast) switch
        {
            (true, true) => NSAppearance.NameAccessibilityHighContrastDarkAqua,
            (true, _) => NSAppearance.NameDarkAqua,
            (_, true) => NSAppearance.NameAccessibilityHighContrastAqua,
            _ => NSAppearance.NameAqua,
        };
        var size = NSFont.SystemFontSize * (NFloat)p.TextScale;
        Control = NSFont.SystemFontOfSize(size)!;
        Box = NSFont.SystemFontOfSize(size * p.BoxSize / 100)!;
        size = size * p.MessageSize / 100;
        var plain = p.Font.Length == 0 ? null : NSFontManager.SharedFontManager.FontWithFamily(p.Font, default, 5, size);
        plain ??= NSFont.SystemFontOfSize(size)!;
        Messages = (plain, Bold(plain));
    }

    /// <summary>The same font in bold, or as it is when it has no bold.</summary>
    public static NSFont Bold(NSFont font) => NSFontManager.SharedFontManager.ConvertFont(font, NSFontTraitMask.Bold) ?? font;

    public static NSColor ToColor(this Rgb color) => NSColor.FromSrgb(color.R / (NFloat)255, color.G / (NFloat)255, color.B / (NFloat)255, 1);
}
