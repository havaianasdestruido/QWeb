using System;
using System.Collections.Generic;
using System.Linq;

namespace NativeBrowser.Filtering
{
    public enum FilterAction { Allow, Block }
    public enum FilterPreset { Off, Basic, Balanced, Strict, Custom }
    public enum ResourceKind { Document, Script, Image, Stylesheet, Font, Media, Frame, XmlHttpRequest, Other }
    public enum FilterDecisionKind { Clean, Blocked, Exception }

    public sealed class FilterDecision
    {
        public FilterDecisionKind Kind { get; set; }
        public string Rule { get; set; }
        public string List { get; set; }
        public bool IsBlocked { get { return Kind == FilterDecisionKind.Blocked; } }
    }

    public sealed class NetworkFilter
    {
        public string Pattern { get; private set; }
        public string SourceList { get; private set; }
        public FilterAction Action { get; private set; }
        public string[] Domains { get; private set; }
        public string[] ExcludedDomains { get; private set; }
        public string[] Types { get; private set; }
        public bool ThirdParty { get; private set; }
        public bool FirstParty { get; private set; }
        public bool Important { get; private set; }
        public bool MatchCase { get; private set; }

        NetworkFilter(string pattern, string list, FilterAction action, string[] domains, string[] excluded, string[] types, bool thirdParty, bool firstParty, bool matchCase, bool important)
        { Pattern = pattern; SourceList = list; Action = action; Domains = domains; ExcludedDomains = excluded; Types = types; ThirdParty = thirdParty; FirstParty = firstParty; MatchCase = matchCase; Important = important; }

        public static bool TryParse(string line, string sourceList, out NetworkFilter filter)
        {
            filter = null;
            if (string.IsNullOrWhiteSpace(line)) return false;
            string s = line.Trim();
            if (s.StartsWith("!") || s.StartsWith("[") || s.Contains("##") || s.Contains("#$#") || s.Contains("#@#")) return false;
            if (s.IndexOfAny(new[] { ' ', '\t' }) > 0 && !s.StartsWith("@@"))
            {
                string[] hostParts = s.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (hostParts.Length < 2 || !(hostParts[0] == "0.0.0.0" || hostParts[0] == "127.0.0.1" || hostParts[0] == "::" || hostParts[0] == "::1")) return false;
                return false;
            }
            FilterAction action = FilterAction.Block;
            if (s.StartsWith("@@")) { action = FilterAction.Allow; s = s.Substring(2); }
            string options = null;
            int dollar = s.LastIndexOf('$');
            if (dollar >= 0) { options = s.Substring(dollar + 1); s = s.Substring(0, dollar); }
            if (s.Length == 0) return false;
            var domains = new List<string>(); var excluded = new List<string>(); var types = new List<string>();
            bool thirdParty = false, firstParty = false, matchCase = false, important = false;
            if (options != null)
            {
                foreach (string raw in options.Split(','))
                {
                    string opt = raw.Trim();
                    if (opt.StartsWith("domain=", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (string item in opt.Substring(7).Split('|'))
                            if (item.StartsWith("~")) excluded.Add(item.Substring(1)); else domains.Add(item);
                    }
                    else if (opt.Equals("third-party", StringComparison.OrdinalIgnoreCase) || opt == "3p") thirdParty = true;
                    else if (opt.Equals("~third-party", StringComparison.OrdinalIgnoreCase) || opt == "1p") firstParty = true;
                    else if (opt.Equals("match-case", StringComparison.OrdinalIgnoreCase)) matchCase = true;
                    else if (opt.Equals("all", StringComparison.OrdinalIgnoreCase)) types.AddRange(new[] { "document", "subdocument", "script", "image", "stylesheet", "font", "media", "object", "other", "xmlhttprequest", "ping", "websocket" });
                    else if (opt.StartsWith("~")) types.Add("~" + NormalizeType(opt.Substring(1)));
                    else if (IsType(opt) || opt.Equals("css", StringComparison.OrdinalIgnoreCase) || opt.Equals("frame", StringComparison.OrdinalIgnoreCase) || opt.Equals("xhr", StringComparison.OrdinalIgnoreCase)) types.Add(NormalizeType(opt));
                    else if (opt.Equals("important", StringComparison.OrdinalIgnoreCase)) important = true;
                    else if (opt.Equals("badfilter", StringComparison.OrdinalIgnoreCase)) return false;
                    else return false;
                }
            }
            filter = new NetworkFilter(s, sourceList ?? "Custom", action, domains.ToArray(), excluded.ToArray(), types.ToArray(), thirdParty, firstParty, matchCase, important);
            return true;
        }

        public bool Matches(Uri request, Uri page, ResourceKind kind)
        {
            if (request == null || !request.IsAbsoluteUri) return false;
            string host = page == null || !page.IsAbsoluteUri ? "" : page.Host;
            if (Domains.Length > 0 && !Domains.Any(d => DomainMatches(host, d))) return false;
            if (ExcludedDomains.Any(d => DomainMatches(host, d))) return false;
            if (Types.Length > 0)
            {
                string type = KindName(kind);
                bool positive = Types.Any(x => !x.StartsWith("~") && x == type);
                bool negative = Types.Any(x => x.StartsWith("~") && x.Substring(1) == type);
                if (positive && negative || positive == false && Types.Any(x => !x.StartsWith("~"))) return false;
                if (!positive && negative) return false;
            }
            if (ThirdParty && host.Length > 0 && SameSite(host, request.Host)) return false;
            if (FirstParty && host.Length > 0 && !SameSite(host, request.Host)) return false;
            return MatchPattern(Pattern, request, MatchCase);
        }

        static string NormalizeType(string value)
        {
            switch (value.ToLowerInvariant()) { case "css": return "stylesheet"; case "frame": case "subdocument": return "subdocument"; case "xhr": case "xmlhttprequest": return "xmlhttprequest"; default: return value.ToLowerInvariant(); }
        }
        static bool IsType(string value) { return new[] { "document", "subdocument", "script", "image", "stylesheet", "font", "media", "object", "other", "xmlhttprequest", "ping", "websocket" }.Contains(value.ToLowerInvariant()); }
        static string KindName(ResourceKind kind) { switch (kind) { case ResourceKind.Document: return "document"; case ResourceKind.Script: return "script"; case ResourceKind.Image: return "image"; case ResourceKind.Stylesheet: return "stylesheet"; case ResourceKind.Font: return "font"; case ResourceKind.Media: return "media"; case ResourceKind.Frame: return "subdocument"; case ResourceKind.XmlHttpRequest: return "xmlhttprequest"; default: return "other"; } }
        static bool DomainMatches(string host, string domain) { domain = domain.TrimStart('.').ToLowerInvariant(); host = (host ?? "").ToLowerInvariant(); return host == domain || host.EndsWith("." + domain, StringComparison.Ordinal); }
        static bool SameSite(string a, string b) { string[] x = a.Split('.'), y = b.Split('.'); return x.Length >= 2 && y.Length >= 2 && x[x.Length - 2] == y[y.Length - 2] && x[x.Length - 1] == y[y.Length - 1]; }
        static bool MatchPattern(string pattern, Uri request, bool matchCase)
        {
            string target = matchCase ? request.AbsoluteUri : request.AbsoluteUri.ToLowerInvariant();
            string p = matchCase ? pattern : pattern.ToLowerInvariant();
            bool anchoredStart = false;
            if (p.StartsWith("||"))
            {
                string rest = p.Substring(2); int end = rest.IndexOfAny(new[] { '^', '/', '*', '|', '?' });
                string host = end < 0 ? rest : rest.Substring(0, end);
                if (host.Length > 0 && !DomainMatches(request.Host, host)) return false;
                p = rest.Substring(host.Length);
                target = matchCase ? request.PathAndQuery : request.PathAndQuery.ToLowerInvariant();
            }
            else if (p.StartsWith("|")) { anchoredStart = true; p = p.Substring(1); }
            bool anchoredEnd = p.EndsWith("|"); if (anchoredEnd) p = p.Substring(0, p.Length - 1);
            string[] pieces = p.Replace("^", "*").Split('*'); int pos = 0;
            foreach (string piece in pieces) { if (piece.Length == 0) continue; int found = target.IndexOf(piece, pos, matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase); if (found < 0 || anchoredStart && pos == 0 && found != 0) return false; pos = found + piece.Length; }
            return !anchoredEnd || pos == target.Length;
        }
    }

