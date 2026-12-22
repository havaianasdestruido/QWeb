using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QWeb.Controls
{
    /// <summary>Round Back / Forward buttons, like the big circles in IE11.</summary>
    public class RoundNavButton : Control
    {
        bool hover, down;
        public bool IsBack = true;
        public bool DarkMode;

        public RoundNavButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(30, 30);
            Cursor = Cursors.Default;
            BackColor = Color.Transparent;
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            IconPainter.Smooth(g);
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            Color top = DarkMode ? (down ? Color.FromArgb(64, 64, 64) : hover ? Color.FromArgb(58, 58, 58) : Color.FromArgb(43, 43, 43)) : Enabled ? (down ? Color.FromArgb(190, 210, 238) : hover ? Color.FromArgb(255, 255, 255) : Color.FromArgb(246, 249, 253)) : Color.FromArgb(240, 243, 247);
            Color bot = DarkMode ? Color.FromArgb(35, 35, 35) : Enabled ? (down ? Color.FromArgb(160, 188, 226) : hover ? Color.FromArgb(214, 230, 250) : Color.FromArgb(206, 222, 243)) : Color.FromArgb(226, 231, 238);
            using (var b = new LinearGradientBrush(r, top, bot, 90f)) g.FillEllipse(b, r);
            using (var pen = new Pen(DarkMode ? Color.FromArgb(94, 94, 94) : Enabled ? Color.FromArgb(106, 134, 176) : Color.FromArgb(190, 198, 210), 1f)) g.DrawEllipse(pen, r);
            IconPainter.Arrow(g, new RectangleF(0, 0, Width, Height), IsBack, DarkMode ? Color.FromArgb(225, 225, 225) : Enabled ? Color.FromArgb(44, 84, 150) : Color.FromArgb(170, 178, 190));
        }
    }

    public enum Glyph { Home, Star, Gear }

    /// <summary>Flat glyph button for the Home / Favorites / Tools icons at the right of the tab row.</summary>
    public class IconButton : Control
    {
        bool hover, down;
        public Glyph Glyph;
        public Image Image;
        public bool DarkMode;

        public IconButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(26, 26);
            BackColor = Color.Transparent;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            IconPainter.Smooth(g);
            if (hover || down)
            {
                var r = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var b = new SolidBrush(DarkMode ? down ? Color.FromArgb(64, 64, 64) : Color.FromArgb(52, 52, 52) : down ? Color.FromArgb(190, 210, 238) : Color.FromArgb(225, 236, 250))) g.FillRectangle(b, r);
                using (var pen = new Pen(DarkMode ? Color.FromArgb(90, 90, 90) : Color.FromArgb(150, 175, 210))) g.DrawRectangle(pen, r);
            }
            var rc = new RectangleF(0, 0, Width, Height);
            if (Image != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Image, new Rectangle(4, 4, Math.Max(1, Width - 8), Math.Max(1, Height - 8)));
                return;
            }
            switch (Glyph)
            {
                case Glyph.Home: IconPainter.Home(g, rc, Color.FromArgb(50, 90, 150)); break;
                case Glyph.Star: IconPainter.Star(g, rc, Color.FromArgb(235, 175, 30)); break;
                default: IconPainter.Gear(g, rc, Color.FromArgb(90, 100, 115)); break;
            }
        }
    }
}
