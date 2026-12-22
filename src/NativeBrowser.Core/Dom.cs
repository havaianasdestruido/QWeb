using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NativeBrowser.Core
{
    /// <summary>Base class of every DOM node.</summary>
    public abstract class DomNode
    {
        public DomElement Parent { get; set; }
    }

    /// <summary>A run of character data.</summary>
    public sealed class DomText : DomNode
    {
        public string Data { get; set; }

        public DomText(string data)
        {
            Data = data;
        }
    }

    /// <summary>An element. Style holds the computed style after StyleEngine.Apply.</summary>
    public sealed class DomElement : DomNode
    {
        public string TagName { get; private set; }
        public Dictionary<string, string> Attributes { get; private set; }
        public List<DomNode> Children { get; private set; }
        public Dictionary<string, string> Style { get; set; }

        public DomElement(string tagName)
        {
            TagName = tagName.ToLowerInvariant();
            Attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Children = new List<DomNode>();
            Style = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public string GetAttribute(string name)
        {
            string value;
            return Attributes.TryGetValue(name, out value) ? value : null;
        }

        public bool HasAttribute(string name)
        {
            return Attributes.ContainsKey(name);
        }

        public void AppendChild(DomNode child)
        {
            if (child == null) throw new ArgumentNullException(nameof(child));
            child.Parent = this;
            Children.Add(child);
        }

        public bool HasClass(string name)
        {
            string value = GetAttribute("class");
            if (value == null) return false;
            foreach (string part in value.Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                if (string.Equals(part, name, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>Concatenated text of all descendant text nodes.</summary>
        public string TextContent()
        {
            var builder = new StringBuilder();
            AppendText(this, builder);
            return builder.ToString();
        }

        private static void AppendText(DomElement element, StringBuilder builder)
        {
            foreach (DomNode node in element.Children)
            {
                var text = node as DomText;
                if (text != null) builder.Append(text.Data);
                else AppendText((DomElement)node, builder);
            }
        }

        /// <summary>All descendant elements in document order.</summary>
        public IEnumerable<DomElement> Descendants()
        {
            var stack = new Stack<IEnumerator<DomNode>>();
            stack.Push(Children.Cast<DomNode>().GetEnumerator());
            while (stack.Count > 0)
            {
                IEnumerator<DomNode> iterator = stack.Peek();
                if (!iterator.MoveNext())
                {
                    iterator.Dispose();
                    stack.Pop();
                    continue;
                }
                var element = iterator.Current as DomElement;
                if (element != null)
                {
                    yield return element;
                    stack.Push(element.Children.Cast<DomNode>().GetEnumerator());
                }
            }
        }

        public DomElement FirstDescendant(string tag)
        {
            foreach (DomElement element in Descendants())
                if (element.TagName == tag) return element;
            return null;
        }
    }

    /// <summary>A parsed document: html/head/body are guaranteed to exist after parsing.</summary>
    public sealed class DomDocument
    {
        public DomElement Root { get; private set; }
        public DomElement Html { get; set; }
        public DomElement Head { get; set; }
        public DomElement Body { get; set; }
        public Uri BaseUri { get; set; }

        public DomDocument()
        {
            Root = new DomElement("#document");
        }

        public string Title
        {
            get
            {
                DomElement title = Root.FirstDescendant("title");
                return title == null ? "" : Regex.Replace(title.TextContent(), "\\s+", " ").Trim();
            }
        }

        public DomElement GetElementById(string id)
        {
            foreach (DomElement element in Root.Descendants())
                if (string.Equals(element.GetAttribute("id"), id, StringComparison.Ordinal)) return element;
            return null;
        }
    }
}
