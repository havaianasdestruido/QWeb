using QWeb.Browsing;
using QWeb.DOM.Duckling;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace QWeb.Rendering
{
    /// <summary>Everything the renderer needs from its host (the web view).</summary>
    public sealed class RenderContext
    {
        public DomDocument Doc;
        public Uri BaseUri;
        public FormState Form;
        public float Zoom = 1f;
        public Func<Uri, Image> GetImage;
        public Func<DomElement, Image> GetCanvas;
        public Func<Uri, bool> ImageFailed;
        public Action<DomElement, Uri, Keys> LinkClicked;
        public Action<DomElement, DomElement> FormSubmitted;
        public Func<DomElement, string, bool> Dispatch;
        public Action<DomElement> FormReset;
        public Action<string> HoverText;
        public bool UseCppTextRenderer;
    }

    internal static class Fonts
    {
        static readonly System.Collections.Generic.Dictionary<string, Font> cache = new System.Collections.Generic.Dictionary<string, Font>();
        static System.Collections.Generic.HashSet<string> installed;

        static string Resolve(string list)
        {
            if (installed == null)
            {
                installed = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (FontFamily f in FontFamily.Families) installed.Add(f.Name);
            }
            foreach (string raw in (list ?? "").Split(','))
            {
                string n = raw.Trim().Trim('"', '\'');
                switch (n.ToLowerInvariant())
                {
                    case "serif": return "Times New Roman";
                    case "sans-serif": return "Arial";
                    case "monospace": return "Consolas";
                    case "cursive": return "Comic Sans MS";
                    case "fantasy": return "Impact";
                    case "system-ui": case "-apple-system": case "blinkmacsystemfont": case "ui-sans-serif": return "Segoe UI";
                }
                if (n.Length > 0 && installed.Contains(n)) return n;
            }
            return "Arial";
        }

        public static Font Get(string family, float px, FontStyle style)
        {
            px = Math.Max(1f, (float)Math.Round(px * 2) / 2f);
            string name = Resolve(family);
            string key = name + "|" + px + "|" + (int)style;
            Font f;
            if (cache.TryGetValue(key, out f)) return f;
            try
            {
                using (var ff = new FontFamily(name))
                    if (!ff.IsStyleAvailable(style)) style = FontStyle.Regular;
                f = new Font(name, px, style, GraphicsUnit.Pixel);
            }
            catch (ArgumentException) { f = new Font("Arial", px, FontStyle.Regular, GraphicsUnit.Pixel); }
            cache[key] = f;
            return f;
        }
    }
}
