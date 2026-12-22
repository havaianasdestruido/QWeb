using System;
using System.Drawing;
using System.Windows.Forms;

namespace QWeb.Controls
{
    /// <summary>
    /// IE11 address bar: rounded white box, favicon, domain-highlighted URL when idle,
    /// a real TextBox when focused, refresh/stop button on the right.
    /// </summary>
    public class AddressBox : Control
    {
        readonly TextBox edit = new TextBox();
        string url = "";
        bool hover, hoverBtn, loading, darkMode;
        public Image Favicon;

        public event EventHandler<string> Navigate;
        public event EventHandler RefreshClicked;
        public event EventHandler StopClicked;

        public AddressBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Font = new Font("Segoe UI", 10f);
            edit.BorderStyle = BorderStyle.None;
            edit.Font = Font;
            edit.Visible = false;
            edit.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Navigate?.Invoke(this, edit.Text); HideEditor(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; HideEditor(); }
            };
            edit.LostFocus += (s, e) => HideEditor();
            Controls.Add(edit);
            Height = 28;
        }

        public string Url
        {
            get { return url; }
            set { url = value ?? ""; if (!edit.Visible) edit.Text = url; Invalidate(); }
        }

        public bool Loading { get { return loading; } set { loading = value; Invalidate(); } }
        public bool DarkMode
        {
            get { return darkMode; }
            set { darkMode = value; edit.BackColor = value ? Color.FromArgb(35, 35, 35) : Color.White; edit.ForeColor = value ? Color.FromArgb(240, 240, 240) : Color.Black; Invalidate(); }
        }

        public void ShowEditor()
        {
            LayoutEdit();
            edit.Text = url;
            edit.Visible = true;
            edit.Focus();
            edit.SelectAll();
            Invalidate();
        }

        void HideEditor()
        {
            if (!edit.Visible) return;
            edit.Visible = false;
            Invalidate();
        }

        void LayoutEdit()
        {
            int h = edit.PreferredHeight;
            edit.SetBounds(28, (Height - h) / 2, Math.Max(10, Width - 28 - 30), h);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutEdit(); }

        Rectangle BtnRect { get { return new Rectangle(Width - 28, 2, 26, Height - 5); } }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = hoverBtn = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hb = BtnRect.Contains(e.Location);
            if (hb != hoverBtn) { hoverBtn = hb; Invalidate(); }
            Cursor = hb ? Cursors.Default : Cursors.IBeam;
            base.OnMouseMove(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (BtnRect.Contains(e.Location))
            {
                if (loading) StopClicked?.Invoke(this, EventArgs.Empty); else RefreshClicked?.Invoke(this, EventArgs.Empty);
            }
            else ShowEditor();
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            IconPainter.Smooth(g);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var b = new SolidBrush(darkMode ? Color.FromArgb(35, 35, 35) : Color.White)) g.FillRectangle(b, r);
            Color border = darkMode ? (edit.Visible ? Color.FromArgb(80, 130, 180) : hover ? Color.FromArgb(100, 100, 100) : Color.FromArgb(75, 75, 75)) : edit.Visible ? Color.FromArgb(61, 123, 173) : hover ? Color.FromArgb(126, 160, 205) : Color.FromArgb(150, 168, 195);
            using (var pen = new Pen(border)) g.DrawRectangle(pen, r);

            var icon = new Rectangle(7, (Height - 16) / 2, 16, 16);
            if (Favicon != null) g.DrawImage(Favicon, icon); else IconPainter.Globe(g, icon);

            if (!edit.Visible)
            {
                var tr = new Rectangle(28, 0, Width - 28 - 32, Height);
                DrawHighlightedUrl(g, tr);
            }
            if (hoverBtn)
                using (var b = new SolidBrush(darkMode ? Color.FromArgb(56, 56, 56) : Color.FromArgb(222, 234, 250))) g.FillRectangle(b, BtnRect);
            if (loading) IconPainter.Cross(g, BtnRect, Color.FromArgb(225, 100, 90), 1.8f);
            else IconPainter.Refresh(g, BtnRect, darkMode ? Color.FromArgb(190, 215, 245) : Color.FromArgb(50, 90, 150));
        }

        void DrawHighlightedUrl(Graphics g, Rectangle tr)
        {
            const TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;
            string pre = "", host = "", rest = url;
            Uri u;
            if ((url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                && Uri.TryCreate(url, UriKind.Absolute, out u))
            {
                int hi = url.IndexOf(u.Host, StringComparison.OrdinalIgnoreCase);
                if (hi >= 0) { pre = url.Substring(0, hi); host = url.Substring(hi, u.Host.Length); rest = url.Substring(hi + host.Length); }
            }
            using (var bold = new Font(Font, FontStyle.Bold))
            {
                int x = tr.Left;
                Color gray = darkMode ? Color.FromArgb(170, 170, 170) : Color.FromArgb(120, 120, 120);
                foreach (var part in new[] { Tuple.Create(pre, Font, gray), Tuple.Create(host, bold, darkMode ? Color.FromArgb(242, 242, 242) : Color.Black), Tuple.Create(rest, Font, gray) })
                {
                    if (part.Item1.Length == 0) continue;
                    var sz = TextRenderer.MeasureText(part.Item1, part.Item2, new Size(int.MaxValue, tr.Height), f);
                    var rect = new Rectangle(x, tr.Top, Math.Max(0, Math.Min(sz.Width, tr.Right - x)), tr.Height);
                    if (rect.Width <= 0) break;
                    TextRenderer.DrawText(g, part.Item1, part.Item2, rect, part.Item3, f | TextFormatFlags.EndEllipsis);
                    x += sz.Width;
                }
            }
        }
    }
}
