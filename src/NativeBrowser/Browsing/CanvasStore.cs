using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NativeBrowser.Core;
using NativeBrowser.Rendering;

namespace NativeBrowser.Browsing
{
    sealed class CanvasStore : IDisposable
    {
        readonly Dictionary<DomElement, Bitmap> images = new Dictionary<DomElement, Bitmap>();
        static int Dimension(DomElement el, string name, int fallback)
        {
            return int.TryParse(el.GetAttribute(name), out int n) ? Math.Max(1, Math.Min(4096, n)) : fallback;
        }
        public Bitmap Image(DomElement el)
        {
            int w = Dimension(el, "width", 300), h = Dimension(el, "height", 150);
            if (images.TryGetValue(el, out var image) && (image.Width != w || image.Height != h))
            { image.Dispose(); images.Remove(el); image = null; }
            if (image == null) images[el] = image = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            return image;
        }
        static Font FontFor(string css)
        {
            var m = Regex.Match(css ?? "", @"([\d.]+)px(?:\s*/\s*[^\s]+)?\s+(.+)", RegexOptions.IgnoreCase);
            float size = m.Success && float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? Math.Min(512, Math.Max(1, n)) : 10;
            FontStyle style = FontStyle.Regular;
            if ((css ?? "").Contains("bold")) style |= FontStyle.Bold;
            if ((css ?? "").Contains("italic")) style |= FontStyle.Italic;
            return Fonts.Get(m.Success ? m.Groups[2].Value : "Arial", size, style);
        }
        static float Number(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) && !float.IsNaN(n) && !float.IsInfinity(n) ? n : 0;
        public string Call(DomElement el, string op, string args)
        {
            string[] a = (args ?? "").Split('|');
            for (int i = 0; i < a.Length; i++) a[i] = Uri.UnescapeDataString(a[i]);
            if (op == "measure" && a.Length >= 2)
            {
                using (var bmp = new Bitmap(1, 1))
                using (var g = Graphics.FromImage(bmp))
                    return g.MeasureString(a[1], FontFor(a[0]), int.MaxValue, StringFormat.GenericTypographic).Width.ToString(CultureInfo.InvariantCulture);
            }
            if (op == "reset") { if (images.TryGetValue(el, out var previous)) previous.Dispose(); images.Remove(el); Image(el); return ""; }
            if (op == "data")
            {
                using (var stream = new MemoryStream()) { Image(el).Save(stream, ImageFormat.Png); return "data:image/png;base64," + Convert.ToBase64String(stream.ToArray()); }
            }
            if (a.Length < 5) return "";
            using (var g = Graphics.FromImage(Image(el)))
            {
                Color color = CssValues.ParseColor(a[0]) ?? Color.Black;
                using (var brush = new SolidBrush(color))
                using (var pen = new Pen(color))
                {
                    float x = Number(a[1]), y = Number(a[2]), w = Number(a[3]), h = Number(a[4]);
                    if (op == "fillRect") g.FillRectangle(brush, x, y, w, h);
                    else if (op == "strokeRect") g.DrawRectangle(pen, x, y, w, h);
                    else if (op == "clearRect") { g.CompositingMode = CompositingMode.SourceCopy; g.FillRectangle(Brushes.Transparent, x, y, w, h); }
                    else if (op == "fillText" && a.Length >= 7) { using (Font f = FontFor(a[6])) g.DrawString(a[5], f, brush, x, y - f.Height, StringFormat.GenericTypographic); }
                }
            }
            return "";
        }
        public void Dispose() { foreach (var image in images.Values) image.Dispose(); images.Clear(); }
    }
}
