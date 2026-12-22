using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;

namespace NativeBrowser.Core
{
    /// <summary>Parsing helpers for CSS colors and lengths.</summary>
    public sealed class CssValues
    {
        private CssValues() { }

        /// <summary>Viewport used for vw/vh units and @media evaluation (set by host before styling).</summary>
        public static int ViewportWidth { get; set; } = 1024;
        public static int ViewportHeight { get; set; } = 768;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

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

        private static bool TrySum(string expression, float fontPx, float percentBase, out float px, int depth)
        {
            px = 0;
            if (depth > 64) return false;
            expression = expression.Trim();
            if (expression.StartsWith("(") && expression.EndsWith(")"))
            {
                int nesting = 0;
                bool outer = true;
                for (int i = 0; i < expression.Length; i++)
                {
                    if (expression[i] == '(') nesting++;
                    if (expression[i] == ')') nesting--;
                    if (nesting == 0 && i < expression.Length - 1) { outer = false; break; }
                }
                if (outer) return TrySum(expression.Substring(1, expression.Length - 2), fontPx, percentBase, out px, depth + 1);
            }
            foreach (string operators in new[] { "+-", "*/" })
            {
                int nesting = 0;
                for (int i = expression.Length - 1; i >= 1; i--)
                {
                    char ch = expression[i];
                    if (ch == ')') nesting++;
                    if (ch == '(') nesting--;
                    if (nesting != 0 || operators.IndexOf(ch) < 0) continue;
                    if ((ch == '+' || ch == '-') && (!char.IsWhiteSpace(expression[i - 1]) || i + 1 >= expression.Length || !char.IsWhiteSpace(expression[i + 1]))) continue;
                    float a, b;
                    if (!TrySum(expression.Substring(0, i), fontPx, percentBase, out a, depth + 1) || !TrySum(expression.Substring(i + 1), fontPx, percentBase, out b, depth + 1)) return false;
                    switch (ch)
                    {
                        case '+': px = a + b; break;
                        case '-': px = a - b; break;
                        case '*': px = a * b; break;
                        case '/': if (b == 0) return false; px = a / b; break;
                    }
                    return !float.IsInfinity(px) && !float.IsNaN(px);
                }
            }
            return TryLengthCore(expression, fontPx, percentBase, out px, depth + 1);
        }

        /// <summary>Converts a CSS length to CSS pixels. A negative percentBase means percentages cannot resolve.</summary>
        public static bool TryLength(string value, float fontPx, float percentBase, out float px)
        {
            return TryLengthCore(value, fontPx, percentBase, out px, 0);
        }

        private static bool TryLengthCore(string value, float fontPx, float percentBase, out float px, int depth)
        {
            px = 0;
            if (depth > 64 || value == null) return false;
            string v = value.Trim().ToLowerInvariant();
            if (v.Length == 0) return false;
            if (v.EndsWith(")"))
            {
                int open = v.IndexOf('(');
                if (open > 0)
                {
                    string fn = v.Substring(0, open);
                    string expr = v.Substring(open + 1, v.Length - open - 2);
                    if (fn == "calc") return TrySum(expr, fontPx, percentBase, out px, depth + 1);
                    if (fn == "min" || fn == "max" || fn == "clamp")
                    {
                        List<string> args = CssParser.SplitTopLevel(expr, ',');
                        if (args.Count == 0 || (fn == "clamp" && args.Count != 3)) return false;
                        var values = new List<float>();
                        foreach (string arg in args)
                        {
                            float n;
                            if (!TryLengthCore(arg, fontPx, percentBase, out n, depth + 1)) return false;
                            values.Add(n);
                        }
                        px = values[0];
                        if (fn == "clamp") px = Math.Max(values[0], Math.Min(values[1], values[2]));
                        else foreach (float n in values) px = fn == "min" ? Math.Min(px, n) : Math.Max(px, n);
                        return true;
                    }
                }
            }
            if (v == "0") return true;
            int i = 0;
            while (i < v.Length && (char.IsDigit(v[i]) || v[i] == '.' || v[i] == '-' || v[i] == '+')) i++;
            if (i == 0) return false;
            float number;
            if (!float.TryParse(v.Substring(0, i), NumberStyles.Float, Inv, out number)) return false;
            string unit = v.Substring(i).Trim();
            switch (unit)
            {
                case "px": case "": px = number; break;
                case "em": px = number * fontPx; break;
                case "ex": px = number * fontPx * 0.5f; break;
                case "rem": px = number * 16; break;
                case "pt": px = number * 96.0f / 72.0f; break;
                case "pc": px = number * 16; break;
                case "in": px = number * 96; break;
                case "cm": px = number * 96.0f / 2.54f; break;
                case "mm": px = number * 96.0f / 25.4f; break;
                case "vw": px = number * ViewportWidth / 100.0f; break;
                case "vh": px = number * ViewportHeight / 100.0f; break;
                case "%": if (percentBase < 0) return false; px = number * percentBase / 100.0f; break;
                default: return false;
            }
            return true;
        }

        public static float ResolveFontSize(string value, float parentPx)
        {
            string v = value.Trim().ToLowerInvariant();
            switch (v)
            {
                case "xx-small": return 9;
                case "x-small": return 10;
                case "small": return 13;
                case "medium": return 16;
                case "large": return 18;
                case "x-large": return 24;
                case "xx-large": return 32;
                case "smaller": return parentPx / 1.2f;
                case "larger": return parentPx * 1.2f;
            }
            float px;
            return TryLength(v, parentPx, parentPx, out px) ? Math.Max(1, px) : parentPx;
        }
    }
}
