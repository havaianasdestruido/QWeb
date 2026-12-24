using QWeb.DOM.Duckling;
using QWeb.Controls;
using QWeb.Extensions;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QWeb.Browsing
{
    partial class QWebView
    {
        Point contextPoint;
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);

        void AttachExtensionMenu(ContextMenuStrip menu)
        {
            for (int i = menu.Items.Count - 1; i >= 0; i--)
                if (menu.Items[i].Tag as string == "qweb-extension") menu.Items[i].Dispose();
            contextPoint = PointToClient(Cursor.Position);
            ExtensionManager.Shared.Initialize();
            var items = ExtensionManager.Shared.BuildMenu();
            if (items.Count == 0) return;
            menu.Items.Add(new ToolStripSeparator { Tag = "qweb-extension" });
            foreach (var action in items)
            {
                var item = new ToolStripMenuItem(action.Title) { Tag = "qweb-extension" };
                item.Click += (s, e) =>
                {
                    ExtensionManager.Shared.CurrentContext = CreateExtensionContext(contextPoint);
                    try { action.Run(); }
                    finally { ExtensionManager.Shared.CurrentContext = null; }
                };
                menu.Items.Add(item);
            }
        }

        public ExtensionContext CreateExtensionContext(Point clientPoint)
        {
            var ctx = new ExtensionContext();
            if (page == null || page.Doc == null) return ctx;
            Uri baseUri = page.FinalUri ?? page.Doc.BaseUri ?? Url;
            ctx.Url = baseUri == null ? "" : baseUri.AbsoluteUri;
            ctx.Title = page.Title ?? DocumentTitle ?? "";
            ctx.PageText = page.Doc.Body == null ? "" : page.Doc.Body.TextContent();
            ctx.SelectedText = GetSelectedText();

            foreach (var element in page.Doc.Root.Descendants())
            {
                if (element.TagName == "a")
                {
                    string href = ResolveExtensionUri(element.GetAttribute("href"), baseUri);
                    if (href != null) ctx.Links.Add(href);
                }
                else if (element.TagName == "img")
                {
                    string src = ResolveExtensionUri(element.GetAttribute("src"), baseUri);
                    if (src != null) ctx.Images.Add(src);
                }
            }

            DomElement hit = HitTestElement(clientPoint);
            if (hit != null)
            {
                ctx.ContextTag = (hit.TagName ?? "").ToLowerInvariant();
                ctx.ContextSrc = ResolveExtensionUri(hit.GetAttribute("src"), baseUri) ?? hit.GetAttribute("src") ?? "";
                ctx.ContextHref = ResolveExtensionUri(hit.GetAttribute("href"), baseUri) ?? hit.GetAttribute("href") ?? "";
                ctx.ContextAlt = hit.GetAttribute("alt") ?? "";
            }
            return ctx;
        }

        static string ResolveExtensionUri(string value, Uri baseUri)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            Uri result;
            if (Uri.TryCreate(baseUri, value.Trim(), out result) &&
                (result.Scheme == Uri.UriSchemeHttp || result.Scheme == Uri.UriSchemeHttps || result.Scheme == "data" || result.Scheme == Uri.UriSchemeFile))
                return result.AbsoluteUri;
            return null;
        }

        string GetSelectedText()
        {
            var focused = FindFocusedTextBox(Controls);
            if (focused != null && !string.IsNullOrEmpty(focused.SelectedText)) return focused.SelectedText;
            string selected = FindSelectedLabel(Controls);
            return !string.IsNullOrEmpty(selected) ? selected : renderer?.SelectedText() ?? "";
        }

        static string FindSelectedLabel(Control.ControlCollection controls)
        {
            foreach (Control control in controls)
            {
                var label = control as HtmlLabel;
                if (label != null && !string.IsNullOrEmpty(label.SelectedText)) return label.SelectedText;
                var layer = control as NativeTextLayer;
                if (layer != null && !string.IsNullOrEmpty(layer.SelectedText)) return layer.SelectedText;
                if (control.HasChildren)
                {
                    string selected = FindSelectedLabel(control.Controls);
                    if (!string.IsNullOrEmpty(selected)) return selected;
                }
            }
            return "";
        }

        static TextBoxBase FindFocusedTextBox(Control.ControlCollection controls)
        {
            foreach (Control control in controls)
            {
                var text = control as TextBoxBase;
                if (text != null && text.ContainsFocus) return text;
                if (control.HasChildren)
                {
                    var found = FindFocusedTextBox(control.Controls);
                    if (found != null) return found;
                }
            }
            return null;
        }

        DomElement HitTestElement(Point clientPoint)
        {
            Point screen = PointToScreen(clientPoint);
            Control control = Control.FromHandle(WindowFromPoint(screen));
            while (control != null)
            {
                var element = control.Tag as DomElement;
                if (element != null) return element;
                if (control == this) break;
                control = control.Parent;
            }
            return null;
        }
    }
}
