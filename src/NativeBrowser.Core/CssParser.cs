using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace NativeBrowser.Core
{
    public sealed class CssDeclaration { public string Name; public string Value; public bool Important; }
    public sealed class AttrSelector { public string Name; public string Op; public string Value; public bool IgnoreCase; }
    public sealed class CompoundSelector
    {
        public string Tag, Id;
        public List<string> Classes = new List<string>(), Pseudos = new List<string>();
        public List<AttrSelector> Attrs = new List<AttrSelector>();
        public List<CompoundSelector> Nots = new List<CompoundSelector>();
        public bool NeverMatches;
    }
    public sealed class ComplexSelector
    {
        public List<CompoundSelector> Compounds = new List<CompoundSelector>();
        public List<char> Combinators = new List<char>();
        public int Specificity;
    }
    public sealed class CssRule { public List<ComplexSelector> Selectors = new List<ComplexSelector>(); public List<CssDeclaration> Declarations = new List<CssDeclaration>(); public int Order; }
    public sealed class CssStylesheet { public List<CssRule> Rules = new List<CssRule>(); public bool HasMedia; }

    /// <summary>CSS tokenizer/parser for rules, media queries, selectors and declarations.</summary>
    public sealed class CssParser
    {
        private CssParser() { }
        private static readonly Regex UrlRe = new Regex("url\\(\\s*(['\"]?)(.*?)\\1\\s*\\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static CssStylesheet Parse(string css, Uri baseUrl = null)
        {
            var sheet = new CssStylesheet();
            if (string.IsNullOrEmpty(css)) return sheet;
            int counter = 0;
            ParseInto(StripComments(css), sheet, baseUrl, ref counter);
            return sheet;
        }

        private static string StripComments(string css)
        {
            if (css.IndexOf("/*", StringComparison.Ordinal) < 0) return css;
            var builder = new StringBuilder(css.Length);
            int i = 0;
            while (i < css.Length)
            {
                if (i + 1 < css.Length && css[i] == '/' && css[i + 1] == '*')
                {
                    int end = css.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (end < 0) break;
                    i = end + 2;
                }
                else builder.Append(css[i++]);
            }
            return builder.ToString();
        }

        private static int FindBlockEnd(string css, int openIndex)
        {
            int depth = 0; char quote = '\0';
            for (int i = openIndex; i < css.Length; i++)
            {
                char c = css[i];
                if (quote != '\0')
                {
                    if (c == '\\') i++;
                    else if (c == quote) quote = '\0';
                }
                else if (c == '"' || c == '\'') quote = c;
                else if (c == '{') depth++;
                else if (c == '}' && --depth == 0) return i;
            }
            return css.Length;
        }

        private static void ParseInto(string css, CssStylesheet sheet, Uri baseUrl, ref int counter)
        {
            int i = 0, n = css.Length;
            while (i < n)
            {
                while (i < n && char.IsWhiteSpace(css[i])) i++;
                if (i >= n) break;
                if (css[i] == '@')
                {
                    int j = i + 1;
                    while (j < n && (char.IsLetter(css[j]) || css[j] == '-')) j++;
                    string name = css.Substring(i + 1, j - i - 1).ToLowerInvariant();
                    int k = j;
                    while (k < n && css[k] != '{' && css[k] != ';') k++;
                    if (k >= n) break;
                    string prelude = css.Substring(j, k - j).Trim();
                    if (css[k] == ';') { i = k + 1; continue; }
                    int close = FindBlockEnd(css, k);
                    string inner = css.Substring(k + 1, Math.Max(0, close - k - 1));
                    if (name == "media") { sheet.HasMedia = true; if (MediaMatches(prelude)) ParseInto(inner, sheet, baseUrl, ref counter); }
                    else if (name == "supports") ParseInto(inner, sheet, baseUrl, ref counter);
                    i = close + 1;
                    continue;
                }
                int block = css.IndexOf('{', i);
                if (block < 0) break;
                string selectorText = css.Substring(i, block - i).Trim();
                int end = FindBlockEnd(css, block);
                string body = css.Substring(block + 1, Math.Max(0, end - block - 1));
                i = end + 1;
                var rule = new CssRule { Selectors = ParseSelectorList(selectorText), Declarations = ParseDeclarations(body, baseUrl), Order = ++counter };
                if (rule.Selectors.Count > 0 && rule.Declarations.Count > 0) sheet.Rules.Add(rule);
            }
        }

        private static bool MediaMatches(string prelude)
        {
            string query = prelude.Trim().ToLowerInvariant();
            if (query.Length == 0) return true;
            foreach (string alt in query.Split(',')) if (AltMatches(alt.Trim())) return true;
            return false;
        }

        private static float MediaPx(string value) { float px; return CssValues.TryLength(value, 16, -1, out px) ? px : 0; }

        private static bool AltMatches(string alt)
        {
            if (alt.StartsWith("not ", StringComparison.Ordinal)) return !AltMatches(alt.Substring(4).Trim());
            foreach (string raw in alt.Replace(" and ", "&").Split('&'))
            {
                string part = raw.Trim();
                if (part.StartsWith("only ", StringComparison.Ordinal)) part = part.Substring(5).Trim();
                if (part == "" || part == "screen" || part == "all") continue;
                if (part == "print" || part == "speech") return false;
                if (!part.StartsWith("(", StringComparison.Ordinal)) return false;
                string inner = part.Trim('(', ')');
                int colon = inner.IndexOf(':');
                if (colon > 0)
                {
                    string feature = inner.Substring(0, colon).Trim(), value = inner.Substring(colon + 1).Trim();
                    switch (feature)
                    {
                        case "min-width": if (CssValues.ViewportWidth < MediaPx(value)) return false; break;
                        case "max-width": if (CssValues.ViewportWidth > MediaPx(value)) return false; break;
                        case "width": if (CssValues.ViewportWidth != MediaPx(value)) return false; break;
                        case "min-height": if (CssValues.ViewportHeight < MediaPx(value)) return false; break;
                        case "max-height": if (CssValues.ViewportHeight > MediaPx(value)) return false; break;
                        case "height": if (CssValues.ViewportHeight != MediaPx(value)) return false; break;
                        case "orientation": if (value != (CssValues.ViewportWidth > CssValues.ViewportHeight ? "landscape" : "portrait")) return false; break;
                        case "prefers-color-scheme": if (value != "light") return false; break;
                        case "prefers-reduced-motion": if (value != "no-preference") return false; break;
                        case "hover": case "any-hover": if (value != "hover") return false; break;
                        case "pointer": case "any-pointer": if (value != "fine") return false; break;
                        default: return false;
                    }
                }
                else
                {
                    Match range = Regex.Match(inner, "^(width|height)\\s*(<=|>=|<|>|=)\\s*(.+)$");
                    if (!range.Success) return false;
                    float actual = range.Groups[1].Value == "width" ? CssValues.ViewportWidth : CssValues.ViewportHeight;
                    float limit = MediaPx(range.Groups[3].Value);
                    string op = range.Groups[2].Value;
                    if (op == "<" && actual >= limit || op == "<=" && actual > limit || op == ">" && actual <= limit || op == ">=" && actual < limit || op == "=" && actual != limit) return false;
                }
            }
            return true;
        }

        public static List<string> SplitTopLevel(string text, char separator)
        {
            var result = new List<string>(); int depth = 0, start = 0; char quote = '\0';
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quote != '\0') { if (c == '\\') i++; else if (c == quote) quote = '\0'; }
                else if (c == '"' || c == '\'') quote = c;
                else if (c == '(' || c == '[') depth++;
                else if (c == ')' || c == ']') depth--;
                else if (c == separator && depth <= 0) { result.Add(text.Substring(start, i - start)); start = i + 1; }
            }
            if (start <= text.Length) result.Add(text.Substring(start));
            return result;
        }

        public static List<string> SplitWhitespace(string text)
        {
            var result = new List<string>(); var builder = new StringBuilder(); int depth = 0; char quote = '\0';
            foreach (char c in text)
            {
                if (quote != '\0') { builder.Append(c); if (c == quote) quote = '\0'; }
                else if (c == '"' || c == '\'') { quote = c; builder.Append(c); }
                else if (c == '(') { depth++; builder.Append(c); }
                else if (c == ')') { depth--; builder.Append(c); }
                else if (char.IsWhiteSpace(c) && depth <= 0) { if (builder.Length > 0) { result.Add(builder.ToString()); builder.Clear(); } }
                else builder.Append(c);
            }
            if (builder.Length > 0) result.Add(builder.ToString());
            return result;
        }

        public static List<CssDeclaration> ParseDeclarations(string text, Uri baseUrl = null)
        {
            var result = new List<CssDeclaration>();
            if (string.IsNullOrWhiteSpace(text)) return result;
            foreach (string chunk in SplitTopLevel(text, ';'))
            {
                int colon = chunk.IndexOf(':'); if (colon <= 0) continue;
                string name = chunk.Substring(0, colon).Trim().ToLowerInvariant();
                string value = chunk.Substring(colon + 1).Trim();
                int important = value.IndexOf("!important", StringComparison.OrdinalIgnoreCase);
                bool isImportant = important >= 0;
                if (isImportant) value = value.Substring(0, important).Trim();
                if (value.Length == 0 || name.Length == 0) continue;
                if (baseUrl != null && value.IndexOf("url(", StringComparison.OrdinalIgnoreCase) >= 0)
                    value = UrlRe.Replace(value, m => AbsoluteUrl(m.Groups[2].Value, baseUrl));
                result.Add(new CssDeclaration { Name = name, Value = value, Important = isImportant });
            }
            return result;
        }

        private static string AbsoluteUrl(string relative, Uri baseUrl)
        {
            string value = relative.Trim();
            if (value.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return "url(\"" + value + "\")";
            Uri uri;
            if (Uri.TryCreate(baseUrl, value, out uri)) return "url(\"" + uri.AbsoluteUri + "\")";
            return "url(\"" + value + "\")";
        }

        public static List<ComplexSelector> ParseSelectorList(string text)
        {
            var result = new List<ComplexSelector>();
            foreach (string raw in SplitTopLevel(text, ','))
            {
                string value = raw.Trim(); if (value.Length == 0) continue;
                ComplexSelector parsed = ParseComplex(value);
                if (parsed != null && parsed.Compounds.Count > 0) result.Add(parsed);
            }
            return result;
        }

        private static ComplexSelector ParseComplex(string text)
        {
            var selector = new ComplexSelector(); char pending = ' '; int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c)) i++;
                else if (c == '>' || c == '+' || c == '~') { pending = c; i++; }
                else
                {
                    CompoundSelector compound = ParseCompound(text, ref i);
                    if (compound == null) return null;
                    selector.Combinators.Add(pending); pending = ' '; selector.Compounds.Add(compound);
                }
            }
            int ids = 0, classes = 0, tags = 0;
            foreach (CompoundSelector compound in selector.Compounds)
            {
                if (compound.Id != null) ids++;
                classes += compound.Classes.Count + compound.Attrs.Count + compound.Pseudos.Count;
                if (compound.Tag != null) tags++;
                foreach (CompoundSelector not in compound.Nots)
                {
                    if (not.Id != null) ids++;
                    classes += not.Classes.Count + not.Attrs.Count;
                    if (not.Tag != null) tags++;
                }
            }
            selector.Specificity = ids * 10000 + classes * 100 + tags;
            return selector;
        }

        private static bool IsIdentChar(char c) { return char.IsLetterOrDigit(c) || c == '-' || c == '_' || c > 127; }
        private static string ReadIdent(string text, ref int i)
        {
            int start = i;
            while (i < text.Length && (IsIdentChar(text[i]) || text[i] == '\\')) { if (text[i] == '\\') i++; i++; }
            if (i > text.Length) i = text.Length;
            return text.Substring(start, Math.Min(i, text.Length) - start).Replace("\\", "");
        }

        private static string ReadBalanced(string text, ref int i, char openChar, char closeChar)
        {
            int depth = 0, start = i + 1;
            while (i < text.Length)
            {
                if (text[i] == openChar) depth++;
                if (text[i] == closeChar && --depth == 0) { string value = text.Substring(start, i - start); i++; return value; }
                i++;
            }
            return text.Substring(Math.Min(start, text.Length));
        }

        private static CompoundSelector ParseCompound(string text, ref int i)
        {
            var compound = new CompoundSelector(); int start = i;
            while (i < text.Length)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c) || c == '>' || c == '+' || c == '~') break;
                if (c == '*') i++;
                else if (c == '#') { i++; compound.Id = ReadIdent(text, ref i); }
                else if (c == '.') { i++; compound.Classes.Add(ReadIdent(text, ref i)); }
                else if (c == '[') compound.Attrs.Add(ParseAttr(ReadBalanced(text, ref i, '[', ']')));
                else if (c == ':')
                {
                    i++;
                    if (i < text.Length && text[i] == ':')
                    {
                        i++; ReadIdent(text, ref i); compound.NeverMatches = true;
                        if (i < text.Length && text[i] == '(') ReadBalanced(text, ref i, '(', ')');
                    }
                    else
                    {
                        string pseudo = ReadIdent(text, ref i).ToLowerInvariant();
                        string arg = null;
                        if (i < text.Length && text[i] == '(') arg = ReadBalanced(text, ref i, '(', ')');
                        if (pseudo == "not" && arg != null)
                        {
                            int k = 0; CompoundSelector inner = ParseCompound(arg.Trim(), ref k);
                            if (inner != null) compound.Nots.Add(inner); else compound.NeverMatches = true;
                        }
                        else if (pseudo == "is" || pseudo == "where") compound.NeverMatches = false;
                        else compound.Pseudos.Add(arg == null ? pseudo : pseudo + "(" + arg.Trim().ToLowerInvariant() + ")");
                    }
                }
                else if (IsIdentChar(c)) compound.Tag = ReadIdent(text, ref i).ToLowerInvariant();
                else return null;
            }
            return i == start ? null : compound;
        }

        private static AttrSelector ParseAttr(string body)
        {
            var attr = new AttrSelector();
            Match match = Regex.Match(body.Trim(), "^([^\\s~|^$*=\\]]+)\\s*(?:([~|^$*]?=)\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s\\]]+))\\s*(i)?)?$");
            if (!match.Success) { attr.Name = body.Trim().ToLowerInvariant(); attr.Op = ""; return attr; }
            attr.Name = match.Groups[1].Value.ToLowerInvariant(); attr.Op = match.Groups[2].Value;
            attr.Value = match.Groups[3].Success ? match.Groups[3].Value : match.Groups[4].Success ? match.Groups[4].Value : match.Groups[5].Value;
            attr.IgnoreCase = match.Groups[6].Success;
            return attr;
        }
    }
}
