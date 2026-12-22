using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NativeBrowser.Core
{
    /// <summary>Tolerant HTML tokenizer and tree builder.</summary>
    public sealed class HtmlParser
    {
        private HtmlParser() { }
        private const int MaxDepth = 200;
        private static readonly HashSet<string> VoidTags = new HashSet<string>(new[] { "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr" });
        private static readonly HashSet<string> RawTextTags = new HashSet<string>(new[] { "script", "style", "textarea", "title" });
        private static readonly HashSet<string> HeadTags = new HashSet<string>(new[] { "base", "link", "meta", "script", "style", "template", "title", "noscript" });
        private static readonly HashSet<string> BlockClosesP = new HashSet<string>(new[] { "address", "article", "aside", "blockquote", "center", "details", "dir", "div", "dl", "fieldset", "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hr", "main", "menu", "nav", "ol", "p", "pre", "section", "table", "ul" });

        public static DomDocument Parse(string html)
        {
            if (html == null) html = "";
            var doc = new DomDocument();
            var stack = new List<DomElement> { doc.Root };
            var seen = new Dictionary<string, DomElement>();
            var text = new StringBuilder();
            int i = 0, n = html.Length;
            while (i < n)
            {
                if (html[i] != '<')
                {
                    int j = html.IndexOf('<', i); if (j < 0) j = n;
                    text.Append(html, i, j - i); i = j; continue;
                }
                if (i + 1 >= n) { text.Append('<'); i++; continue; }
                char next = html[i + 1];
                if (next == '!')
                {
                    Flush(text, stack);
                    if (string.CompareOrdinal(html, i, "<!--", 0, 4) == 0)
                    {
                        int commentEnd = html.IndexOf("-->", i + 4, StringComparison.Ordinal);
                        i = commentEnd < 0 ? n : commentEnd + 3;
                    }
                    else { int end = html.IndexOf('>', i); i = end < 0 ? n : end + 1; }
                }
                else if (next == '?')
                {
                    Flush(text, stack); int end = html.IndexOf('>', i); i = end < 0 ? n : end + 1;
                }
                else if (next == '/')
                {
                    int start = i + 2, endName = start;
                    while (endName < n && (char.IsLetterOrDigit(html[endName]) || html[endName] == '-' || html[endName] == ':')) endName++;
                    int end = html.IndexOf('>', i); Flush(text, stack);
                    if (endName > start) CloseTag(stack, html.Substring(start, endName - start).ToLowerInvariant());
                    i = end < 0 ? n : end + 1;
                }
                else if (char.IsLetter(next))
                {
                    int start = i + 1, endName = start;
                    while (endName < n && !char.IsWhiteSpace(html[endName]) && html[endName] != '>' && html[endName] != '/') endName++;
                    string tag = html.Substring(start, endName - start).ToLowerInvariant();
                    var element = new DomElement(tag); bool selfClose = false;
                    i = ParseAttributes(html, endName, element, ref selfClose); Flush(text, stack);
                    if (tag == "html" || tag == "head" || tag == "body")
                    {
                        DomElement existing;
                        if (seen.TryGetValue(tag, out existing))
                        {
                            foreach (KeyValuePair<string, string> attribute in element.Attributes)
                                if (!existing.Attributes.ContainsKey(attribute.Key)) existing.Attributes[attribute.Key] = attribute.Value;
                            continue;
                        }
                        seen[tag] = element;
                    }
                    ImplicitClose(stack, tag);
                    stack[stack.Count - 1].AppendChild(element);
                    if (RawTextTags.Contains(tag) && !selfClose)
                    {
                        int close = html.IndexOf("</" + tag, i, StringComparison.OrdinalIgnoreCase);
                        int contentEnd = close < 0 ? n : close;
                        string raw = html.Substring(i, contentEnd - i);
                        if (raw.Length > 0)
                        {
                            if (tag == "textarea" || tag == "title") raw = DecodeEntities(raw);
                            element.AppendChild(new DomText(raw));
                        }
                        int gt = close < 0 ? -1 : html.IndexOf('>', close);
                        i = gt < 0 ? n : gt + 1;
                    }
                    else if (!VoidTags.Contains(tag) && !selfClose && stack.Count < MaxDepth) stack.Add(element);
                }
                else { text.Append('<'); i++; }
            }
            Flush(text, stack); Normalize(doc); return doc;
        }

        private static string DecodeEntities(string value)
        {
            if (value.IndexOf('&') < 0) return value;
            value = Regex.Replace(value, "&(nbsp|amp|lt|gt|quot)(?![A-Za-z0-9=;])", "&$1;", RegexOptions.IgnoreCase);
            return WebUtility.HtmlDecode(value);
        }

        private static void Flush(StringBuilder text, List<DomElement> stack)
        {
            if (text.Length == 0) return;
            string value = text.ToString(); text.Clear();
            stack[stack.Count - 1].AppendChild(new DomText(DecodeEntities(value)));
        }

        private static int ParseAttributes(string html, int start, DomElement element, ref bool selfClose)
        {
            int n = html.Length, i = start;
            while (i < n)
            {
                while (i < n && char.IsWhiteSpace(html[i])) i++;
                if (i >= n) break;
                char c = html[i];
                if (c == '>') return i + 1;
                if (c == '/')
                {
                    if (i + 1 < n && html[i + 1] == '>') { selfClose = true; return i + 2; }
                    i++; continue;
                }
                int attrStart = i;
                while (i < n && !char.IsWhiteSpace(html[i]) && html[i] != '=' && html[i] != '>' && !(html[i] == '/' && i + 1 < n && html[i + 1] == '>')) i++;
                string name = html.Substring(attrStart, i - attrStart).ToLowerInvariant();
                while (i < n && char.IsWhiteSpace(html[i])) i++;
                string value = "";
                if (i < n && html[i] == '=')
                {
                    i++; while (i < n && char.IsWhiteSpace(html[i])) i++;
                    if (i < n && (html[i] == '"' || html[i] == '\''))
                    {
                        char quote = html[i++]; int end = html.IndexOf(quote, i); if (end < 0) end = n;
                        value = html.Substring(i, end - i); i = Math.Min(n, end + 1);
                    }
                    else
                    {
                        int valueStart = i;
                        while (i < n && !char.IsWhiteSpace(html[i]) && html[i] != '>') i++;
                        value = html.Substring(valueStart, i - valueStart);
                    }
                    value = DecodeEntities(value);
                }
                if (name.Length > 0 && !element.Attributes.ContainsKey(name)) element.Attributes[name] = value;
            }
            return n;
        }

        private static DomElement Top(List<DomElement> stack) { return stack[stack.Count - 1]; }
        private static void PopWhile(List<DomElement> stack, params string[] names)
        {
            while (stack.Count > 1 && Array.IndexOf(names, Top(stack).TagName) >= 0) stack.RemoveAt(stack.Count - 1);
        }
        private static void CloseIfInScope(List<DomElement> stack, string tag, string[] stops)
        {
            for (int i = stack.Count - 1; i >= 1; i--)
            {
                string current = stack[i].TagName;
                if (current == tag) { stack.RemoveRange(i, stack.Count - i); return; }
                if (Array.IndexOf(stops, current) >= 0) return;
            }
        }
        private static void ImplicitClose(List<DomElement> stack, string tag)
        {
            if (BlockClosesP.Contains(tag) && Top(stack).TagName == "p") stack.RemoveAt(stack.Count - 1);
            switch (tag)
            {
                case "body": PopWhile(stack, "head"); break;
                case "li": CloseIfInScope(stack, "li", new[] { "ul", "ol", "menu", "dir" }); break;
                case "dt": case "dd": CloseIfInScope(stack, "dt", new[] { "dl" }); CloseIfInScope(stack, "dd", new[] { "dl" }); break;
                case "tr": PopWhile(stack, "td", "th", "tr"); break;
                case "td": case "th": PopWhile(stack, "td", "th"); break;
                case "thead": case "tbody": case "tfoot": PopWhile(stack, "td", "th", "tr", "thead", "tbody", "tfoot"); break;
                case "option": PopWhile(stack, "option"); break;
                case "optgroup": PopWhile(stack, "option", "optgroup"); break;
            }
        }
        private static void CloseTag(List<DomElement> stack, string tag)
        {
            string[] boundary = { "table", "td", "th", "caption" };
            bool isBoundary = Array.IndexOf(boundary, tag) >= 0;
            for (int i = stack.Count - 1; i >= 1; i--)
            {
                string current = stack[i].TagName;
                if (current == tag) { stack.RemoveRange(i, stack.Count - i); return; }
                if (!isBoundary && Array.IndexOf(boundary, current) >= 0) return;
            }
        }

        private static void Normalize(DomDocument doc)
        {
            DomElement html = doc.Root.Children.OfType<DomElement>().FirstOrDefault(x => x.TagName == "html");
            if (html == null)
            {
                html = new DomElement("html");
                List<DomNode> children = doc.Root.Children.ToList(); doc.Root.Children.Clear();
                foreach (DomNode child in children) html.AppendChild(child);
                doc.Root.AppendChild(html);
            }
            else
            {
                List<DomNode> extras = doc.Root.Children.Where(x => x != html).ToList();
                foreach (DomNode extra in extras) { doc.Root.Children.Remove(extra); html.AppendChild(extra); }
            }
            DomElement head = html.Children.OfType<DomElement>().FirstOrDefault(x => x.TagName == "head");
            DomElement body = html.Children.OfType<DomElement>().FirstOrDefault(x => x.TagName == "body");
            if (body == null) body = new DomElement("body");
            if (head == null) head = new DomElement("head");
            bool beforeBody = true;
            foreach (DomNode node in html.Children.ToArray())
            {
                if (node == body) beforeBody = false;
                if (node == head || node == body) continue;
                var element = node as DomElement; var text = node as DomText;
                if (beforeBody && element != null && HeadTags.Contains(element.TagName)) { html.Children.Remove(node); head.AppendChild(node); continue; }
                if (text != null && string.IsNullOrWhiteSpace(text.Data) && beforeBody && head.Parent == null) { html.Children.Remove(node); continue; }
                beforeBody = false; html.Children.Remove(node); body.AppendChild(node);
            }
            if (head.Parent == null) { head.Parent = html; html.Children.Insert(0, head); }
            if (body.Parent == null) html.AppendChild(body);
            doc.Html = html; doc.Head = head; doc.Body = body;
        }
    }
}
