using System;
using System.Drawing;
using System.Windows.Forms;

namespace QWeb.Controls
{
    public sealed class BrowserRibbon : UserControl
    {
        public static Color Navy { get; private set; } = Color.FromArgb(29, 57, 94);
        static Color Accent = Color.FromArgb(49, 100, 162);
        static Color Surface = Color.FromArgb(225, 235, 248);
        static bool darkMode;
        public readonly TabPage Home = new TabPage("Home");
        public readonly TabPage Favorites = new TabPage("Favorites");
        public readonly TabPage Settings = new TabPage("Settings");
        readonly TabControl tabs = new TabControl();
        public readonly ToolStrip QuickAccess = new ToolStrip();
        public readonly ToolStripDropDownButton ApplicationButton = new ToolStripDropDownButton("Browser");
        public readonly ToolStripMenuItem CustomizeQuickAccess = new ToolStripMenuItem("Quick access toolbar");
        readonly ToolStripButton minimize = new ToolStripButton("Minimize ribbon");
        bool minimized;

        public static void SetColorMode(bool dark)
        {
            darkMode = dark;
            Navy = dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(29, 57, 94);
            Accent = dark ? Color.FromArgb(55, 55, 55) : Color.FromArgb(49, 100, 162);
            Surface = dark ? Color.FromArgb(38, 38, 38) : Color.FromArgb(225, 235, 248);
        }

        public void ApplyColorMode()
        {
            BackColor = Surface;
            QuickAccess.BackColor = Surface;
            QuickAccess.ForeColor = darkMode ? Color.FromArgb(240, 240, 240) : Color.Black;
            tabs.BackColor = Surface;
            foreach (TabPage page in tabs.TabPages) page.BackColor = Surface;
            ApplyControlColors(this);
            Invalidate(true);
        }

        static void ApplyControlColors(Control parent)
        {
            foreach (Control control in parent.Controls)
            {
                if (control is Button button)
                {
                    button.BackColor = darkMode ? Color.FromArgb(52, 52, 52) : Color.White;
                    button.ForeColor = darkMode ? Color.FromArgb(240, 240, 240) : Navy;
                    button.FlatAppearance.BorderColor = darkMode ? Color.FromArgb(76, 76, 76) : Color.FromArgb(134, 162, 199);
                    button.FlatAppearance.MouseOverBackColor = darkMode ? Color.FromArgb(67, 67, 67) : Color.FromArgb(197, 218, 244);
                }
                else if (control is Label label) { label.ForeColor = darkMode ? Color.FromArgb(215, 215, 215) : Navy; label.BackColor = Surface; }
                else if (!(control is TabControl)) control.BackColor = Surface;
                ApplyControlColors(control);
            }
        }

