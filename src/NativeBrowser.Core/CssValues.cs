using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;

namespace NativeBrowser.Core
{
    /// <summary>Parsing helpers for CSS colors and lengths.</summary>
    public sealed partial class CssValues
    {
        private CssValues() { }

        /// <summary>Viewport used for vw/vh units and @media evaluation (set by host before styling).</summary>
        public static int ViewportWidth { get; set; } = 1024;
        public static int ViewportHeight { get; set; } = 768;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        // Color parsing is implemented in CssValues.Colors.cs.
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

