using System;
using System.Drawing;
using System.Windows.Forms;

namespace NativeBrowser.Controls
{
    /// <summary>
    /// A Win32 child window that draws one run of text exactly the way the layout engine measured it
    /// (GDI TextRenderer, no padding) plus underline / strike-through.
    /// </summary>
    public class HtmlLabel : Label
    {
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
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, Text, Font, new Point(0, 0), ForeColor, Flags);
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
