using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NativeBrowser.Browsing;
using NativeBrowser.Controls;

namespace NativeBrowser
{
    /// <summary>IE11-style shell: round back/forward, address bar, tabs on the same row, favorites bar, status bar.</summary>
    public sealed class MainForm : Form, IMessageFilter
    {
        const string Home = "about:home";
        readonly RoundNavButton back = new RoundNavButton { IsBack = true };
        readonly RoundNavButton fwd = new RoundNavButton { IsBack = false };
        readonly AddressBox addr = new AddressBox();
        readonly TabStrip tabs = new TabStrip();
        readonly IconButton homeBtn = new IconButton { Glyph = Glyph.Home };
        readonly IconButton favBtn = new IconButton { Glyph = Glyph.Star };
        readonly IconButton toolsBtn = new IconButton { Glyph = Glyph.Gear };
        readonly Panel top = new Panel { Height = 44, Dock = DockStyle.Top };
        readonly FlowLayoutPanel favBar = new FlowLayoutPanel { Height = 26, Dock = DockStyle.Top, WrapContents = false, Padding = new Padding(4, 1, 4, 0) };
        readonly Panel host = new Panel { Dock = DockStyle.Fill };
        readonly StatusStrip status = new StatusStrip { SizingGrip = false };
        readonly ToolStripStatusLabel statusText = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft, Text = "Done" };
        readonly ToolStripDropDownButton zoomBtn = new ToolStripDropDownButton("100%");
        readonly List<NativeWebView> views = new List<NativeWebView>();
        readonly List<string[]> favorites = new List<string[]>();
        static readonly string FavFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NativeBrowser", "favorites.txt");

        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);

        NativeWebView Current { get { int i = tabs.SelectedIndex; return i >= 0 && i < views.Count ? views[i] : null; } }

        public MainForm(string[] args)
        {
            Text = "NativeBrowser";
            Size = new Size(1100, 760);
            MinimumSize = new Size(640, 400);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            Font = new Font("Segoe UI", 9f);

            top.Paint += (s, e) =>
            {
                using (var b = new LinearGradientBrush(top.ClientRectangle, Color.FromArgb(244, 248, 253), Color.FromArgb(212, 225, 243), 90f)) e.Graphics.FillRectangle(b, top.ClientRectangle);
            };
            top.Controls.AddRange(new Control[] { back, fwd, addr, tabs, homeBtn, favBtn, toolsBtn });
            favBar.BackColor = Color.FromArgb(246, 249, 253);
            status.BackColor = Color.FromArgb(240, 244, 250);
            zoomBtn.DropDownItems.AddRange(new[] { 50, 75, 100, 125, 150, 200, 300 }.Select(p => (ToolStripItem)new ToolStripMenuItem(p + "%", null, (s, e) => { if (Current != null) Current.ZoomFactor = p / 100f; })).ToArray());
            status.Items.AddRange(new ToolStripItem[] { statusText, zoomBtn });

            Controls.Add(host);
            Controls.Add(favBar);
            Controls.Add(top);
            Controls.Add(status);
            top.Resize += (s, e) => LayoutTop();

            back.Click += (s, e) => { if (Current != null) Current.GoBack(); };
            fwd.Click += (s, e) => { if (Current != null) Current.GoForward(); };
            homeBtn.Click += (s, e) => Open(Home);
            favBtn.Click += (s, e) => ShowFavorites();
            toolsBtn.Click += (s, e) => ShowTools();
            addr.Navigate += (s, text) => { if (Current != null) Current.Navigate(text); };
            addr.RefreshClicked += (s, e) => { if (Current != null) Current.Refresh(); };
            addr.StopClicked += (s, e) => { if (Current != null) Current.Stop(); };
            tabs.SelectedChanged += (s, e) => SyncChrome();
            tabs.NewTabRequested += (s, e) => NewTab(Home);
            tabs.CloseRequested += (s, i) => CloseTab(i);

            LoadFavorites();
            BuildFavBar();
            LayoutTop();
            Application.AddMessageFilter(this);
            FormClosed += (s, e) => Application.RemoveMessageFilter(this);

            if (args.Length == 0) NewTab(Home);
            else foreach (string a in args) NewTab(a);
        }

        // ------------------------------------------------------------------ layout

        void LayoutTop()
        {
            int w = top.ClientSize.Width;
            int centerY = top.ClientSize.Height / 2;
            back.Location = new Point(6, centerY - back.Height / 2);
            fwd.Location = new Point(38, centerY - fwd.Height / 2);
            int right = 3 * 28 + 8;
            int addrLeft = 74;
            int avail = Math.Max(300, w - addrLeft - right - 8);
            int addrW = Math.Max(160, (int)(avail * 0.46));
            addr.SetBounds(addrLeft, centerY - 14, addrW, 28);
            tabs.SetBounds(addr.Right + 8, 12, Math.Max(80, w - addr.Right - 8 - right), 32);
            homeBtn.Location = new Point(w - right + 2, centerY - homeBtn.Height / 2);
            favBtn.Location = new Point(w - right + 30, centerY - favBtn.Height / 2);
            toolsBtn.Location = new Point(w - right + 58, centerY - toolsBtn.Height / 2);
        }

        // ------------------------------------------------------------------ tabs

        void Open(string input) { if (Current != null) Current.Navigate(input); else NewTab(input); }

        void NewTab(string input)
        {
            var v = new NativeWebView { Dock = DockStyle.Fill, Visible = false };
            var item = new TabItem { Tag = v };
            v.TitleChanged += (s, t) => { item.Title = t; tabs.Invalidate(); if (Current == v) SyncChrome(); };
            v.Navigated += (s, e) => { if (Current == v) SyncChrome(); };
            v.Navigating += (s, u) => { if (Current == v) addr.Url = u.OriginalString; };
            v.LoadingChanged += (s, e) => { item.Loading = v.IsLoading; tabs.UpdateLoading(); if (Current == v) SyncChrome(); };
            v.StatusTextChanged += (s, t) => { if (Current == v) statusText.Text = t; };
            v.FaviconChanged += (s, e) => { item.Icon = v.Favicon; tabs.Invalidate(); if (Current == v) SyncChrome(); };
            v.ZoomChanged += (s, e) => { if (Current == v) SyncChrome(); };
            v.NewWindowRequested += (s, u) => NewTab(u.OriginalString);
            host.Controls.Add(v);
            views.Add(v);
            tabs.Tabs.Add(item);
            tabs.SelectedIndex = tabs.Tabs.Count - 1;
            SyncChrome();
            v.Navigate(input);
            v.Focus();
        }

        void CloseTab(int i)
        {
            if (i < 0 || i >= views.Count) return;
            if (views.Count == 1) { Close(); return; }
            NativeWebView v = views[i];
            views.RemoveAt(i);
            tabs.Tabs.RemoveAt(i);
            host.Controls.Remove(v);
            v.Dispose();
            int sel = Math.Min(Math.Max(0, i - 1 < 0 ? 0 : (tabs.SelectedIndex >= i ? tabs.SelectedIndex - 1 : tabs.SelectedIndex)), views.Count - 1);
            tabs.SelectedIndex = -1;
            tabs.SelectedIndex = sel;
        }

        void SyncChrome()
        {
            for (int i = 0; i < views.Count; i++) views[i].Visible = i == tabs.SelectedIndex;
            NativeWebView v = Current;
            if (v == null) return;
            back.Enabled = v.CanGoBack;
            fwd.Enabled = v.CanGoForward;
            addr.Url = v.Url != null ? v.Url.OriginalString : "";
            addr.Loading = v.IsLoading;
            addr.Favicon = v.Favicon;
            Text = (string.IsNullOrEmpty(v.DocumentTitle) ? "New tab" : v.DocumentTitle) + " - NativeBrowser";
            zoomBtn.Text = (int)Math.Round(v.ZoomFactor * 100) + "%";
            if (!v.IsLoading) statusText.Text = "Done";
            tabs.Invalidate();
            v.Focus();
        }

        // ------------------------------------------------------------------ favorites + tools

        void LoadFavorites()
        {
            favorites.Clear();
            try
            {
                if (File.Exists(FavFile))
                    foreach (string l in File.ReadAllLines(FavFile)) { string[] p = l.Split('|'); if (p.Length == 2) favorites.Add(p); }
            }
            catch (IOException) { }
            if (favorites.Count == 0)
            {
                favorites.Add(new[] { "Start page", Home });
                favorites.Add(new[] { "Native test page", "about:test" });
                favorites.Add(new[] { "Example", "http://example.com/" });
                favorites.Add(new[] { "Hacker News", "https://news.ycombinator.com/" });
                favorites.Add(new[] { "DuckDuckGo Lite", "https://lite.duckduckgo.com/lite/" });
            }
        }

        void SaveFavorites()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FavFile));
                File.WriteAllLines(FavFile, favorites.Select(f => f[0] + "|" + f[1]));
            }
            catch (IOException) { }
        }

        void BuildFavBar()
        {
            favBar.Controls.Clear();
            foreach (string[] f in favorites.Take(12))
            {
                string url = f[1];
                var b = new Button { Text = f[0], FlatStyle = FlatStyle.Flat, AutoSize = true, Height = 22, Margin = new Padding(1, 1, 1, 0), BackColor = Color.Transparent, UseVisualStyleBackColor = false };
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(220, 232, 248);
                b.Click += (s, e) => Open(url);
                favBar.Controls.Add(b);
            }
        }

        void AddFavorite()
        {
            NativeWebView v = Current;
            if (v == null || v.Url == null) return;
            favorites.Add(new[] { (v.DocumentTitle ?? "Page").Replace("|", " "), v.Url.OriginalString });
            SaveFavorites();
            BuildFavBar();
        }

        void ShowFavorites()
        {
            var m = new ContextMenuStrip();
            m.Items.Add("Add to favorites\tCtrl+D", null, (s, e) => AddFavorite());
            m.Items.Add(new ToolStripSeparator());
            foreach (string[] f in favorites)
            {
                string url = f[1];
                m.Items.Add(f[0], null, (s, e) => Open(url));
            }
            m.Show(favBtn, new Point(0, favBtn.Height));
        }

        void ShowTools()
        {
            var m = new ContextMenuStrip();
            m.Items.Add("New tab\tCtrl+T", null, (s, e) => NewTab(Home));
            m.Items.Add("View source\tCtrl+U", null, (s, e) => ViewSource());
            var zoom = new ToolStripMenuItem("Zoom");
            zoom.DropDownItems.Add("Zoom in\tCtrl++", null, (s, e) => Zoom(0.1f));
            zoom.DropDownItems.Add("Zoom out\tCtrl+-", null, (s, e) => Zoom(-0.1f));
            zoom.DropDownItems.Add("Reset\tCtrl+0", null, (s, e) => { if (Current != null) Current.ZoomFactor = 1f; });
            m.Items.Add(zoom);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("About NativeBrowser", null, (s, e) => MessageBox.Show(this,
                "NativeBrowser\r\nEvery DOM element is rendered as a real Win32 control.\r\nHTML/CSS engine: VB.NET. Shell + renderer: C#.\r\nNo JavaScript engine.", "About"));
            m.Show(toolsBtn, new Point(0, toolsBtn.Height));
        }

        void ViewSource() { string u = Current != null ? Current.GetSourceUrl() : null; if (u != null) NewTab("view-source:" + u); }
        void Zoom(float d) { if (Current != null) Current.ZoomFactor = (float)Math.Round(Current.ZoomFactor + d, 2); }

        // ------------------------------------------------------------------ keys + wheel

        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            NativeWebView v = Current;
            switch (k)
            {
                case Keys.Control | Keys.T: NewTab(Home); return true;
                case Keys.Control | Keys.W: CloseTab(tabs.SelectedIndex); return true;
                case Keys.Control | Keys.L: case Keys.Alt | Keys.D: case Keys.F6: addr.ShowEditor(); return true;
                case Keys.F5: case Keys.Control | Keys.R: if (v != null) v.Refresh(); return true;
                case Keys.Escape: if (v != null && v.IsLoading) { v.Stop(); return true; } break;
                case Keys.Alt | Keys.Left: if (v != null) v.GoBack(); return true;
                case Keys.Alt | Keys.Right: if (v != null) v.GoForward(); return true;
                case Keys.Alt | Keys.Home: Open(Home); return true;
                case Keys.Control | Keys.D: AddFavorite(); return true;
                case Keys.Control | Keys.U: ViewSource(); return true;
                case Keys.Control | Keys.Oemplus: case Keys.Control | Keys.Add: Zoom(0.1f); return true;
                case Keys.Control | Keys.OemMinus: case Keys.Control | Keys.Subtract: Zoom(-0.1f); return true;
                case Keys.Control | Keys.D0: case Keys.Control | Keys.NumPad0: if (v != null) v.ZoomFactor = 1f; return true;
                case Keys.Control | Keys.Tab: if (tabs.Tabs.Count > 1) tabs.SelectedIndex = (tabs.SelectedIndex + 1) % tabs.Tabs.Count; return true;
                case Keys.Control | Keys.Shift | Keys.Tab: if (tabs.Tabs.Count > 1) tabs.SelectedIndex = (tabs.SelectedIndex + tabs.Tabs.Count - 1) % tabs.Tabs.Count; return true;
            }
            return base.ProcessCmdKey(ref msg, k);
        }

        // wheel goes to the control focused by WinForms; route it to the page under the cursor instead
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A) return false;
            long lp = m.LParam.ToInt64();
            var pt = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
            Control c = Control.FromHandle(WindowFromPoint(pt));
            if (c == null || c.FindForm() != this) return false;
            var tb = c as TextBoxBase;
            if ((tb != null && tb.Multiline) || c is ListBox || c is ComboBox) return false;
            NativeWebView v = null;
            for (Control p = c; p != null && v == null; p = p.Parent) v = p as NativeWebView;
            if (v == null) return false;
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            if ((ModifierKeys & Keys.Control) != 0) v.ZoomFactor = (float)Math.Round(v.ZoomFactor + (delta > 0 ? 0.1f : -0.1f), 2);
            else v.ScrollBy(-delta / 120 * 60);
            return true;
        }
    }
}
