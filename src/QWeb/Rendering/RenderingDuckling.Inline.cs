using QWeb.Controls;
using QWeb.DOM.Duckling;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace QWeb.Rendering
{
    public sealed partial class RenderingDuckling
    {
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
                var textBounds = new Rectangle(left + offset + it.X, baselineY - TextBaseline(it.Font), gw, it.Font.Height);
                if (ctx.UseCppTextRenderer)
                {
                    NativeTextLayer layer = TextLayer(cont);
                    layer.AddRun(txt, it.Font, it.Color, it.Under, it.Strike, textBounds);
                    textLayerItems[layer].Add(new Item { Link = it.Link, LinkUri = it.LinkUri, LabelEl = it.LabelEl });
                }
                else
                {
                    HtmlLabel label = MakeLabel(it, txt);
                    label.SetBounds(textBounds.X, textBounds.Y, textBounds.Width, textBounds.Height);
                    cont.Controls.Add(label);
                }
                for (DomElement el = it.Element; el != null; el = el.Parent)
                {
                    if (IsBlock(Display(el))) break;
                    RememberBounds(el, cont, textBounds);
                }
                controlCount++;
                i = j + 1;
            }
            return lineH;
        }

        NativeTextLayer TextLayer(Control host)
        {
            if (textLayers.TryGetValue(host, out NativeTextLayer layer)) return layer;
            layer = new NativeTextLayer { Dock = DockStyle.Fill };
            var targets = new List<Item>();
            textLayers[host] = layer;
            textLayerItems[layer] = targets;
            layer.RunClicked += (s, e) =>
            {
                if (e.RunIndex < 0 || e.RunIndex >= targets.Count) return;
                Item item = targets[e.RunIndex];
                if (item.Link != null && item.LinkUri != null) ctx.LinkClicked(item.Link, item.LinkUri, Control.ModifierKeys);
                else if (item.LabelEl != null) FocusLabelTarget(item.LabelEl);
            };
            layer.RunHovered += (s, e) =>
            {
                if (e.RunIndex < 0 || e.RunIndex >= targets.Count) ctx.HoverText(null);
                else
                {
                    Item item = targets[e.RunIndex];
                    ctx.HoverText(item.LinkUri != null ? item.LinkUri.ToString() : item.Link?.GetAttribute("href"));
                }
            };
            host.Controls.Add(layer);
            layer.SendToBack();
            return layer;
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
