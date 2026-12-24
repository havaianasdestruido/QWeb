using QWeb.AdBlock;
using QWeb.Browsing;
using QWeb.Controls;
using QWeb.Extensions;
using QWeb.Filtering;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QWeb
{
    /// <summary>IE11-style shell: round back/forward, address bar, tabs on the same row, favorites bar, status bar.</summary>
    public sealed partial class MainForm : Form, IMessageFilter
    {
        const string Home = "about:home";
        readonly RoundNavButton back = new RoundNavButton { IsBack = true };
        readonly RoundNavButton fwd = new RoundNavButton { IsBack = false };
        readonly AddressBox addr = new AddressBox();
        readonly TabStrip tabs = new TabStrip();
        readonly BrowserRibbon ribbon = new BrowserRibbon();
        FlowLayoutPanel favoriteCommands;
        readonly IconButton homeBtn = new IconButton { Glyph = Glyph.Home };
        readonly IconButton favBtn = new IconButton { Glyph = Glyph.Star };
        readonly IconButton toolsBtn = new IconButton { Glyph = Glyph.Gear };
        readonly Panel top = new Panel { Height = 42, Dock = DockStyle.Top };
        readonly MenuStrip ieMenu = new MenuStrip { Dock = DockStyle.Top, Visible = false, BackColor = Color.FromArgb(245, 245, 245) };
        readonly ToolStrip ieToolbar = new ToolStrip { Dock = DockStyle.Top, Visible = false, GripStyle = ToolStripGripStyle.Hidden, Height = 38, Padding = new Padding(4, 3, 4, 3), BackColor = Color.FromArgb(245, 245, 245) };
        readonly ToolStripTextBox ieAddress = new ToolStripTextBox { AutoSize = false, Width = 380, ToolTipText = "Address" };
        readonly ToolStripTextBox ieSearch = new ToolStripTextBox { AutoSize = false, Width = 150, ToolTipText = "Search" };
        readonly ToolStripDropDownButton iePage = new ToolStripDropDownButton("Page");
        readonly ToolStripDropDownButton ieSafety = new ToolStripDropDownButton("Safety");
        readonly ToolStripDropDownButton ieTools = new ToolStripDropDownButton("Tools");
        readonly Panel tabRow = new Panel { Height = 32, Dock = DockStyle.Top, BackColor = BrowserRibbon.Navy };
        readonly Button menuBtn = CaptionButton("QWeb");
        readonly Button refreshBtn = CaptionButton("↻");
        readonly Button minimizeBtn = CaptionButton("—");
        readonly Button maximizeBtn = CaptionButton("□");
        readonly Button closeBtn = CaptionButton("×");
        readonly Label dragArea = new Label { BackColor = Color.Transparent };
        readonly ToolTip captionTips = new ToolTip();
        readonly ContextMenuStrip favoritesMenu = new ContextMenuStrip();
        readonly ContextMenuStrip toolsMenu = new ContextMenuStrip();
        readonly ContextMenuStrip browserMenu = new ContextMenuStrip();
        readonly FlowLayoutPanel favBar = new FlowLayoutPanel { Height = 26, Dock = DockStyle.Top, WrapContents = false, Padding = new Padding(4, 1, 4, 0) };
        readonly Panel host = new Panel { Dock = DockStyle.Fill };
        readonly Panel renderWarning = new Panel { Height = 42, Dock = DockStyle.Bottom, Visible = false, BackColor = Color.FromArgb(255, 153, 0) };
        readonly Label renderWarningText = new Label { Dock = DockStyle.Fill, ForeColor = Color.Black, Font = new Font("Segoe UI", 8.25f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Padding = new Padding(8, 0, 4, 0) };
        readonly FlowLayoutPanel renderWarningActions = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 420, WrapContents = false, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 3) };
        readonly Button useLegacyRenderer = new Button { Text = "Use legacy as default", Width = 135, Height = 28, Margin = new Padding(3, 0, 3, 0) };
        readonly Button keepCppRenderer = new Button { Text = "Keep experimental", Width = 123, Height = 28, Margin = new Padding(3, 0, 3, 0) };
        readonly Button suppressRenderWarning = new Button { Text = "Don't warn me again", Width = 141, Height = 28, Margin = new Padding(3, 0, 3, 0) };
        readonly StatusStrip status = new StatusStrip { SizingGrip = false };
        readonly ToolStripStatusLabel statusText = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft, Text = "Done" };
        readonly ToolStripDropDownButton zoomBtn = new ToolStripDropDownButton("100%");
        readonly List<QWebView> views = new List<QWebView>();
        readonly Dictionary<QWebView, string> renderWarningSites = new Dictionary<QWebView, string>();
        readonly HashSet<QWebView> renderWarningDismissed = new HashSet<QWebView>();
        readonly List<string[]> favorites = new List<string[]>();
        static readonly string FavFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QWeb", "favorites.txt");
        static readonly string UiFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QWeb", "ui-style.txt");
        static readonly string ToolbarIconFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QWeb", "toolbar-icons.txt");
        static readonly string ThemeFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QWeb", "theme.txt");
        static readonly string RenderBackendFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QWeb", "render-backend.txt");
        static readonly string BackgroundFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QWeb", "background-notifications.txt");
        static readonly string LegacyProfile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NativeBrowser");
        enum ShellStyle { IeLike, OldUi, QWeb }
        enum ToolbarIconSet { InternetExplorer, QWeb }
        static readonly Image IeHomeIcon = LoadToolbarIcon("ie-home.ico");
        static readonly Image IeFavoritesIcon = LoadToolbarIcon("ie-favorites.ico");
        static readonly Image IeToolsIcon = LoadToolbarIcon("ie-tools.ico");
        ShellStyle shellStyle = ShellStyle.IeLike;
        ToolbarIconSet toolbarIconSet = ToolbarIconSet.InternetExplorer;
        bool darkMode;
        bool renderWarningSuppressed;
        bool runInBackground = true;
        int notificationCheckMinutes = 5;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer notificationPollTimer = new System.Windows.Forms.Timer();
        bool exiting;
        bool ieLike { get { return shellStyle == ShellStyle.IeLike; } }
        bool oldUi { get { return shellStyle == ShellStyle.OldUi; } }

        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);

        static Button CaptionButton(string text)
        {
            var b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                BackColor = BrowserRibbon.Navy,
                TabStop = true,
                Margin = Padding.Empty
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(65, 108, 162);
            return b;
        }

        static Icon LoadBrowserIcon()
        {
            using (Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream("QWeb.Assets.qweb-planet.ico"))
                return stream == null ? SystemIcons.Application : new Icon(stream);
        }

        static Image LoadToolbarIcon(string fileName)
        {
            using (Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream("QWeb.Assets." + fileName))
            using (Icon icon = stream == null ? null : new Icon(stream))
                return icon == null ? null : icon.ToBitmap();
        }

        QWebView Current { get { int i = tabs.SelectedIndex; return i >= 0 && i < views.Count ? views[i] : null; } }

        public MainForm(string[] args)
        {
            Text = "QWeb (QuackWeb)";
            Icon = LoadBrowserIcon();
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(5);
            BackColor = BrowserRibbon.Navy;
            Size = new Size(1100, 760);
            MinimumSize = new Size(640, 400);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            Font = new Font("Segoe UI", 9f);
            LoadUiStyle();
            LoadRenderBackend();
            LoadToolbarIconSet();
            LoadTheme();
            BrowserRibbon.SetColorMode(darkMode);

            top.Paint += (s, e) =>
            {
                Color start = darkMode ? Color.FromArgb(32, 32, 32) : ieLike ? Color.FromArgb(238, 238, 238) : Color.FromArgb(74, 116, 170);
                Color end = darkMode ? Color.FromArgb(26, 26, 26) : ieLike ? Color.FromArgb(218, 218, 218) : BrowserRibbon.Navy;
                using (var b = new LinearGradientBrush(top.ClientRectangle, start, end, 90f)) e.Graphics.FillRectangle(b, top.ClientRectangle);
            };
            top.Controls.AddRange(new Control[] { back, fwd, addr, homeBtn, favBtn, toolsBtn, menuBtn, refreshBtn, minimizeBtn, maximizeBtn, closeBtn, dragArea });
            tabs.Dock = DockStyle.Fill;
            tabs.BackColor = BrowserRibbon.Navy;
            tabRow.Controls.Add(tabs);
            top.MouseDown += CaptionMouseDown;
            dragArea.MouseDown += CaptionMouseDown;
            dragArea.DoubleClick += (s, e) => ToggleMaximize();
            menuBtn.Click += (s, e) => ShowBrowserMenu();
            refreshBtn.AccessibleName = "Refresh or stop";
            captionTips.SetToolTip(refreshBtn, "Refresh (F5)");
            captionTips.SetToolTip(homeBtn, "Home");
            captionTips.SetToolTip(favBtn, "Favorites");
            captionTips.SetToolTip(toolsBtn, "Settings");
            refreshBtn.Click += (s, e) => { var v = Current; if (v != null) { if (v.IsLoading) v.Stop(); else v.Refresh(); } };
            minimizeBtn.AccessibleName = "Minimize";
            maximizeBtn.AccessibleName = "Maximize or restore";
            closeBtn.AccessibleName = "Close window";
            minimizeBtn.Click += (s, e) => WindowState = FormWindowState.Minimized;
            maximizeBtn.Click += (s, e) => ToggleMaximize();
            closeBtn.Click += (s, e) => Close();
            favBar.BackColor = BrowserRibbon.Navy;
            status.BackColor = Color.FromArgb(240, 244, 250);
            zoomBtn.DropDownItems.AddRange(new[] { 50, 75, 100, 125, 150, 200, 300 }.Select(p => (ToolStripItem)new ToolStripMenuItem(p + "%", null, (s, e) => { if (Current != null) Current.ZoomFactor = p / 100f; })).ToArray());
            status.Items.AddRange(new ToolStripItem[] { statusText, zoomBtn });
            renderWarningActions.Controls.AddRange(new Control[] { suppressRenderWarning, keepCppRenderer, useLegacyRenderer });
            renderWarning.Controls.Add(renderWarningText);
            renderWarning.Controls.Add(renderWarningActions);
            useLegacyRenderer.Click += (s, e) => SetRenderBackend(false);
            keepCppRenderer.Click += (s, e) => DismissRenderWarning();
            suppressRenderWarning.Click += (s, e) => SuppressRenderWarning();

            Controls.Add(host);
            Controls.Add(ribbon);
            Controls.Add(favBar);
            Controls.Add(tabRow);
            Controls.Add(ieToolbar);
            Controls.Add(ieMenu);
            Controls.Add(top);
            Controls.Add(renderWarning);
            Controls.Add(status);
            top.Resize += (s, e) => LayoutTop();
            Resize += (s, e) => LayoutIE();

            back.Click += (s, e) => { if (Current != null) Current.GoBack(); };
            fwd.Click += (s, e) => { if (Current != null) Current.GoForward(); };
            homeBtn.Click += (s, e) => Open(Home);
            favBtn.Click += (s, e) => ShowFavorites();
            toolsBtn.Click += (s, e) => ShowTools();
            addr.Navigate += (s, text) => { if (Current != null) Current.Navigate(text); };
            addr.RefreshClicked += (s, e) => { if (Current != null) Current.Refresh(); };
            addr.StopClicked += (s, e) => { if (Current != null) Current.Stop(); };
            ieAddress.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Open(ieAddress.Text); } };
            ieSearch.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Open(ieSearch.Text); } };
            tabs.SelectedChanged += (s, e) => SyncChrome();
            tabs.NewTabRequested += (s, e) => NewTab(Home);
            tabs.CloseRequested += (s, i) => CloseTab(i);

            LoadFavorites();
            BuildRibbon();
            BuildFavBar();
            BuildIEMenu();
            BuildIEToolbar();
            ApplyDarkMode(false);
            SetUiStyle(shellStyle, false);
            LayoutTop();
            LayoutIE();
            Application.AddMessageFilter(this);
            FormClosed += (s, e) => { Application.RemoveMessageFilter(this); captionTips.Dispose(); tray.Visible = false; tray.Dispose(); notificationPollTimer.Dispose(); };
            LoadBackgroundSettings();
            ExtensionManager.Shared.Initialize();
            SetupTray();
            notificationPollTimer.Tick += (s, e) => PollNotificationChecks();
            ApplyBackgroundSettings(false);
            FormClosing += MainForm_FormClosing;

            if (args.Length == 0) NewTab(Home);
            else foreach (string a in args) NewTab(a);
        }

        // ------------------------------------------------------------------ layout

        void LayoutTop()
        {
            int w = top.ClientSize.Width;
            menuBtn.SetBounds(3, 5, 105, 32);
            back.Location = new Point(112, 6);
            fwd.Location = new Point(143, 6);
            refreshBtn.SetBounds(175, 6, 30, 30);
            homeBtn.Location = new Point(208, 8);
            int right = w - 102;
            minimizeBtn.SetBounds(right, 4, 32, 32);
            maximizeBtn.SetBounds(right + 33, 4, 32, 32);
            closeBtn.SetBounds(right + 66, 4, 34, 32);
            toolsBtn.Location = new Point(right - 29, 8);
            favBtn.Location = new Point(right - 57, 8);
            int available = Math.Max(100, right - 62 - 240);
            int addressWidth = Math.Min(480, Math.Max(100, (int)(available * 0.72)));
            addr.SetBounds(240, 7, addressWidth, 28);
            dragArea.SetBounds(addr.Right + 4, 0, Math.Max(0, right - 60 - addr.Right - 4), 42);
            dragArea.ForeColor = darkMode || !ieLike ? Color.White : Color.FromArgb(60, 60, 60);
            dragArea.TextAlign = ContentAlignment.MiddleCenter;
            dragArea.AutoEllipsis = true;
            if (ieLike) dragArea.SetBounds(8, 0, Math.Max(0, right - 16), 42);
        }

        void LayoutIE()
        {
            int width = Math.Max(640, ClientSize.Width - 20);
            int fieldsWidth = Math.Max(210, width - 565);
            ieAddress.Width = Math.Min(420, Math.Max(120, fieldsWidth - 125));
            ieSearch.Width = Math.Min(165, Math.Max(90, fieldsWidth - ieAddress.Width));
        }

        void LoadUiStyle()
        {
            try { if (!File.Exists(UiFile) && File.Exists(Path.Combine(LegacyProfile, "ui-style.txt"))) { Directory.CreateDirectory(Path.GetDirectoryName(UiFile)); File.Copy(Path.Combine(LegacyProfile, "ui-style.txt"), UiFile); } }
            catch (IOException) { }
            try
            {
                if (File.Exists(UiFile))
                {
                    string saved = File.ReadAllText(UiFile).Trim();
                    shellStyle = string.Equals(saved, "current", StringComparison.OrdinalIgnoreCase) || string.Equals(saved, "qweb", StringComparison.OrdinalIgnoreCase) ? ShellStyle.QWeb :
                        string.Equals(saved, "old-ui", StringComparison.OrdinalIgnoreCase) ? ShellStyle.OldUi : ShellStyle.IeLike;
                }
                else shellStyle = ShellStyle.IeLike;
            }
            catch (IOException) { shellStyle = ShellStyle.IeLike; }
        }

        void LoadToolbarIconSet()
        {
            try
            {
                if (File.Exists(ToolbarIconFile) && string.Equals(File.ReadAllText(ToolbarIconFile).Trim(), "qweb", StringComparison.OrdinalIgnoreCase))
                    toolbarIconSet = ToolbarIconSet.QWeb;
            }
            catch (IOException) { }
            ApplyToolbarIconSet();
        }

        void LoadTheme()
        {
            try { darkMode = File.Exists(ThemeFile) && string.Equals(File.ReadAllText(ThemeFile).Trim(), "dark", StringComparison.OrdinalIgnoreCase); }
            catch (IOException) { darkMode = false; }
        }

        void ApplyDarkMode(bool save)
        {
            Win32DarkMode.Apply(darkMode);
            BrowserRibbon.SetColorMode(darkMode);
            ribbon.ApplyColorMode();
            back.DarkMode = fwd.DarkMode = homeBtn.DarkMode = favBtn.DarkMode = toolsBtn.DarkMode = darkMode;
            addr.DarkMode = darkMode;
            tabs.DarkMode = darkMode;
            ApplyToolStripTheme(ieMenu);
            ApplyToolStripTheme(ieToolbar);
            ApplyToolStripTheme(status);
            ApplyToolStripTheme(favoritesMenu);
            ApplyToolStripTheme(toolsMenu);
            ApplyToolStripTheme(browserMenu);
            status.BackColor = darkMode ? Color.FromArgb(34, 34, 34) : Color.FromArgb(240, 244, 250);
            status.ForeColor = darkMode ? Color.FromArgb(235, 235, 235) : Color.Black;
            statusText.ForeColor = darkMode ? Color.FromArgb(235, 235, 235) : Color.Black;
            BackColor = darkMode ? Color.FromArgb(24, 24, 24) : BrowserRibbon.Navy;
            if (save)
            {
                try { Directory.CreateDirectory(Path.GetDirectoryName(ThemeFile)); File.WriteAllText(ThemeFile, darkMode ? "dark" : "light"); }
                catch (IOException) { }
            }
            SetUiStyle(shellStyle, false);
            Invalidate(true);
        }

        void SetDarkMode(bool value)
        {
            darkMode = value;
            ApplyDarkMode(true);
        }

        void ApplyToolStripTheme(ToolStrip strip)
        {
            if (strip == null) return;
            Color surface = darkMode ? Color.FromArgb(38, 38, 38) : Color.FromArgb(245, 245, 245);
            Color text = darkMode ? Color.FromArgb(240, 240, 240) : Color.FromArgb(30, 30, 30);
            strip.BackColor = surface;
            strip.ForeColor = text;
            strip.RenderMode = ToolStripRenderMode.Professional;
            strip.Renderer = new ToolStripProfessionalRenderer(new ChromeColorTable(darkMode));
            foreach (ToolStripItem item in strip.Items)
            {
                item.BackColor = surface;
                item.ForeColor = text;
                if (item is ToolStripDropDownItem dropDown) ApplyToolStripTheme(dropDown.DropDown);
            }
        }

        ToolStripMenuItem CreateThemeMenu()
        {
            var menu = new ToolStripMenuItem("Theme");
            var light = new ToolStripMenuItem("Light") { Checked = !darkMode };
            light.Click += (s, e) => SetDarkMode(false);
            var dark = new ToolStripMenuItem("Dark") { Checked = darkMode };
            dark.Click += (s, e) => SetDarkMode(true);
            menu.DropDownItems.AddRange(new ToolStripItem[] { light, dark });
            return menu;
        }

        void ApplyToolbarIconSet()
        {
            bool useInternetExplorer = toolbarIconSet == ToolbarIconSet.InternetExplorer;
            homeBtn.Image = useInternetExplorer ? IeHomeIcon : null;
            favBtn.Image = useInternetExplorer ? IeFavoritesIcon : null;
            toolsBtn.Image = useInternetExplorer ? IeToolsIcon : null;
            homeBtn.Invalidate(); favBtn.Invalidate(); toolsBtn.Invalidate();
        }

        void SetToolbarIconSet(ToolbarIconSet value, bool save)
        {
            toolbarIconSet = value;
            ApplyToolbarIconSet();
            if (save)
            {
                try { Directory.CreateDirectory(Path.GetDirectoryName(ToolbarIconFile)); File.WriteAllText(ToolbarIconFile, value == ToolbarIconSet.InternetExplorer ? "ie" : "qweb"); }
                catch (IOException) { }
            }
        }

        ToolStripMenuItem CreateToolbarIconMenu()
        {
            var menu = new ToolStripMenuItem("Toolbar icons");
            var ie = new ToolStripMenuItem("Internet Explorer icons") { Checked = toolbarIconSet == ToolbarIconSet.InternetExplorer };
            ie.Click += (s, e) => SetToolbarIconSet(ToolbarIconSet.InternetExplorer, true);
            var qweb = new ToolStripMenuItem("QWeb vector icons") { Checked = toolbarIconSet == ToolbarIconSet.QWeb };
            qweb.Click += (s, e) => SetToolbarIconSet(ToolbarIconSet.QWeb, true);
            menu.DropDownItems.AddRange(new ToolStripItem[] { ie, qweb });
            return menu;
        }

        void SetUiStyle(ShellStyle style, bool save)
        {
            shellStyle = style;
            bool useIE = style == ShellStyle.IeLike;
            bool useOld = style == ShellStyle.OldUi;
            bool classicChrome = useIE || useOld;
            FormBorderStyle = classicChrome ? FormBorderStyle.Sizable : FormBorderStyle.None;
            Padding = classicChrome || WindowState == FormWindowState.Maximized ? Padding.Empty : new Padding(5);
            top.Visible = !useOld;
            if (save)
            {
                try { Directory.CreateDirectory(Path.GetDirectoryName(UiFile)); File.WriteAllText(UiFile, style == ShellStyle.IeLike ? "ie-like" : style == ShellStyle.OldUi ? "old-ui" : "qweb"); }
                catch (IOException) { }
            }
            foreach (Control c in new Control[] { back, fwd, addr, homeBtn, favBtn, toolsBtn, refreshBtn }) c.Visible = !useOld;
            menuBtn.Visible = style == ShellStyle.QWeb;
            ieMenu.Visible = useOld;
            ieToolbar.Visible = useOld;
            favBar.Visible = classicChrome;
            ribbon.Visible = style == ShellStyle.QWeb;
            tabRow.BackColor = darkMode ? Color.FromArgb(32, 32, 32) : classicChrome ? Color.FromArgb(225, 232, 239) : BrowserRibbon.Navy;
            tabs.BackColor = tabRow.BackColor;
            favBar.BackColor = darkMode ? Color.FromArgb(37, 37, 37) : classicChrome ? Color.FromArgb(239, 239, 239) : BrowserRibbon.Navy;
            foreach (Control c in favBar.Controls) if (c is Button b)
                {
                    b.BackColor = favBar.BackColor;
                    b.ForeColor = darkMode ? Color.FromArgb(235, 235, 235) : classicChrome ? Color.FromArgb(40, 40, 40) : Color.White;
                    b.FlatAppearance.MouseOverBackColor = darkMode ? Color.FromArgb(55, 55, 55) : classicChrome ? Color.FromArgb(220, 225, 232) : Color.FromArgb(60, 100, 153);
                }
            foreach (Button b in new[] { minimizeBtn, maximizeBtn, closeBtn })
            {
                b.BackColor = darkMode ? Color.FromArgb(39, 39, 39) : classicChrome ? Color.FromArgb(218, 218, 218) : BrowserRibbon.Navy;
                b.ForeColor = darkMode ? Color.FromArgb(235, 235, 235) : classicChrome ? Color.FromArgb(35, 35, 35) : Color.White;
                b.FlatAppearance.MouseOverBackColor = darkMode ? Color.FromArgb(62, 62, 62) : classicChrome ? Color.FromArgb(190, 210, 235) : Color.FromArgb(65, 108, 162);
            }
            ApplyToolStripTheme(ieMenu);
            ApplyToolStripTheme(ieToolbar);
            top.Invalidate();
            LayoutTop(); LayoutIE();
            Text = (Current == null || string.IsNullOrEmpty(Current.DocumentTitle) ? "Internet Explorer" : Current.DocumentTitle) + (useIE ? " - IE-like" : useOld ? " - Old UI" : " - QWeb");
        }

        void BuildIEToolbar()
        {
            var backItem = new ToolStripButton("◀") { ToolTipText = "Back" };
            backItem.Click += (s, e) => Current?.GoBack();
            var forwardItem = new ToolStripButton("▶") { ToolTipText = "Forward" };
            forwardItem.Click += (s, e) => Current?.GoForward();
            var refreshItem = new ToolStripButton("Refresh") { ToolTipText = "Refresh (F5)" };
            refreshItem.Click += (s, e) => { if (Current != null) { if (Current.IsLoading) Current.Stop(); else Current.Refresh(); } };
            var homeItem = new ToolStripButton("Home"); homeItem.Click += (s, e) => Open(Home);
            var go = new ToolStripButton("Go"); go.Click += (s, e) => Open(ieAddress.Text);
            var search = new ToolStripButton("Search"); search.Click += (s, e) => Open(ieSearch.Text);
            iePage.DropDownItems.Clear();
            iePage.DropDownItems.Add("View source", null, (s, e) => ViewSource());
            var zoomMenu = new ToolStripMenuItem("Zoom");
            foreach (int percent in new[] { 50, 75, 100, 125, 150, 200, 300 })
                zoomMenu.DropDownItems.Add(percent + "%", null, (s, e) => { if (Current != null) Current.ZoomFactor = percent / 100f; });
            iePage.DropDownItems.Add(zoomMenu);
            ieSafety.DropDownItems.Clear();
            ieSafety.DropDownItems.Add("Page address", null, (s, e) => MessageBox.Show(this, Current?.Url?.OriginalString ?? "No page is open.", "Page address"));
            ieTools.DropDownItems.Clear();
            var ieToggle = new ToolStripMenuItem("Use IE-like mode") { Checked = false };
            ieToggle.Click += (s, e) => SetUiStyle(ShellStyle.IeLike, true);
            ieTools.DropDownItems.Add(ieToggle);
            ieTools.DropDownItems.Add("Favorites", null, (s, e) => ShowFavorites());
            ieToolbar.Items.AddRange(new ToolStripItem[] { backItem, forwardItem, refreshItem, homeItem,
                new ToolStripLabel("Address"), ieAddress, go, new ToolStripSeparator(), ieSearch, search,
                new ToolStripSeparator(), iePage, ieSafety, ieTools });
        }

        void BuildIEMenu()
        {
            var file = new ToolStripMenuItem("File");
            file.DropDownItems.Add("New tab", null, (s, e) => NewTab(Home));
            file.DropDownItems.Add("Close tab", null, (s, e) => CloseTab(tabs.SelectedIndex));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add("Exit", null, (s, e) => Close());
            var edit = new ToolStripMenuItem("Edit");
            edit.DropDownItems.Add("Select address", null, (s, e) => { ieAddress.Focus(); ieAddress.SelectAll(); });
            var view = new ToolStripMenuItem("View");
            view.DropDownItems.Add("Back", null, (s, e) => Current?.GoBack());
            view.DropDownItems.Add("Forward", null, (s, e) => Current?.GoForward());
            view.DropDownItems.Add("Stop", null, (s, e) => Current?.Stop());
            view.DropDownItems.Add("Refresh", null, (s, e) => Current?.Refresh());
            var zoom = new ToolStripMenuItem("Zoom");
            foreach (int percent in new[] { 50, 75, 100, 125, 150, 200, 300 })
                zoom.DropDownItems.Add(percent + "%", null, (s, e) => { if (Current != null) Current.ZoomFactor = percent / 100f; });
            view.DropDownItems.Add(zoom);
            view.DropDownItems.Add("View source", null, (s, e) => ViewSource());
            view.DropDownItems.Add(new ToolStripSeparator());
            var showFavorites = new ToolStripMenuItem("Favorites bar") { Checked = favBar.Visible, CheckOnClick = true };
            showFavorites.CheckedChanged += (s, e) => favBar.Visible = showFavorites.Checked;
            view.DropDownItems.Add(showFavorites);
            var fav = new ToolStripMenuItem("Favorites");
            fav.DropDownItems.Add("Add to Favorites", null, (s, e) => AddFavorite());
            fav.DropDownItems.Add(new ToolStripSeparator());
            foreach (string[] entry in favorites)
            {
                string url = entry[1];
                fav.DropDownItems.Add(entry[0], null, (s, e) => Open(url));
            }
            var tools = new ToolStripMenuItem("Tools");
            tools.DropDownItems.Add("IE-like", null, (s, e) => SetUiStyle(ShellStyle.IeLike, true));
            tools.DropDownItems.Add("Old UI", null, (s, e) => SetUiStyle(ShellStyle.OldUi, true));
            tools.DropDownItems.Add("QWeb", null, (s, e) => SetUiStyle(ShellStyle.QWeb, true));
            tools.DropDownItems.Add(new ToolStripSeparator());
            tools.DropDownItems.Add(CreateToolbarIconMenu());
            tools.DropDownItems.Add(CreateThemeMenu());
            tools.DropDownItems.Add(CreateRenderBackendMenu());
            tools.DropDownItems.Add(new ToolStripSeparator());
            tools.DropDownItems.Add(CreateAdBlockMenu());
            tools.DropDownItems.Add(CreatePrivacyMenu());
            tools.DropDownItems.Add(CreateNotificationsMenu());
            tools.DropDownItems.Add(new ToolStripSeparator());
            tools.DropDownItems.Add("About", null, (s, e) => ShowAbout());
            var help = new ToolStripMenuItem("Help"); help.DropDownItems.Add("About QWeb", null, (s, e) => ShowAbout());
            ieMenu.Items.AddRange(new ToolStripItem[] { file, edit, view, fav, tools, help });
        }

        ToolStripMenuItem CreateAdBlockMenu()
        {
            var adBlock = new ToolStripMenuItem("Ad blocker");
            var enabled = new ToolStripMenuItem("Enabled") { Checked = AdBlockService.Shared.Enabled, CheckOnClick = true };
            enabled.CheckedChanged += (s, e) => AdBlockService.Shared.Enabled = enabled.Checked;
            adBlock.DropDownItems.Add(enabled);
            var preset = new ToolStripMenuItem("Preset");
            foreach (FilterPreset value in new[] { FilterPreset.Off, FilterPreset.Basic, FilterPreset.Balanced, FilterPreset.Strict })
            {
                var item = new ToolStripMenuItem(value.ToString()) { Checked = AdBlockService.Shared.Engine.Preset == value, CheckOnClick = true };
                item.Click += (s, e) => AdBlockService.Shared.SetPreset(value);
                preset.DropDownItems.Add(item);
            }
            adBlock.DropDownItems.Add(preset);
            adBlock.DropDownItems.Add("Add filter list URL...", null, (s, e) => AddFilterList());
            adBlock.DropDownItems.Add("Add custom rule...", null, (s, e) => AddCustomFilter());
            return adBlock;
        }

        ToolStripMenuItem CreatePrivacyMenu()
        {
            var privacy = new ToolStripMenuItem("Privacy and data");
            var cookies = new ToolStripMenuItem("Cookie policy");
            foreach (CookiePolicy policy in new[] { CookiePolicy.AllowAll, CookiePolicy.FirstPartyOnly, CookiePolicy.BlockAll })
            {
                string label = policy == CookiePolicy.AllowAll ? "Allow all cookies (including third-party)" :
                    policy == CookiePolicy.FirstPartyOnly ? "Allow first-party cookies only" : "Block cookies (do not send or store)";
                var item = new ToolStripMenuItem(label) { Checked = BrowserDataBackup.Policy == policy, CheckOnClick = true };
                item.Click += (s, e) => BrowserDataBackup.SetPolicy(policy);
                cookies.DropDownItems.Add(item);
            }
            privacy.DropDownItems.Add(cookies);
            privacy.DropDownItems.Add(new ToolStripSeparator());
            privacy.DropDownItems.Add("Export QWeb backup...", null, (s, e) => ExportBackup());
            privacy.DropDownItems.Add("Restore QWeb backup...", null, (s, e) => RestoreBackup());
            privacy.DropDownItems.Add("Import cookies from another browser...", null, (s, e) => ImportCookies());
            privacy.DropDownItems.Add("Export cookies (Netscape format)...", null, (s, e) => ExportCookies());
            privacy.DropDownItems.Add("Clear stored cookies...", null, (s, e) => ClearCookies());
            return privacy;
        }

        void ExportBackup()
        {
            using (var dialog = new SaveFileDialog { Filter = "QWeb backup (*.qweb-backup.json)|*.qweb-backup.json|JSON files (*.json)|*.json", FileName = "qweb-backup.json" })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    try { BrowserDataBackup.Export(dialog.FileName, favorites); MessageBox.Show(this, "Cookies, cookie policy, and favorites were backed up.", "Backup complete"); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Backup failed", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void RestoreBackup()
        {
            using (var dialog = new OpenFileDialog { Filter = "QWeb backup (*.qweb-backup.json;*.json)|*.qweb-backup.json;*.json|All files (*.*)|*.*" })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    try
                    {
                        BrowserBackup backup = BrowserDataBackup.Import(dialog.FileName);
                        favorites.Clear(); favorites.AddRange(backup.Favorites.Where(x => x != null && x.Length >= 2).Select(x => new[] { x[0], x[1] }));
                        SaveFavorites(); BuildFavBar();
                        MessageBox.Show(this, "Restored " + backup.Cookies.Count + " cookies and " + favorites.Count + " favorites.", "Restore complete");
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Restore failed", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void ImportCookies()
        {
            using (var dialog = new OpenFileDialog { Filter = "Netscape cookies.txt (*.txt)|*.txt|All files (*.*)|*.*" })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    try { int count = BrowserDataBackup.ImportNetscape(dialog.FileName); MessageBox.Show(this, "Imported " + count + " cookies.", "Import complete"); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Cookie import failed", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void ExportCookies()
        {
            using (var dialog = new SaveFileDialog { Filter = "Netscape cookies.txt (*.txt)|*.txt", FileName = "cookies.txt" })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    try { File.WriteAllText(dialog.FileName, BrowserDataBackup.ExportNetscape()); MessageBox.Show(this, "Cookies exported in Netscape cookies.txt format.", "Export complete"); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Cookie export failed", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void ClearCookies()
        {
            if (MessageBox.Show(this, "Delete all cookies stored by QWeb?", "Clear cookies", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                BrowserDataBackup.ClearCookies();
        }

        void AddCustomFilter()
        {
            string rule = Prompt("Enter an ABP/uBlock network rule:", "Add filter rule", "||ads.example^");
            if (!string.IsNullOrWhiteSpace(rule) && !AdBlockService.Shared.AddCustomRule(rule))
                MessageBox.Show(this, "That rule is not a supported network filter.", "Invalid filter rule", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void AddFilterList()
        {
            string address = Prompt("Enter a filter list URL:", "Add filter list", "https://easylist.to/easylist/easylist.txt");
            Uri uri;
            if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || (uri.Scheme != "https" && uri.Scheme != "http")) return;
            try
            {
                var client = new System.Net.WebClient();
                client.DownloadStringCompleted += (s, e) =>
                {
                    if (e.Error != null) { MessageBox.Show(this, e.Error.Message, "Filter list download failed", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
                    int count = AdBlockService.Shared.AddList(uri.Host, e.Result);
                    MessageBox.Show(this, "Loaded " + count + " network rules from " + uri.Host + ".", "Filter list loaded");
                };
                client.DownloadStringAsync(uri);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Filter list download failed", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        static string Prompt(string message, string title, string initial)
        {
            using (var form = new Form { Text = title, Width = 520, Height = 150, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false })
            using (var label = new Label { Text = message, Left = 12, Top = 12, Width = 480 })
            using (var input = new TextBox { Text = initial, Left = 12, Top = 38, Width = 480 })
            using (var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 332, Top = 72, Width = 75 })
            using (var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 417, Top = 72, Width = 75 })
            {
                form.Controls.AddRange(new Control[] { label, input, ok, cancel });
                form.AcceptButton = ok; form.CancelButton = cancel;
                return form.ShowDialog() == DialogResult.OK ? input.Text : "";
            }
        }

        void CaptionMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks == 2) { ToggleMaximize(); return; }
            ReleaseCapture();
            SendMessage(Handle, 0x00A1, new IntPtr(2), IntPtr.Zero);
        }

        void ToggleMaximize()
        {
            if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
            else
            {
                MaximizedBounds = Screen.FromHandle(Handle).WorkingArea;
                WindowState = FormWindowState.Maximized;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (shellStyle == ShellStyle.QWeb) Padding = WindowState == FormWindowState.Maximized ? Padding.Empty : new Padding(5);
            maximizeBtn.Text = WindowState == FormWindowState.Maximized ? "❐" : "□";
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (shellStyle != ShellStyle.QWeb || m.Msg != 0x0084 || WindowState != FormWindowState.Normal || m.Result != IntPtr.Zero && m.Result.ToInt32() != 1) return;
            Point p = PointToClient(Cursor.Position);
            bool left = p.X < 5, right = p.X >= ClientSize.Width - 5;
            bool up = p.Y < 5, down = p.Y >= ClientSize.Height - 5;
            int hit = up && left ? 13 : up && right ? 14 : down && left ? 16 : down && right ? 17 : left ? 10 : right ? 11 : up ? 12 : down ? 15 : 0;
            if (hit != 0) m.Result = new IntPtr(hit);
        }

        // ------------------------------------------------------------------ tabs

        void Open(string input) { if (Current != null) Current.Navigate(input); else NewTab(input); }

        void NewTab(string input)
        {
            var v = new QWebView { Dock = DockStyle.Fill, Visible = false };
            var item = new TabItem { Tag = v };
            v.TitleChanged += (s, t) => { item.Title = t; tabs.Invalidate(); if (Current == v) SyncChrome(); };
            v.Navigated += (s, e) => { if (Current == v) SyncChrome(); };
            v.Navigating += (s, u) =>
            {
                renderWarningSites[v] = WarningSite(u);
                renderWarningDismissed.Remove(v);
                if (Current == v) addr.Url = u.OriginalString;
                UpdateRenderWarning();
            };
            v.LoadingChanged += (s, e) => { item.Loading = v.IsLoading; tabs.UpdateLoading(); if (Current == v) SyncChrome(); };
            v.StatusTextChanged += (s, t) => { if (Current == v) statusText.Text = t; };
            v.FaviconChanged += (s, e) => { item.Icon = v.Favicon; tabs.Invalidate(); if (Current == v) SyncChrome(); };
            v.ZoomChanged += (s, e) => { if (Current == v) SyncChrome(); };
            v.NewWindowRequested += (s, u) => NewTab(u.OriginalString);
            v.NotificationRequested += (s, n) => { try { NotificationPresenter.Show(tray, n); } catch (Exception ex) { BrowserLog.Write("notification", "Show failed", ex); } };
            v.RequestNotificationPermission = origin => HandleNotificationPermissionRequest(origin);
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
            QWebView v = views[i];
            renderWarningSites.Remove(v);
            renderWarningDismissed.Remove(v);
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
            QWebView v = Current;
            if (v == null) { UpdateRenderWarning(); return; }
            back.Enabled = v.CanGoBack;
            fwd.Enabled = v.CanGoForward;
            addr.Url = v.Url != null ? v.Url.OriginalString : "";
            if (!ieAddress.Focused) ieAddress.Text = v.Url != null ? v.Url.OriginalString : "";
            addr.Loading = v.IsLoading;
            refreshBtn.Text = v.IsLoading ? "×" : "↻";
            captionTips.SetToolTip(refreshBtn, v.IsLoading ? "Stop loading" : "Refresh (F5)");
            addr.Favicon = v.Favicon;
            Text = (string.IsNullOrEmpty(v.DocumentTitle) ? "New tab" : v.DocumentTitle) + (ieLike ? " - IE-like" : oldUi ? " - Old UI" : " - QWeb");
            dragArea.Text = v.DocumentTitle ?? "New tab";
            zoomBtn.Text = (int)Math.Round(v.ZoomFactor * 100) + "%";
            if (!v.IsLoading) statusText.Text = "Done";
            UpdateRenderWarning();
            tabs.Invalidate();
            v.Focus();
        }

        // ------------------------------------------------------------------ favorites + tools

        void LoadFavorites()
        {
            favorites.Clear();
            try
            {
                if (!File.Exists(FavFile) && File.Exists(Path.Combine(LegacyProfile, "favorites.txt")))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FavFile));
                    File.Copy(Path.Combine(LegacyProfile, "favorites.txt"), FavFile);
                }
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
                var b = new Button { Text = f[0], FlatStyle = FlatStyle.Flat, AutoSize = true, Height = 22, Margin = new Padding(1, 1, 1, 0), BackColor = Color.Transparent, ForeColor = Color.White, UseVisualStyleBackColor = false };
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(60, 100, 153);
                b.Click += (s, e) => Open(url);
                favBar.Controls.Add(b);
            }
            RefreshRibbonFavorites();
        }

        void BuildRibbon()
        {
            ribbon.ApplicationButton.DropDownItems.Add("New tab", null, (s, e) => NewTab(Home));
            ribbon.ApplicationButton.DropDownItems.Add("Settings", null, (s, e) => ShowTools());
            ribbon.ApplicationButton.DropDownItems.Add("IE-like", null, (s, e) => SetUiStyle(ShellStyle.IeLike, true));
            ribbon.ApplicationButton.DropDownItems.Add("Old UI", null, (s, e) => SetUiStyle(ShellStyle.OldUi, true));
            ribbon.ApplicationButton.DropDownItems.Add("QWeb", null, (s, e) => SetUiStyle(ShellStyle.QWeb, true));
            ribbon.ApplicationButton.DropDownItems.Add(new ToolStripSeparator());
            ribbon.ApplicationButton.DropDownItems.Add("About", null, (s, e) => ShowAbout());
            ribbon.ApplicationButton.DropDownItems.Add(ribbon.CustomizeQuickAccess);
            ribbon.QuickCommand("New tab", () => NewTab(Home));
            ribbon.QuickCommand("Refresh", () => Current?.Refresh());
            ribbon.QuickCommand("Add favorite", AddFavorite);
            var navigation = BrowserRibbon.Group(ribbon.Home, "Navigation");
            BrowserRibbon.Command(navigation, "Back", () => Current?.GoBack());
            BrowserRibbon.Command(navigation, "Forward", () => Current?.GoForward());
            BrowserRibbon.Command(navigation, "Refresh", () => Current?.Refresh());
            BrowserRibbon.Command(navigation, "Home", () => Open(Home));
            var tabsGroup = BrowserRibbon.Group(ribbon.Home, "Tabs");
            BrowserRibbon.Command(tabsGroup, "New tab", () => NewTab(Home));
            BrowserRibbon.Command(tabsGroup, "Close tab", () => CloseTab(tabs.SelectedIndex));
            var favoritesGroup = BrowserRibbon.Group(ribbon.Favorites, "Manage");
            BrowserRibbon.Command(favoritesGroup, "Add favorite", AddFavorite);
            favoriteCommands = BrowserRibbon.Group(ribbon.Favorites, "Saved pages");
            var zoom = BrowserRibbon.Group(ribbon.Settings, "Zoom");
            BrowserRibbon.Command(zoom, "Zoom in", () => Zoom(0.1f));
            BrowserRibbon.Command(zoom, "Zoom out", () => Zoom(-0.1f));
            BrowserRibbon.Command(zoom, "Reset", () => { if (Current != null) Current.ZoomFactor = 1f; });
            var page = BrowserRibbon.Group(ribbon.Settings, "Page");
            BrowserRibbon.Command(page, "View source", ViewSource);
            BrowserRibbon.Command(page, "About", ShowAbout);
        }

        void RefreshRibbonFavorites()
        {
            if (favoriteCommands == null) return;
            foreach (Control c in favoriteCommands.Controls.Cast<Control>().ToArray()) c.Dispose();
            foreach (string[] f in favorites)
            {
                string url = f[1];
                BrowserRibbon.Command(favoriteCommands, f[0], () => Open(url));
            }
        }

        void ShowAbout()
        {
            MessageBox.Show(this, "QWeb (QuackWeb)\r\nDOM Duckling: QWeb.DOM.Duckling\r\nRendering Duckling: C# layout and Win32 controls\r\nExperimental text backend: C++ GDI\r\nJS Duckling: QWeb.JS.Duckling (Jint)", "About QWeb");
        }

        void AddFavorite()
        {
            QWebView v = Current;
            if (v == null || v.Url == null) return;
            favorites.Add(new[] { (v.DocumentTitle ?? "Page").Replace("|", " "), v.Url.OriginalString });
            SaveFavorites();
            BuildFavBar();
        }

        void ShowFavorites()
        {
            var menu = favoritesMenu;
            ClearMenu(menu);
            menu.Items.Add("Add favorite\tCtrl+D", null, (s, e) => AddFavorite());
            menu.Items.Add(new ToolStripSeparator());
            foreach (string[] f in favorites)
            {
                string url = f[1];
                menu.Items.Add(f[0], null, (s, e) => Open(url));
            }
            ApplyToolStripTheme(menu);
            menu.Show(favBtn, new Point(0, favBtn.Height));
        }

        void ShowTools()
        {
            var menu = toolsMenu;
            ClearMenu(menu);
            menu.Items.Add("IE-like", null, (s, e) => SetUiStyle(ShellStyle.IeLike, true));
            menu.Items.Add("Old UI", null, (s, e) => SetUiStyle(ShellStyle.OldUi, true));
            menu.Items.Add("QWeb", null, (s, e) => SetUiStyle(ShellStyle.QWeb, true));
            menu.Items.Add(CreateToolbarIconMenu());
            menu.Items.Add(CreateThemeMenu());
            menu.Items.Add(CreateRenderBackendMenu());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(CreateAdBlockMenu());
            menu.Items.Add(CreatePrivacyMenu());
            menu.Items.Add(CreateNotificationsMenu());
            menu.Items.Add(CreateExtensionsMenu());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Zoom in", null, (s, e) => Zoom(0.1f));
            menu.Items.Add("Zoom out", null, (s, e) => Zoom(-0.1f));
            menu.Items.Add("Reset zoom", null, (s, e) => { if (Current != null) Current.ZoomFactor = 1f; });
            menu.Items.Add("View source", null, (s, e) => ViewSource());
            menu.Items.Add("About", null, (s, e) => ShowAbout());
            ApplyToolStripTheme(menu);
            menu.Show(toolsBtn, new Point(0, toolsBtn.Height));
        }

        ToolStripMenuItem CreateRenderBackendMenu()
        {
            var menu = new ToolStripMenuItem("Rendering backend");
            var csharp = new ToolStripMenuItem("C# controls") { Checked = !QWebView.UseCppTextRenderer };
            var cpp = new ToolStripMenuItem("C++ GDI text (experimental)") { Checked = QWebView.UseCppTextRenderer };
            csharp.Click += (s, e) => SetRenderBackend(false);
            cpp.Click += (s, e) => SetRenderBackend(true);
            menu.DropDownItems.Add(csharp);
            menu.DropDownItems.Add(cpp);
            return menu;
        }

        void LoadRenderBackend()
        {
            string saved = "";
            try { if (File.Exists(RenderBackendFile)) saved = File.ReadAllText(RenderBackendFile).Trim(); }
            catch (IOException) { }
            renderWarningSuppressed = string.Equals(saved, "cpp-no-warning", StringComparison.OrdinalIgnoreCase);
            QWebView.UseCppTextRenderer = !string.Equals(saved, "csharp", StringComparison.OrdinalIgnoreCase) && NativeTextLayer.NativeBackendAvailable;
        }

        void SetRenderBackend(bool useCpp)
        {
            if (useCpp && !NativeTextLayer.NativeBackendAvailable)
            {
                MessageBox.Show(this, "The C++ GDI text backend is not installed for this build. C# controls remain selected.", "QWeb rendering backend");
                return;
            }
            bool changed = QWebView.UseCppTextRenderer != useCpp;
            QWebView.UseCppTextRenderer = useCpp;
            if (!useCpp) renderWarningSuppressed = false;
            if (useCpp && changed) renderWarningDismissed.Clear();
            SaveRenderBackend();
            foreach (QWebView view in views) view.RefreshRenderer();
            UpdateRenderWarning();
        }

        void SaveRenderBackend()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RenderBackendFile));
                File.WriteAllText(RenderBackendFile, !QWebView.UseCppTextRenderer ? "csharp" : renderWarningSuppressed ? "cpp-no-warning" : "cpp");
            }
            catch (IOException) { }
        }

        void DismissRenderWarning()
        {
            QWebView view = Current;
            if (view != null) renderWarningDismissed.Add(view);
            UpdateRenderWarning();
        }

        void SuppressRenderWarning()
        {
            renderWarningSuppressed = true;
            SaveRenderBackend();
            UpdateRenderWarning();
        }

        void UpdateRenderWarning()
        {
            QWebView view = Current;
            string site;
            bool show = QWebView.UseCppTextRenderer && !renderWarningSuppressed && view != null &&
                renderWarningSites.TryGetValue(view, out site) && !renderWarningDismissed.Contains(view);
            renderWarning.Visible = show;
            if (!show) return;
            site = renderWarningSites[view];
            renderWarningText.Text = view.IsLoading
                ? "Loading " + site + " — this page may be incompatible with the experimental C++ backend."
                : "This page may be incompatible with the experimental C++ backend: " + site;
        }

        static string WarningSite(Uri uri)
        {
            if (uri == null) return "this page";
            return uri.IsAbsoluteUri && !string.IsNullOrEmpty(uri.Host) ? uri.Host : uri.ToString();
        }

        void LoadBackgroundSettings()
        {
            try
            {
                if (!File.Exists(BackgroundFile)) return;
                foreach (string line in File.ReadAllLines(BackgroundFile))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    if (key == "runInBackground") runInBackground = value == "1";
                    else if (key == "checkMinutes") { int m; if (int.TryParse(value, out m)) notificationCheckMinutes = m; }
                }
            }
            catch (IOException) { }
        }

        void SaveBackgroundSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(BackgroundFile));
                File.WriteAllLines(BackgroundFile, new[] { "runInBackground=" + (runInBackground ? "1" : "0"), "checkMinutes=" + notificationCheckMinutes });
            }
            catch (IOException) { }
        }

        void SetupTray()
        {
            tray.Icon = Icon;
            tray.Text = "QWeb";
            tray.Visible = false;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open QWeb", null, (s, e) => RestoreFromTray());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (s, e) => ExitFromTray());
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (s, e) => RestoreFromTray();
            tray.BalloonTipClicked += (s, e) => RestoreFromTray();
        }

        void RestoreFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = WindowState == FormWindowState.Minimized ? FormWindowState.Normal : WindowState;
            Activate();
        }

        void ExitFromTray()
        {
            exiting = true;
            tray.Visible = false;
            Close();
        }

        void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (exiting || !runInBackground || e.CloseReason == CloseReason.WindowsShutDown) return;
            e.Cancel = true;
            tray.Visible = true;
            ShowInTaskbar = false;
            Hide();
        }

        void ApplyBackgroundSettings(bool save)
        {
            notificationPollTimer.Stop();
            if (notificationCheckMinutes > 0)
            {
                notificationPollTimer.Interval = Math.Max(1, notificationCheckMinutes) * 60 * 1000;
                notificationPollTimer.Start();
            }
            if (!Visible && runInBackground) tray.Visible = true;
            if (save) SaveBackgroundSettings();
        }

        void PollNotificationChecks()
        {
            if (notificationCheckMinutes <= 0) return;
            foreach (var v in views.ToArray())
            {
                try { v.PollNotifications(); }
                catch (Exception ex) { BrowserLog.Write("notification", "Poll failed", ex); }
            }
        }

        string HandleNotificationPermissionRequest(string origin)
        {
            if (InvokeRequired) return (string)Invoke(new Func<string>(() => HandleNotificationPermissionRequest(origin)));
            string current = NotificationPermissionStore.Get(origin);
            if (current != "default") return current;
            var result = MessageBox.Show(this,
                "Allow " + origin + " to show desktop notifications?",
                "Website Notification", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            string decision = result == DialogResult.Yes ? "granted" : "denied";
            try { NotificationPermissionStore.Set(origin, decision); }
            catch (Exception ex) { BrowserLog.Write("notification", "Could not save permission", ex); }
            return decision;
        }

        ToolStripMenuItem CreateNotificationsMenu()
        {
            var menu = new ToolStripMenuItem("Website notifications");
            var bg = new ToolStripMenuItem("Run in background (keep checking when closed)") { Checked = runInBackground };
            bg.Click += (s, e) => { runInBackground = !runInBackground; ApplyBackgroundSettings(true); };
            menu.DropDownItems.Add(bg);
            menu.DropDownItems.Add(new ToolStripSeparator());
            var freq = new ToolStripMenuItem("Check frequency");
            int[] options = new[] { 0, 1, 5, 10, 15, 30 };
            foreach (int minutes in options)
            {
                int m = minutes;
                string label = m == 0 ? "Off" : m + " minute" + (m == 1 ? "" : "s");
                var item = new ToolStripMenuItem(label) { Checked = notificationCheckMinutes == m };
                item.Click += (s, e) => { notificationCheckMinutes = m; ApplyBackgroundSettings(true); };
                freq.DropDownItems.Add(item);
            }
            menu.DropDownItems.Add(freq);
            string mode = NotificationPresenter.UseLegacyBalloon ? "Windows XP/Vista/7 balloon" : "Windows 8+ toast";
            menu.DropDownItems.Add(new ToolStripMenuItem("Delivery: " + mode) { Enabled = false });
            return menu;
        }

        void ShowBrowserMenu()
        {
            var menu = browserMenu;
            ClearMenu(menu);
            menu.Items.Add("New tab\tCtrl+T", null, (s, e) => NewTab(Home));
            menu.Items.Add("Favorites", null, (s, e) => ShowFavorites());
            menu.Items.Add("Settings", null, (s, e) => ShowTools());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("IE-like", null, (s, e) => SetUiStyle(ShellStyle.IeLike, true));
            menu.Items.Add("Old UI", null, (s, e) => SetUiStyle(ShellStyle.OldUi, true));
            menu.Items.Add("QWeb", null, (s, e) => SetUiStyle(ShellStyle.QWeb, true));
            menu.Items.Add(new ToolStripMenuItem("Show ribbon", null, (s, e) => ribbon.Visible = !ribbon.Visible) { Checked = ribbon.Visible });
            menu.Items.Add(new ToolStripMenuItem("Show favorites bar", null, (s, e) => favBar.Visible = !favBar.Visible) { Checked = favBar.Visible });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Close window", null, (s, e) => Close());
            ApplyToolStripTheme(menu);
            menu.Show(menuBtn, new Point(0, menuBtn.Height));
        }

        static void ClearMenu(ContextMenuStrip menu)
        {
            foreach (ToolStripItem item in menu.Items.Cast<ToolStripItem>().ToArray()) item.Dispose();
            menu.Items.Clear();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                favoritesMenu?.Dispose();
                toolsMenu?.Dispose();
                browserMenu?.Dispose();
            }
            base.Dispose(disposing);
        }

        void ViewSource() { string u = Current != null ? Current.GetSourceUrl() : null; if (u != null) NewTab("view-source:" + u); }
        void Zoom(float d) { if (Current != null) Current.ZoomFactor = (float)Math.Round(Current.ZoomFactor + d, 2); }

        // ------------------------------------------------------------------ keys + wheel

        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            QWebView v = Current;
            switch (k)
            {
                case Keys.Control | Keys.F1: ribbon.Visible = true; ribbon.ToggleMinimized(); return true;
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
            QWebView v = null;
            for (Control p = c; p != null && v == null; p = p.Parent) v = p as QWebView;
            if (v == null) return false;
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            if ((ModifierKeys & Keys.Control) != 0) v.ZoomFactor = (float)Math.Round(v.ZoomFactor + (delta > 0 ? 0.1f : -0.1f), 2);
            else v.ScrollBy(-delta / 120 * 60);
            return true;
        }
    }
}
