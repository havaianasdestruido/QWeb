using NativeBrowser.Core;
using System;
using System.Collections.Generic;
using System.Text;

namespace NativeBrowser.Browsing
{
    /// <summary>Values the user typed into native controls, keyed by DOM element so they survive re-layout.</summary>
    public sealed class FormState
    {
        readonly Dictionary<DomElement, string> text = new Dictionary<DomElement, string>();
        readonly Dictionary<DomElement, bool> check = new Dictionary<DomElement, bool>();
        readonly Dictionary<DomElement, List<int>> sel = new Dictionary<DomElement, List<int>>();

        public string GetText(DomElement e, string def) { string v; return text.TryGetValue(e, out v) ? v : def; }
        public void SetText(DomElement e, string v) { text[e] = v; }
        public bool GetChecked(DomElement e, bool def) { bool v; return check.TryGetValue(e, out v) ? v : def; }
        public void SetChecked(DomElement e, bool v) { check[e] = v; }
        public List<int> GetSelection(DomElement e, List<int> def) { List<int> v; return sel.TryGetValue(e, out v) ? v : def; }
        public void SetSelection(DomElement e, List<int> v) { sel[e] = v; }

        public void Reset(DomElement form)
        {
            foreach (DomElement e in form.Descendants()) { text.Remove(e); check.Remove(e); sel.Remove(e); }
        }
    }

    public static class FormSupport
    {
        public static string InputType(DomElement e)
        {
            return (e.GetAttribute("type") ?? "text").Trim().ToLowerInvariant();
        }

        public static DomElement FormOf(DomElement e)
        {
            for (DomElement p = e.Parent; p != null; p = p.Parent) if (p.TagName == "form") return p;
            return null;
        }

        public static List<DomElement> Options(DomElement select)
        {
            var list = new List<DomElement>();
            foreach (DomElement d in select.Descendants()) if (d.TagName == "option") list.Add(d);
            return list;
        }

        public static string OptionText(DomElement o)
        {
            return System.Text.RegularExpressions.Regex.Replace(o.TextContent(), @"\s+", " ").Trim();
        }

        public static string OptionValue(DomElement o)
        {
            return o.GetAttribute("value") ?? OptionText(o);
        }

        public static string TextAreaDefault(DomElement e)
        {
            string t = e.TextContent();
            if (t.StartsWith("\r\n")) t = t.Substring(2); else if (t.StartsWith("\n")) t = t.Substring(1);
            return t;
        }

        public static List<int> DefaultSelection(DomElement select)
        {
            var opts = Options(select);
            var r = new List<int>();
            for (int i = 0; i < opts.Count; i++) if (opts[i].HasAttribute("selected")) r.Add(i);
            bool multi = select.HasAttribute("multiple");
            if (r.Count == 0 && !multi && opts.Count > 0) r.Add(0);
            if (!multi && r.Count > 1) { int last = r[r.Count - 1]; r.Clear(); r.Add(last); }
            return r;
        }

        public static List<KeyValuePair<string, string>> Collect(DomElement form, DomElement submitter, FormState fs)
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (DomElement e in form.Descendants())
            {
                string name = e.GetAttribute("name");
                if (string.IsNullOrEmpty(name) || e.HasAttribute("disabled")) continue;
                switch (e.TagName)
                {
                    case "input":
                        string type = InputType(e);
                        if (type == "submit" || type == "image")
                        {
                            if (e == submitter) list.Add(new KeyValuePair<string, string>(name, e.GetAttribute("value") ?? ""));
                        }
                        else if (type == "checkbox" || type == "radio")
                        {
                            if (fs.GetChecked(e, e.HasAttribute("checked")))
                                list.Add(new KeyValuePair<string, string>(name, e.GetAttribute("value") ?? "on"));
                        }
                        else if (type != "reset" && type != "button" && type != "file")
                        {
                            list.Add(new KeyValuePair<string, string>(name, fs.GetText(e, e.GetAttribute("value") ?? "")));
                        }
                        break;
                    case "textarea":
                        list.Add(new KeyValuePair<string, string>(name, fs.GetText(e, TextAreaDefault(e))));
                        break;
                    case "select":
                        var opts = Options(e);
                        foreach (int i in fs.GetSelection(e, DefaultSelection(e)))
                            if (i >= 0 && i < opts.Count && !opts[i].HasAttribute("disabled"))
                                list.Add(new KeyValuePair<string, string>(name, OptionValue(opts[i])));
                        break;
                    case "button":
                        if (e == submitter) list.Add(new KeyValuePair<string, string>(name, e.GetAttribute("value") ?? ""));
                        break;
                }
            }
            return list;
        }

        public static string UrlEncode(string s)
        {
            return Uri.EscapeDataString((s ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n")).Replace("%20", "+");
        }

        public static string Encode(List<KeyValuePair<string, string>> data)
        {
            var sb = new StringBuilder();
            foreach (var kv in data)
            {
                if (sb.Length > 0) sb.Append('&');
                sb.Append(UrlEncode(kv.Key)).Append('=').Append(UrlEncode(kv.Value));
            }
            return sb.ToString();
        }
    }
}
