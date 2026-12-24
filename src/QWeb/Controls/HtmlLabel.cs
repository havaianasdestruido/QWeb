using System;
using System.Drawing;
using System.Windows.Forms;

namespace QWeb.Controls
{
    /// <summary>
    /// A Win32 child window that draws one run of text exactly the way the layout engine measured it
    /// (GDI TextRenderer, no padding) plus underline / strike-through.
    /// </summary>
    public class HtmlLabel : Label
    {
        int selectionAnchor = -1;
        int selectionEnd = -1;
        bool selecting;
        bool suppressClick;

        public string SelectedText
        {
            get
            {
                if (selectionAnchor < 0 || selectionEnd < 0 || selectionAnchor == selectionEnd) return "";
                int start = Math.Min(selectionAnchor, selectionEnd);
                return Text.Substring(start, Math.Abs(selectionEnd - selectionAnchor));
            }
        }

        public bool Underline;
        public bool Strike;

        public const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            TextFormatFlags.SingleLine | TextFormatFlags.NoClipping | TextFormatFlags.Left | TextFormatFlags.Top;

        public HtmlLabel()
        {
            AutoSize = false;
            UseMnemonic = false;
            Padding = Padding.Empty;
            Margin = Padding.Empty;
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.IBeam;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                selectionAnchor = selectionEnd = IndexAt(e.X);
                selecting = true;
                Capture = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (selecting && (Control.MouseButtons & MouseButtons.Left) != 0)
            {
                selectionEnd = IndexAt(e.X);
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { suppressClick = selectionAnchor != selectionEnd; selecting = false; Capture = false; }
            base.OnMouseUp(e);
        }

        protected override void OnClick(EventArgs e)
        {
            if (suppressClick) { suppressClick = false; return; }
            base.OnClick(e);
        }

        int IndexAt(int x)
        {
            if (x <= 0) return 0;
            for (int i = 1; i <= Text.Length; i++)
            {
                int width = TextRenderer.MeasureText(Text.Substring(0, i), Font, Size.Empty, Flags).Width;
                if (x < width) return i - (x < width - 1 ? 1 : 0);
            }
            return Text.Length;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, Text, Font, new Point(0, 0), ForeColor, Flags);
            if (selectionAnchor >= 0 && selectionEnd >= 0 && selectionAnchor != selectionEnd)
            {
                int start = Math.Min(selectionAnchor, selectionEnd);
                int length = Math.Abs(selectionEnd - selectionAnchor);
                int left = TextRenderer.MeasureText(Text.Substring(0, start), Font, Size.Empty, Flags).Width;
                string selected = Text.Substring(start, length);
                int width = TextRenderer.MeasureText(selected, Font, Size.Empty, Flags).Width;
                var bounds = new Rectangle(left, 0, Math.Max(1, width), Math.Max(Font.Height, Height));
                using (var brush = new SolidBrush(SystemColors.Highlight)) e.Graphics.FillRectangle(brush, bounds);
                TextRenderer.DrawText(e.Graphics, selected, Font, new Point(left, 0), SystemColors.HighlightText, Flags);
            }
            if (!Underline && !Strike) return;
            FontFamily ff = Font.FontFamily;
            float em = ff.GetEmHeight(Font.Style);
            float asc = ff.GetCellAscent(Font.Style) * Font.Size / em;
            using (var pen = new Pen(ForeColor, Math.Max(1f, Font.Size / 14f)))
            {
                if (Underline)
                {
                    float y = asc + Math.Max(1f, Font.Size * 0.08f);
                    e.Graphics.DrawLine(pen, 0, y, Width, y);
                }
                if (Strike)
                {
                    float y = asc - Font.Size * 0.3f;
                    e.Graphics.DrawLine(pen, 0, y, Width, y);
                }
            }
        }
    }
}