    public sealed class FilterEngine
    {
        sealed class Entry { public NetworkFilter Filter; public FilterPreset MinimumPreset; }
        readonly List<Entry> filters = new List<Entry>();
        public FilterPreset Preset { get; private set; }
        public IEnumerable<NetworkFilter> Filters { get { return filters.Select(x => x.Filter); } }
        public int Count { get { return filters.Count; } }
        public void SetPreset(FilterPreset preset) { Preset = preset; }
        public void RemoveList(string name) { filters.RemoveAll(x => string.Equals(x.Filter.SourceList, name, StringComparison.OrdinalIgnoreCase)); }

        public FilterEngine(FilterPreset preset = FilterPreset.Balanced) { Preset = preset; }
        public int Load(string listName, string text)
        { return Load(listName, text, FilterPreset.Basic); }
        public int Load(string listName, string text, FilterPreset minimumPreset)
        {
            int before = filters.Count;
            foreach (string line in (text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = line.Trim();
                string[] hosts = trimmed.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (hosts.Length > 1 && (hosts[0] == "0.0.0.0" || hosts[0] == "127.0.0.1" || hosts[0] == "::" || hosts[0] == "::1"))
                {
                    foreach (string host in hosts.Skip(1)) { NetworkFilter hostFilter; if (NetworkFilter.TryParse("||" + host + "^", listName, out hostFilter)) filters.Add(new Entry { Filter = hostFilter, MinimumPreset = minimumPreset }); }
                    continue;
                }
                NetworkFilter filter; if (NetworkFilter.TryParse(line, listName, out filter)) filters.Add(new Entry { Filter = filter, MinimumPreset = minimumPreset });
            }
            return filters.Count - before;
        }
        public FilterDecision Check(Uri request, Uri page, ResourceKind kind)
        {
            if (Preset == FilterPreset.Off) return new FilterDecision { Kind = FilterDecisionKind.Clean };
            IEnumerable<NetworkFilter> active = filters.Where(x => Preset >= x.MinimumPreset).Select(x => x.Filter);
            NetworkFilter important = active.FirstOrDefault(f => f.Action == FilterAction.Block && f.Important && f.Matches(request, page, kind));
            if (important != null) return new FilterDecision { Kind = FilterDecisionKind.Blocked, Rule = important.Pattern, List = important.SourceList };
            NetworkFilter exception = active.LastOrDefault(f => f.Action == FilterAction.Allow && f.Matches(request, page, kind));
            if (exception != null) return new FilterDecision { Kind = FilterDecisionKind.Exception, Rule = exception.Pattern, List = exception.SourceList };
            NetworkFilter block = active.FirstOrDefault(f => f.Action == FilterAction.Block && f.Matches(request, page, kind));
            return block == null ? new FilterDecision { Kind = FilterDecisionKind.Clean } : new FilterDecision { Kind = FilterDecisionKind.Blocked, Rule = block.Pattern, List = block.SourceList };
        }
    }
}
