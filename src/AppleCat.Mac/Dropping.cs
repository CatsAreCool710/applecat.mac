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

/// <summary>The same feedback on the window and on a message box, which AppKit asks separately.</summary>
internal sealed class FileDrop(Func<CGPoint, ChatPane> at, Action<string> tell, Action<ChatPane, Conversation, IReadOnlyList<string>> send)
{
    private IReadOnlyList<string>? _files;
    private ChatPane? _marked;

    // A null result leaves a drag of text to the message box.
    public NSDragOperation? Enter(INSDraggingInfo sender)
    {
        End();
        if (Dropping.FilesOn(sender.DraggingPasteboard) is not { Count: > 0 } files)
        {
            return null;
        }

        // AppKit asks again and again while the mouse is there. Read the files only once.
        if (!files.Any(File.Exists))
        {
            _files = [];
            tell(files.Any(Directory.Exists) ? "Folders can't be sent" : "The files couldn't be found");
        }
        else
        {
            _files = files;
        }

        return Update(sender);
    }

    public NSDragOperation? Update(INSDraggingInfo sender)
    {
        if (_files is null)
        {
            return null;
        }

        var pane = at(sender.DraggingLocation);
        Mark(_files.Count > 0 && pane.Shown is { IsClosed: false, Network.CanSendFiles: true } ? pane : null);
        return _marked is null ? NSDragOperation.None : NSDragOperation.Copy;
    }

    public bool? Drop(INSDraggingInfo sender)
    {
        if (_files is not { } files)
        {
            return null;
        }

        var canSend = Update(sender) == NSDragOperation.Copy;
        var pane = _marked;
        End();
        if (!canSend || pane?.Shown is not { } where)
        {
            return false;
        }

        // The source program waits for this method. Keep the destination even if another chat opens.
        Views.Later(() => send(pane, where, files));
        return true;
    }

    public void End()
    {
        _files = null;
        Mark(null);
    }

    private void Mark(ChatPane? pane)
    {
        if (pane == _marked)
        {
            return;
        }

        if (_marked?.View.Layer is { } before)
        {
            before.BorderWidth = 0;
        }

        _marked = pane;
        if (pane is not null)
        {
            pane.View.WantsLayer = true;
            if (pane.View.Layer is { } layer)
            {
                layer.BorderColor = NSColor.ControlAccent.CGColor;
                layer.BorderWidth = 3;
            }
        }
    }
}

/// <summary>The whole of a window, which takes files that are dropped on it.</summary>
internal sealed class DropView : NSView
{
    public DropView() => RegisterForDraggedTypes([Dropping.Files]);

    /// <summary>Dialogs can also accept folders, for instance to import logs.</summary>
    public Action<IReadOnlyList<string>, CGPoint>? Dropped { get; init; }

    public FileDrop? Upload { get; init; }

    public override NSDragOperation DraggingEntered(INSDraggingInfo sender) =>
        Upload is null ? NSDragOperation.Copy : Upload.Enter(sender) ?? NSDragOperation.None;

    public override NSDragOperation DraggingUpdated(INSDraggingInfo sender) =>
        Upload is null ? NSDragOperation.Copy : Upload.Update(sender) ?? NSDragOperation.None;

    public override void DraggingExited(INSDraggingInfo? sender) => Upload?.End();

    public override void DraggingEnded(INSDraggingInfo sender) => Upload?.End();

    public override bool PerformDragOperation(INSDraggingInfo sender)
    {
        if (Upload is not null)
        {
            return Upload.Drop(sender) == true;
        }

        if (Dropped is not { } dropped || Dropping.FilesOn(sender.DraggingPasteboard) is not { Count: > 0 } files)
        {
            return false;
        }

        // The program that they come from waits until this is over.
        var place = sender.DraggingLocation;
        Views.Later(() => dropped(files, place));
        return true;
    }
}

/// <summary>The message box, which sends files instead of taking their names.</summary>
internal sealed class MessageBox(Func<bool> paste, FileDrop upload) : NSTextView(new CGRect(0, 0, 300, 80))
{
    /// <summary>Keys that are something else here. True when they were.</summary>
    public Func<NSEvent, bool>? Pressed { get; set; }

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

    public override NSDragOperation DraggingEntered(INSDraggingInfo sender) => upload.Enter(sender) ?? base.DraggingEntered(sender);

    public override NSDragOperation DraggingUpdated(INSDraggingInfo sender) => upload.Update(sender) ?? base.DraggingUpdated(sender);

    public override void DraggingExited(INSDraggingInfo? sender)
    {
        upload.End();
        base.DraggingExited(sender);
    }

    public override void DraggingEnded(INSDraggingInfo sender)
    {
        upload.End();
        base.DraggingEnded(sender);
    }

    public override bool PerformDragOperation(INSDraggingInfo sender)
    {
        if (upload.Drop(sender) is { } sent)
        {
            return sent;
        }

        var isDone = false;
        Pasting(() => isDone = base.PerformDragOperation(sender));
        return isDone;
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
