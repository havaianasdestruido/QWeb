using NativeBrowser.Core;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net;

namespace NativeBrowser.Browsing
{
    // Node IDs keep JavaScript wrappers stable without exposing CLR objects.
    sealed class ScriptDom
    {
        readonly List<DomNode> nodes = new List<DomNode>();
        readonly Dictionary<DomNode, int> ids = new Dictionary<DomNode, int>();
        readonly DomDocument doc;
        readonly FormState form;
        readonly Action changed;
        readonly Action<DomElement> focus;
        readonly Action titleChanged;
        readonly Func<DomElement, Rectangle> geometry;
        readonly CanvasStore canvases = new CanvasStore();
        readonly Dictionary<DomElement, Uri> documentUrls = new Dictionary<DomElement, Uri>();
        readonly Dictionary<DomElement, DomElement> shadowRoots = new Dictionary<DomElement, DomElement>();
        readonly HashSet<DomElement> closedShadowRoots = new HashSet<DomElement>();
        public Image CanvasImage(DomElement element) => canvases.Image(element);
        public void Dispose() => canvases.Dispose();

        public ScriptDom(DomDocument doc, FormState form, Action changed, Action<DomElement> focus, Action titleChanged,
            Func<DomElement, Rectangle> geometry)
        {
            this.doc = doc;
            this.form = form;
            this.changed = changed;
            this.focus = focus;
            this.titleChanged = titleChanged;
            this.geometry = geometry;
            Id(doc.Root);
        }

        int Id(DomNode node)
        {
            if (node == null) return -1;
            int id;
            if (!ids.TryGetValue(node, out id))
            {
                id = nodes.Count;
                nodes.Add(node);
                ids.Add(node, id);
            }
            return id;
        }

        public int NodeId(DomElement element) { return Id(element); }

        string Children(DomElement el) { return string.Join(",", el.Children.Select(n => Id(n))); }

        static string Html(DomNode node)
        {
            var text = node as DomText;
            if (text != null) return WebUtility.HtmlEncode(text.Data);
            var el = (DomElement)node;
            string attrs = string.Concat(el.Attributes.Select(a => " " + a.Key + "=\"" + WebUtility.HtmlEncode(a.Value) + "\""));
            string start = "<" + el.TagName + attrs + ">";
            if (" area base br col embed hr img input link meta param source track wbr ".Contains(" " + el.TagName + " ")) return start;
            return start + string.Concat(el.Children.Select(Html)) + "</" + el.TagName + ">";
        }

        static void Clear(DomElement el)
        {
            foreach (DomNode child in el.Children) child.Parent = null;
            el.Children.Clear();
        }

        static DomNode Clone(DomNode node, bool deep)
        {
            if (node is DomText text) return new DomText(text.Data);
            var source = node as DomElement;
            if (source == null) return null;
            var copy = new DomElement(source.TagName);
            foreach (var attr in source.Attributes) copy.Attributes[attr.Key] = attr.Value;
            if (deep)
                foreach (DomNode child in source.Children) copy.AppendChild(Clone(child, true));
            return copy;
        }

