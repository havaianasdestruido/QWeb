using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NativeBrowser.Controls
{
    /// <summary>Vector glyphs for the IE11-style chrome (no image resources needed).</summary>
    internal static class IconPainter
    {
        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        public static void Arrow(Graphics g, RectangleF r, bool back, Color c)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = Math.Min(r.Width, r.Height);
            float d = back ? -1 : 1;
            PointF[] pts =
            {
                new PointF(cx + d * s * 0.38f, cy), new PointF(cx + d * s * 0.02f, cy - s * 0.34f),
                new PointF(cx + d * s * 0.02f, cy - s * 0.14f), new PointF(cx - d * s * 0.38f, cy - s * 0.14f),
                new PointF(cx - d * s * 0.38f, cy + s * 0.14f), new PointF(cx + d * s * 0.02f, cy + s * 0.14f),
                new PointF(cx + d * s * 0.02f, cy + s * 0.34f)
            };
            using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
        }

        public static void Refresh(Graphics g, RectangleF r, Color c)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, rad = Math.Min(r.Width, r.Height) * 0.32f;
            using (var pen = new Pen(c, 1.8f))
                g.DrawArc(pen, cx - rad, cy - rad, rad * 2, rad * 2, -50, 280);
            double a = 230 * Math.PI / 180;
            float px = cx + rad * (float)Math.Cos(a), py = cy + rad * (float)Math.Sin(a);
            float tx = -(float)Math.Sin(a), ty = (float)Math.Cos(a), nx = (float)Math.Cos(a), ny = (float)Math.Sin(a);
            PointF[] head =
            {
                new PointF(px + tx * 4.5f, py + ty * 4.5f),
                new PointF(px - tx * 1f + nx * 4f, py - ty * 1f + ny * 4f),
                new PointF(px - tx * 1f - nx * 4f, py - ty * 1f - ny * 4f)
            };
            using (var b = new SolidBrush(c)) g.FillPolygon(b, head);
        }

        public static void Cross(Graphics g, RectangleF r, Color c, float width)
        {
            float m = Math.Min(r.Width, r.Height) * 0.28f;
            using (var pen = new Pen(c, width))
            {
                g.DrawLine(pen, r.X + m, r.Y + m, r.Right - m, r.Bottom - m);
                g.DrawLine(pen, r.Right - m, r.Y + m, r.X + m, r.Bottom - m);
            }
        }

        public static void Plus(Graphics g, RectangleF r, Color c)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, m = Math.Min(r.Width, r.Height) * 0.25f;
            using (var pen = new Pen(c, 1.8f))
            {
                g.DrawLine(pen, cx - m, cy, cx + m, cy);
                g.DrawLine(pen, cx, cy - m, cx, cy + m);
            }
        }

        public static void Home(Graphics g, RectangleF r, Color c)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = Math.Min(r.Width, r.Height);
            PointF[] roof = { new PointF(cx, cy - s * 0.36f), new PointF(cx + s * 0.42f, cy + s * 0.02f), new PointF(cx - s * 0.42f, cy + s * 0.02f) };
            using (var b = new SolidBrush(c))
            {
                g.FillPolygon(b, roof);
                g.FillRectangle(b, cx - s * 0.26f, cy + s * 0.02f, s * 0.52f, s * 0.34f);
            }
            using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, cx - s * 0.07f, cy + s * 0.14f, s * 0.14f, s * 0.22f);
        }

        public static void Star(Graphics g, RectangleF r, Color c)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2 + 1, R = Math.Min(r.Width, r.Height) * 0.44f, ri = R * 0.42f;
            var pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 5;
                float rad = i % 2 == 0 ? R : ri;
                pts[i] = new PointF(cx + rad * (float)Math.Cos(a), cy + rad * (float)Math.Sin(a));
            }
            using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
        }

        public static void Gear(Graphics g, RectangleF r, Color c)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, R = Math.Min(r.Width, r.Height) * 0.44f, ri = R * 0.74f;
            var pts = new System.Collections.Generic.List<PointF>();
            for (int i = 0; i < 8; i++)
            {
                double b0 = i * 45.0;
                double[] ang = { b0 - 12, b0 - 7, b0 + 7, b0 + 12 };
                float[] rad = { ri, R, R, ri };
                for (int k = 0; k < 4; k++)
                {
                    double a = ang[k] * Math.PI / 180;
                    pts.Add(new PointF(cx + rad[k] * (float)Math.Cos(a), cy + rad[k] * (float)Math.Sin(a)));
                }
            }
            using (var path = new GraphicsPath(FillMode.Alternate))
            using (var b = new SolidBrush(c))
            {
                path.AddPolygon(pts.ToArray());
                float h = R * 0.36f;
                path.AddEllipse(cx - h, cy - h, h * 2, h * 2);
                g.FillPath(b, path);
            }
        }

        public static void Globe(Graphics g, Rectangle r)
        {
            var rf = new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
            using (var b = new LinearGradientBrush(rf, Color.FromArgb(120, 190, 245), Color.FromArgb(30, 100, 190), 90f)) g.FillEllipse(b, rf);
            using (var pen = new Pen(Color.FromArgb(230, 245, 255), 1f))
            {
                g.DrawEllipse(pen, rf.X + rf.Width * 0.28f, rf.Y, rf.Width * 0.44f, rf.Height);
                g.DrawLine(pen, rf.X, rf.Y + rf.Height / 2, rf.Right, rf.Y + rf.Height / 2);
            }
            using (var pen = new Pen(Color.FromArgb(20, 70, 150), 1f)) g.DrawEllipse(pen, rf);
        }
    }
}
