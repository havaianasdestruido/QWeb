using NativeBrowser.Core;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace NativeBrowser.Controls
{
    internal sealed class LinearGradient
    {
        readonly List<Color> colors = new List<Color>();
        readonly List<float> positions = new List<float>();
        float angle = 180;

        public static LinearGradient Parse(string value)
        {
            const string prefix = "linear-gradient(";
            if (value == null || !value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !value.EndsWith(")")) return null;
            var parts = CssParser.SplitTopLevel(value.Substring(prefix.Length, value.Length - prefix.Length - 1), ',');
            var gradient = new LinearGradient();
            int first = 0;
            if (parts.Count > 0 && gradient.Direction(parts[0].Trim().ToLowerInvariant())) first++;
            for (int i = first; i < parts.Count; i++)
            {
                var tokens = CssParser.SplitWhitespace(parts[i].Trim());
                if (tokens.Count == 0) return null;
                Color? color = CssValues.ParseColor(tokens[0]);
                if (!color.HasValue) return null;
                float position = float.NaN;
                if (tokens.Count > 1)
                {
                    string p = tokens[1];
                    if (!p.EndsWith("%") || !float.TryParse(p.Substring(0, p.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out position) || float.IsInfinity(position) || float.IsNaN(position)) return null;
                    position /= 100;
                }
                gradient.colors.Add(color.Value);
                gradient.positions.Add(position);
            }
            if (gradient.colors.Count < 2) return null;
            gradient.Normalize();
            return gradient;
        }

        bool Direction(string value)
        {
            if (value.StartsWith("to ", StringComparison.Ordinal))
            {
                bool top = value.Contains("top"), bottom = value.Contains("bottom");
                bool left = value.Contains("left"), right = value.Contains("right");
                if (!(top || bottom || left || right)) return false;
                angle = top ? (right ? 45 : left ? 315 : 0) : bottom ? (right ? 135 : left ? 225 : 180) : right ? 90 : 270;
                return true;
            }
            float degrees;
            if (value.EndsWith("deg") && float.TryParse(value.Substring(0, value.Length - 3), NumberStyles.Float, CultureInfo.InvariantCulture, out degrees) && !float.IsInfinity(degrees) && !float.IsNaN(degrees))
            { angle = degrees; return true; }
            return false;
        }

        void Normalize()
        {
            int last = positions.Count - 1;
            if (float.IsNaN(positions[0])) positions[0] = 0;
            if (float.IsNaN(positions[last])) positions[last] = 1;
            int start = 0;
            for (int end = 1; end <= last; end++)
            {
                if (float.IsNaN(positions[end])) continue;
                positions[end] = Math.Max(positions[start], positions[end]);
                for (int i = start + 1; i < end; i++)
                    positions[i] = positions[start] + (positions[end] - positions[start]) * (i - start) / (end - start);
                start = end;
            }
        }

        public void Paint(Graphics graphics, Rectangle bounds)
        {
            if (bounds.Width < 1 || bounds.Height < 1) return;
            double radians = (angle % 360) * Math.PI / 180;
            float dx = (float)Math.Sin(radians), dy = -(float)Math.Cos(radians);
            float length = Math.Abs(bounds.Width * dx) + Math.Abs(bounds.Height * dy);
            float cx = bounds.Left + bounds.Width / 2f, cy = bounds.Top + bounds.Height / 2f;
            var a = new PointF(cx - dx * length / 2, cy - dy * length / 2);
            var b = new PointF(cx + dx * length / 2, cy + dy * length / 2);
            if (a == b) return;
            // GDI+ requires strictly increasing stops within the unit interval.
            var stops = new List<float> { 0 };
            var shades = new List<Color> { colors[0] };
            for (int i = 0; i < positions.Count; i++)
            {
                float p = Math.Max(0, Math.Min(1, positions[i]));
                if (p <= stops[stops.Count - 1]) { shades[shades.Count - 1] = colors[i]; continue; }
                stops.Add(p); shades.Add(colors[i]);
            }
            if (stops[stops.Count - 1] < 1) { stops.Add(1); shades.Add(colors[colors.Count - 1]); }
            using (var brush = new LinearGradientBrush(a, b, shades[0], shades[shades.Count - 1]))
            {
                brush.InterpolationColors = new ColorBlend { Positions = stops.ToArray(), Colors = shades.ToArray() };
                graphics.FillRectangle(brush, bounds);
            }
        }
    }
}
