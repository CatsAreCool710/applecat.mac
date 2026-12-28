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
using WebKit;

namespace AppleCat.Mac;

/// <summary>
/// Shows a <see cref="WebField"/> with the WebKit of macOS, which VoiceOver reads as it does a page in a
/// browser. The page is loaded when it is first seen, since each one has a process of its own.
/// </summary>
internal sealed class WebPage : WKWebView, IWKNavigationDelegate, IWKUIDelegate
{
    /// <summary>What the usual menu also has: to load the page again, and to get files.</summary>
    private static readonly string[] Unwanted = ["Reload", "GoBack", "GoForward", "Stop", "Download", "OpenLinkInNewWindow", "OpenImage", "OpenFrame", "Inspect"];

    private readonly WebField _field;
    private bool _isLoading;
    private bool _isLoaded;
    private PageLook? _look;
    private NSObject? _closing;

    public WebPage(WebField field)
        : base(new CGRect(0, 0, 600, 400), Limits)
    {
        _field = field;
        TranslatesAutoresizingMaskIntoConstraints = false;
        this.Name(field.Name);
        (NavigationDelegate, UIDelegate) = (this, this);
        field.Going += Go;
    }

    private static WKWebViewConfiguration Limits
    {
        get
        {
            var all = new WKWebViewConfiguration { WebsiteDataStore = WKWebsiteDataStore.NonPersistentDataStore };

            // A script in a page doesn't run. Those of this class do.
            all.DefaultWebpagePreferences!.AllowsContentJavaScript = false;

            // Tab goes from link to link, and out of the page after the last one.
            all.Preferences.TabFocusesLinks = true;
            return all;
        }
    }

    public override void ViewDidMoveToWindow()
    {
        base.ViewDidMoveToWindow();
        Theme.Changed -= Repaint;
        _closing?.Dispose();
        _closing = null;
        if (Window is null)
        {
            return;
        }

        Theme.Changed += Repaint;

        // The page is still in a window that was closed, and would be kept with its process.
        _closing = NSWindow.Notifications.ObserveWillClose(Window, (_, _) => RemoveFromSuperview());
        if (_isLoading)
        {
            Repaint();
            return;
        }

        _isLoading = true;
        _look = Theme.Page;
        Paint(_look);
        LoadHtmlString(_field.Html(_look), null!);
    }

    public override void WillOpenMenu(NSMenu menu, NSEvent theEvent)
    {
        base.WillOpenMenu(menu, theEvent);
        foreach (var item in menu.Items.Where(i => Unwanted.Any(u => i.Identifier?.Contains(u, StringComparison.Ordinal) == true)).ToList())
        {
            menu.RemoveItem(item);
        }
    }

    /// <summary>Only the page itself is loaded here.</summary>
    [Export("webView:decidePolicyForNavigationAction:decisionHandler:")]
    public void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction, Action<WKNavigationActionPolicy> decisionHandler)
    {
        if (!_isLoaded && navigationAction.NavigationType == WKNavigationType.Other)
        {
            decisionHandler(WKNavigationActionPolicy.Allow);
            return;
        }

        decisionHandler(WKNavigationActionPolicy.Cancel);
        if (navigationAction.NavigationType is WKNavigationType.LinkActivated or WKNavigationType.Other)
        {
            var address = navigationAction.Request.Url?.AbsoluteString;
            BeginInvokeOnMainThread(() => _field.Follow(address));
        }
    }

    [Export("webView:didFinishNavigation:")]
    public void DidFinishNavigation(WKWebView webView, WKNavigation navigation)
    {
        _isLoaded = true;
        if (_field.Place.Length > 0)
        {
            Go();
        }
    }

    /// <summary>macOS ended the process of the page, such as when memory was needed.</summary>
    [Export("webViewWebContentProcessDidTerminate:")]
    public void ContentProcessDidTerminate(WKWebView webView)
    {
        _isLoaded = false;
        _look = Theme.Page;
        LoadHtmlString(_field.Html(_look), null!);
    }

    private void Go()
    {
        if (_isLoaded)
        {
            Run(_field.GoingScript);
        }
    }

    private void Repaint()
    {
        if (_look != Theme.Page)
        {
            _look = Theme.Page;
            Paint(_look);
            if (_isLoaded)
            {
                Run(WebField.StyleScript(_look));
            }
        }
    }

    /// <summary>What is seen beside the page, and when it is scrolled past its end.</summary>
    private void Paint(PageLook look) => UnderPageBackgroundColor = look.Colors.Back.ToColor();

    private void Run(string script) => EvaluateJavaScript(script, static (_, error) =>
    {
        if (error is not null)
        {
            // The page is as it was, and can be read.
            ErrorLog.Write(new NSErrorException(error));
        }
    });
}