        public string Call(string op, int id, string a, string b)
        {
            DomNode node = id >= 0 && id < nodes.Count ? nodes[id] : null;
            var el = node as DomElement;
            switch (op)
            {
                case "html": return Id(doc.Html).ToString();
                case "head": return Id(doc.Head).ToString();
                case "body": return Id(doc.Body).ToString();
                case "create": return Id(new DomElement(a)).ToString();
                case "fragment": return Id(new DomElement("#document-fragment")).ToString();
                case "shadowRoot":
                    if (el == null) return "-1";
                    if (!shadowRoots.TryGetValue(el, out DomElement shadow))
                    {
                        shadow = new DomElement("#shadow-root");
                        shadowRoots[el] = shadow;
                        shadow.Parent = el;
                        if (b == "closed") closedShadowRoots.Add(el);
                    }
                    return Id(shadow).ToString();
                case "shadowHost":
                    foreach (var pair in shadowRoots)
                        if (pair.Value == el) return Id(pair.Key).ToString();
                    return "-1";
                case "shadowMode":
                    foreach (var pair in shadowRoots)
                        if (pair.Value == el) return closedShadowRoots.Contains(pair.Key) ? "closed" : "open";
                    return "open";
                case "newDocument":
                    var newDoc = new DomElement("#document");
                    var html = new DomElement("html"); var head = new DomElement("head"); var body = new DomElement("body");
                    newDoc.AppendChild(html); html.AppendChild(head); html.AppendChild(body);
                    if (!string.IsNullOrEmpty(a)) { var titleEl = new DomElement("title"); titleEl.AppendChild(new DomText(a)); head.AppendChild(titleEl); }
                    documentUrls[newDoc] = doc.BaseUri;
                    return Id(newDoc).ToString();
                case "documentUrl": return el != null && documentUrls.TryGetValue(el, out Uri documentUrl) ? documentUrl.AbsoluteUri : doc.BaseUri?.AbsoluteUri ?? "about:blank";
                case "newElementNs":
                    var qualified = a.Split(':');
                    var made = new DomElement(qualified[qualified.Length - 1]);
                    if (el != null && a.StartsWith("svg:", StringComparison.OrdinalIgnoreCase)) made.Style["svg-namespace"] = "true";
                    return Id(made).ToString();
                case "docHtml": return Id(el?.FirstDescendant("html")).ToString();
                case "docHead": return Id(el?.FirstDescendant("head")).ToString();
                case "docBody": return Id(el?.FirstDescendant("body")).ToString();
                case "text": return Id(new DomText(a)).ToString();
                case "comment":
                    var comment = new DomElement("#comment"); comment.AppendChild(new DomText(a)); return Id(comment).ToString();
                case "clone": return node == null ? "-1" : Id(Clone(node, a == "true")).ToString();
                case "type": return node is DomText ? "3" : el?.TagName == "#comment" ? "8" : node == doc.Root || el?.TagName == "#document" ? "9" : el?.TagName == "#document-fragment" || el?.TagName == "#shadow-root" ? "11" : "1";
                case "namespace":
                    for (DomElement p = el; p != null; p = p.Parent)
                        if (p.TagName == "svg") return "svg";
                    return "html";
                case "rect":
                    Rectangle rect = el == null || geometry == null ? Rectangle.Empty : geometry(el);
                    return string.Join(",", new[] { rect.X, rect.Y, rect.Width, rect.Height }.Select(n => n.ToString(CultureInfo.InvariantCulture)));
                case "canvas":
                    if (el == null) return "";
                    string result = canvases.Call(el, a, b);
                    if (a == "fillRect" || a == "strokeRect" || a == "clearRect" || a == "fillText") changed();
                    return result;
                case "tag": return el == null ? "" : el.TagName.ToUpperInvariant();
                case "parent":
                    if (el?.TagName == "#shadow-root") { foreach (var pair in shadowRoots) if (pair.Value == el) return Id(pair.Key).ToString(); }
                    return Id(node?.Parent).ToString();
                case "children": return el == null ? "" : Children(el);
                case "byId":
                    return Id(doc.GetElementById(a)).ToString();
                case "query":
                    if (el == null || string.IsNullOrWhiteSpace(a)) return "";
                    var selectors = CssParser.ParseSelectorList(a);
                    return string.Join(",", el.Descendants()
                        .Where(e => selectors.Any(s => StyleEngine.MatchesParsed(s, e))).Select(e => Id(e)));
                case "matches": return StyleEngine.MatchesSelector(a, el) ? "true" : "false";
                case "get": return el?.GetAttribute(a);
                case "focus": if (el != null) focus?.Invoke(el); break;
                case "style": return el != null && el.Style.ContainsKey(a) ? el.Style[a] : "";
                case "attrs": return el == null ? "" : string.Join(",", el.Attributes.Keys);
                case "set":
                    if (el != null) { el.Attributes[a.ToLowerInvariant()] = b; changed(); }
                    break;
                case "unset":
                    if (el != null && el.Attributes.Remove(a)) changed();
                    break;
                case "content":
                    return node is DomText ? ((DomText)node).Data : el?.TextContent() ?? "";
                case "contentSet":
                    if (node is DomText) ((DomText)node).Data = a;
                    else if (el != null) { Clear(el); el.AppendChild(new DomText(a)); }
                    changed();
                    break;
                case "inner": return el == null ? "" : string.Concat(el.Children.Select(Html));
                case "innerSet":
                    if (el != null)
                    {
                        var parsed = HtmlParser.Parse("<body>" + a + "</body>");
                        Clear(el);
                        foreach (DomNode child in parsed.Body.Children.ToArray()) el.AppendChild(child);
                        changed();
                    }
                    break;
                case "insert":
                    int childId;
                    if (el == null || !int.TryParse(a, out childId) || childId < 0 || childId >= nodes.Count) break;
                    DomNode childNode = nodes[childId];
                    if (b == a) break;
                    for (DomElement p = el; p != null; p = p.Parent) if (p == childNode) return "false";
                    if (childNode is DomElement fragment && fragment.TagName == "#document-fragment")
                    {
                        int fragmentBefore;
                        int fragmentPos = int.TryParse(b, out fragmentBefore) && fragmentBefore >= 0 && fragmentBefore < nodes.Count
                            ? el.Children.IndexOf(nodes[fragmentBefore]) : -1;
                        foreach (DomNode item in fragment.Children.ToArray())
                        {
                            fragment.Children.Remove(item);
                            item.Parent = el;
                            if (fragmentPos < 0) el.Children.Add(item); else el.Children.Insert(fragmentPos++, item);
                        }
                        changed();
                        break;
                    }
                    if (childNode.Parent != null) childNode.Parent.Children.Remove(childNode);
                    int before;
                    int pos = int.TryParse(b, out before) && before >= 0 && before < nodes.Count
                        ? el.Children.IndexOf(nodes[before]) : -1;
                    childNode.Parent = el;
                    if (pos < 0) el.Children.Add(childNode); else el.Children.Insert(pos, childNode);
                    changed();
                    break;
                case "remove":
                    if (node?.Parent != null) { node.Parent.Children.Remove(node); node.Parent = null; changed(); }
                    break;
                case "value":
                    if (el == null) return "";
                    if (el.TagName == "select")
                    {
                        var options = FormSupport.Options(el);
                        var selected = form.GetSelection(el, FormSupport.DefaultSelection(el));
                        return selected.Count > 0 && selected[0] >= 0 && selected[0] < options.Count
                            ? FormSupport.OptionValue(options[selected[0]]) : "";
                    }
                    return form.GetText(el, el.GetAttribute("value") ?? (el.TagName == "textarea" ? el.TextContent() : ""));
                case "valueSet":
                    if (el != null)
                    {
                        if (el.TagName == "select")
                        {
                            var opts = FormSupport.Options(el);
                            int index = opts.FindIndex(o => FormSupport.OptionValue(o) == a);
                            form.SetSelection(el, index < 0 ? new List<int>() : new List<int> { index });
                        }
                        else form.SetText(el, a);
                        changed();
                    }
                    break;
                case "selectedIndex":
                    if (el == null) return "-1";
                    var selection = form.GetSelection(el, FormSupport.DefaultSelection(el));
                    return selection.Count == 0 ? "-1" : selection[0].ToString();
                case "selectedIndexSet":
                    int selectedIndex;
                    if (el != null && int.TryParse(a, out selectedIndex))
                    {
                        form.SetSelection(el, selectedIndex >= 0 && selectedIndex < FormSupport.Options(el).Count
                            ? new List<int> { selectedIndex } : new List<int>());
                        changed();
                    }
                    break;
                case "checked": return el != null && form.GetChecked(el, el.HasAttribute("checked")) ? "true" : "false";
                case "checkedSet": if (el != null) { form.SetChecked(el, a == "true"); changed(); } break;
                case "title": return doc.Title;
                case "titleSet":
                    var title = doc.Root.FirstDescendant("title");
                    if (title == null) { title = new DomElement("title"); doc.Head.AppendChild(title); }
                    Clear(title); title.AppendChild(new DomText(a)); titleChanged?.Invoke();
                    break;
            }
            return "";
        }
    }
}
