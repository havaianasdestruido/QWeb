using QWeb.Controls;
using QWeb.DOM.Duckling;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace QWeb.Rendering
{
    /// <summary>
    /// Converts a styled DOM into a tree of real Win32 controls:
    /// text runs -> Label windows, button -> BUTTON, input -> EDIT, select -> COMBOBOX, etc.
    /// Block/inline/table layout is computed here; the controls are positioned absolutely inside BoxPanels.
    /// </summary>
    public sealed partial class RenderingDuckling
    {
        sealed class Box
        {
            public int ML, MR, MT, MB, BL, BR, BT, BB, PL, PR, PT, PB, ContentW;
            public bool AutoML, AutoMR, HasW;
            public int? FixedH;
            public int MinH;
        }

        sealed class Item
        {
            public int Kind;                 // 0 text, 1 control, 2 line break
            public string Text;
            public Font Font;
            public Color Color;
            public Color? Bg;
            public bool Under, Strike, SpaceBefore, NoBreakBefore, Soft, CenterLine;
            public DomElement Link, LabelEl, Element;
            public Uri LinkUri;
            public string Title;
            public Control Ctl;
            public int W, H, X, ML, MT;
            public List<string> Anchors;
        }

        sealed class TextStyle
        {
            public Font Font; public Color Color; public Color? Bg; public bool Under, Strike;
            public DomElement Link, LabelEl, Element; public Uri LinkUri; public string Title; public int LH;
        }

        sealed class InlineState { public bool PendingSpace; public List<string> PendingAnchors; }
        sealed class AnchorRef { public string Id; public Control Cont; public int Y; }
        sealed class BreakNode : DomNode { }

        const int MaxControls = 6000;
        const TextFormatFlags MeasureFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoClipping;

        readonly RenderContext ctx;
        readonly float zoom;
        int controlCount;
        bool estimating;
        Control root;
        readonly Dictionary<Font, Dictionary<string, int>> measureCache = new Dictionary<Font, Dictionary<string, int>>();
        readonly Dictionary<DomElement, TextStyle> textStyles = new Dictionary<DomElement, TextStyle>();
        readonly Dictionary<Control, NativeTextLayer> textLayers = new Dictionary<Control, NativeTextLayer>();
        readonly Dictionary<NativeTextLayer, List<Item>> textLayerItems = new Dictionary<NativeTextLayer, List<Item>>();
        readonly List<AnchorRef> anchorRefs = new List<AnchorRef>();
        readonly Dictionary<DomElement, Control> controlsByElement = new Dictionary<DomElement, Control>();
        readonly List<KeyValuePair<Control, int>> fixedBoxes = new List<KeyValuePair<Control, int>>();
        readonly Dictionary<DomElement, Control> positioned = new Dictionary<DomElement, Control>();
        sealed class LayoutBounds { public Control Host; public Rectangle Rect; }
        readonly Dictionary<DomElement, List<LayoutBounds>> bounds = new Dictionary<DomElement, List<LayoutBounds>>();

        void RememberBounds(DomElement element, Control host, Rectangle rect)
        {
            if (element == null) return;
            if (!bounds.TryGetValue(element, out var list)) bounds[element] = list = new List<LayoutBounds>();
            list.Add(new LayoutBounds { Host = host, Rect = rect });
        }

        public Rectangle GetElementBounds(DomElement element)
        {
            if (element == null) return Rectangle.Empty;
            if (!bounds.TryGetValue(element, out var list))
            {
                if (!controlsByElement.TryGetValue(element, out var control)) return Rectangle.Empty;
                list = new List<LayoutBounds> { new LayoutBounds { Host = control, Rect = control.ClientRectangle } };
            }
            Rectangle result = Rectangle.Empty;
            bool first = true;
            foreach (var entry in list)
            {
                Rectangle rect = entry.Rect;
                for (Control c = entry.Host; c != null && c != root; c = c.Parent) rect.Offset(c.Left, c.Top);
                result = first ? rect : Rectangle.Union(result, rect);
                first = false;
            }
            return result;
        }

        void RememberPosition(DomElement element, Control box)
        {
            string position = S(element, "position");
            if (position == "relative" || position == "absolute" || position == "fixed")
                positioned[element] = box;
        }

        Point RelativeOffset(DomElement element, int width, int height)
        {
            if (S(element, "position") != "relative") return Point.Empty;
            float x, y;
            if (!TryLen(S(element, "left"), element, width, out x))
                x = TryLen(S(element, "right"), element, width, out float right) ? -right : 0;
            if (!TryLen(S(element, "top"), element, height, out y))
                y = TryLen(S(element, "bottom"), element, height, out float bottom) ? -bottom : 0;
            return new Point((int)Math.Round(x), (int)Math.Round(y));
        }
        public void ScrollFixed(int scrollY)
        {
            foreach (var box in fixedBoxes) box.Key.Top = box.Value + scrollY;
        }

        public void FocusElement(DomElement element)
        {
            Control control;
            if (controlsByElement.TryGetValue(element, out control) && control.CanFocus) control.Focus();
        }

        public DomElement FocusedElement()
        {
            foreach (var pair in controlsByElement)
                if (pair.Value.ContainsFocus) return pair.Key;
            return null;
        }

        public void RestoreFocus(DomElement element, int selectionStart, int selectionLength)
        {
            if (element == null) return;
            Control control;
            if (!controlsByElement.TryGetValue(element, out control) || !control.CanFocus) return;
            control.Focus();
            var text = control as TextBoxBase;
            if (text != null && selectionStart >= 0)
                text.Select(Math.Min(selectionStart, text.TextLength), Math.Min(selectionLength, Math.Max(0, text.TextLength - selectionStart)));
        }

        public int[] FocusSelection(DomElement element)
        {
            Control control;
            var text = element != null && controlsByElement.TryGetValue(element, out control) ? control as TextBoxBase : null;
            return text == null ? new[] { -1, 0 } : new[] { text.SelectionStart, text.SelectionLength };
        }

        public string SelectedText()
        {
            foreach (NativeTextLayer layer in textLayers.Values)
                if (!string.IsNullOrEmpty(layer.SelectedText)) return layer.SelectedText;
            return "";
        }

        public readonly Dictionary<string, int> Anchors = new Dictionary<string, int>();
        public Color PageBackground = Color.White;
        public bool Truncated;
        public int ControlCount { get { return controlCount; } }

        public RenderingDuckling(RenderContext context)
        {
            ctx = context;
            zoom = context.Zoom;
        }

        // ------------------------------------------------------------------ entry

        public Panel Build(int width, out int height)
        {
            var rootPanel = new BoxPanel();
            root = rootPanel;
            DomElement body = ctx.Doc.Body;
            Color? bg = BgOf(body) ?? BgOf(ctx.Doc.Html);
            PageBackground = Blend(bg ?? Color.White, Color.White);
            rootPanel.BackColor = PageBackground;
            int h = 0;
            if (body != null)
            {
                Box b = CalcBox(body, width, false);
                int top = b.MT;
                if (b.BT == 0 && b.PT == 0)
                {
                    foreach (DomNode node in body.Children)
                    {
                        var child = node as DomElement;
                        var text = node as DomText;
                        if (text != null && string.IsNullOrWhiteSpace(text.Data)) continue;
                        if (child != null && Display(child) == "none") continue;
                        if (child != null && IsBlock(Display(child)) && !IsReplacedTag(child.TagName))
                            top -= Math.Min(top, PxPos(child, "margin-top", width));
                        break;
                    }
                }
                h = LayoutBlockBox(body, rootPanel, 0, top, width, b) + top + b.MB;
            }
            if (Truncated)
            {
                var note = new HtmlLabel { Text = "[Page truncated: too many elements for native windows]", Font = Fonts.Get("Segoe UI", 12 * zoom, FontStyle.Bold), ForeColor = Color.Firebrick };
                note.SetBounds(8, h, Measure(note.Text, note.Font) + 2, note.Font.Height);
                rootPanel.Controls.Add(note);
                h += note.Height + 8;
            }
            height = Math.Max(h, 0);
            int maxRight = width;
            foreach (Control c in rootPanel.Controls) maxRight = Math.Max(maxRight, c.Right);
            rootPanel.Size = new Size(maxRight, Math.Max(height, (int)(CssValues.ViewportHeight * zoom)));
            foreach (DomElement el in ctx.Doc.Root.Descendants())
            {
                if (S(el, "position") != "fixed" || Display(el) == "none") continue;
                bool hidden = false;
                for (DomElement p = el.Parent; p != null; p = p.Parent)
                    if (Display(p) == "none") { hidden = true; break; }
                if (hidden) continue;
                int viewportH = (int)(CssValues.ViewportHeight * zoom);
                int left = PxPos(el, "left", width), right = PxPos(el, "right", width);
                int top = PxPos(el, "top", viewportH);
                Box box = CalcBox(el, width, true);
                var holder = new BoxPanel();
                rootPanel.Controls.Add(holder);
                int fixedHeight = LayoutBlockBox(el, holder, 0, 0, width, box);
                int w = box.ContentW + box.PL + box.PR + box.BL + box.BR;
                int x = S(el, "left") != null && S(el, "left") != "auto" ? left : Math.Max(0, width - right - w);
                if (S(el, "top") == null || S(el, "top") == "auto")
                    top = Math.Max(0, viewportH - PxPos(el, "bottom", viewportH) - fixedHeight);
                holder.SetBounds(x + box.ML, top, Math.Max(1, w), Math.Max(1, fixedHeight));
                holder.BringToFront();
                fixedBoxes.Add(new KeyValuePair<Control, int>(holder, top));
            }
            LayoutAbsolute(rootPanel, width);
            foreach (AnchorRef a in anchorRefs)
            {
                int y = a.Y;
                for (Control c = a.Cont; c != null && c != root; c = c.Parent) y += c.Top;
                if (!Anchors.ContainsKey(a.Id)) Anchors[a.Id] = y;
            }
            return rootPanel;
        }

        // ------------------------------------------------------------------ style access

        static string S(DomElement e, string prop)
        {
            if (e == null || e.Style == null) return null;
            string v;
            return e.Style.TryGetValue(prop, out v) ? v : null;
        }

        float FontPx(DomElement e)
        {
            string v = S(e, "font-size");
            float f;
            if (v != null && float.TryParse(v.Replace("px", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) return f;
            return 16f;
        }

        bool TryLen(string v, DomElement e, float pctBase, out float px)
        {
            px = 0;
            if (string.IsNullOrEmpty(v)) return false;
            if (!CssValues.TryLength(v, FontPx(e), pctBase < 0 ? -1 : pctBase / zoom, out px)) return false;
            px *= zoom;
            return true;
        }

        int PxPos(DomElement e, string prop, float pctBase)
        {
            float px;
            if (!TryLen(S(e, prop), e, pctBase, out px)) return 0;
            return Math.Max(0, (int)Math.Round(px));
        }

        Color ColorOf(DomElement e)
        {
            Color? c = CssValues.ParseColor(S(e, "color"));
            if (!c.HasValue) return Color.Black;
            return c.Value.A == 255 ? c.Value : Blend(c.Value, BackgroundUnder(e));
        }

        static Color Blend(Color foreground, Color background)
        {
            int a = foreground.A;
            return Color.FromArgb((foreground.R * a + background.R * (255 - a) + 127) / 255,
                (foreground.G * a + background.G * (255 - a) + 127) / 255,
                (foreground.B * a + background.B * (255 - a) + 127) / 255);
        }

        Color BackgroundUnder(DomElement e)
        {
            if (e == null) return PageBackground;
            var layers = new Stack<Color>();
            for (DomElement p = e; p != null; p = p.Parent)
            {
                Color? c = CssValues.ParseColor(S(p, "background-color"));
                if (!c.HasValue || c.Value.A == 0) continue;
                layers.Push(c.Value);
                if (c.Value.A == 255) break;
            }
            Color result = Color.White;
            while (layers.Count > 0) result = Blend(layers.Pop(), result);
            return result;
        }

        Color? BgOf(DomElement e)
        {
            string v = S(e, "background-color");
            if (v == null || v == "transparent") return null;
            if (v == "currentcolor") return ColorOf(e);
            Color? c = CssValues.ParseColor(v);
            if (!c.HasValue || c.Value.A == 0) return null;
            return c;
        }

        Font GetFont(DomElement e)
        {
            FontStyle st = FontStyle.Regular;
            if (S(e, "font-weight") == "bold") st |= FontStyle.Bold;
            string fs = S(e, "font-style");
            if (fs == "italic" || fs == "oblique") st |= FontStyle.Italic;
            return Fonts.Get(S(e, "font-family") ?? "serif", FontPx(e) * zoom, st);
        }

        int Measure(string text, Font f)
        {
            Dictionary<string, int> d;
            if (!measureCache.TryGetValue(f, out d)) { d = new Dictionary<string, int>(); measureCache[f] = d; }
            int w;
            if (d.TryGetValue(text, out w)) return w;
            w = TextRenderer.MeasureText(text, f, new Size(int.MaxValue, int.MaxValue), MeasureFlags).Width;
            d[text] = w;
            return w;
        }

        int SpaceW(Font f) { return Math.Max(1, Measure("a a", f) - Measure("aa", f)); }

        bool TryResolve(string s, out Uri u)
        {
            u = null;
            if (string.IsNullOrWhiteSpace(s)) return false;
            return Uri.TryCreate(ctx.BaseUri, s.Trim(), out u);
        }

        static string Unurl(string v)
        {
            string s = v.Trim();
            if (!s.StartsWith("url(", StringComparison.OrdinalIgnoreCase)) return null;
            s = s.Substring(4).TrimEnd(')').Trim().Trim('"', '\'');
            return s;
        }

        static int AttrInt(DomElement e, string name, int def)
        {
            int v;
            return int.TryParse((e.GetAttribute(name) ?? "").Trim(), out v) ? v : def;
        }

        // ------------------------------------------------------------------ box model

        int BorderW(DomElement e, string side)
        {
            string st = S(e, "border-" + side + "-style");
            if (st == null || st == "none" || st == "hidden") return 0;
            string w = S(e, "border-" + side + "-width");
            if (w == null || w == "medium") return Math.Max(1, (int)Math.Round(3 * zoom));
            if (w == "thin") return Math.Max(1, (int)Math.Round(1 * zoom));
            if (w == "thick") return Math.Max(1, (int)Math.Round(5 * zoom));
            float px;
            if (!TryLen(w, e, -1, out px)) return Math.Max(1, (int)Math.Round(3 * zoom));
            return px <= 0 ? 0 : Math.Max(1, (int)Math.Round(px));
        }

        Color BorderColor(DomElement e, string side)
        {
            string c = S(e, "border-" + side + "-color");
            if (c == null || c == "currentcolor") return ColorOf(e);
            Color? col = CssValues.ParseColor(c);
            return col.HasValue ? col.Value : ColorOf(e);
        }

        Box CalcBox(DomElement e, int availW, bool shrink)
        {
            var b = new Box();
            float pb = availW;
            b.AutoML = S(e, "margin-left") == "auto";
            b.AutoMR = S(e, "margin-right") == "auto";
            b.ML = b.AutoML ? 0 : PxPos(e, "margin-left", pb);
            b.MR = b.AutoMR ? 0 : PxPos(e, "margin-right", pb);
            b.MT = PxPos(e, "margin-top", pb);
            b.MB = PxPos(e, "margin-bottom", pb);
            b.BL = BorderW(e, "left"); b.BR = BorderW(e, "right"); b.BT = BorderW(e, "top"); b.BB = BorderW(e, "bottom");
            b.PL = PxPos(e, "padding-left", pb); b.PR = PxPos(e, "padding-right", pb);
            b.PT = PxPos(e, "padding-top", pb); b.PB = PxPos(e, "padding-bottom", pb);

            int extras = b.PL + b.PR + b.BL + b.BR;
            int vextras = b.PT + b.PB + b.BT + b.BB;
            bool borderBox = S(e, "box-sizing") == "border-box";
            float w;
            if (TryLen(S(e, "width"), e, pb, out w))
            {
                b.HasW = true;
                int cw = (int)Math.Round(w);
                if (borderBox) cw -= extras;
                b.ContentW = Math.Max(0, cw);
            }
            else if (shrink)
            {
                int mc = MaxContentOf(e);
                b.ContentW = Math.Max(0, Math.Min(mc, availW - b.ML - b.MR - extras));
            }
            else b.ContentW = Math.Max(0, availW - b.ML - b.MR - extras);

            float mx, mn;
            if (TryLen(S(e, "max-width"), e, pb, out mx))
            {
                int m = (int)Math.Round(mx) - (borderBox ? extras : 0);
                if (b.ContentW > m) b.ContentW = Math.Max(0, m);
            }
            if (TryLen(S(e, "min-width"), e, pb, out mn))
            {
                int m = (int)Math.Round(mn) - (borderBox ? extras : 0);
                if (b.ContentW < m) b.ContentW = m;
            }

            int leftover = availW - (b.ContentW + extras) - b.ML - b.MR;
            if (leftover > 0)
            {
                if (b.AutoML && b.AutoMR) { b.ML = leftover / 2; b.MR = leftover - leftover / 2; }
                else if (b.AutoML) b.ML = leftover;
                else if (b.AutoMR) b.MR = leftover;
            }

            float hh;
            if (TryLen(S(e, "height"), e, -1, out hh)) b.FixedH = Math.Max(0, (int)Math.Round(hh) + (borderBox ? 0 : vextras));
            float mh;
            if (TryLen(S(e, "min-height"), e, -1, out mh)) b.MinH = Math.Max(0, (int)Math.Round(mh) + (borderBox ? 0 : vextras));
            return b;
        }

        static bool HasBorder(Box b) { return b.BL + b.BR + b.BT + b.BB > 0; }

        int ApplyHeight(int h, Box b, DomElement e)
        {
            if (b.FixedH.HasValue)
            {
                string ov = S(e, "overflow");
                h = (ov == "hidden" || ov == "auto" || ov == "scroll") ? b.FixedH.Value : Math.Max(h, b.FixedH.Value);
            }
            return Math.Max(h, b.MinH);
        }

        BoxPanel NewBox(DomElement e, Box b, Color? fallbackBg)
        {
            var p = new BoxPanel();
            string[] sides = { "top", "right", "bottom", "left" };
            int[] bw = { b.BT, b.BR, b.BB, b.BL };
            for (int i = 0; i < 4; i++)
            {
                p.Borders[i] = bw[i];
                if (bw[i] > 0)
                {
                    p.BorderStyles[i] = S(e, "border-" + sides[i] + "-style") ?? "solid";
                    p.BorderColors[i] = BorderColor(e, sides[i]);
                }
            }
            Color? bg = BgOf(e) ?? fallbackBg;
            if (bg.HasValue) p.BackColor = bg.Value;
            float rad;
            if (TryLen(S(e, "border-radius"), e, -1, out rad)) p.Radius = (int)Math.Round(rad);
            string bi = S(e, "background-image");
            if (bi != null)
            {
                p.Gradient = LinearGradient.Parse(bi);
                string u = Unurl(bi);
                Uri uri;
                if (u != null && TryResolve(u, out uri))
                {
                    Image img = ctx.GetImage(uri);
                    if (img != null)
                    {
                        p.BackgroundImage = img;
                        string size = S(e, "background-size");
                        p.BackgroundImageLayout = (size == "cover" || size == "contain") ? ImageLayout.Zoom
                            : S(e, "background-repeat") == "no-repeat" ? ImageLayout.None : ImageLayout.Tile;
                    }
                }
            }
            p.Tag = e;
            controlCount++;
            return p;
        }

        bool NeedsPanel(DomElement e, Box b)
        {
            if (S(e, "position") == "relative" || S(e, "position") == "absolute" || S(e, "position") == "fixed") return true;
            if (HasBorder(b) || BgOf(e).HasValue) return true;
            string bi = S(e, "background-image");
            if (bi != null && (bi.StartsWith("url(", StringComparison.OrdinalIgnoreCase) || LinearGradient.Parse(bi) != null)) return true;
            float r;
            if (TryLen(S(e, "border-radius"), e, -1, out r) && r > 0) return true;
            string ov = S(e, "overflow");
            return b.FixedH.HasValue && (ov == "hidden" || ov == "auto" || ov == "scroll");
        }

        // ------------------------------------------------------------------ display classification

        static bool IsReplacedTag(string tag)
        {
            switch (tag)
            {
                case "img":
                case "input":
                case "button":
                case "select":
                case "textarea":
                case "progress":
                case "meter":
                case "iframe":
                case "object":
                case "embed":
                case "video":
                case "audio":
                case "canvas":
                case "svg":
                    return true;
            }
            return false;
        }

        string Display(DomElement e)
        {
            string d = S(e, "display") ?? "inline";
            if (d == "none") return d;
            DomElement p = e.Parent;
            if (p != null && p.TagName != "#document")
            {
                string pd = S(p, "display");
                if (pd == "flex" || pd == "inline-flex")
                {
                    string dir = S(p, "flex-direction");
                    if ((dir == null || dir.StartsWith("row")) && (d == "block" || d == "inline" || d == "list-item"))
                        return "inline-block";
                }
            }
            string fl = S(e, "float");
            if ((fl == "left" || fl == "right") && (d == "block" || d == "list-item" || d == "inline")) return "inline-block";
            switch (d)
            {
                case "flex":
                case "grid":
                case "table-row":
                case "table-row-group":
                case "table-header-group":
                case "table-footer-group":
                case "table-caption":
                case "table-column":
                case "table-column-group":
                    return "block";
                case "inline-flex":
                case "inline-grid":
                case "inline-table":
                case "table-cell":
                    return "inline-block";
                case "contents":
                    return "inline";
            }
            return d;
        }

        static bool IsBlock(string d) { return d == "block" || d == "list-item" || d == "table"; }

    }
}