        public BrowserRibbon()
        {
            Dock = DockStyle.Top;
            Height = 160;
            tabs.Dock = DockStyle.Fill;
            tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            tabs.SizeMode = TabSizeMode.Fixed;
            tabs.ItemSize = new Size(90, 25);
            tabs.Padding = new Point(8, 3);
            tabs.DrawItem += DrawTab;
            tabs.MouseDown += (s, e) =>
            {
                if (!minimized) return;
                for (int i = 0; i < tabs.TabCount; i++)
                    if (tabs.GetTabRect(i).Contains(e.Location)) { tabs.SelectedIndex = i; ToggleMinimized(); break; }
            };
            QuickAccess.Dock = DockStyle.Top;
            QuickAccess.GripStyle = ToolStripGripStyle.Hidden;
            QuickAccess.BackColor = Surface;
            QuickAccess.Items.Add(ApplicationButton);
            QuickAccess.Items.Add(new ToolStripSeparator());
            minimize.Alignment = ToolStripItemAlignment.Right;
            minimize.Click += (s, e) => ToggleMinimized();
            QuickAccess.Items.Add(minimize);
            foreach (TabPage page in new[] { Home, Favorites, Settings })
            {
                page.BackColor = Surface;
                page.Padding = new Padding(8, 5, 8, 5);
                tabs.TabPages.Add(page);
            }
            Controls.Add(tabs);
            Controls.Add(QuickAccess);
            try { minimized = Convert.ToInt32(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\QWeb", "RibbonMinimized", Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\NativeBrowser", "RibbonMinimized", 0))) != 0; }
            catch (Exception) { }
            ApplyMinimized();
        }

        public TabPage SelectedTab
        {
            get { return tabs.SelectedTab; }
            set { tabs.SelectedTab = value; if (minimized) ToggleMinimized(); }
        }

        public void ToggleMinimized()
        {
            minimized = !minimized;
            ApplyMinimized();
            try { Microsoft.Win32.Registry.SetValue(@"HKEY_CURRENT_USER\Software\QWeb", "RibbonMinimized", minimized ? 1 : 0); }
            catch (Exception) { }
        }

        public void QuickCommand(string label, Action action)
        {
            var button = new ToolStripButton(label) { DisplayStyle = ToolStripItemDisplayStyle.Text };
            bool visible = true;
            try { visible = Convert.ToInt32(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\QWeb", "QuickAccess " + label, Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\NativeBrowser", "QuickAccess " + label, 1))) != 0; }
            catch (Exception) { }
            button.Visible = visible;
            button.Click += (s, e) => action();
            QuickAccess.Items.Insert(QuickAccess.Items.IndexOf(minimize), button);
            var option = new ToolStripMenuItem(label) { Checked = visible, CheckOnClick = true };
            option.CheckedChanged += (s, e) =>
            {
                button.Visible = option.Checked;
                try { Microsoft.Win32.Registry.SetValue(@"HKEY_CURRENT_USER\Software\QWeb", "QuickAccess " + label, option.Checked ? 1 : 0); }
                catch (Exception) { }
            };
            CustomizeQuickAccess.DropDownItems.Add(option);
        }

        void ApplyMinimized()
        {
            Height = minimized ? QuickAccess.Height + 31 : 160;
            minimize.Text = minimized ? "Expand ribbon" : "Minimize ribbon";
        }

        void DrawTab(object sender, DrawItemEventArgs e)
        {
            bool selected = e.Index == tabs.SelectedIndex;
            using (var brush = new SolidBrush(selected ? Accent : Navy)) e.Graphics.FillRectangle(brush, e.Bounds);
            TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, Font, e.Bounds, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        public static FlowLayoutPanel Group(TabPage page, string title)
        {
            var group = new Panel { Width = 12, Height = 70, Dock = DockStyle.None, BackColor = Surface };
            var commands = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 43, WrapContents = false, BackColor = Surface };
            var label = new Label { Dock = DockStyle.Bottom, Height = 19, Text = title, TextAlign = ContentAlignment.MiddleCenter, ForeColor = darkMode ? Color.FromArgb(215, 215, 215) : Navy };
            group.Controls.Add(commands);
            group.Controls.Add(label);
            var row = page.Controls.Count == 0 ? new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true } : (FlowLayoutPanel)page.Controls[0];
            if (page.Controls.Count == 0) page.Controls.Add(row);
            row.Controls.Add(group);
            commands.ControlAdded += (s, e) =>
            {
                int width = 12;
                foreach (Control c in commands.Controls) width += c.Width + c.Margin.Horizontal;
                group.Width = width;
            };
            return commands;
        }

        public static void Command(FlowLayoutPanel group, string text, Action action)
        {
            var button = new Button
            {
                Text = text,
                AutoSize = true,
                Height = 34,
                FlatStyle = FlatStyle.Flat,
                BackColor = darkMode ? Color.FromArgb(52, 52, 52) : Color.White,
                ForeColor = darkMode ? Color.FromArgb(240, 240, 240) : Navy,
                Margin = new Padding(3, 3, 3, 2),
                Padding = new Padding(6, 0, 6, 0)
            };
            button.FlatAppearance.BorderColor = darkMode ? Color.FromArgb(76, 76, 76) : Color.FromArgb(134, 162, 199);
            button.FlatAppearance.MouseOverBackColor = darkMode ? Color.FromArgb(67, 67, 67) : Color.FromArgb(197, 218, 244);
            button.Click += (s, e) => action();
            group.Controls.Add(button);
        }
    }
}
