using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using NativeBrowser.Core;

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

        public ScriptDom(DomDocument doc, FormState form, Action changed, Action<DomElement> focus, Action titleChanged)
        {
            this.doc = doc;
            this.form = form;
            this.changed = changed;
            this.focus = focus;
            this.titleChanged = titleChanged;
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
                case "text": return Id(new DomText(a)).ToString();
                case "type": return node is DomText ? "3" : node == doc.Root ? "9" : "1";
                case "tag": return el == null ? "" : el.TagName.ToUpperInvariant();
                case "parent": return Id(node?.Parent).ToString();
                case "children": return el == null ? "" : Children(el);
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
                    for (DomElement p = el; p != null; p = p.Parent) if (p == childNode) return "false";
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
                case "value": return el == null ? "" : form.GetText(el, el.GetAttribute("value") ?? (el.TagName == "textarea" ? el.TextContent() : ""));
                case "valueSet": if (el != null) { form.SetText(el, a); changed(); } break;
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
