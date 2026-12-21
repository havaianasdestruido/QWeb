using NativeBrowser.Controls;
using NativeBrowser.Core;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace NativeBrowser.Rendering
{
    public sealed partial class NativeRenderer
    {
        sealed class Cell
        {
            public DomElement El, Row;
            public int R, C, CS, RS, Min, Max, W, H, ContentH;
            public float Pct;
            public Box B;
            public BoxPanel Panel;
        }

        // ------------------------------------------------------------------ content-width estimation

        int TextWidth(DomText t, bool min)
        {
            DomElement p = t.Parent;
            if (p == null) return 0;
            Font f = GetFont(p);
            string ws = S(p, "white-space") ?? "normal";
            string s = t.Data;
            if (ws == "pre" || ws == "pre-wrap")
            {
                int best = 0;
                foreach (string line in s.Replace("\r", "").Split('\n')) best = Math.Max(best, Measure(line.Replace("\t", "        "), f));
                return best;
            }
            s = Regex.Replace(s, @"\s+", " ").Trim();
            if (s.Length == 0) return 0;
            if (!min || ws == "nowrap") return Measure(s, f);
            int w = 0;
            foreach (string word in s.Split(' ')) w = Math.Max(w, Measure(word, f));
            return w;
        }

        int MaxContentOf(DomElement e) { return ContentWidth(e, false); }
        int MinContentOf(DomElement e) { return ContentWidth(e, true); }

        int ContentWidth(DomElement e, bool min)
        {
            return e.TagName == "table" ? TableWidth(e, min) : ChildrenWidth(e, min);
        }

        int ChildrenWidth(DomElement e, bool min)
        {
            int best = 0, run = 0;
            foreach (DomNode n in e.Children)
            {
                var t = n as DomText;
                if (t != null)
                {
                    int w = TextWidth(t, min);
                    if (min) best = Math.Max(best, w); else run += w;
                    continue;
                }
                var c = (DomElement)n;
                string d = Display(c);
                if (d == "none") continue;
                if (c.TagName == "br") { if (!min) { best = Math.Max(best, run); run = 0; } continue; }
                if (IsReplacedTag(c.TagName))
                {
                    Size sz = ReplacedSize(c, 600);
                    int iw = sz.Width;
                    if (min) best = Math.Max(best, iw); else run += iw;
                    continue;
                }
                if (IsBlock(d))
                {
                    if (!min) { best = Math.Max(best, run); run = 0; }
                    best = Math.Max(best, OuterContent(c, min));
                    continue;
                }
                int w2 = d == "inline-block" ? OuterContent(c, min) : ChildrenWidth(c, min);
                if (min) best = Math.Max(best, w2); else run += w2;
            }
            return Math.Max(best, run);
        }

        int OuterContent(DomElement c, bool min)
        {
            Box b = CalcBox(c, 0, false);
            int extras = b.ML + b.MR + b.PL + b.PR + b.BL + b.BR;
            float wpx;
            if (TryLen(S(c, "width"), c, -1, out wpx)) return (int)Math.Round(wpx) + extras;
            return ContentWidth(c, min) + extras;
        }

        int TableWidth(DomElement table, bool min)
        {
            int best = 0;
            var rows = new List<DomElement>();
            CollectRows(table, rows, null, null, null);
            int spacing = Z(2);
            foreach (DomElement r in rows)
            {
                int sum = spacing;
                foreach (DomNode n in r.Children)
                {
                    var c = n as DomElement;
                    if (c == null || (c.TagName != "td" && c.TagName != "th")) continue;
                    int w = OuterContent(c, min);
                    if (min) best = Math.Max(best, w + 2 * spacing); else sum += w + spacing;
                }
                if (!min) best = Math.Max(best, sum);
            }
            return best;
        }

        static void CollectRows(DomElement table, List<DomElement> rows, DomElement[] captionOut, List<DomElement> unused1, List<DomElement> unused2)
        {
            var heads = new List<DomElement>();
            var bodies = new List<DomElement>();
            var foots = new List<DomElement>();
            foreach (DomNode n in table.Children)
            {
                var c = n as DomElement;
                if (c == null) continue;
                switch (c.TagName)
                {
                    case "caption": if (captionOut != null && captionOut[0] == null) captionOut[0] = c; break;
                    case "thead": AddRows(c, heads); break;
                    case "tbody": AddRows(c, bodies); break;
                    case "tfoot": AddRows(c, foots); break;
                    case "tr": bodies.Add(c); break;
                }
            }
            rows.AddRange(heads);
            rows.AddRange(bodies);
            rows.AddRange(foots);
        }

        static void AddRows(DomElement group, List<DomElement> list)
        {
            foreach (DomNode n in group.Children)
            {
                var c = n as DomElement;
                if (c != null && c.TagName == "tr") list.Add(c);
            }
        }

        // ------------------------------------------------------------------ table layout

        int LayoutTable(DomElement table, Control cont, int left, int top, int availW, Box b)
        {
            var rows = new List<DomElement>();
            var cap = new DomElement[1];
            CollectRows(table, rows, cap, null, null);
            DomElement caption = cap[0];

            bool collapse = S(table, "border-collapse") == "collapse";
            int spacing = 0;
            if (!collapse)
            {
                float sp;
                string bs = S(table, "border-spacing");
                int attr;
                if (bs != null && TryLen(bs.Split(' ')[0], table, -1, out sp)) spacing = (int)Math.Round(sp);
                else if (int.TryParse(table.GetAttribute("cellspacing"), out attr)) spacing = Z(attr);
                else spacing = Z(2);
                if (int.TryParse(table.GetAttribute("cellspacing"), out attr)) spacing = Z(attr);
            }

            // ---- grid
            var cells = new List<Cell>();
            var occ = new HashSet<long>();
            int ncols = 0;
            for (int r = 0; r < rows.Count; r++)
            {
                int col = 0;
                foreach (DomNode n in rows[r].Children)
                {
                    var ce = n as DomElement;
                    if (ce == null || (ce.TagName != "td" && ce.TagName != "th") || S(ce, "display") == "none") continue;
                    while (occ.Contains(r * 4096L + col)) col++;
                    int cs = Math.Max(1, Math.Min(64, AttrInt(ce, "colspan", 1)));
                    int rs = Math.Max(1, Math.Min(64, AttrInt(ce, "rowspan", 1)));
                    rs = Math.Min(rs, rows.Count - r);
                    cells.Add(new Cell { El = ce, Row = rows[r], R = r, C = col, CS = cs, RS = rs });
                    for (int dr = 0; dr < rs; dr++) for (int dc = 0; dc < cs; dc++) occ.Add((r + dr) * 4096L + col + dc);
                    col += cs;
                    ncols = Math.Max(ncols, col);
                }
            }
            int bw = b.BL + b.BR + b.PL + b.PR, bh = b.BT + b.BB + b.PT + b.PB;
            if (ncols == 0 || cells.Count == 0) return bh;

            // ---- column widths
            var colMin = new int[ncols];
            var colMax = new int[ncols];
            var colPct = new float[ncols];
            foreach (Cell c in cells)
            {
                c.B = CalcBox(c.El, b.ContentW, false);
                int extras = c.B.PL + c.B.PR + c.B.BL + c.B.BR;
                c.Min = MinContentOf(c.El) + extras;
                c.Max = Math.Max(MaxContentOf(c.El) + extras, c.Min);
                string wv = S(c.El, "width");
                float wpx;
                if (wv != null && wv.EndsWith("%")) float.TryParse(wv.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out c.Pct);
                else if (TryLen(wv, c.El, -1, out wpx)) c.Max = Math.Max((int)Math.Round(wpx) + (S(c.El, "box-sizing") == "border-box" ? 0 : extras), c.Min);
                if (S(c.El, "white-space") == "nowrap") c.Min = c.Max;
            }
            foreach (Cell c in cells)
                if (c.CS == 1)
                {
                    colMin[c.C] = Math.Max(colMin[c.C], c.Min);
                    colMax[c.C] = Math.Max(colMax[c.C], c.Max);
                    colPct[c.C] = Math.Max(colPct[c.C], c.Pct);
                }
            foreach (Cell c in cells)
                if (c.CS > 1)
                {
                    int haveMin = 0, haveMax = 0;
                    for (int k = c.C; k < c.C + c.CS; k++) { haveMin += colMin[k]; haveMax += colMax[k]; }
                    for (int k = c.C; k < c.C + c.CS; k++)
                    {
                        if (c.Min > haveMin) colMin[k] += (c.Min - haveMin) / c.CS;
                        if (c.Max > haveMax) colMax[k] += (c.Max - haveMax) / c.CS;
                    }
                }

            int area = Math.Max(0, b.ContentW - spacing * (ncols + 1));
            bool autoWidth = !b.HasW;
            int sumMin = 0, sumMax = 0;
            for (int k = 0; k < ncols; k++)
            {
                if (colPct[k] > 0) colMax[k] = Math.Max(colMin[k], (int)(colPct[k] * area / 100f));
                colMax[k] = Math.Max(colMax[k], colMin[k]);
                sumMin += colMin[k];
                sumMax += colMax[k];
            }
            var colW = new int[ncols];
            float totalPct = 0;
            for (int k = 0; k < ncols; k++) totalPct += colPct[k];
            if (totalPct > 0 && totalPct <= 100 && b.HasW)
            {
                int remaining = area;
                for (int k = 0; k < ncols; k++)
                    if (colPct[k] > 0) { colW[k] = (int)(area * colPct[k] / 100); remaining -= colW[k]; }
                int weight = 0;
                for (int k = 0; k < ncols; k++) if (colPct[k] == 0) weight += Math.Max(1, colMax[k]);
                for (int k = 0; k < ncols && weight > 0; k++)
                {
                    if (colPct[k] != 0) continue;
                    int w = Math.Max(1, colMax[k]);
                    colW[k] = remaining * w / weight;
                    remaining -= colW[k];
                    weight -= w;
                }
                // Preserve header words when percentage hints are too narrow.
                var headerMin = new int[ncols];
                foreach (Cell c in cells)
                    if (c.CS == 1 && c.El.TagName == "th")
                        headerMin[c.C] = Math.Max(headerMin[c.C], c.Min);
                for (int k = 0; k < ncols; k++)
                {
                    int need = Math.Max(0, headerMin[k] - colW[k]);
                    for (int donor = 0; donor < ncols && need > 0; donor++)
                    {
                        if (donor == k) continue;
                        int take = Math.Min(need, Math.Max(0, colW[donor] - headerMin[donor]));
                        colW[donor] -= take;
                        colW[k] += take;
                        need -= take;
                    }
                }
            }
            else if (sumMax <= area)
            {
                if (autoWidth) Array.Copy(colMax, colW, ncols);
                else
                {
                    int extra = area - sumMax;
                    for (int k = 0; k < ncols; k++) colW[k] = colMax[k] + (sumMax > 0 ? (int)((long)extra * colMax[k] / sumMax) : extra / ncols);
                }
            }
            else if (area <= sumMin) Array.Copy(colMin, colW, ncols);
            else
            {
                double t = (double)(area - sumMin) / (sumMax - sumMin);
                for (int k = 0; k < ncols; k++) colW[k] = colMin[k] + (int)((colMax[k] - colMin[k]) * t);
            }
            int colTotal = 0;
            for (int k = 0; k < ncols; k++) colTotal += colW[k];
            int tableInner = colTotal + spacing * (ncols + 1);
            int tableOuterW = tableInner + bw;

            // ---- placement of the table box
            int leftover = availW - tableOuterW - b.ML - b.MR;
            int boxX = left + b.ML;
            DomElement par = table.Parent;
            bool parentCenters = par != null && (par.TagName == "center" || S(par, "text-align") == "-webkit-center");
            if (leftover > 0 && ((b.AutoML && b.AutoMR) || parentCenters)) boxX += leftover / 2;
            else if (leftover > 0 && b.AutoML) boxX += leftover;

            Control host = cont;
            int ox, oy;
            BoxPanel tablePanel = null;
            if (NeedsPanel(table, b))
            {
                tablePanel = NewBox(table, b, null);
                RememberPosition(table, tablePanel);
                cont.Controls.Add(tablePanel);
                host = tablePanel;
                ox = b.BL + b.PL;
                oy = b.BT + b.PT;
            }
            else
            {
                ox = boxX + b.PL;
                oy = top + b.PT;
            }

            int capH = 0;
            if (caption != null)
            {
                capH = LayoutChildren(caption, host, ox, oy, tableInner);
                oy += capH;
            }

            // ---- lay out each cell's content
            foreach (Cell c in cells)
            {
                int w = spacing * (c.CS - 1);
                for (int k = c.C; k < c.C + c.CS; k++) w += colW[k];
                c.W = w;
                Color? rowBg = BgOf(c.Row);
                if (!rowBg.HasValue && c.Row.Parent != null && c.Row.Parent.TagName != "table") rowBg = BgOf(c.Row.Parent);
                BoxPanel p = NewBox(c.El, c.B, rowBg);
                RememberPosition(c.El, p);
                int cw = Math.Max(0, w - c.B.PL - c.B.PR - c.B.BL - c.B.BR);
                c.ContentH = LayoutChildren(c.El, p, c.B.BL + c.B.PL, c.B.BT + c.B.PT, cw);
                c.H = c.B.BT + c.B.PT + c.ContentH + c.B.PB + c.B.BB;
                float hpx;
                if (TryLen(S(c.El, "height"), c.El, -1, out hpx)) c.H = Math.Max(c.H, (int)Math.Round(hpx));
                c.Panel = p;
                host.Controls.Add(p);
            }

            var rowH = new int[rows.Count];
            foreach (Cell c in cells) if (c.RS == 1) rowH[c.R] = Math.Max(rowH[c.R], c.H);
            foreach (Cell c in cells)
                if (c.RS > 1)
                {
                    int have = spacing * (c.RS - 1);
                    for (int k = c.R; k < c.R + c.RS; k++) have += rowH[k];
                    if (c.H > have) rowH[c.R + c.RS - 1] += c.H - have;
                }
            var rowY = new int[rows.Count];
            var colX = new int[ncols];
            int yy = oy + spacing;
            for (int k = 0; k < rows.Count; k++) { rowY[k] = yy; yy += rowH[k] + spacing; }
            int xx = ox + spacing;
            for (int k = 0; k < ncols; k++) { colX[k] = xx; xx += colW[k] + spacing; }

            foreach (Cell c in cells)
            {
                int h = spacing * (c.RS - 1);
                for (int k = c.R; k < c.R + c.RS; k++) h += rowH[k];
                c.Panel.SetBounds(colX[c.C], rowY[c.R], c.W, h);
                int delta = h - c.H;
                string va = S(c.El, "vertical-align") ?? "middle";
                if (delta > 0 && (va == "middle" || va == "bottom"))
                {
                    int shift = va == "middle" ? delta / 2 : delta;
                    foreach (Control ch in c.Panel.Controls) ch.Top += shift;
                }
            }

            int tableH = capH + spacing * (rows.Count + 1);
            foreach (int rh in rowH) tableH += rh;
            int outerH = tableH + bh;
            if (tablePanel != null) tablePanel.SetBounds(boxX, top, tableOuterW, outerH);
            return outerH;
        }
    }
}
