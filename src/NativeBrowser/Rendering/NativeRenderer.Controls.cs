using NativeBrowser.Browsing;
using NativeBrowser.Controls;
using NativeBrowser.Core;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace NativeBrowser.Rendering
{
    public sealed partial class NativeRenderer
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
        const int EM_SETCUEBANNER = 0x1501;

        bool updatingRadio;

        // ------------------------------------------------------------------ dispatch

        Control CreateReplaced(DomElement e, int availW)
        {
            Control c = null;
            switch (e.TagName)
            {
                case "img": c = CreateImg(e, availW); break;
                case "input": c = CreateInput(e, availW); break;
                case "button": c = MakeButton(e, Regex.Replace(e.TextContent(), @"\s+", " ").Trim(), (e.GetAttribute("type") ?? "submit").ToLowerInvariant(), availW); break;
                case "select": c = CreateSelect(e, availW); break;
                case "textarea": c = CreateTextArea(e, availW); break;
                case "progress": case "meter": c = CreateProgress(e, availW); break;
                case "iframe": case "object": case "embed": case "video": case "audio": c = CreatePlaceholder(e, availW); break;
                case "canvas":
                    int canvasW = Math.Max(1, AttrInt(e, "width", 300)), canvasH = Math.Max(1, AttrInt(e, "height", 150));
                    c = new PictureBox
                    {
                        SizeMode = PictureBoxSizeMode.StretchImage,
                        Image = ctx.GetCanvas?.Invoke(e),
                        BackColor = Color.Transparent,
                        Size = Fit(e, Z(canvasW), Z(canvasH), availW)
                    };
                    break;
                case "svg": c = CreateSvgSpace(e, availW); break;
            }
            if (c != null) Register(e, c);
            return c;
        }

        void Register(DomElement e, Control c)
        {
            c.Tag = e;
            if (!estimating) controlsByElement[e] = c;
        }

        Size ReplacedSize(DomElement e, int availW)
        {
            bool old = estimating;
            estimating = true;
            Control c = null;
            try { c = CreateReplaced(e, availW); }
            finally { estimating = old; }
            if (c == null) return Size.Empty;
            Size s = c.Size;
            c.Dispose();
            return s;
        }

        Size Fit(DomElement e, int natW, int natH, int availW)
        {
            float w, h;
            int W = natW, H = natH;
            if (TryLen(S(e, "width"), e, availW, out w)) W = (int)Math.Round(w);
            if (TryLen(S(e, "height"), e, -1, out h)) H = (int)Math.Round(h);
            return new Size(Math.Max(1, W), Math.Max(1, H));
        }

        int Z(int v) { return (int)Math.Round(v * zoom); }

        // ------------------------------------------------------------------ img

        Control CreateImg(DomElement e, int availW)
        {
            string src = e.GetAttribute("src");
            Uri uri = null;
            Image img = null;
            if (!string.IsNullOrEmpty(src) && TryResolve(src, out uri)) img = ctx.GetImage(uri);
            string alt = e.GetAttribute("alt");

            if (img == null && uri != null && ctx.ImageFailed(uri) && !string.IsNullOrEmpty(alt))
            {
                Font f = GetFont(e);
                var l = new HtmlLabel { Text = alt, Font = f, ForeColor = ColorOf(e) };
                l.Size = new Size(Measure(alt, f) + 2, f.Height);
                return l;
            }

            int nw = img != null ? Z(img.Width) : Z(24), nh = img != null ? Z(img.Height) : Z(24);
            float cw, ch;
            bool hw = TryLen(S(e, "width"), e, availW, out cw);
            bool hh = TryLen(S(e, "height"), e, -1, out ch);
            int w = nw, h = nh;
            if (hw && hh) { w = (int)Math.Round(cw); h = (int)Math.Round(ch); }
            else if (hw) { w = (int)Math.Round(cw); h = img != null && img.Width > 0 ? (int)Math.Round(nh * (double)w / nw) : nh; }
            else if (hh) { h = (int)Math.Round(ch); w = img != null && img.Height > 0 ? (int)Math.Round(nw * (double)h / nh) : nw; }
            float mx;
            if (TryLen(S(e, "max-width"), e, availW, out mx) && w > mx && mx > 0)
            {
                h = (int)Math.Round(h * (double)mx / w);
                w = (int)Math.Round(mx);
            }
            var pic = new PictureBox { SizeMode = PictureBoxSizeMode.StretchImage, Image = img, BackColor = Color.Transparent };
            pic.Size = new Size(Math.Max(1, w), Math.Max(1, h));
            DomElement link = FindLink(e);
            if (link != null)
            {
                Uri target;
                if (TryResolve(link.GetAttribute("href"), out target))
                {
                    pic.Cursor = Cursors.Hand;
                    pic.Click += (s, a) => ctx.LinkClicked(link, target, Control.ModifierKeys);
                    pic.MouseEnter += (s, a) => ctx.HoverText(target.ToString());
                    pic.MouseLeave += (s, a) => ctx.HoverText(null);
                }
            }
            return pic;
        }

        // ------------------------------------------------------------------ input

        Control CreateInput(DomElement e, int availW)
        {
            string type = FormSupport.InputType(e);
            switch (type)
            {
                case "hidden": return null;
                case "submit": return MakeButton(e, e.GetAttribute("value") ?? "Submit", "submit", availW);
                case "reset": return MakeButton(e, e.GetAttribute("value") ?? "Reset", "reset", availW);
                case "button": return MakeButton(e, e.GetAttribute("value") ?? "", "button", availW);
                case "image": return MakeButton(e, e.GetAttribute("alt") ?? e.GetAttribute("value") ?? "Submit", "submit", availW);
                case "checkbox": return MakeCheck(e, false, availW);
                case "radio": return MakeCheck(e, true, availW);
                case "range": return MakeRange(e, availW);
                case "color": return MakeColor(e, availW);
                case "file": return MakeFile(e, availW);
                case "date": case "time": case "datetime-local": return MakeDate(e, type, availW);
                case "number": return MakeNumber(e, availW);
                default: return MakeTextBox(e, type, availW);
            }
        }

        DomElement FirstSubmit(DomElement form)
        {
            foreach (DomElement d in form.Descendants())
            {
                if (d.TagName == "input" && (FormSupport.InputType(d) == "submit" || FormSupport.InputType(d) == "image")) return d;
                if (d.TagName == "button" && (d.GetAttribute("type") ?? "submit").ToLowerInvariant() == "submit") return d;
            }
            return null;
        }

        Control MakeButton(DomElement e, string text, string type, int availW)
        {
            Font f = GetFont(e);
            var btn = new Button { Text = text, Font = f, FlatStyle = FlatStyle.System, UseMnemonic = false, Enabled = !e.HasAttribute("disabled") };
            Box m = CalcBox(e, availW, false);
            int tw = Measure(text, f);
            int natW, natH;
            if (m.PL + m.PR + m.PT + m.PB > 0) { natW = tw + m.PL + m.PR + 8; natH = f.Height + m.PT + m.PB + 6; }
            else { natW = Math.Max(Z(75), tw + Z(24)); natH = Math.Max(Z(23), f.Height + Z(10)); }
            Color? bg = BgOf(e);
            if (bg.HasValue)
            {
                btn.FlatStyle = FlatStyle.Standard;
                btn.UseVisualStyleBackColor = false;
                btn.BackColor = Blend(bg.Value, BackgroundUnder(e.Parent));
                btn.ForeColor = ColorOf(e);
            }
            btn.Size = Fit(e, natW, natH, availW);
            btn.Click += (s, a) =>
            {
                if (!ctx.Dispatch(e, "click")) return;
                DomElement form = FormSupport.FormOf(e);
                if (form == null) return;
                if (type == "submit") ctx.FormSubmitted(form, e);
                else if (type == "reset") ctx.FormReset(form);
            };
            return btn;
        }

        Control MakeTextBox(DomElement e, string type, int availW)
        {
            Font f = GetFont(e);
            var tb = new TextBox { Font = f, BorderStyle = BorderStyle.Fixed3D };
            tb.Text = ctx.Form.GetText(e, e.GetAttribute("value") ?? "");
            if (type == "password") tb.UseSystemPasswordChar = true;
            int max = AttrInt(e, "maxlength", 0);
            if (max > 0) tb.MaxLength = max;
            tb.ReadOnly = e.HasAttribute("readonly");
            tb.Enabled = !e.HasAttribute("disabled");
            Color? bg = BgOf(e);
            if (bg.HasValue) tb.BackColor = Blend(bg.Value, BackgroundUnder(e.Parent));
            int size = AttrInt(e, "size", 20);
            if (size <= 0) size = 20;
            int natW = Measure("0000000000", f) / 10 * size + 8;
            tb.Size = Fit(e, natW, tb.PreferredHeight, availW);
            string ph = e.GetAttribute("placeholder");
            if (!string.IsNullOrEmpty(ph))
                tb.HandleCreated += (s, a) => SendMessage(tb.Handle, EM_SETCUEBANNER, IntPtr.Zero, ph);
            tb.TextChanged += (s, a) => { ctx.Form.SetText(e, tb.Text); ctx.Dispatch(e, "input"); };
            tb.Leave += (s, a) => ctx.Dispatch(e, "change");
            tb.KeyDown += (s, a) =>
            {
                if (a.KeyCode != Keys.Enter) return;
                DomElement form = FormSupport.FormOf(e);
                if (form == null) return;
                a.SuppressKeyPress = true;
                ctx.FormSubmitted(form, FirstSubmit(form));
            };
            return tb;
        }

        Control CreateTextArea(DomElement e, int availW)
        {
            Font f = GetFont(e);
            var tb = new TextBox { Font = f, Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, WordWrap = true, BorderStyle = BorderStyle.Fixed3D };
            tb.Text = ctx.Form.GetText(e, FormSupport.TextAreaDefault(e)).Replace("\r\n", "\n").Replace("\n", "\r\n");
            tb.ReadOnly = e.HasAttribute("readonly");
            tb.Enabled = !e.HasAttribute("disabled");
            Color? bg = BgOf(e);
            if (bg.HasValue) tb.BackColor = Blend(bg.Value, BackgroundUnder(e.Parent));
            int cols = Math.Max(1, AttrInt(e, "cols", 20)), rows = Math.Max(1, AttrInt(e, "rows", 2));
            tb.Size = Fit(e, Measure("0000000000", f) / 10 * cols + SystemInformation.VerticalScrollBarWidth + 6, rows * f.Height + 8, availW);
            tb.TextChanged += (s, a) => { ctx.Form.SetText(e, tb.Text); ctx.Dispatch(e, "input"); };
            tb.Leave += (s, a) => ctx.Dispatch(e, "change");
            return tb;
        }

        Control MakeCheck(DomElement e, bool radio, int availW)
        {
            bool state = ctx.Form.GetChecked(e, e.HasAttribute("checked"));
            Control c;
            if (radio)
            {
                var rb = new RadioButton { FlatStyle = FlatStyle.System, AutoSize = false, AutoCheck = false, Checked = state };
                rb.Click += (s, a) => { if (!rb.Checked) rb.Checked = true; };
                rb.CheckedChanged += (s, a) =>
                {
                    if (updatingRadio) return;
                    ctx.Form.SetChecked(e, rb.Checked);
                    if (rb.Checked) UncheckOthers(e);
                    ctx.Dispatch(e, "change");
                };
                c = rb;
            }
            else
            {
                var cb = new CheckBox { FlatStyle = FlatStyle.System, AutoSize = false, Checked = state };
                cb.CheckedChanged += (s, a) => { ctx.Form.SetChecked(e, cb.Checked); ctx.Dispatch(e, "change"); };
                c = cb;
            }
            c.Enabled = !e.HasAttribute("disabled");
            c.Size = Fit(e, Z(16), Z(16), availW);
            return c;
        }

        void UncheckOthers(DomElement e)
        {
            string name = e.GetAttribute("name");
            if (string.IsNullOrEmpty(name)) return;
            DomElement scope = FormSupport.FormOf(e) ?? ctx.Doc.Body;
            foreach (DomElement d in scope.Descendants())
            {
                if (d == e || d.TagName != "input" || FormSupport.InputType(d) != "radio" || d.GetAttribute("name") != name) continue;
                ctx.Form.SetChecked(d, false);
                Control c;
                var rb = controlsByElement.TryGetValue(d, out c) ? c as RadioButton : null;
                if (rb != null) { updatingRadio = true; rb.Checked = false; updatingRadio = false; }
            }
        }

        Control CreateSelect(DomElement e, int availW)
        {
            List<DomElement> opts = FormSupport.Options(e);
            Font f = GetFont(e);
            bool multi = e.HasAttribute("multiple");
            int size = AttrInt(e, "size", multi ? 4 : 1);
            List<int> sel = ctx.Form.GetSelection(e, FormSupport.DefaultSelection(e));
            int maxW = Z(30);
            foreach (DomElement o in opts) maxW = Math.Max(maxW, Measure(FormSupport.OptionText(o), f));
            bool enabled = !e.HasAttribute("disabled");

            if (!multi && size <= 1)
            {
                var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = f, Enabled = enabled };
                foreach (DomElement o in opts) cb.Items.Add(FormSupport.OptionText(o));
                if (sel.Count > 0 && sel[0] < cb.Items.Count) cb.SelectedIndex = sel[0];
                cb.Width = Fit(e, maxW + SystemInformation.VerticalScrollBarWidth + 12, cb.Height, availW).Width;
                cb.DropDownWidth = Math.Max(cb.Width, maxW + SystemInformation.VerticalScrollBarWidth + 8);
                cb.SelectedIndexChanged += (s, a) => { ctx.Form.SetSelection(e, new List<int> { cb.SelectedIndex }); ctx.Dispatch(e, "change"); };
                return cb;
            }
            var lb = new ListBox { Font = f, SelectionMode = multi ? SelectionMode.MultiExtended : SelectionMode.One, IntegralHeight = false, Enabled = enabled };
            foreach (DomElement o in opts) lb.Items.Add(FormSupport.OptionText(o));
            foreach (int i in sel) if (i >= 0 && i < lb.Items.Count) lb.SetSelected(i, true);
            lb.Size = Fit(e, maxW + SystemInformation.VerticalScrollBarWidth + 12, Math.Max(2, size) * lb.ItemHeight + 4, availW);
            lb.SelectedIndexChanged += (s, a) =>
            {
                var l = new List<int>();
                foreach (int i in lb.SelectedIndices) l.Add(i);
                ctx.Form.SetSelection(e, l);
                ctx.Dispatch(e, "change");
            };
            return lb;
        }

        Control CreateProgress(DomElement e, int availW)
        {
            bool isProgress = e.TagName == "progress";
            double min = isProgress ? 0 : ParseD(e.GetAttribute("min"), 0);
            double max = ParseD(e.GetAttribute("max"), 1);
            string vs = e.GetAttribute("value");
            var pb = new ProgressBar { Minimum = 0, Maximum = 1000 };
            if (isProgress && vs == null)
            {
                pb.Style = ProgressBarStyle.Marquee;
                pb.MarqueeAnimationSpeed = 30;
            }
            else
            {
                double v = ParseD(vs, 0);
                double frac = max > min ? (v - min) / (max - min) : 0;
                pb.Value = (int)Math.Max(0, Math.Min(1000, Math.Round(frac * 1000)));
            }
            pb.Size = Fit(e, Z(isProgress ? 160 : 80), Z(isProgress ? 16 : 14), availW);
            return pb;
        }

        static double ParseD(string s, double def)
        {
            double d;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : def;
        }

        Control MakeRange(DomElement e, int availW)
        {
            int min = (int)ParseD(e.GetAttribute("min"), 0), max = (int)ParseD(e.GetAttribute("max"), 100);
            if (max <= min) max = min + 100;
            string cur = ctx.Form.GetText(e, e.GetAttribute("value") ?? ((min + max) / 2).ToString());
            int val = (int)Math.Max(min, Math.Min(max, ParseD(cur, (min + max) / 2.0)));
            var tr = new TrackBar { Minimum = min, Maximum = max, Value = val, TickStyle = TickStyle.None, AutoSize = false, Enabled = !e.HasAttribute("disabled") };
            tr.Size = Fit(e, Z(129), Z(24), availW);
            tr.ValueChanged += (s, a) => ctx.Form.SetText(e, tr.Value.ToString());
            return tr;
        }

        Control MakeColor(DomElement e, int availW)
        {
            string cur = ctx.Form.GetText(e, e.GetAttribute("value") ?? "#000000");
            Color? c0 = CssValues.ParseColor(cur);
            var btn = new Button { FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, BackColor = c0 ?? Color.Black, Enabled = !e.HasAttribute("disabled") };
            btn.Size = Fit(e, Z(44), Z(24), availW);
            btn.Click += (s, a) =>
            {
                using (var dlg = new ColorDialog { Color = btn.BackColor, FullOpen = true })
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        btn.BackColor = dlg.Color;
                        ctx.Form.SetText(e, string.Format("#{0:x2}{1:x2}{2:x2}", dlg.Color.R, dlg.Color.G, dlg.Color.B));
                    }
            };
            return btn;
        }

        Control MakeFile(DomElement e, int availW)
        {
            Font f = GetFont(e);
            var host = new Panel { BackColor = Color.Transparent };
            var btn = new Button { Text = "Choose File", Font = f, FlatStyle = FlatStyle.System, UseMnemonic = false };
            btn.SetBounds(0, 0, Math.Max(Z(88), Measure("Choose File", f) + Z(20)), Math.Max(Z(23), f.Height + Z(8)));
            string none = "No file chosen";
            var lbl = new HtmlLabel { Text = ctx.Form.GetText(e, none), Font = f, ForeColor = Color.FromArgb(70, 70, 70) };
            lbl.SetBounds(btn.Right + Z(6), (btn.Height - f.Height) / 2, Math.Max(Z(100), Measure(lbl.Text, f)) + 2, f.Height);
            host.Size = new Size(lbl.Right + Z(120), btn.Height);
            host.Controls.Add(btn);
            host.Controls.Add(lbl);
            btn.Click += (s, a) =>
            {
                using (var dlg = new OpenFileDialog())
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        lbl.Text = System.IO.Path.GetFileName(dlg.FileName);
                        lbl.Width = Measure(lbl.Text, f) + 2;
                        ctx.Form.SetText(e, lbl.Text);
                    }
            };
            return host;
        }

        Control MakeDate(DomElement e, string type, int availW)
        {
            Font f = GetFont(e);
            string stateFmt = type == "date" ? "yyyy-MM-dd" : type == "time" ? "HH:mm" : "yyyy-MM-ddTHH:mm";
            var dtp = new DateTimePicker { Font = f, Enabled = !e.HasAttribute("disabled") };
            if (type == "date") dtp.Format = DateTimePickerFormat.Short;
            else if (type == "time") { dtp.Format = DateTimePickerFormat.Time; dtp.ShowUpDown = true; }
            else { dtp.Format = DateTimePickerFormat.Custom; dtp.CustomFormat = "yyyy-MM-dd HH:mm"; }
            string cur = ctx.Form.GetText(e, e.GetAttribute("value") ?? "");
            DateTime dt;
            if (DateTime.TryParseExact(cur, stateFmt, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) dtp.Value = dt;
            else if (type == "date") { dtp.ShowCheckBox = true; dtp.Checked = false; }
            EventHandler upd = (s, a) => ctx.Form.SetText(e, dtp.ShowCheckBox && !dtp.Checked ? "" : dtp.Value.ToString(stateFmt, CultureInfo.InvariantCulture));
            dtp.Width = Fit(e, Z(type == "date" ? 130 : type == "time" ? 100 : 170), dtp.Height, availW).Width;
            dtp.ValueChanged += upd;
            return dtp;
        }

        Control MakeNumber(DomElement e, int availW)
        {
            Font f = GetFont(e);
            decimal min = (decimal)ParseD(e.GetAttribute("min"), -1000000000), max = (decimal)ParseD(e.GetAttribute("max"), 1000000000);
            decimal step = (decimal)ParseD(e.GetAttribute("step"), 1);
            if (step <= 0) step = 1;
            var nud = new NumericUpDown { Font = f, Minimum = min, Maximum = max, Increment = step, Enabled = !e.HasAttribute("disabled") };
            nud.DecimalPlaces = step == Math.Floor(step) ? 0 : Math.Min(6, (decimal.GetBits(step)[3] >> 16) & 0xFF);
            string cur = ctx.Form.GetText(e, e.GetAttribute("value") ?? "");
            decimal v;
            if (decimal.TryParse(cur, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= min && v <= max) nud.Value = v;
            else nud.Text = "";
            nud.Size = Fit(e, Z(80), nud.PreferredHeight, availW);
            nud.TextChanged += (s, a) => ctx.Form.SetText(e, nud.Text);
            return nud;
        }

        // ------------------------------------------------------------------ placeholders

        Control CreatePlaceholder(DomElement e, int availW)
        {
            string tag = e.TagName;
            string src = e.GetAttribute("src") ?? e.GetAttribute("data");
            if (src == null)
                foreach (DomElement d in e.Descendants())
                    if (d.TagName == "source" && d.GetAttribute("src") != null) { src = d.GetAttribute("src"); break; }
            Size sz = Fit(e, Z(300), Z(tag == "audio" ? 32 : 150), availW);
            var p = new BoxPanel { BackColor = Color.FromArgb(244, 244, 244), Size = sz };
            p.Borders = new[] { 1, 1, 1, 1 };
            p.BorderStyles = new[] { "solid", "solid", "solid", "solid" };
            p.BorderColors = new[] { Color.Silver, Color.Silver, Color.Silver, Color.Silver };
            Font f = Fonts.Get("Segoe UI", 12 * zoom, FontStyle.Regular);
            string text = "[" + tag + (src != null ? ": " + src : "") + "]";
            var lbl = new HtmlLabel { Text = text, Font = f, ForeColor = Color.Gray };
            int tw = Math.Min(Measure(text, f) + 2, Math.Max(10, sz.Width - 8));
            lbl.SetBounds(Math.Max(2, (sz.Width - tw) / 2), Math.Max(2, (sz.Height - f.Height) / 2), tw, f.Height);
            p.Controls.Add(lbl);
            Uri uri;
            if (src != null && TryResolve(src, out uri) && (tag == "iframe" || tag == "object" || tag == "embed"))
            {
                p.Cursor = Cursors.Hand;
                lbl.Cursor = Cursors.Hand;
                EventHandler go = (s, a) => ctx.LinkClicked(e, uri, Control.ModifierKeys);
                p.Click += go;
                lbl.Click += go;
            }
            return p;
        }

        Control CreateSvgSpace(DomElement e, int availW)
        {
            return new SvgPanel(e) { Size = Fit(e, Z(24), Z(24), availW) };
        }
    }
}
