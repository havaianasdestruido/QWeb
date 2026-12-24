using QWeb.Controls;
using QWeb.DOM.Duckling;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace QWeb.Rendering
{
    public sealed partial class RenderingDuckling
    {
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
            string heightValue = S(e, "height");
            bool viewportHeight = e == ctx.Doc.Body && string.Equals(heightValue, "100%", StringComparison.OrdinalIgnoreCase);
            float explicitHeight = 0;
            if (viewportHeight || TryLen(heightValue, e, -1, out explicitHeight))
            {
                int target = viewportHeight ? (int)Math.Round(CssValues.ViewportHeight * zoom) : (int)Math.Round(explicitHeight);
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

    }
}
