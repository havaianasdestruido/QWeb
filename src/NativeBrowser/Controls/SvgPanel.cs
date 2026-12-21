using NativeBrowser.Core;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace NativeBrowser.Controls
{
    // Native painting for common inline SVG shapes and path commands.
    public sealed class SvgPanel : Panel
    {
        readonly DomElement svg;
        static readonly Regex Tokens = new Regex(@"[-+]?(?:\d*\.\d+|\d+\.?\d*)(?:[eE][-+]?\d+)?|[a-zA-Z]", RegexOptions.Compiled);
        public SvgPanel(DomElement svg) { this.svg = svg; BackColor = Color.Transparent; SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true); }
        static float Number(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) && !float.IsNaN(n) && !float.IsInfinity(n) ? n : 0;
        static float Attr(DomElement e, string name, float fallback = 0) => e.GetAttribute(name) == null ? fallback : Number(e.GetAttribute(name));
        string PaintValue(DomElement e, string name, string fallback)
        {
            for (var p = e; p != null; p = p.Parent)
            {
                if (p.Style.TryGetValue(name, out string value) && value != "inherit") return value;
                value = p.GetAttribute(name);
                if (value != null && value != "inherit") return value;
                if (p == svg) break;
            }
            return fallback;
        }
        Color PaintColor(DomElement e, string value)
        {
            if (value == "currentcolor") value = PaintValue(e, "color", "black");
            return CssValues.ParseColor(value) ?? Color.Black;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width <= 0 || Height <= 0) return;
            var vb = Tokens.Matches(svg.GetAttribute("viewbox") ?? "");
            float x = vb.Count >= 4 ? Number(vb[0].Value) : 0, y = vb.Count >= 4 ? Number(vb[1].Value) : 0;
            float w = vb.Count >= 4 ? Number(vb[2].Value) : Attr(svg, "width", 24), h = vb.Count >= 4 ? Number(vb[3].Value) : Attr(svg, "height", 24);
            if (w <= 0 || h <= 0) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = Math.Min(Width / w, Height / h);
            g.TranslateTransform((Width - w * scale) / 2, (Height - h * scale) / 2);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-x, -y);
            foreach (var el in svg.Descendants())
            {
                using (var path = Shape(el))
                {
                    if (path == null || path.PointCount == 0) continue;
                    string fill = PaintValue(el, "fill", "black"), stroke = PaintValue(el, "stroke", "none");
                    if (fill != "none") using (var brush = new SolidBrush(PaintColor(el, fill))) g.FillPath(brush, path);
                    if (stroke != "none") using (var pen = new Pen(PaintColor(el, stroke), Math.Max(.1f, Number(PaintValue(el, "stroke-width", "1"))))) g.DrawPath(pen, path);
                }
            }
        }
        static GraphicsPath Shape(DomElement e)
        {
            var p = new GraphicsPath(FillMode.Winding);
            switch (e.TagName)
            {
                case "rect":
                    float w = Attr(e, "width"), h = Attr(e, "height");
                    if (w > 0 && h > 0) p.AddRectangle(new RectangleF(Attr(e, "x"), Attr(e, "y"), w, h));
                    break;
                case "circle":
                case "ellipse":
                    float rx = Attr(e, e.TagName == "circle" ? "r" : "rx"), ry = Attr(e, e.TagName == "circle" ? "r" : "ry");
                    if (rx > 0 && ry > 0) p.AddEllipse(Attr(e, "cx") - rx, Attr(e, "cy") - ry, 2 * rx, 2 * ry);
                    break;
                case "line": p.AddLine(Attr(e, "x1"), Attr(e, "y1"), Attr(e, "x2"), Attr(e, "y2")); break;
                case "polygon":
                case "polyline":
                    var points = Tokens.Matches(e.GetAttribute("points") ?? "");
                    for (int i = 2; i + 1 < points.Count; i += 2)
                        p.AddLine(Number(points[i - 2].Value), Number(points[i - 1].Value), Number(points[i].Value), Number(points[i + 1].Value));
                    if (e.TagName == "polygon" && p.PointCount > 0) p.CloseFigure();
                    break;
                case "path": ReadPath(p, e.GetAttribute("d") ?? ""); break;
            }
            return p;
        }
        static void ReadPath(GraphicsPath path, string data)
        {
            var t = Tokens.Matches(data); int i = 0; char cmd = '\0';
            PointF cur = PointF.Empty, start = PointF.Empty, control = PointF.Empty;
            char previous = '\0';
            while (i < t.Count)
            {
                string token = t[i].Value;
                if (char.IsLetter(token[0])) { cmd = token[0]; i++; }
                if (cmd == '\0') break;
                char op = char.ToUpperInvariant(cmd); bool rel = char.IsLower(cmd);
                if (op == 'Z') { path.CloseFigure(); cur = start; previous = op; cmd = '\0'; continue; }
                int count = op == 'M' || op == 'L' || op == 'T' ? 2 : op == 'H' || op == 'V' ? 1 : op == 'C' ? 6 : op == 'S' || op == 'Q' ? 4 : op == 'A' ? 7 : 0;
                if (count == 0 || i + count > t.Count) break;
                float[] a = new float[count]; bool valid = true;
                for (int n = 0; n < count; n++) { if (char.IsLetter(t[i + n].Value[0])) { valid = false; break; } a[n] = Number(t[i + n].Value); }
                if (!valid) break;
                i += count;
                PointF P(float x, float y) => new PointF(x + (rel ? cur.X : 0), y + (rel ? cur.Y : 0));
                PointF end = cur;
                switch (op)
                {
                    case 'M': cur = start = P(a[0], a[1]); path.StartFigure(); cmd = rel ? 'l' : 'L'; break;
                    case 'L': end = P(a[0], a[1]); path.AddLine(cur, end); cur = end; break;
                    case 'H': end = new PointF(a[0] + (rel ? cur.X : 0), cur.Y); path.AddLine(cur, end); cur = end; break;
                    case 'V': end = new PointF(cur.X, a[0] + (rel ? cur.Y : 0)); path.AddLine(cur, end); cur = end; break;
                    case 'C': { var c1 = P(a[0], a[1]); control = P(a[2], a[3]); end = P(a[4], a[5]); path.AddBezier(cur, c1, control, end); cur = end; break; }
                    case 'S': { var c1 = previous == 'C' || previous == 'S' ? new PointF(2 * cur.X - control.X, 2 * cur.Y - control.Y) : cur; control = P(a[0], a[1]); end = P(a[2], a[3]); path.AddBezier(cur, c1, control, end); cur = end; break; }
                    case 'Q':
                    case 'T':
                        var q = op == 'Q' ? P(a[0], a[1]) : previous == 'Q' || previous == 'T' ? new PointF(2 * cur.X - control.X, 2 * cur.Y - control.Y) : cur;
                        end = op == 'Q' ? P(a[2], a[3]) : P(a[0], a[1]);
                        path.AddBezier(cur, new PointF(cur.X + (q.X - cur.X) * 2 / 3, cur.Y + (q.Y - cur.Y) * 2 / 3), new PointF(end.X + (q.X - end.X) * 2 / 3, end.Y + (q.Y - end.Y) * 2 / 3), end);
                        control = q; cur = end; break;
                    case 'A': end = P(a[5], a[6]); Arc(path, cur, end, a[0], a[1], a[2], a[3] != 0, a[4] != 0); cur = end; break;
                }
                previous = op;
            }
        }

        static void Arc(GraphicsPath path, PointF from, PointF to, double rx, double ry, double rotation, bool large, bool sweep)
        {
            rx = Math.Abs(rx); ry = Math.Abs(ry);
            if (from == to) return;
            if (rx == 0 || ry == 0) { path.AddLine(from, to); return; }
            double phi = rotation * Math.PI / 180, c = Math.Cos(phi), s = Math.Sin(phi);
            double dx = (from.X - to.X) / 2, dy = (from.Y - to.Y) / 2;
            double x = c * dx + s * dy, y = -s * dx + c * dy;
            double scale = x * x / (rx * rx) + y * y / (ry * ry);
            if (scale > 1) { scale = Math.Sqrt(scale); rx *= scale; ry *= scale; }
            double den = rx * rx * y * y + ry * ry * x * x;
            double f = den == 0 ? 0 : Math.Sqrt(Math.Max(0, (rx * rx * ry * ry - den) / den)) * (large == sweep ? -1 : 1);
            double cxp = f * rx * y / ry, cyp = -f * ry * x / rx;
            double cx = c * cxp - s * cyp + (from.X + to.X) / 2, cy = s * cxp + c * cyp + (from.Y + to.Y) / 2;
            double ux = (x - cxp) / rx, uy = (y - cyp) / ry, vx = (-x - cxp) / rx, vy = (-y - cyp) / ry;
            double start = Math.Atan2(uy, ux), delta = Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
            if (!sweep && delta > 0) delta -= 2 * Math.PI;
            if (sweep && delta < 0) delta += 2 * Math.PI;
            int segments = Math.Max(1, (int)Math.Ceiling(Math.Abs(delta) / (Math.PI / 2)));
            double step = delta / segments;
            PointF Point(double angle, double tangent)
            {
                double px = rx * (Math.Cos(angle) - tangent * Math.Sin(angle));
                double py = ry * (Math.Sin(angle) + tangent * Math.Cos(angle));
                return new PointF((float)(cx + c * px - s * py), (float)(cy + s * px + c * py));
            }
            for (int n = 0; n < segments; n++)
            {
                double a = start + n * step, b = a + step, k = 4.0 / 3 * Math.Tan(step / 4);
                path.AddBezier(Point(a, 0), Point(a, k), Point(b, -k), Point(b, 0));
            }
        }
    }
}
