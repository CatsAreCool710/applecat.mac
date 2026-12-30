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



namespace AppleCat.Mac;

/// <summary>Files and pictures from other programs, by dragging and by copying.</summary>
internal static class Dropping
{
    public static string Files { get; } = NSPasteboardType.FileUrl.GetConstant()!;

    /// <summary>A conversation that is dragged to another place in its list. Nothing else takes it.</summary>
    public const string Row = "io.github.applecat.row";

    /// <summary>What goes along with the mouse. Which conversation it is, only the list needs to know.</summary>
    public static NSPasteboardItem NewRow()
    {
        var item = new NSPasteboardItem();
        using var nothing = NSData.FromArray([0]);
        item.SetDataForType(nothing, Row);
        return item;
    }

    /// <summary>The files that were copied or are being dragged.</summary>
    public static IReadOnlyList<string> FilesOn(NSPasteboard board)
    {
        var kind = new ObjCRuntime.Class(typeof(NSUrl));
        return [.. (board.ReadObjectsForClasses([kind], null) ?? []).OfType<NSUrl>().Where(u => u.IsFileUrl).Select(u => u.Path).OfType<string>()];
    }

    /// <summary>A picture that was copied without any text, as a PNG file.</summary>
    public static byte[]? PictureOn(NSPasteboard board)
    {
        if (board.GetAvailableTypeFromArray([NSPasteboardType.String.GetConstant()!]) is not null)
        {
            return null;
        }

        if (board.GetDataForType(NSPasteboardType.Png.GetConstant()!) is { } png)
        {
            return png.ToArray();
        }

        // What was copied from the screen is often only there in this older kind.
        return board.GetDataForType(NSPasteboardType.Tiff.GetConstant()!) is { } tiff && NSBitmapImageRep.ImageRepFromData(tiff) is NSBitmapImageRep picture
            ? picture.RepresentationUsingTypeProperties(NSBitmapImageFileType.Png)?.ToArray() : null;
    }
}

/// <summary>The whole of a window, which takes files that are dropped on it.</summary>
internal sealed class DropView : NSView
{
    public DropView() => RegisterForDraggedTypes([Dropping.Files]);

    /// <summary>Files, and where in the window they were dropped.</summary>
    public required Action<IReadOnlyList<string>, CGPoint> Dropped { get; init; }

    public override NSDragOperation DraggingEntered(INSDraggingInfo sender) => NSDragOperation.Copy;

    public override bool PerformDragOperation(INSDraggingInfo sender)
    {
        if (Dropping.FilesOn(sender.DraggingPasteboard) is not { Count: > 0 } files)
        {
            return false;
        }

        // The program that they come from waits until this is over.
        var place = sender.DraggingLocation;
        Views.Later(() => Dropped(files, place));
        return true;
    }
}

/// <summary>The message box, which sends files instead of taking their names.</summary>
internal sealed class MessageBox(Func<bool> paste, Action<IReadOnlyList<string>> dropped) : NSTextView(new CGRect(0, 0, 300, 80))
{
    /// <summary>Keys that are something else here. True when they were.</summary>
    public Func<NSEvent, bool>? Pressed { get; set; }

    public Action? Send { get; set; }

    /// <summary>The menu that the system made for its text, with an entry to send it.</summary>
    public NSMenu WithSend(NSMenu menu)
    {
        if (menu.ItemWithTitle("Send") is null)
        {
            if (menu.Count > 0)
            {
                menu.AddItem(NSMenuItem.SeparatorItem);
            }

            menu.AddItem(new NSMenuItem("Send", "", (_, _) => Views.Later(() => Send?.Invoke()), _ => !string.IsNullOrEmpty(Value)));
        }

        return menu;
    }

    /// <summary>The keyboard goes elsewhere.</summary>
    public Action? Left { get; set; }

    /// <summary>What changes now comes from the clipboard, another program or a drag, and nobody typed it.</summary>
    public bool IsPasting { get; private set; }

    public override bool ResignFirstResponder()
    {
        Left?.Invoke();
        return base.ResignFirstResponder();
    }

    public override bool PerformKeyEquivalent(NSEvent theEvent) =>
        (Window?.FirstResponder == this && theEvent.Type == NSEventType.KeyDown && Pressed?.Invoke(theEvent) == true) || base.PerformKeyEquivalent(theEvent);

    public override void Paste(NSObject? sender)
    {
        if (!paste())
        {
            Pasting(() => base.Paste(sender!));
        }
    }

    /// <summary>What Command+V does here.</summary>
    public override void PasteAsPlainText(NSObject? sender)
    {
        if (!paste())
        {
            Pasting(() => base.PasteAsPlainText(sender!));
        }
    }

    /// <summary>Control+Y brings back what Control+K took out, which can be from another box.</summary>
    public void Yanks()
    {
        // AppKit does it right after this, and has nothing to override.
        IsPasting = true;
        Views.Later(() => IsPasting = false);
    }

    /// <summary>Services put their text in this way.</summary>
    public override bool ReadSelectionFromPasteboard(NSPasteboard pboard)
    {
        var isDone = false;
        Pasting(() => isDone = base.ReadSelectionFromPasteboard(pboard));
        return isDone;
    }

    public override bool ReadSelectionFromPasteboard(NSPasteboard pboard, string type)
    {
        var isDone = false;
        Pasting(() => isDone = base.ReadSelectionFromPasteboard(pboard, type));
        return isDone;
    }

    public override bool PerformDragOperation(INSDraggingInfo sender)
    {
        if (Dropping.FilesOn(sender.DraggingPasteboard) is not { Count: > 0 } files)
        {
            var isDone = false;
            Pasting(() => isDone = base.PerformDragOperation(sender));
            return isDone;
        }

        Views.Later(() => dropped(files));
        return true;
    }

    private void Pasting(Action insert)
    {
        // One of these can go through another.
        var before = IsPasting;
        IsPasting = true;
        try
        {
            insert();
        }
        finally
        {
            IsPasting = before;
        }
    }
}
