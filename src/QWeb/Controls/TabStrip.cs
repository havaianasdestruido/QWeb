using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QWeb.Controls
{
    public class TabItem
    {
        public string Title = "New tab";
        public Image Icon;
        public bool Loading;
        public object Tag;
    }

    /// <summary>Owner-drawn tab row in the IE11 style (rounded top corners, close button, new-tab stub).</summary>
    public class TabStrip : Control
    {
        public readonly List<TabItem> Tabs = new List<TabItem>();
        int selected = -1, hoverTab = -1;
        bool hoverClose, hoverNew;
        public bool DarkMode;
        readonly Timer loadingTimer = new Timer { Interval = 40 };
        int loadingAngle;

        public event EventHandler SelectedChanged;
        public event EventHandler<int> CloseRequested;
        public event EventHandler NewTabRequested;

        const int NewBtnW = 30;

        public TabStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Font = new Font("Segoe UI", 9f);
            loadingTimer.Tick += (s, e) =>
            {
                if (!Tabs.Exists(t => t.Loading)) { loadingTimer.Stop(); return; }
                loadingAngle = (loadingAngle + 24) % 360;
                Invalidate();
            };
        }

        public void UpdateLoading()
        {
            if (Tabs.Exists(t => t.Loading)) loadingTimer.Start();
            else loadingTimer.Stop();
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) loadingTimer.Dispose();
            base.Dispose(disposing);
        }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                if (value == selected) return;
                selected = value;
                Invalidate();
                SelectedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        int TabWidth()
        {
            if (Tabs.Count == 0) return 0;
            return Math.Max(70, Math.Min(210, (Width - NewBtnW - 4) / Tabs.Count));
        }

        Rectangle TabRect(int i) { int w = TabWidth(); return new Rectangle(2 + i * w, 3, w - 1, Height - 3); }
        Rectangle CloseRect(int i) { Rectangle r = TabRect(i); return new Rectangle(r.Right - 20, r.Top + (r.Height - 14) / 2, 14, 14); }
        Rectangle NewRect() { int x = 2 + Tabs.Count * TabWidth() + 2; return new Rectangle(x, 7, NewBtnW - 4, Height - 7); }

        int HitTab(Point p)
        {
            for (int i = 0; i < Tabs.Count; i++) if (TabRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitTab(e.Location);
            bool hc = h >= 0 && CloseRect(h).Contains(e.Location);
            bool hn = NewRect().Contains(e.Location);
            if (h != hoverTab || hc != hoverClose || hn != hoverNew) { hoverTab = h; hoverClose = hc; hoverNew = hn; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hoverTab = -1; hoverClose = hoverNew = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int h = HitTab(e.Location);
            if (e.Button == MouseButtons.Middle && h >= 0) { CloseRequested?.Invoke(this, h); return; }
            if (e.Button == MouseButtons.Left)
            {
                if (h >= 0)
                {
                    if (CloseRect(h).Contains(e.Location) && (h == selected || h == hoverTab)) CloseRequested?.Invoke(this, h);
                    else SelectedIndex = h;
                }
                else if (NewRect().Contains(e.Location)) NewTabRequested?.Invoke(this, EventArgs.Empty);
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            IconPainter.Smooth(g);
            Color border = DarkMode ? Color.FromArgb(66, 66, 66) : Color.FromArgb(143, 167, 201);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < Tabs.Count; i++)
                {
                    bool sel = i == selected;
                    if ((pass == 0) == sel) continue;           // unselected first, selected on top
                    Rectangle r = TabRect(i);
                    using (var path = TabPath(r))
                    {
                        Color c1 = DarkMode ? sel ? Color.FromArgb(45, 45, 45) : i == hoverTab ? Color.FromArgb(55, 55, 55) : Color.FromArgb(38, 38, 38) : sel ? Color.White : (i == hoverTab ? Color.FromArgb(240, 246, 253) : Color.FromArgb(222, 233, 247));
                        Color c2 = DarkMode ? sel ? Color.FromArgb(45, 45, 45) : i == hoverTab ? Color.FromArgb(47, 47, 47) : Color.FromArgb(32, 32, 32) : sel ? Color.FromArgb(250, 252, 255) : (i == hoverTab ? Color.FromArgb(214, 228, 247) : Color.FromArgb(196, 212, 236));
                        using (var b = new LinearGradientBrush(r, c1, c2, 90f)) g.FillPath(b, path);
                        using (var pen = new Pen(border)) g.DrawPath(pen, path);
                    }
                    if (sel)
                        using (var b = new SolidBrush(DarkMode ? Color.FromArgb(45, 45, 45) : Color.White)) g.FillRectangle(b, r.Left + 1, r.Bottom - 1, r.Width - 1, 2);

                    int x = r.Left + 8;
                    var icon = new Rectangle(x, r.Top + (r.Height - 16) / 2 + 1, 16, 16);
                    if (Tabs[i].Loading)
                    {
                        using (var pen = new Pen(DarkMode ? Color.FromArgb(120, 170, 220) : Color.FromArgb(55, 115, 185), 2f))
                            g.DrawArc(pen, Rectangle.Inflate(icon, -2, -2), loadingAngle, 260);
                    }
                    else if (Tabs[i].Icon != null) g.DrawImage(Tabs[i].Icon, icon);
                    else IconPainter.Globe(g, icon);
                    x += 21;
                    var tr = new Rectangle(x, r.Top, r.Right - x - 22, r.Height);
                    string t = Tabs[i].Loading ? "Connecting…" : Tabs[i].Title;
                    TextRenderer.DrawText(g, t, Font, tr, DarkMode ? sel ? Color.FromArgb(245, 245, 245) : Color.FromArgb(190, 190, 190) : sel ? Color.Black : Color.FromArgb(60, 60, 60),
                        TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.Left);
                    if (sel || i == hoverTab)
                    {
                        Rectangle cr = CloseRect(i);
                        if (hoverClose && i == hoverTab)
                            using (var b = new SolidBrush(Color.FromArgb(232, 120, 110))) g.FillEllipse(b, cr);
                        IconPainter.Cross(g, cr, hoverClose && i == hoverTab ? Color.White : Color.FromArgb(70, 80, 95), 1.6f);
                    }
                }
            }
            Rectangle nr = NewRect();
            using (var path = TabPath(nr))
            {
                using (var b = new LinearGradientBrush(nr, DarkMode ? hoverNew ? Color.FromArgb(55, 55, 55) : Color.FromArgb(42, 42, 42) : hoverNew ? Color.FromArgb(240, 246, 253) : Color.FromArgb(228, 237, 249), DarkMode ? Color.FromArgb(34, 34, 34) : Color.FromArgb(204, 220, 242), 90f)) g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(170, 190, 218))) g.DrawPath(pen, path);
            }
            IconPainter.Plus(g, nr, DarkMode ? Color.FromArgb(210, 210, 210) : Color.FromArgb(90, 105, 130));
            using (var pen = new Pen(border)) g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
            if (selected >= 0 && selected < Tabs.Count)
            {
                Rectangle r = TabRect(selected);
                using (var b = new SolidBrush(DarkMode ? Color.FromArgb(45, 45, 45) : Color.White)) g.FillRectangle(b, r.Left + 1, Height - 1, r.Width - 1, 1);
            }
        }

        static GraphicsPath TabPath(Rectangle r)
        {
            var p = new GraphicsPath();
            int d = 6;
            p.AddLine(r.Left, r.Bottom, r.Left, r.Top + d);
            p.AddArc(r.Left, r.Top, d * 2, d * 2, 180, 90);
            p.AddLine(r.Left + d, r.Top, r.Right - d, r.Top);
            p.AddArc(r.Right - d * 2, r.Top, d * 2, d * 2, 270, 90);
            p.AddLine(r.Right, r.Top + d, r.Right, r.Bottom);
            return p;
        }
    }
}
