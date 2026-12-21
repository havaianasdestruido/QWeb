using NativeBrowser.Controls;
using NativeBrowser.Core;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace NativeBrowser.Rendering
{
    /// <summary>
    /// Converts a styled DOM into a tree of real Win32 controls:
    /// text runs -> Label windows, button -> BUTTON, input -> EDIT, select -> COMBOBOX, etc.
    /// Block/inline/table layout is computed here; the controls are positioned absolutely inside BoxPanels.
    /// </summary>
    public sealed partial class NativeRenderer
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

        public readonly Dictionary<string, int> Anchors = new Dictionary<string, int>();
        public Color PageBackground = Color.White;
        public bool Truncated;

        public NativeRenderer(RenderContext context)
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
            if (!CssValues.TryLength(v, FontPx(e), pctBase < 0 ? -1 : pctBase / zoom, ref px)) return false;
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

        // ------------------------------------------------------------------ block layout

        void RecordAnchor(DomElement e, Control cont, int y)
        {
            string id = e.GetAttribute("id");
            if (!string.IsNullOrEmpty(id)) anchorRefs.Add(new AnchorRef { Id = id, Cont = cont, Y = y });
            if (e.TagName == "a")
            {
                string nm = e.GetAttribute("name");
                if (!string.IsNullOrEmpty(nm)) anchorRefs.Add(new AnchorRef { Id = nm, Cont = cont, Y = y });
            }
        }

        /// <summary>Lays out the children of e into cont; returns the height used.</summary>
        int LayoutChildren(DomElement e, Control cont, int left, int top, int width)
        {
            string display = S(e, "display");
            if (display == "flex" || display == "inline-flex")
                return LayoutFlex(e, cont, left, top, width);
            if (display == "grid" || display == "inline-grid")
                return LayoutGrid(e, cont, left, top, width);
            int y = top, prevMB = 0;
            var run = new List<DomNode>();
            foreach (DomNode node in ComposedChildren(e))
            {
                var c = node as DomElement;
                if (c != null)
                {
                    if (e.TagName == "fieldset" && c.TagName == "legend") continue;
                    if (S(c, "position") == "fixed" || S(c, "position") == "absolute") continue;
                    string d = Display(c);
                    if (d == "none") continue;
                    if (IsBlock(d) && !IsReplacedTag(c.TagName))
                    {
                        FlushRun(e, run, cont, left, width, ref y, ref prevMB);
                        BlockChild(c, cont, left, width, ref y, ref prevMB);
                        continue;
                    }
                    run.Add(c);
                    if (IsBlock(d)) run.Add(new BreakNode());      // display:block replaced element ends its line
                    continue;
                }
                run.Add(node);
            }
            FlushRun(e, run, cont, left, width, ref y, ref prevMB);
            y += prevMB;
            return y - top;
        }

        static List<DomNode> ComposedChildren(DomElement host)
        {
            DomElement shadow = host.Children.OfType<DomElement>().FirstOrDefault(n => n.TagName == "#shadow-root");
            if (shadow == null) return host.Children.ToList();
            var light = host.Children.Where(n => !(n is DomElement e && e.TagName == "#shadow-root")).ToList();
            var result = new List<DomNode>();
            Action<DomElement> expand = null;
            expand = node =>
            {
                if (node.TagName == "slot")
                {
                    string name = node.GetAttribute("name") ?? "";
                    var assigned = light.Where(n => string.Equals((n as DomElement)?.GetAttribute("slot") ?? "", name, StringComparison.Ordinal)).ToList();
                    if (assigned.Count > 0) result.AddRange(assigned);
                    else result.AddRange(node.Children);
                    return;
                }
                result.Add(node);
            };
            foreach (DomNode child in shadow.Children)
                if (child is DomElement element) expand(element); else result.Add(child);
            return result;
        }

        sealed class FlexItem
        {
            public DomElement Element;
            public Box Box;
            public int Basis, Width;
            public float Grow, Shrink;
        }

        static float FlexNumber(string value, float fallback)
        {
            return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? Math.Max(0, n) : fallback;
        }

        int LayoutFlex(DomElement e, Control cont, int left, int top, int width)
        {
            string direction = S(e, "flex-direction") ?? "row";
            int gap = PxPos(e, direction.StartsWith("column") ? "row-gap" : "column-gap", width);
            if (gap == 0) gap = PxPos(e, "gap", width);
            var items = new List<FlexItem>();
            foreach (DomNode node in e.Children)
            {
                var child = node as DomElement;
                if (node is DomText text && !string.IsNullOrWhiteSpace(text.Data))
                {
                    child = new DomElement("span");
                    foreach (string prop in new[] { "color", "font-family", "font-size", "font-weight", "font-style", "line-height", "white-space" })
                        if (S(e, prop) != null) child.Style[prop] = S(e, prop);
                    child.Style["display"] = "block";
                    child.AppendChild(new DomText(text.Data));
                }
                if (child == null || Display(child) == "none" || S(child, "position") == "absolute" || S(child, "position") == "fixed") continue;
                Box b = CalcBox(child, width, true);
                string[] flex = (S(child, "flex") ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                float grow = FlexNumber(S(child, "flex-grow"), flex.Length > 0 ? FlexNumber(flex[0], flex[0] == "auto" ? 1 : 0) : 0);
                float shrink = FlexNumber(S(child, "flex-shrink"), flex.Length > 1 ? FlexNumber(flex[1], 1) : 1);
                int basis = b.ContentW + b.PL + b.PR + b.BL + b.BR + b.ML + b.MR;
                string basisValue = S(child, "flex-basis") ?? (flex.Length > 2 ? flex[2] : null);
                if (basisValue == null && flex.Length > 0 &&
                    float.TryParse(flex[0], NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                    basisValue = "0";
                if (basisValue == null && !b.HasW && IsReplacedTag(child.TagName))
                    basis = ReplacedSize(child, width).Width + b.ML + b.MR;
                if (TryLen(basisValue, child, width, out float basisPx))
                    basis = (int)Math.Round(basisPx) + b.PL + b.PR + b.BL + b.BR + b.ML + b.MR;
                items.Add(new FlexItem { Element = child, Box = b, Basis = Math.Max(0, basis), Grow = grow, Shrink = shrink });
            }
            if (items.Count == 0) return 0;
            items = items.OrderBy(i => int.TryParse(S(i.Element, "order"), out int order) ? order : 0).ToList();
            if (direction == "row-reverse" || direction == "column-reverse") items.Reverse();
            if (direction.StartsWith("column"))
            {
                int cy = top;
                foreach (FlexItem item in items)
                {
                    Box b = CalcBox(item.Element, width, false);
                    cy += b.MT;
                    if (IsReplacedTag(item.Element.TagName))
                    {
                        Control replaced = CreateReplaced(item.Element, width);
                        if (replaced != null)
                        {
                            replaced.Location = new Point(left + b.ML, cy);
                            cont.Controls.Add(replaced);
                            cy += replaced.Height;
                        }
                    }
                    else cy += LayoutBlockBox(item.Element, cont, left, cy, width, b);
                    cy += b.MB + gap;
                }
                return Math.Max(0, cy - top - gap);
            }
            if (S(e, "flex-wrap") == "wrap")
            {
                int y = top;
                var line = new List<FlexItem>();
                int used = 0;
                int rowGap = PxPos(e, "row-gap", width);
                if (rowGap == 0) rowGap = gap;
                foreach (FlexItem item in items)
                {
                    if (line.Count > 0 && used + gap + item.Basis > width)
                    {
                        y += LayoutFlexLine(e, line, cont, left, y, width, gap) + rowGap;
                        line.Clear(); used = 0;
                    }
                    if (line.Count > 0) used += gap;
                    line.Add(item); used += item.Basis;
                }
                if (line.Count > 0) y += LayoutFlexLine(e, line, cont, left, y, width, gap);
                return y - top;
            }
            return LayoutFlexLine(e, items, cont, left, top, width, gap);
        }

        int LayoutFlexLine(DomElement e, List<FlexItem> items, Control cont, int left, int top, int width, int gap)
        {
            int available = Math.Max(0, width - gap * (items.Count - 1));
            int total = items.Sum(i => i.Basis);
            float factors = items.Sum(i => total <= available ? i.Grow : i.Shrink * i.Basis);
            int remaining = available - total;
            int distributed = 0;
            foreach (FlexItem item in items)
            {
                float factor = total <= available ? item.Grow : item.Shrink * item.Basis;
                int change = factors > 0 ? (int)Math.Round(remaining * factor / factors) : 0;
                item.Width = Math.Max(0, item.Basis + change);
                distributed += item.Width;
            }
            int free = Math.Max(0, available - distributed);
            string justify = S(e, "justify-content") ?? "start";
            int x = left + (justify == "center" ? free / 2 : justify == "end" || justify == "flex-end" ? free : 0);
            int extraGap = justify == "space-between" && items.Count > 1 ? free / (items.Count - 1) : 0;
            if (justify == "space-around") { extraGap = free / items.Count; x += extraGap / 2; }
            if (justify == "space-evenly") { extraGap = free / (items.Count + 1); x += extraGap; }
            int maxH = 0;
            var boxes = new List<Control>();
            foreach (FlexItem item in items)
            {
                Box b = item.Box;
                b.ContentW = Math.Max(0, item.Width - b.ML - b.MR - b.PL - b.PR - b.BL - b.BR);
                var holder = new BoxPanel();
                cont.Controls.Add(holder);
                int h;
                if (IsReplacedTag(item.Element.TagName))
                {
                    Control replaced = CreateReplaced(item.Element, item.Width);
                    h = replaced?.Height ?? 0;
                    if (replaced != null)
                    {
                        replaced.Width = Math.Max(1, b.ContentW + b.PL + b.PR + b.BL + b.BR);
                        holder.Controls.Add(replaced);
                    }
                }
                else h = LayoutBlockBox(item.Element, holder, -b.ML, 0, item.Width, b);
                holder.SetBounds(x + b.ML, top + b.MT, Math.Max(1, item.Width - b.ML - b.MR), h);
                boxes.Add(holder);
                maxH = Math.Max(maxH, h + b.MT + b.MB);
                x += item.Width + gap + extraGap;
            }
            string align = S(e, "align-items") ?? "stretch";
            if (TryLen(S(e, "height"), e, -1, out float explicitHeight))
            {
                int target = (int)Math.Round(explicitHeight);
                if (S(e, "box-sizing") == "border-box")
                    target -= PxPos(e, "padding-top", width) + PxPos(e, "padding-bottom", width) + BorderW(e, "top") + BorderW(e, "bottom");
                maxH = Math.Max(maxH, target);
            }
            for (int i = 0; i < boxes.Count; i++)
            {
                Control box = boxes[i];
                int spare = maxH - box.Height - items[i].Box.MT - items[i].Box.MB;
                if (align == "center") box.Top += spare / 2;
                else if (align == "end" || align == "flex-end") box.Top += spare;
                else if (align == "stretch" && spare > 0 && S(items[i].Element, "height") == null)
                {
                    box.Height += spare;
                    foreach (Control child in box.Controls) child.Height += spare;
                }
            }
            return maxH;
        }

        int LayoutGrid(DomElement e, Control cont, int left, int top, int width)
        {
            int columnGap = PxPos(e, "column-gap", width), rowGap = PxPos(e, "row-gap", width);
            if (columnGap == 0) columnGap = PxPos(e, "gap", width);
            if (rowGap == 0) rowGap = PxPos(e, "gap", width);
            var tracks = new List<string>();
            foreach (string token in CssParser.SplitWhitespace(S(e, "grid-template-columns") ?? "1fr"))
            {
                if (token.StartsWith("repeat(", StringComparison.OrdinalIgnoreCase) && token.EndsWith(")"))
                {
                    string[] parts = token.Substring(7, token.Length - 8).Split(new[] { ',' }, 2);
                    if (parts.Length == 2 && int.TryParse(parts[0].Trim(), out int count))
                        for (int i = 0; i < Math.Min(64, Math.Max(1, count)); i++) tracks.Add(parts[1].Trim());
                    else tracks.Add("1fr");
                }
                else tracks.Add(token);
            }
            if (tracks.Count == 0) tracks.Add("1fr");
            int available = Math.Max(0, width - columnGap * (tracks.Count - 1));
            var widths = new int[tracks.Count];
            var fractions = new float[tracks.Count];
            int used = 0;
            float totalFr = 0;
            for (int i = 0; i < tracks.Count; i++)
            {
                string t = tracks[i];
                if (t.StartsWith("minmax(") && t.EndsWith(")"))
                {
                    string[] parts = t.Substring(7, t.Length - 8).Split(',');
                    t = parts.Length == 2 ? parts[1].Trim() : "1fr";
                }
                if (t.EndsWith("fr") && float.TryParse(t.Substring(0, t.Length - 2), NumberStyles.Float, CultureInfo.InvariantCulture, out float fr))
                {
                    fractions[i] = Math.Max(0, fr); totalFr += fractions[i];
                }
                else if (TryLen(t, e, width, out float px)) widths[i] = Math.Max(0, (int)Math.Round(px));
                else { fractions[i] = 1; totalFr++; }
                used += widths[i];
            }
            int remaining = Math.Max(0, available - used), assigned = 0;
            for (int i = 0; i < tracks.Count; i++)
            {
                if (fractions[i] <= 0 || totalFr <= 0) continue;
                int next = (int)Math.Round(remaining * fractions[i] / totalFr);
                widths[i] = next; assigned += next;
            }
            if (totalFr > 0 && assigned != remaining)
                for (int i = widths.Length - 1; i >= 0; i--) if (fractions[i] > 0) { widths[i] += remaining - assigned; break; }
            var occupied = new HashSet<long>();
            var placed = new List<GridItem>();
            int cursor = 0;
            foreach (DomNode node in e.Children)
            {
                var child = node as DomElement;
                if (node is DomText text && !string.IsNullOrWhiteSpace(text.Data))
                {
                    child = new DomElement("span");
                    foreach (string prop in new[] { "color", "font-family", "font-size", "font-weight", "font-style", "line-height" })
                        if (S(e, prop) != null) child.Style[prop] = S(e, prop);
                    child.Style["display"] = "block";
                    child.AppendChild(new DomText(text.Data));
                }
                if (child == null || Display(child) == "none" || S(child, "position") == "absolute" || S(child, "position") == "fixed") continue;
                GridPlacement(S(child, "grid-column"), S(child, "grid-column-start"), widths.Length, out int col, out int cs);
                GridPlacement(S(child, "grid-row"), S(child, "grid-row-start"), 4096, out int row, out int rs);
                int cell = row >= 0 ? row * widths.Length + Math.Max(0, col) : col >= 0 ? (cursor / widths.Length) * widths.Length + col : cursor;
                bool Fits(int index)
                {
                    int testColumn = index % widths.Length, testRow = index / widths.Length;
                    if (testColumn + cs > widths.Length) return false;
                    for (int dr = 0; dr < rs; dr++)
                        for (int dc = 0; dc < cs; dc++)
                            if (occupied.Contains((long)(testRow + dr) * widths.Length + testColumn + dc)) return false;
                    return true;
                }
                int attempts = 0;
                while (!Fits(cell) && attempts++ < 65536)
                    cell += col >= 0 ? widths.Length : 1;
                if (attempts >= 65536) continue;
                int column = cell % widths.Length, r = cell / widths.Length;
                for (int dr = 0; dr < rs; dr++)
                    for (int dc = 0; dc < cs; dc++) occupied.Add((long)(r + dr) * widths.Length + column + dc);
                cursor = cell + cs;
                int x = left;
                for (int i = 0; i < column; i++) x += widths[i] + columnGap;
                int cellWidth = columnGap * (cs - 1);
                for (int i = column; i < column + cs; i++) cellWidth += widths[i];
                Box b = CalcBox(child, cellWidth, false);
                var holder = new BoxPanel();
                cont.Controls.Add(holder);
                int h;
                if (IsReplacedTag(child.TagName))
                {
                    Control control = CreateReplaced(child, cellWidth);
                    h = control?.Height ?? 0;
                    if (control != null) { control.Location = new Point(b.ML, 0); holder.Controls.Add(control); }
                }
                else h = LayoutBlockBox(child, holder, 0, 0, cellWidth, b);
                holder.SetBounds(x, 0, cellWidth, h + b.MT + b.MB);
                placed.Add(new GridItem { Holder = holder, Row = r, Span = rs, Height = h + b.MT + b.MB });
            }
            if (placed.Count == 0) return 0;
            int rows = placed.Max(p => p.Row + p.Span);
            var heights = new int[rows];
            var rowTracks = CssParser.SplitWhitespace(S(e, "grid-template-rows") ?? "");
            for (int i = 0; i < rows && i < rowTracks.Count; i++)
                if (TryLen(rowTracks[i], e, -1, out float px)) heights[i] = Math.Max(0, (int)Math.Round(px));
            foreach (GridItem item in placed.OrderBy(p => p.Span))
            {
                int have = rowGap * (item.Span - 1);
                for (int i = item.Row; i < item.Row + item.Span; i++) have += heights[i];
                if (item.Height > have) heights[item.Row + item.Span - 1] += item.Height - have;
            }
            foreach (GridItem item in placed)
            {
                int y = top;
                for (int i = 0; i < item.Row; i++) y += heights[i] + rowGap;
                int h = rowGap * (item.Span - 1);
                for (int i = item.Row; i < item.Row + item.Span; i++) h += heights[i];
                item.Holder.SetBounds(item.Holder.Left, y, item.Holder.Width, h);
            }
            return heights.Sum() + rowGap * (rows - 1);
        }

        sealed class GridItem
        {
            public Control Holder;
            public int Row, Span, Height;
        }

        static void GridPlacement(string value, string start, int limit, out int index, out int span)
        {
            index = -1; span = 1;
            string[] parts = (value ?? "").Split('/');
            string first = string.IsNullOrWhiteSpace(start) ? parts[0].Trim() : start.Trim();
            if (int.TryParse(first, out int n) && n > 0) index = Math.Min(limit - 1, n - 1);
            foreach (string raw in parts)
            {
                string part = raw.Trim();
                if (part.StartsWith("span ") && int.TryParse(part.Substring(5), out int count))
                    span = Math.Max(1, Math.Min(limit, count));
            }
            if (index >= 0) span = Math.Min(span, limit - index);
        }

        void BlockChild(DomElement c, Control cont, int left, int width, ref int y, ref int prevMB)
        {
            if (controlCount > MaxControls) { Truncated = true; return; }
            string vis = S(c, "visibility");
            if (vis == "hidden" || vis == "collapse") return;
            Box b = CalcBox(c, width, false);
            y += Math.Max(prevMB, b.MT);
            int h = LayoutBlockBox(c, cont, left, y, width, b);
            y += h;
            prevMB = b.MB;
        }

        void LayoutAbsolute(Control rootPanel, int viewportWidth)
        {
            foreach (DomElement el in ctx.Doc.Root.Descendants())
            {
                if (S(el, "position") != "absolute" || Display(el) == "none") continue;
                bool hidden = false;
                Control host = rootPanel;
                int width = viewportWidth, height = (int)(CssValues.ViewportHeight * zoom);
                for (DomElement p = el.Parent; p != null; p = p.Parent)
                {
                    if (Display(p) == "none") { hidden = true; break; }
                    if (positioned.TryGetValue(p, out Control box))
                    {
                        host = box; width = box.ClientSize.Width; height = box.ClientSize.Height;
                        break;
                    }
                }
                if (hidden) continue;
                bool hasLeft = TryLen(S(el, "left"), el, width, out float lx);
                bool hasRight = TryLen(S(el, "right"), el, width, out float rx);
                bool hasTop = TryLen(S(el, "top"), el, height, out float ty);
                bool hasBottom = TryLen(S(el, "bottom"), el, height, out float by);
                Box b = CalcBox(el, width, true);
                if (!b.HasW && hasLeft && hasRight)
                    b.ContentW = Math.Max(0, width - (int)(lx + rx) - b.ML - b.MR - b.PL - b.PR - b.BL - b.BR);
                int outerWidth = b.ContentW + b.PL + b.PR + b.BL + b.BR;
                int x = hasLeft ? (int)Math.Round(lx) : hasRight ? width - (int)Math.Round(rx) - outerWidth : 0;
                // Bottom alignment needs the measured height.
                var holder = new BoxPanel();
                host.Controls.Add(holder);
                int h = LayoutBlockBox(el, holder, -b.ML, 0, width, b);
                holder.SetBounds(x + b.ML, hasTop ? (int)Math.Round(ty) : hasBottom ? height - (int)Math.Round(by) - h : 0,
                    Math.Max(1, outerWidth + b.ML + b.MR), Math.Max(1, h));
                holder.BringToFront();
            }
        }

        void FlushRun(DomElement block, List<DomNode> run, Control cont, int left, int width, ref int y, ref int prevMB)
        {
            if (run.Count == 0) return;
            if (controlCount > MaxControls) { Truncated = true; run.Clear(); return; }
            int y2 = y + prevMB;
            int h = LayoutInline(block, run, cont, left, y2, width);
            run.Clear();
            if (h > 0) { y = y2 + h; prevMB = 0; }
        }

        /// <summary>Lays out one block-level element; returns its border-box height.</summary>
        int LayoutBlockBox(DomElement e, Control cont, int left, int top, int availW, Box b)
        {
            int height = LayoutBlockBoxCore(e, cont, left, top, availW, b);
            Point offset = RelativeOffset(e, availW, height);
            RememberBounds(e, cont, new Rectangle(left + b.ML + offset.X, top + offset.Y,
                b.ContentW + b.PL + b.PR + b.BL + b.BR, height));
            return height;
        }

        int LayoutBlockBoxCore(DomElement e, Control cont, int left, int top, int availW, Box b)
        {
            RecordAnchor(e, cont, top);
            switch (e.TagName)
            {
                case "table": return LayoutTable(e, cont, left, top, availW, b);
                case "hr": return LayoutHr(e, cont, left, top, b);
                case "fieldset": return LayoutFieldset(e, cont, left, top, availW, b);
            }
            int boxW = b.ContentW + b.PL + b.PR + b.BL + b.BR;
            int boxX = left + b.ML;
            bool isItem = Display(e) == "list-item";
            if (NeedsPanel(e, b))
            {
                BoxPanel panel = NewBox(e, b, null);
                cont.Controls.Add(panel);
                RememberPosition(e, panel);
                int ch = LayoutChildren(e, panel, b.BL + b.PL, b.BT + b.PT, b.ContentW);
                int h = ApplyHeight(b.BT + b.PT + ch + b.PB + b.BB, b, e);
                Point offset = RelativeOffset(e, availW, h);
                panel.SetBounds(boxX + offset.X, top + offset.Y, boxW, h);
                if (isItem) AddMarker(e, panel, b.BL + b.PL, b.BT + b.PT);
                return h;
            }
            else
            {
                int ch = LayoutChildren(e, cont, boxX + b.PL, top + b.PT, b.ContentW);
                int h = ApplyHeight(b.PT + ch + b.PB, b, e);
                if (isItem) AddMarker(e, cont, boxX + b.PL, top + b.PT);
                return h;
            }
        }

        int LayoutHr(DomElement e, Control cont, int left, int top, Box b)
        {
            var p = new BoxPanel();
            p.Borders = new[] { 1, 0, 1, 0 };
            p.BorderStyles = new[] { "solid", "none", "solid", "none" };
            p.BorderColors = new[] { Color.FromArgb(160, 160, 160), Color.Empty, Color.White, Color.Empty };
            p.Tag = e;
            controlCount++;
            cont.Controls.Add(p);
            p.SetBounds(left + b.ML, top, Math.Max(1, b.ContentW + b.PL + b.PR + b.BL + b.BR), 2);
            return 2;
        }

        int LayoutFieldset(DomElement e, Control cont, int left, int top, int availW, Box b)
        {
            DomElement legend = null;
            foreach (DomNode n in e.Children)
            {
                var c = n as DomElement;
                if (c != null && c.TagName == "legend") { legend = c; break; }
            }
            int boxW = b.ContentW + b.PL + b.PR + b.BL + b.BR;
            var outer = new BoxPanel { Tag = e };
            RememberPosition(e, outer);
            var border = NewBox(e, b, null);
            cont.Controls.Add(outer);
            outer.Controls.Add(border);
            BoxPanel label = null;
            int legendHeight = 0;
            if (legend != null)
            {
                Box lb = CalcBox(legend, b.ContentW, true);
                lb.ContentW = Math.Min(b.ContentW, Math.Max(lb.ContentW, MaxContentOf(legend) + Z(4)));
                int lw = lb.ContentW + lb.PL + lb.PR + lb.BL + lb.BR;
                label = new BoxPanel();
                for (DomElement p = e; p != null; p = p.Parent)
                {
                    Color? bg = BgOf(p);
                    if (bg.HasValue) { label.BackColor = bg.Value; break; }
                }
                if (label.BackColor == Color.Transparent) label.BackColor = PageBackground;
                outer.Controls.Add(label);
                int lh = LayoutChildren(legend, label, lb.PL, lb.PT, lb.ContentW);
                legendHeight = Math.Max(GetFont(legend).Height, lh + lb.PT + lb.PB);
                label.SetBounds(b.BL + b.PL, 0, Math.Max(1, lw), legendHeight);
                label.BringToFront();
            }
            int borderTop = Math.Max(0, (legendHeight - b.BT) / 2);
            int innerTop = Math.Max(b.BT, legendHeight - borderTop) + b.PT;
            int ch = LayoutChildren(e, border, b.BL + b.PL, innerTop, b.ContentW);
            int borderHeight = ApplyHeight(innerTop + ch + b.PB + b.BB, b, e);
            border.SetBounds(0, borderTop, Math.Max(1, boxW), borderHeight);
            label?.BringToFront();
            int h = borderTop + borderHeight;
            Point offset = RelativeOffset(e, availW, h);
            outer.SetBounds(left + b.ML + offset.X, top + offset.Y, Math.Max(1, boxW), h);
            return h;
        }

        // ------------------------------------------------------------------ list markers

        static string Roman(int n)
        {
            if (n <= 0 || n > 3999) return n.ToString();
            string[] r = { "m", "cm", "d", "cd", "c", "xc", "l", "xl", "x", "ix", "v", "iv", "i" };
            int[] v = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 };
            var sb = new StringBuilder();
            for (int i = 0; i < v.Length; i++) while (n >= v[i]) { sb.Append(r[i]); n -= v[i]; }
            return sb.ToString();
        }

        static string Alpha(int n)
        {
            if (n <= 0) return n.ToString();
            var sb = new StringBuilder();
            while (n > 0) { n--; sb.Insert(0, (char)('a' + n % 26)); n /= 26; }
            return sb.ToString();
        }

        string MarkerText(DomElement li, string type)
        {
            switch (type)
            {
                case "disc": return "\u2022";
                case "circle": return "\u25E6";
                case "square": return "\u25AA";
            }
            int start = 1;
            DomElement par = li.Parent;
            if (par != null && par.TagName == "ol") start = AttrInt(par, "start", 1);
            int n = start - 1;
            if (par != null)
            {
                foreach (DomNode s in par.Children)
                {
                    var se = s as DomElement;
                    if (se == null || se.TagName != "li") continue;
                    int val;
                    n = int.TryParse(se.GetAttribute("value"), out val) ? val : n + 1;
                    if (se == li) break;
                }
            }
            switch (type)
            {
                case "lower-alpha": case "lower-latin": return Alpha(n) + ".";
                case "upper-alpha": case "upper-latin": return Alpha(n).ToUpperInvariant() + ".";
                case "lower-roman": return Roman(n) + ".";
                case "upper-roman": return Roman(n).ToUpperInvariant() + ".";
                case "decimal-leading-zero": return n.ToString("00") + ".";
                default: return n + ".";
            }
        }

        void AddMarker(DomElement li, Control cont, int contentLeft, int contentTop)
        {
            string type = S(li, "list-style-type") ?? "disc";
            if (type == "none") return;
            string text = MarkerText(li, type);
            Font f = GetFont(li);
            int w = Measure(text, f);
            var lbl = new HtmlLabel { Text = text, Font = f, ForeColor = ColorOf(li) };
            lbl.SetBounds(contentLeft - w - (int)(8 * zoom), contentTop, w + 2, f.Height);
            cont.Controls.Add(lbl);
            controlCount++;
        }

        // ------------------------------------------------------------------ inline layout

        static bool IsWs(char c) { return c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f'; }

        static DomElement FindAncestor(DomElement e, string tag)
        {
            for (DomElement p = e; p != null; p = p.Parent) if (p.TagName == tag) return p;
            return null;
        }

        static DomElement FindLink(DomElement e)
        {
            for (DomElement p = e; p != null; p = p.Parent) if (p.TagName == "a" && p.HasAttribute("href")) return p;
            return null;
        }

        Color? InlineBg(DomElement e)
        {
            for (DomElement p = e; p != null && p.TagName != "body"; p = p.Parent)
            {
                if (Display(p) != "inline") break;
                Color? c = BgOf(p);
                if (c.HasValue) return c;
            }
            return null;
        }

        int LineHeightOf(DomElement e, Font f)
        {
            string lh = S(e, "line-height");
            if (lh == null || lh == "normal") return f.Height;
            float n;
            if (float.TryParse(lh, NumberStyles.Float, CultureInfo.InvariantCulture, out n)) return Math.Max(f.Height, (int)Math.Round(n * FontPx(e) * zoom));
            float px;
            if (TryLen(lh, e, FontPx(e) * zoom, out px)) return Math.Max(f.Height, (int)Math.Round(px));
            return f.Height;
        }

        TextStyle StyleFor(DomElement p)
        {
            TextStyle ts;
            if (textStyles.TryGetValue(p, out ts)) return ts;
            ts = new TextStyle();
            ts.Element = p;
            ts.Font = GetFont(p);
            ts.Color = ColorOf(p);
            string deco = S(p, "text-decoration") ?? "none";
            ts.Under = deco.Contains("underline");
            ts.Strike = deco.Contains("line-through");
            ts.Bg = InlineBg(p);
            ts.Link = FindLink(p);
            if (ts.Link != null) TryResolve(ts.Link.GetAttribute("href"), out ts.LinkUri);
            ts.LabelEl = FindAncestor(p, "label");
            for (DomElement q = p; q != null; q = q.Parent)
            {
                string t = q.GetAttribute("title");
                if (!string.IsNullOrEmpty(t)) { ts.Title = t; break; }
            }
            ts.LH = LineHeightOf(p, ts.Font);
            textStyles[p] = ts;
            return ts;
        }

        Item NewTextItem(TextStyle ts, string text)
        {
            return new Item
            {
                Kind = 0,
                Text = text,
                Font = ts.Font,
                Color = ts.Color,
                Bg = ts.Bg,
                Under = ts.Under,
                Strike = ts.Strike,
                Link = ts.Link,
                LinkUri = ts.LinkUri,
                LabelEl = ts.LabelEl,
                Title = ts.Title,
                Element = ts.Element,
                W = Measure(text, ts.Font),
                H = Math.Max(ts.Font.Height, ts.LH)
            };
        }

        static string Transform(string s, string tt)
        {
            switch (tt)
            {
                case "uppercase": return s.ToUpperInvariant();
                case "lowercase": return s.ToLowerInvariant();
                case "capitalize":
                    var sb = new StringBuilder(s.Length);
                    bool start = true;
                    foreach (char c in s) { sb.Append(start && char.IsLetter(c) ? char.ToUpperInvariant(c) : c); start = char.IsWhiteSpace(c); }
                    return sb.ToString();
            }
            return s;
        }

        void AttachAnchors(Item it, InlineState st)
        {
            if (st.PendingAnchors != null) { it.Anchors = st.PendingAnchors; st.PendingAnchors = null; }
        }

        void AddWithSplit(Item it, int availW, bool nowrap, List<Item> items)
        {
            if (nowrap || it.W <= availW || availW < 40 || it.Text.Length < 2) { items.Add(it); return; }
            string rest = it.Text;
            bool first = true;
            while (rest.Length > 0)
            {
                int lo = 1, hi = rest.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (Measure(rest.Substring(0, mid), it.Font) <= availW) lo = mid; else hi = mid - 1;
                }
                Item part = first ? it : new Item
                {
                    Kind = 0,
                    Font = it.Font,
                    Color = it.Color,
                    Bg = it.Bg,
                    Under = it.Under,
                    Strike = it.Strike,
                    Link = it.Link,
                    LinkUri = it.LinkUri,
                    LabelEl = it.LabelEl,
                    Title = it.Title,
                    Element = it.Element,
                    H = it.H
                };
                part.Text = rest.Substring(0, lo);
                part.W = Measure(part.Text, part.Font);
                part.SpaceBefore = first && it.SpaceBefore;
                items.Add(part);
                rest = rest.Substring(lo);
                first = false;
            }
        }

        void AddText(DomText t, List<Item> items, InlineState st, int availW)
        {
            DomElement p = t.Parent;
            if (p == null || t.Data.Length == 0) return;
            string vis = S(p, "visibility");
            if (vis == "hidden" || vis == "collapse") return;
            TextStyle ts = StyleFor(p);
            string data = Transform(t.Data, S(p, "text-transform"));
            string ws = S(p, "white-space") ?? "normal";
            bool pre = ws == "pre" || ws == "pre-wrap";
            bool nowrap = ws == "nowrap";

            if (pre)
            {
                data = data.Replace("\r\n", "\n").Replace('\r', '\n');
                if (p.TagName == "pre" && p.Children.Count > 0 && p.Children[0] == t && data.StartsWith("\n")) data = data.Substring(1);
                string[] lines = data.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if (i > 0) items.Add(new Item { Kind = 2, H = ts.LH });
                    string ln = lines[i].Replace("\t", "        ");
                    if (ln.Length == 0) continue;
                    Item it = NewTextItem(ts, ln);
                    it.NoBreakBefore = true;
                    AttachAnchors(it, st);
                    items.Add(it);
                }
                st.PendingSpace = false;
                return;
            }

            int k = 0;
            while (k < data.Length)
            {
                if (IsWs(data[k])) { st.PendingSpace = true; k++; continue; }
                int j = k;
                while (j < data.Length && !IsWs(data[j])) j++;
                Item it = NewTextItem(ts, data.Substring(k, j - k));
                it.SpaceBefore = st.PendingSpace && items.Count > 0 && items[items.Count - 1].Kind != 2;
                it.NoBreakBefore = nowrap;
                st.PendingSpace = false;
                AttachAnchors(it, st);
                bool breakWords = S(p, "overflow-wrap") == "anywhere" || S(p, "overflow-wrap") == "break-word" ||
                    S(p, "word-wrap") == "break-word" || S(p, "word-break") == "break-all";
                AddWithSplit(it, availW, nowrap || !breakWords, items);
                k = j;
            }
        }

        void Collect(DomNode node, List<Item> items, InlineState st, int availW)
        {
            if (node is BreakNode) { items.Add(new Item { Kind = 2, Soft = true }); st.PendingSpace = false; return; }
            var t = node as DomText;
            if (t != null) { AddText(t, items, st, availW); return; }
            var e = (DomElement)node;
            string d = Display(e);
            if (S(e, "position") == "absolute" || S(e, "position") == "fixed") return;
            if (d == "none") return;
            string vis = S(e, "visibility");
            if (vis == "hidden" || vis == "collapse") return;
            if (controlCount > MaxControls) { Truncated = true; return; }

            string id = e.GetAttribute("id") ?? (e.TagName == "a" ? e.GetAttribute("name") : null);
            if (!string.IsNullOrEmpty(id)) { if (st.PendingAnchors == null) st.PendingAnchors = new List<string>(); st.PendingAnchors.Add(id); }

            if (e.TagName == "br")
            {
                Font f = GetFont(e.Parent ?? e);
                items.Add(new Item { Kind = 2, H = f.Height });
                st.PendingSpace = false;
                return;
            }
            if (e.TagName == "wbr") return;

            if (IsReplacedTag(e.TagName))
            {
                Control ctl = CreateReplaced(e, availW);
                if (ctl == null) return;
                Box m = CalcBox(e, availW, false);
                var it = new Item { Kind = 1, Ctl = ctl, ML = m.ML, MT = m.MT, W = ctl.Width + m.ML + m.MR, H = ctl.Height + m.MT + m.MB };
                it.SpaceBefore = st.PendingSpace && items.Count > 0 && items[items.Count - 1].Kind != 2;
                it.CenterLine = S(e, "display") == "block" && m.AutoML && m.AutoMR;
                st.PendingSpace = false;
                AttachAnchors(it, st);
                items.Add(it);
                return;
            }

            if (d == "inline-block" || IsBlock(d))
            {
                bool full = IsBlock(d);
                if (full && items.Count > 0) items.Add(new Item { Kind = 2, Soft = true });
                Box bx;
                Control panel = LayoutInlineBlock(e, availW, full, out bx);
                var it = new Item { Kind = 1, Ctl = panel, ML = bx.ML, MT = bx.MT, W = panel.Width + bx.ML + bx.MR, H = panel.Height + bx.MT + bx.MB };
                it.SpaceBefore = st.PendingSpace && items.Count > 0 && items[items.Count - 1].Kind != 2;
                st.PendingSpace = false;
                AttachAnchors(it, st);
                items.Add(it);
                if (full) items.Add(new Item { Kind = 2, Soft = true });
                return;
            }

            foreach (DomNode child in e.Children) Collect(child, items, st, availW);
        }

        Control LayoutInlineBlock(DomElement e, int availW, bool full, out Box b)
        {
            b = CalcBox(e, availW, !full);
            // Inline ancestors can contain block tables and fieldsets. Use their
            // specialized layout rather than stacking their children as blocks.
            if (full && (e.TagName == "table" || e.TagName == "fieldset"))
            {
                var holder = new BoxPanel();
                int height = LayoutBlockBox(e, holder, -b.ML, 0, availW, b);
                holder.Size = new Size(Math.Max(1, b.ContentW + b.PL + b.PR + b.BL + b.BR), height);
                return holder;
            }
            BoxPanel panel = NewBox(e, b, null);
            RememberPosition(e, panel);
            int ch = LayoutChildren(e, panel, b.BL + b.PL, b.BT + b.PT, b.ContentW);
            int h = ApplyHeight(b.BT + b.PT + ch + b.PB + b.BB, b, e);
            panel.Size = new Size(b.ContentW + b.PL + b.PR + b.BL + b.BR, h);
            return panel;
        }

        int LayoutInline(DomElement block, List<DomNode> nodes, Control cont, int left, int top, int width)
        {
            var items = new List<Item>();
            var st = new InlineState();
            foreach (DomNode n in nodes) Collect(n, items, st, width);

            bool anyContent = false;
            foreach (Item it in items) if (it.Kind != 2) { anyContent = true; break; }
            if (anyContent)
            {
                while (items.Count > 0 && items[items.Count - 1].Kind == 2 && items[items.Count - 1].Soft) items.RemoveAt(items.Count - 1);
                if (items.Count > 0 && items[items.Count - 1].Kind == 2) items.RemoveAt(items.Count - 1);
            }
            else
            {
                bool hard = false;
                foreach (Item it in items) if (it.Kind == 2 && !it.Soft) hard = true;
                if (!hard) return 0;
            }
            if (items.Count == 0) return 0;

            string align = S(block, "text-align") ?? "left";
            int y = top, lineW = 0;
            var line = new List<Item>();
            foreach (Item it in items)
            {
                if (it.Kind == 2)
                {
                    if (line.Count > 0 || !it.Soft) y += PlaceLine(line, lineW, it.Soft ? 0 : it.H, cont, left, y, width, align);
                    line.Clear();
                    lineW = 0;
                    continue;
                }
                int sp = (line.Count > 0 && it.SpaceBefore) ? SpaceW(it.Font ?? GetFont(block)) : 0;
                if (line.Count > 0 && !it.NoBreakBefore && lineW + sp + it.W > width)
                {
                    y += PlaceLine(line, lineW, 0, cont, left, y, width, align, true);
                    line.Clear();
                    lineW = 0;
                    sp = 0;
                }
                it.X = lineW + sp;
                lineW += sp + it.W;
                line.Add(it);
            }
            if (line.Count > 0) y += PlaceLine(line, lineW, 0, cont, left, y, width, align);
            return y - top;
        }

        static bool SameRun(Item a, Item b)
        {
            return b.Kind == 0 && a.Font == b.Font && a.Color == b.Color && a.Under == b.Under && a.Strike == b.Strike &&
                   a.Link == b.Link && a.LabelEl == b.LabelEl && a.Element == b.Element && a.Bg.Equals(b.Bg) && a.Title == b.Title;
        }

        int PlaceLine(List<Item> line, int lineW, int forcedH, Control cont, int left, int y, int width, string align, bool wrapped = false)
        {
            bool justified = wrapped && align == "justify" && width > lineW;
            if (justified)
            {
                int gaps = 0;
                for (int n = 1; n < line.Count; n++) if (line[n].SpaceBefore) gaps++;
                if (gaps == 0) justified = false;
                else
                {
                    int used = 0, gap = 0;
                    for (int n = 1; n < line.Count; n++)
                    {
                        if (line[n].SpaceBefore) { gap++; used = (width - lineW) * gap / gaps; }
                        line[n].X += used;
                    }
                }
            }
            int above = 0, below = 0;
            foreach (Item it in line)
            {
                int baseline = it.Kind == 1 ? it.H : TextBaseline(it.Font) + Math.Max(0, it.H - it.Font.Height) / 2;
                above = Math.Max(above, baseline);
                below = Math.Max(below, it.H - baseline);
            }
            int lineH = Math.Max(forcedH, above + below);
            if (lineH <= 0) lineH = 16;
            int baselineY = y + above + Math.Max(0, lineH - above - below) / 2;
            int offset = 0;
            bool single = line.Count == 1 && line[0].CenterLine;
            if (align == "center" || align == "-webkit-center" || align == "-moz-center" || single) offset = Math.Max(0, (width - lineW) / 2);
            else if (align == "right" || align == "end" || align == "-webkit-right") offset = Math.Max(0, width - lineW);

            int i = 0;
            while (i < line.Count)
            {
                Item it = line[i];
                if (it.Anchors != null) foreach (string a in it.Anchors) anchorRefs.Add(new AnchorRef { Id = a, Cont = cont, Y = y });
                if (it.Kind == 1)
                {
                    it.Ctl.Location = new Point(left + offset + it.X + it.ML, baselineY - it.H + it.MT);
                    cont.Controls.Add(it.Ctl);
                    controlCount++;
                    i++;
                    continue;
                }
                int j = i;
                var sb = new StringBuilder(it.Text);
                while (j + 1 < line.Count && SameRun(it, line[j + 1]) && !(justified && line[j + 1].SpaceBefore))
                {
                    j++;
                    if (line[j].SpaceBefore) sb.Append(' ');
                    sb.Append(line[j].Text);
                    if (line[j].Anchors != null) foreach (string a in line[j].Anchors) anchorRefs.Add(new AnchorRef { Id = a, Cont = cont, Y = y });
                }
                string txt = sb.ToString();
                int gw = Measure(txt, it.Font) + 1;
                HtmlLabel lbl = MakeLabel(it, txt);
                lbl.SetBounds(left + offset + it.X, baselineY - TextBaseline(it.Font), gw, it.Font.Height);
                cont.Controls.Add(lbl);
                for (DomElement el = it.Element; el != null; el = el.Parent)
                {
                    if (IsBlock(Display(el))) break;
                    RememberBounds(el, cont, lbl.Bounds);
                }
                controlCount++;
                i = j + 1;
            }
            return lineH;
        }

        static int TextBaseline(Font font)
        {
            FontFamily family = font.FontFamily;
            FontStyle style = font.Style & (FontStyle.Bold | FontStyle.Italic);
            float descent = family.GetCellDescent(style) * font.Size / family.GetEmHeight(style);
            return Math.Max(1, font.Height - (int)Math.Round(descent));
        }

        HtmlLabel MakeLabel(Item it, string txt)
        {
            var lbl = new HtmlLabel { Text = txt, Font = it.Font, ForeColor = it.Color, Underline = it.Under, Strike = it.Strike };
            if (it.Bg.HasValue) lbl.BackColor = it.Bg.Value;
            if (it.Link != null)
            {
                DomElement link = it.Link;
                Uri uri = it.LinkUri;
                lbl.Cursor = Cursors.Hand;
                lbl.Click += (s, a) => { if (uri != null) ctx.LinkClicked(link, uri, Control.ModifierKeys); };
                lbl.MouseEnter += (s, a) => ctx.HoverText(uri != null ? uri.ToString() : link.GetAttribute("href"));
                lbl.MouseLeave += (s, a) => ctx.HoverText(null);
            }
            else if (it.LabelEl != null)
            {
                DomElement lab = it.LabelEl;
                lbl.Click += (s, a) => FocusLabelTarget(lab);
            }
            return lbl;
        }

        void FocusLabelTarget(DomElement label)
        {
            DomElement target = null;
            string f = label.GetAttribute("for");
            if (!string.IsNullOrEmpty(f)) target = ctx.Doc.GetElementById(f);
            else
                foreach (DomElement d in label.Descendants())
                    if (d.TagName == "input" || d.TagName == "select" || d.TagName == "textarea") { target = d; break; }
            Control c;
            if (target == null || !controlsByElement.TryGetValue(target, out c)) return;
            var cb = c as CheckBox;
            var rb = c as RadioButton;
            if (cb != null) cb.Checked = !cb.Checked;
            else if (rb != null) rb.Checked = true;
            else c.Focus();
        }
    }
}
