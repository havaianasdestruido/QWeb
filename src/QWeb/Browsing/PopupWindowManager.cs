using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace QWeb.Browsing
{
    /// <summary>Owns script-opened native windows and their opener/message relationship.</summary>
    internal sealed class PopupWindowManager : IDisposable
    {
        sealed class Entry
        {
            public string Id, Name, Opener;
            public Form Form;
            public QWebView View;
            public bool Closed;
        }

        readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        int sequence;
        bool disposed;

        public void RegisterRoot(string id, QWebView view)
        {
            entries[id] = new Entry { Id = id, View = view };
        }

        public string Open(string openerId, string url, string name, string features)
        {
            if (disposed || !entries.TryGetValue(openerId, out Entry opener) || opener.Closed) return "";
            if (opener.Form == null && opener.View != null) opener.Form = opener.View.FindForm();
            name = name ?? "";
            Entry existing = !string.IsNullOrEmpty(name) ? FindByName(name) : null;
            if (existing != null)
            {
                existing.Form?.Activate();
                Navigate(existing, url);
                return existing.Id;
            }

            var settings = ParseFeatures(features);
            var form = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                AutoScaleMode = AutoScaleMode.None,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                ClientSize = new Size(settings.Width, settings.Height),
                Location = new Point(settings.Left ?? (opener.Form != null ? opener.Form.Left : 0),
                    settings.Top ?? (opener.Form != null ? opener.Form.Top : 0)),
                Text = "QWeb popup"
            };
            string id = "popup-" + (++sequence).ToString(CultureInfo.InvariantCulture);
            var view = new QWebView(this, id, openerId) { Dock = DockStyle.Fill };
            form.Controls.Add(view);
            var entry = new Entry { Id = id, Name = name, Opener = openerId, Form = form, View = view };
            entries[id] = entry;
            form.FormClosed += (s, e) =>
            {
                entry.Closed = true;
                if (!view.IsDisposed) view.Dispose();
            };
            if (opener.Form != null) form.Show(opener.Form); else form.Show();
            // WinForms can resize borderless forms while applying the monitor DPI.
            // Reapply the requested browser window dimensions after the first show.
            form.ClientSize = new Size(settings.Width, settings.Height);
            Navigate(entry, url);
            BrowserLog.Write("popup", "Opened " + id + " name=" + name + " url=" + url +
                " client=" + form.ClientSize + " bounds=" + form.Bounds);
            return id;
        }

        Entry FindByName(string name)
        {
            foreach (Entry entry in entries.Values)
                if (!entry.Closed && string.Equals(entry.Name, name, StringComparison.Ordinal)) return entry;
            return null;
        }

        static void Navigate(Entry entry, string value)
        {
            if (entry == null || entry.Closed || entry.View == null) return;
            Uri target;
            if (Uri.TryCreate(entry.View.Url, value ?? "", out target)) entry.View.Navigate(target.AbsoluteUri);
            else if (Uri.TryCreate(value, UriKind.Absolute, out target)) entry.View.Navigate(target.AbsoluteUri);
        }

        public string Action(string id, string action, string value)
        {
            if (!entries.TryGetValue(id ?? "", out Entry entry)) return action == "closed" ? "true" : "";
            switch (action)
            {
                case "closed": return entry.Closed || entry.Form == null || entry.Form.IsDisposed ? "true" : "false";
                case "close":
                    if (!entry.Closed && entry.Form != null && !entry.Form.IsDisposed) entry.Form.Close();
                    return "";
                case "navigate": Navigate(entry, value); return "";
                case "focus": if (!entry.Closed && entry.Form != null && !entry.Form.IsDisposed) entry.Form.Activate(); return "";
                case "blur": if (!entry.Closed && entry.Form != null && !entry.Form.IsDisposed) entry.Form.Owner?.Activate(); return "";
                case "move":
                    if (!entry.Closed && entry.Form != null && !entry.Form.IsDisposed && ParsePair(value, out int x, out int y)) entry.Form.Location = new Point(x, y);
                    return "";
                case "resize":
                    if (!entry.Closed && entry.Form != null && !entry.Form.IsDisposed && ParsePair(value, out int w, out int h))
                        entry.Form.ClientSize = new Size(Math.Max(1, w), Math.Max(1, h));
                    return "";
                default: return "";
            }
        }

        public void PostMessage(string targetId, string sourceId, string json, string targetOrigin)
        {
            if (!entries.TryGetValue(targetId ?? "", out Entry target) || target.Closed || target.View == null) return;
            Uri source = entries.TryGetValue(sourceId ?? "", out Entry sender) ? sender.View?.Url : null;
            Uri destination = target.View.Url;
            string origin = source == null ? "null" : source.GetLeftPart(UriPartial.Authority);
            if (!string.IsNullOrEmpty(targetOrigin) && targetOrigin != "*" &&
                (destination == null || !string.Equals(targetOrigin, destination.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))) return;
            target.View.ReceiveMessage(json ?? "null", origin);
        }

        static bool ParsePair(string value, out int first, out int second)
        {
            first = second = 0;
            string[] parts = (value ?? "").Split(',');
            return parts.Length == 2 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out first) &&
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out second);
        }

        sealed class Features { public int Width = 800, Height = 600; public int? Left, Top; }
        static Features ParseFeatures(string text)
        {
            var result = new Features();
            foreach (Match match in Regex.Matches(text ?? "", @"(?:^|[,\s])\s*(width|height|left|top|screenX|screenY)\s*=\s*(-?\d+)", RegexOptions.IgnoreCase))
            {
                if (!int.TryParse(match.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) continue;
                switch (match.Groups[1].Value.ToLowerInvariant())
                {
                    case "width": result.Width = Math.Max(1, value); break;
                    case "height": result.Height = Math.Max(1, value); break;
                    case "left": case "screenx": result.Left = value; break;
                    case "top": case "screeny": result.Top = value; break;
                }
            }
            return result;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (Entry entry in entries.Values)
            {
                if (entry.Form != null && !entry.Form.IsDisposed) entry.Form.Close();
            }
            entries.Clear();
        }
    }
}
