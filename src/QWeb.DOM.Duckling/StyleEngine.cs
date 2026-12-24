using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace QWeb.DOM.Duckling
{
    /// <summary>CSS cascade and computed style engine.</summary>
    public sealed class StyleEngine
    {
        private StyleEngine() { }
        private const int OriginUA = 1, OriginHint = 2, OriginAuthor = 3, OriginInline = 4;
        private static readonly string[] Sides = { "top", "right", "bottom", "left" };
        private static readonly HashSet<string> Inherited = new HashSet<string>(new[] { "color", "font-family", "font-style", "font-weight", "line-height", "text-align", "text-decoration", "visibility", "white-space", "list-style-type", "cursor", "text-transform", "border-collapse", "border-spacing", "direction" }, StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> KeywordProps = new HashSet<string>(new[] { "display", "float", "text-align", "visibility", "white-space", "text-transform", "vertical-align", "overflow", "overflow-x", "overflow-y", "position", "list-style-type", "box-sizing", "flex-direction", "justify-content", "border-collapse", "clear", "font-style", "cursor", "background-repeat", "background-size", "text-decoration" }, StringComparer.OrdinalIgnoreCase);
        private static readonly string UaCss = string.Join("\n", new[] {
            "head,link,meta,script,style,title,base,template,datalist,noembed,noscript,area,param,source,track,colgroup,col,[hidden]{display:none}",
            "html,body{display:block}", "body{margin:8px}",
            "address,article,aside,blockquote,center,dd,details,dialog,dir,div,dl,dt,fieldset,figcaption,figure,footer,form,h1,h2,h3,h4,h5,h6,header,hgroup,hr,main,menu,nav,ol,p,pre,section,summary,ul,legend,noscript,optgroup{display:block}",
            "li{display:list-item}", "table{display:table;border-spacing:2px}",
            "thead{display:table-header-group}tbody{display:table-row-group}tfoot{display:table-footer-group}",
            "tr{display:table-row}td,th{display:table-cell;padding:1px}caption{display:table-caption}",
            "img,button,input,select,textarea,progress,meter,video,audio,canvas,iframe,object,embed,svg{display:inline-block}",
            "input[type=hidden]{display:none}",
            "h1{font-size:2em;margin:.67em 0;font-weight:bold}h2{font-size:1.5em;margin:.83em 0;font-weight:bold}",
            "h3{font-size:1.17em;margin:1em 0;font-weight:bold}h4{margin:1.33em 0;font-weight:bold}",
            "h5{font-size:.83em;margin:1.67em 0;font-weight:bold}h6{font-size:.67em;margin:2.33em 0;font-weight:bold}",
            "p,dl,menu{margin:1em 0}ul,ol{margin:1em 0;padding-left:40px}ul ul,ul ol,ol ul,ol ol{margin:0}",
            "dd{margin-left:40px}blockquote,figure{margin:1em 40px}",
            "pre,code,kbd,samp,tt{font-family:Consolas,'Courier New',monospace;font-size:13px}",
            "pre{white-space:pre;margin:1em 0}hr{margin:8px 0}", "a[href]{color:#0000ee;text-decoration:underline;cursor:pointer}",
            "b,strong,th{font-weight:bold}th{text-align:center}", "i,em,cite,var,dfn,address{font-style:italic}",
            "u,ins{text-decoration:underline}s,strike,del{text-decoration:line-through}",
            "small{font-size:smaller}big{font-size:larger}sub,sup{font-size:smaller}mark{background-color:#ff0;color:#000}",
            "center{text-align:center}", "ul{list-style-type:disc}ul ul{list-style-type:circle}ul ul ul{list-style-type:square}ol{list-style-type:decimal}",
            "fieldset{margin:0 2px;padding:.35em .75em .625em;border:2px groove #c0c0c0}legend{padding:0 2px}",
            "button,input,select,textarea{font:13.333px 'Segoe UI',Tahoma,Arial,sans-serif}"
        });
        private static readonly CssStylesheet UaSheet = CssParser.Parse(UaCss);

        private sealed class Entry { public ComplexSelector Selector; public CssRule Rule; public int Origin; public long Seq; }
        private sealed class RuleIndex
        {
            public readonly Dictionary<string, List<Entry>> ById = new Dictionary<string, List<Entry>>();
            public readonly Dictionary<string, List<Entry>> ByClass = new Dictionary<string, List<Entry>>();
            public readonly Dictionary<string, List<Entry>> ByTag = new Dictionary<string, List<Entry>>();
            public readonly List<Entry> Universal = new List<Entry>();
            private static void Put(Dictionary<string, List<Entry>> map, string key, Entry entry)
            {
                List<Entry> list;
                if (!map.TryGetValue(key, out list)) map[key] = list = new List<Entry>();
                list.Add(entry);
            }
            public void AddSheet(CssStylesheet sheet, int origin, int sheetIndex)
            {
                foreach (CssRule rule in sheet.Rules)
                    foreach (ComplexSelector selector in rule.Selectors)
                    {
                        var entry = new Entry { Selector = selector, Rule = rule, Origin = origin, Seq = (long)sheetIndex * 10000000L + rule.Order };
                        CompoundSelector last = selector.Compounds[selector.Compounds.Count - 1];
                        if (last.NeverMatches) continue;
                        if (last.Id != null) Put(ById, last.Id, entry);
                        else if (last.Classes.Count > 0) Put(ByClass, last.Classes[0], entry);
                        else if (last.Tag != null) Put(ByTag, last.Tag, entry);
                        else Universal.Add(entry);
                    }
            }
            public void Collect(DomElement element, List<Entry> result)
            {
                List<Entry> list; string id = element.GetAttribute("id");
                if (id != null && ById.TryGetValue(id, out list)) result.AddRange(list);
                string classes = element.GetAttribute("class");
                if (classes != null)
                    foreach (string name in classes.Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                        if (ByClass.TryGetValue(name, out list)) result.AddRange(list);
                if (ByTag.TryGetValue(element.TagName, out list)) result.AddRange(list);
                result.AddRange(Universal);
            }
        }
        private sealed class Weighted { public CssDeclaration Decl; public int Origin, Spec, Idx; public long Seq; }
        private static int CompareWeighted(Weighted a, Weighted b)
        {
            int compare = a.Decl.Important.CompareTo(b.Decl.Important); if (compare != 0) return compare;
            compare = a.Origin.CompareTo(b.Origin); if (compare != 0) return compare;
            compare = a.Spec.CompareTo(b.Spec); if (compare != 0) return compare;
            compare = a.Seq.CompareTo(b.Seq); return compare != 0 ? compare : a.Idx.CompareTo(b.Idx);
        }

        public static void Apply(DomDocument doc, IList<CssStylesheet> authorSheets)
        {
            var index = new RuleIndex(); index.AddSheet(UaSheet, OriginUA, 0); int sheetIndex = 1;
            if (authorSheets != null) foreach (CssStylesheet sheet in authorSheets) { if (sheet != null) index.AddSheet(sheet, OriginAuthor, sheetIndex); sheetIndex++; }
            var initial = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "font-size", "16px" }, { "color", "#000000" }, { "font-family", "'Times New Roman', serif" },
                { "font-weight", "normal" }, { "font-style", "normal" }, { "text-align", "left" }, { "line-height", "normal" },
                { "white-space", "normal" }, { "visibility", "visible" }, { "list-style-type", "disc" }
            };
            doc.Root.Style = initial;
            foreach (DomNode child in doc.Root.Children) { var element = child as DomElement; if (element != null) ComputeNode(element, initial, index, 0); }
        }

        private static void ComputeNode(DomElement element, Dictionary<string, string> parent, RuleIndex index, int depth)
        {
            var style = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> item in parent)
                if (Inherited.Contains(item.Key) || item.Key.StartsWith("--", StringComparison.Ordinal)) style[item.Key] = item.Value;
            if (depth > 400) { style["font-size"] = parent["font-size"]; element.Style = style; return; }
            var candidates = new List<Entry>(); index.Collect(element, candidates);
            var matched = new List<Weighted>();
            foreach (Entry entry in candidates)
                if (MatchesComplex(entry.Selector, element))
                {
                    int declarationIndex = 0;
                    foreach (CssDeclaration declaration in entry.Rule.Declarations)
                        matched.Add(new Weighted { Decl = declaration, Origin = entry.Origin, Spec = entry.Selector.Specificity, Seq = entry.Seq, Idx = declarationIndex++ });
                }
            int hintIndex = 0;
            foreach (CssDeclaration declaration in Hints(element)) matched.Add(new Weighted { Decl = declaration, Origin = OriginHint, Spec = 0, Seq = 0, Idx = hintIndex++ });
            string inline = element.GetAttribute("style");
            if (inline != null)
            {
                int inlineIndex = 0;
                foreach (CssDeclaration declaration in CssParser.ParseDeclarations(inline)) matched.Add(new Weighted { Decl = declaration, Origin = OriginInline, Spec = 0, Seq = 0, Idx = inlineIndex++ });
            }
            matched.Sort(CompareWeighted);
            foreach (Weighted item in matched) if (item.Decl.Name.StartsWith("--", StringComparison.Ordinal)) style[item.Decl.Name] = item.Decl.Value;
            foreach (Weighted item in matched)
            {
                if (item.Decl.Name.StartsWith("--", StringComparison.Ordinal)) continue;
                string value = ResolveVars(item.Decl.Value, style);
                if (value != null) SetProp(style, item.Decl.Name, value, parent);
            }
            if (!style.ContainsKey("font-size")) style["font-size"] = parent["font-size"];
            element.Style = style;
            foreach (DomNode child in element.Children) { var nested = child as DomElement; if (nested != null) ComputeNode(nested, style, index, depth + 1); }
        }

        public static bool MatchesSelector(string selector, DomElement element)
        {
            if (string.IsNullOrWhiteSpace(selector) || element == null) return false;
            foreach (ComplexSelector parsed in CssParser.ParseSelectorList(selector)) if (parsed.Compounds.Count > 0 && MatchesComplex(parsed, element)) return true;
            return false;
        }
        public static bool MatchesParsed(ComplexSelector selector, DomElement element) { return selector != null && selector.Compounds.Count > 0 && MatchesComplex(selector, element); }
        private static bool MatchesComplex(ComplexSelector selector, DomElement element) { return MatchFrom(selector, selector.Compounds.Count - 1, element); }
        private static bool MatchFrom(ComplexSelector selector, int i, DomElement element)
        {
            if (!MatchesCompound(selector.Compounds[i], element)) return false;
            if (i == 0) return true;
            char relation = selector.Combinators[i];
            if (relation == '>') return element.Parent != null && MatchFrom(selector, i - 1, element.Parent);
            if (relation == '+') { DomElement previous = PrevElement(element); return previous != null && MatchFrom(selector, i - 1, previous); }
            if (relation == '~')
            {
                DomElement sibling = PrevElement(element);
                while (sibling != null) { if (MatchFrom(selector, i - 1, sibling)) return true; sibling = PrevElement(sibling); }
                return false;
            }
            DomElement ancestor = element.Parent;
            while (ancestor != null) { if (MatchFrom(selector, i - 1, ancestor)) return true; ancestor = ancestor.Parent; }
            return false;
        }
        private static DomElement PrevElement(DomElement element)
        {
            DomElement parent = element.Parent; if (parent == null) return null;
            DomElement previous = null;
            foreach (DomNode node in parent.Children) { if (node == element) return previous; var child = node as DomElement; if (child != null) previous = child; }
            return null;
        }
        private static bool MatchesCompound(CompoundSelector selector, DomElement element)
        {
            if (selector.NeverMatches) return false;
            if (selector.Tag != null && !string.Equals(selector.Tag, element.TagName, StringComparison.Ordinal)) return false;
            if (selector.Id != null && !string.Equals(selector.Id, element.GetAttribute("id"), StringComparison.Ordinal)) return false;
            foreach (string name in selector.Classes) if (!element.HasClass(name)) return false;
            foreach (AttrSelector attr in selector.Attrs) if (!MatchAttr(attr, element)) return false;
            foreach (string pseudo in selector.Pseudos) if (!MatchPseudo(pseudo, element)) return false;
            foreach (CompoundSelector not in selector.Nots) if (MatchesCompound(not, element)) return false;
            return true;
        }
        private static bool MatchAttr(AttrSelector selector, DomElement element)
        {
            string value = element.GetAttribute(selector.Name); if (value == null) return false;
            if (selector.Op == "") return true;
            string target = selector.Value;
            if (selector.IgnoreCase) { value = value.ToLowerInvariant(); target = target.ToLowerInvariant(); }
            switch (selector.Op)
            {
                case "=": return value == target;
                case "~=": return Array.IndexOf(value.Split(' '), target) >= 0;
                case "|=": return value == target || value.StartsWith(target + "-", StringComparison.Ordinal);
                case "^=": return target.Length > 0 && value.StartsWith(target, StringComparison.Ordinal);
                case "$=": return target.Length > 0 && value.EndsWith(target, StringComparison.Ordinal);
                case "*=": return target.Length > 0 && value.IndexOf(target, StringComparison.Ordinal) >= 0;
            }
            return false;
        }
        private static int ElementIndex(DomElement element, out int total)
        {
            DomElement parent = element.Parent; int index = 0; total = 0; if (parent == null) return 1;
            foreach (DomNode node in parent.Children) { var child = node as DomElement; if (child == null) continue; total++; if (child == element) index = total; }
            return index;
        }
        private static bool NthMatches(string argument, int position)
        {
            string value = argument.Replace(" ", "");
            if (value == "odd") return position % 2 == 1;
            if (value == "even") return position % 2 == 0;
            int number; if (int.TryParse(value, out number)) return position == number;
            Match match = Regex.Match(value, "^([+-]?\\d*)n([+-]\\d+)?$"); if (!match.Success) return false;
            string aText = match.Groups[1].Value;
            int a = aText == "" || aText == "+" ? 1 : aText == "-" ? -1 : int.Parse(aText);
            int b = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : 0;
            if (a == 0) return position == b;
            int delta = position - b; return delta % a == 0 && delta / a >= 0;
        }
        private static bool MatchPseudo(string pseudo, DomElement element)
        {
            int total;
            switch (pseudo)
            {
                case "link": case "any-link": return (element.TagName == "a" || element.TagName == "area") && element.HasAttribute("href");
                case "root": return element.TagName == "html";
                case "first-child": return ElementIndex(element, out total) == 1;
                case "last-child": return ElementIndex(element, out total) == total;
                case "only-child": ElementIndex(element, out total); return total == 1;
                case "empty": return element.Children.Count == 0;
                case "checked": return element.HasAttribute("checked") || element.HasAttribute("selected");
                case "disabled": return element.HasAttribute("disabled");
                case "enabled": return !element.HasAttribute("disabled");
            }
            if (pseudo.StartsWith("nth-child(", StringComparison.Ordinal)) return NthMatches(pseudo.Substring(10, pseudo.Length - 11), ElementIndex(element, out total));
            if (pseudo.StartsWith("nth-last-child(", StringComparison.Ordinal)) { int index = ElementIndex(element, out total); return NthMatches(pseudo.Substring(15, pseudo.Length - 16), total - index + 1); }
            return false;
        }

        private static readonly Regex VarRe = new Regex("var\\(\\s*(--[\\w-]+)\\s*(?:,\\s*([^)]*))?\\)", RegexOptions.Compiled);
        private static string ResolveVars(string value, Dictionary<string, string> style)
        {
            if (value.IndexOf("var(", StringComparison.Ordinal) < 0) return value;
            string result = value;
            for (int pass = 0; pass <= 4; pass++)
            {
                bool failed = false;
                result = VarRe.Replace(result, match => { string resolved; if (style.TryGetValue(match.Groups[1].Value, out resolved)) return resolved; if (match.Groups[2].Success) return match.Groups[2].Value.Trim(); failed = true; return ""; });
                if (failed) return null;
                if (result.IndexOf("var(", StringComparison.Ordinal) < 0) break;
            }
            return result;
        }
        private static CssDeclaration Decl(string name, string value) { return new CssDeclaration { Name = name, Value = value }; }
        private static string DimensionValue(string value)
        {
            if (value == null) return null; string text = value.Trim(); if (text.Length == 0) return null;
            if (text.EndsWith("%", StringComparison.Ordinal)) return text;
            float number; return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) ? text + "px" : null;
        }
        private static DomElement AncestorTable(DomElement element)
        {
            DomElement parent = element.Parent; while (parent != null) { if (parent.TagName == "table") return parent; parent = parent.Parent; }
            return null;
        }
        private static List<CssDeclaration> Hints(DomElement element)
        {
            var list = new List<CssDeclaration>(); string tag = element.TagName, value = element.GetAttribute("bgcolor");
            if (value != null && (tag == "body" || tag == "table" || tag == "tr" || tag == "td" || tag == "th")) list.Add(Decl("background-color", Regex.IsMatch(value, "^[0-9a-fA-F]{6}$") ? "#" + value : value));
            if (tag == "body" && element.GetAttribute("text") != null) list.Add(Decl("color", element.GetAttribute("text")));
            if (tag == "font")
            {
                if (element.GetAttribute("color") != null) list.Add(Decl("color", element.GetAttribute("color")));
                if (element.GetAttribute("face") != null) list.Add(Decl("font-family", element.GetAttribute("face")));
                string size = element.GetAttribute("size"); int n;
                if (size != null)
                {
                    int[] sizes = { 10, 13, 16, 18, 24, 32, 48 }; bool relative = size.StartsWith("+") || size.StartsWith("-");
                    if (int.TryParse(size.Trim(), out n)) { int level = Math.Max(1, Math.Min(7, relative ? 3 + n : n)); list.Add(Decl("font-size", sizes[level - 1] + "px")); }
                }
            }
            string align = element.GetAttribute("align");
            if (align != null)
            {
                align = align.ToLowerInvariant();
                if (new[] { "div", "p", "h1", "h2", "h3", "h4", "h5", "h6", "td", "th", "tr", "tbody", "thead", "tfoot", "caption" }.Contains(tag))
                { if (align == "center" || align == "left" || align == "right") list.Add(Decl("text-align", align)); }
                else if (tag == "table" && align == "center") { list.Add(Decl("margin-left", "auto")); list.Add(Decl("margin-right", "auto")); }
            }
            if (element.GetAttribute("valign") != null) list.Add(Decl("vertical-align", element.GetAttribute("valign").ToLowerInvariant()));
            if (new[] { "img", "table", "td", "th", "hr", "iframe", "canvas", "video", "object", "embed", "svg" }.Contains(tag))
            { string width = DimensionValue(element.GetAttribute("width")), height = DimensionValue(element.GetAttribute("height")); if (width != null) list.Add(Decl("width", width)); if (height != null) list.Add(Decl("height", height)); }
            if (element.HasAttribute("nowrap") && (tag == "td" || tag == "th")) list.Add(Decl("white-space", "nowrap"));
            if (tag == "table") { int border; if (int.TryParse(element.GetAttribute("border"), out border) && border > 0) list.Add(Decl("border", border + "px outset gray")); }
            else if (tag == "td" || tag == "th")
            {
                DomElement table = AncestorTable(element); if (table != null)
                { int border, padding; if (int.TryParse(table.GetAttribute("border"), out border) && border > 0) list.Add(Decl("border", "1px inset gray")); if (int.TryParse(table.GetAttribute("cellpadding"), out padding)) list.Add(Decl("padding", padding + "px")); }
            }
            return list;
        }
        private static float ParsePx(string value, float fallback)
        {
            float number; return value != null && float.TryParse(value.Replace("px", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out number) ? number : fallback;
        }
        private static void Box4(Dictionary<string, string> style, string format, string value)
        {
            List<string> parts = CssParser.SplitWhitespace(value); if (parts.Count == 0) return;
            string top = parts[0], right = parts.Count > 1 ? parts[1] : top, bottom = parts.Count > 2 ? parts[2] : top, left = parts.Count > 3 ? parts[3] : right;
            style[string.Format(format, "top")] = top; style[string.Format(format, "right")] = right; style[string.Format(format, "bottom")] = bottom; style[string.Format(format, "left")] = left;
        }
        private static bool IsBorderStyle(string value) { return new[] { "none", "hidden", "solid", "dashed", "dotted", "double", "groove", "ridge", "inset", "outset" }.Contains(value); }
        private static bool IsBorderWidth(string value) { return value == "thin" || value == "medium" || value == "thick" || value.Length > 0 && (char.IsDigit(value[0]) || value[0] == '.'); }
        private static void SetBorderSide(Dictionary<string, string> style, string side, string value)
        {
            string width = null, borderStyle = null, color = null;
            foreach (string token in CssParser.SplitWhitespace(value))
            {
                string lower = token.ToLowerInvariant(); if (IsBorderStyle(lower)) borderStyle = lower; else if (IsBorderWidth(lower)) width = lower; else color = token;
            }
            style["border-" + side + "-width"] = width ?? "medium"; style["border-" + side + "-style"] = borderStyle ?? "none"; style["border-" + side + "-color"] = color ?? "currentcolor";
        }
        private static void SetProp(Dictionary<string, string> style, string name, string value, Dictionary<string, string> parent)
        {
            name = name.ToLowerInvariant(); value = value.Trim(); if (value.Length == 0) return; string lower = value.ToLowerInvariant();
            if (lower == "inherit") { string parentValue; if (parent.TryGetValue(name, out parentValue)) style[name] = parentValue; else style.Remove(name); return; }
            if (lower == "initial" || lower == "unset") { style.Remove(name); return; }
            switch (name)
            {
                case "margin": Box4(style, "margin-{0}", value); break;
                case "padding": Box4(style, "padding-{0}", value); break;
                case "border-width": Box4(style, "border-{0}-width", value); break;
                case "border-style": Box4(style, "border-{0}-style", lower); break;
                case "border-color": Box4(style, "border-{0}-color", value); break;
                case "border": foreach (string side in Sides) SetBorderSide(style, side, value); break;
                case "border-top": case "border-right": case "border-bottom": case "border-left": SetBorderSide(style, name.Substring(7), value); break;
                case "border-radius": style["border-radius"] = CssParser.SplitWhitespace(value)[0]; break;
                case "background":
                    string color = null, image = "none", repeat = "repeat";
                    foreach (string token in CssParser.SplitWhitespace(value))
                    {
                        string item = token.ToLowerInvariant();
                        if (item.StartsWith("url(", StringComparison.Ordinal) || item.Contains("gradient(")) image = token;
                        else if (item == "no-repeat" || item == "repeat-x" || item == "repeat-y" || item == "repeat") repeat = item;
                        else if (item == "cover" || item == "contain") style["background-size"] = item;
                        else if (item == "currentcolor" || CssValues.ParseColor(item).HasValue) color = token;
                    }
                    style["background-color"] = color ?? "transparent"; style["background-image"] = image; style["background-repeat"] = repeat; break;
                case "background-image": style[name] = value; break;
                case "font":
                    string fontStyle = "normal", fontWeight = "normal"; List<string> tokens = CssParser.SplitWhitespace(value);
                    for (int i = 0; i < tokens.Count; i++)
                    {
                        string token = tokens[i].ToLowerInvariant();
                        if (token == "italic" || token == "oblique") fontStyle = "italic";
                        else if (token == "bold" || token == "bolder") fontWeight = "bold";
                        else if (token == "normal" || token == "small-caps" || token == "lighter") { }
                        else
                        {
                            int weight; if (int.TryParse(token, out weight) && weight >= 100 && weight <= 900) { fontWeight = weight >= 600 ? "bold" : "normal"; continue; }
                            int slash = token.IndexOf('/'); string size = slash > 0 ? token.Substring(0, slash) : token;
                            if (slash > 0 && slash < token.Length - 1) style["line-height"] = token.Substring(slash + 1);
                            style["font-style"] = fontStyle; style["font-weight"] = fontWeight; SetProp(style, "font-size", size, parent);
                            if (i + 1 < tokens.Count) style["font-family"] = string.Join(" ", tokens.Skip(i + 1)); return;
                        }
                    }
                    break;
                case "font-size": style[name] = ResolveFontSizeString(value, parent); break;
                case "font-weight":
                    int numericWeight;
                    if (lower == "bold" || lower == "bolder") style[name] = "bold";
                    else if (lower == "normal" || lower == "lighter") style[name] = "normal";
                    else if (int.TryParse(lower, out numericWeight)) style[name] = numericWeight >= 600 ? "bold" : "normal";
                    break;
                case "font-style": style[name] = lower == "oblique" ? "italic" : lower; break;
                case "text-decoration": case "text-decoration-line": style["text-decoration"] = lower; break;
                case "list-style":
                    foreach (string token in CssParser.SplitWhitespace(lower))
                        if (new[] { "none", "disc", "circle", "square", "decimal", "lower-alpha", "upper-alpha", "lower-roman", "upper-roman", "decimal-leading-zero", "lower-latin", "upper-latin" }.Contains(token)) style["list-style-type"] = token;
                    break;
                case "overflow": style["overflow"] = lower; break;
                default: if (KeywordProps.Contains(name) || name.EndsWith("-style", StringComparison.Ordinal)) style[name] = lower; else style[name] = value; break;
            }
        }
        private static string ResolveFontSizeString(string value, Dictionary<string, string> parent)
        {
            float parentPx = ParsePx(parent["font-size"], 16); float px = CssValues.ResolveFontSize(value, parentPx);
            return px.ToString("0.##", CultureInfo.InvariantCulture) + "px";
        }
    }
}
