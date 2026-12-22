using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;

namespace NativeBrowser.Core
{
    public sealed partial class CssValues
    {
        public static Color? ParseColor(string value)
        {
            if (value == null) return null;
            string v = value.Trim().ToLowerInvariant();
            if (v.Length == 0) return null;
            if (v == "transparent") return Color.Transparent;
            if (v[0] == '#') return ParseHex(v.Substring(1));
            if (v.StartsWith("rgb", StringComparison.Ordinal)) return ParseRgb(v);
            if (v.StartsWith("hsl", StringComparison.Ordinal)) return ParseHsl(v);
            if (v == "rebeccapurple") return Color.FromArgb(102, 51, 153);
            if (v.Contains("grey")) v = v.Replace("grey", "gray");
            if (char.IsLetter(v[0]))
            {
                Color color = Color.FromName(v);
                if (color.IsKnownColor) return color;
            }
            return null;
        }

        private static Color? ParseHex(string h)
        {
            try
            {
                if (h.Length == 3 || h.Length == 4)
                {
                    var builder = new StringBuilder();
                    foreach (char ch in h) builder.Append(ch).Append(ch);
                    h = builder.ToString();
                }
                if (h.Length != 6 && h.Length != 8) return null;
                int r = Convert.ToInt32(h.Substring(0, 2), 16);
                int g = Convert.ToInt32(h.Substring(2, 2), 16);
                int b = Convert.ToInt32(h.Substring(4, 2), 16);
                int alpha = h.Length == 8 ? Convert.ToInt32(h.Substring(6, 2), 16) : 255;
                return Color.FromArgb(alpha, r, g, b);
            }
            catch (FormatException) { return null; }
        }

        private static string[] FunctionArgs(string value)
        {
            int open = value.IndexOf('(');
            int close = value.LastIndexOf(')');
            if (open < 0 || close < open) return null;
            string inner = value.Substring(open + 1, close - open - 1).Replace('/', ' ').Replace(',', ' ');
            return inner.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }

        private static bool ParseNumber(string value, out float result)
        {
            return float.TryParse(value.TrimEnd('%'), NumberStyles.Float, Inv, out result);
        }

        private static Color? ParseRgb(string value)
        {
            string[] parts = FunctionArgs(value);
            if (parts == null || parts.Length < 3) return null;
            var rgb = new int[3];
            for (int i = 0; i < 3; i++)
            {
                float component;
                if (!ParseNumber(parts[i], out component)) return null;
                if (parts[i].EndsWith("%")) component *= 2.55f;
                rgb[i] = Math.Max(0, Math.Min(255, (int)Math.Round(component)));
            }
            int alpha = 255;
            if (parts.Length >= 4)
            {
                float a;
                if (ParseNumber(parts[3], out a))
                {
                    if (parts[3].EndsWith("%")) a /= 100.0f;
                    alpha = (int)Math.Round(Math.Max(0, Math.Min(1, a)) * 255);
                }
            }
            return Color.FromArgb(alpha, rgb[0], rgb[1], rgb[2]);
        }

        private static Color? ParseHsl(string value)
        {
            string[] parts = FunctionArgs(value);
            if (parts == null || parts.Length < 3) return null;
            float h, s, l;
            if (!ParseNumber(parts[0].Replace("deg", ""), out h) || !ParseNumber(parts[1], out s) || !ParseNumber(parts[2], out l)) return null;
            s = Math.Max(0, Math.Min(1, s / 100.0f));
            l = Math.Max(0, Math.Min(1, l / 100.0f));
            h = ((h % 360.0f) + 360.0f) % 360.0f;
            float c = (1 - Math.Abs(2 * l - 1)) * s;
            float x = c * (1 - Math.Abs((h / 60.0f) % 2 - 1));
            float m = l - c / 2;
            float r1, g1, b1;
            switch ((int)Math.Floor(h / 60.0f))
            {
                case 0: r1 = c; g1 = x; b1 = 0; break;
                case 1: r1 = x; g1 = c; b1 = 0; break;
                case 2: r1 = 0; g1 = c; b1 = x; break;
                case 3: r1 = 0; g1 = x; b1 = c; break;
                case 4: r1 = x; g1 = 0; b1 = c; break;
                default: r1 = c; g1 = 0; b1 = x; break;
            }
            int alpha = 255;
            if (parts.Length >= 4)
            {
                float a;
                if (ParseNumber(parts[3], out a))
                {
                    if (parts[3].EndsWith("%")) a /= 100.0f;
                    alpha = (int)Math.Round(Math.Max(0, Math.Min(1, a)) * 255);
                }
            }
            return Color.FromArgb(alpha, (int)Math.Round((r1 + m) * 255), (int)Math.Round((g1 + m) * 255), (int)Math.Round((b1 + m) * 255));
        }

    }
}
