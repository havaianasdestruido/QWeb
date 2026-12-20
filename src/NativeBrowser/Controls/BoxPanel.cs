using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NativeBrowser.Controls
{
    /// <summary>Win32 container used for CSS boxes: background, per-side borders, rounded corners.</summary>
    public class BoxPanel : Panel
    {
        // order: top, right, bottom, left
        public int[] Borders = new int[4];
        public Color[] BorderColors = new Color[4];
        public string[] BorderStyles = { "none", "none", "none", "none" };
        public int Radius;
        internal LinearGradient Gradient;

        public BoxPanel()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }

        static GraphicsPath Rounded(Rectangle r, int radius)
        {
            int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Radius > 0 && Width > 2 && Height > 2)
            {
                using (var path = Rounded(new Rectangle(0, 0, Width, Height), Radius))
                {
                    Region old = Region;
                    Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (Gradient != null) Gradient.Paint(e.Graphics, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            if (Radius > 0 && Borders[0] > 0)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int w = Borders[0];
                var rect = new Rectangle(w / 2, w / 2, Width - w - 1, Height - w - 1);
                using (var path = Rounded(rect, Radius))
                using (var pen = new Pen(BorderColors[0], w))
                    g.DrawPath(pen, path);
                return;
            }
            for (int s = 0; s < 4; s++) DrawSide(g, s);
        }

        void DrawSide(Graphics g, int side)
        {
            int w = Borders[side];
            if (w <= 0) return;
            string style = BorderStyles[side] ?? "solid";
            Color c = BorderColors[side];
            if (style == "inset" || style == "outset")
            {
                bool topLeft = side == 0 || side == 3;
                bool dark = style == "inset" ? topLeft : !topLeft;
                c = dark ? ControlPaint.Dark(c) : ControlPaint.LightLight(c);
            }
            Rectangle r;
            switch (side)
            {
                case 0: r = new Rectangle(0, 0, Width, w); break;
                case 1: r = new Rectangle(Width - w, 0, w, Height); break;
                case 2: r = new Rectangle(0, Height - w, Width, w); break;
                default: r = new Rectangle(0, 0, w, Height); break;
            }
            if (style == "dashed" || style == "dotted")
            {
                using (var pen = new Pen(c, w))
                {
                    pen.DashStyle = style == "dashed" ? DashStyle.Dash : DashStyle.Dot;
                    if (side == 0 || side == 2) g.DrawLine(pen, r.Left, r.Top + w / 2f, r.Right, r.Top + w / 2f);
                    else g.DrawLine(pen, r.Left + w / 2f, r.Top, r.Left + w / 2f, r.Bottom);
                }
                return;
            }
            using (var b = new SolidBrush(c)) g.FillRectangle(b, r);
        }
    }
}
