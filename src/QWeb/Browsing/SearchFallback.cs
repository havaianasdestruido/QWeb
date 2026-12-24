using System;

namespace QWeb.Browsing
{
    internal static class SearchFallback
    {
        public static bool TryGet(NavRequest request, FetchResult response, out Uri target, out string reason)
        {
            target = null;
            reason = null;
            string provider, query;
            if (request == null || request.Method != "GET" || !TryReadSearch(request.Uri, out provider, out query)) return false;

            string html = Fetcher.Decode(response.Data ?? new byte[0], response.Charset).ToLowerInvariant();
            bool captcha = response.Status == 429 || IsCaptcha(request.Uri, html);
            string next = null;
            if (provider == "google")
            {
                if (captcha) { next = "bing"; reason = "Google CAPTCHA or rate limit"; }
                else if (response.Status >= 400 || html.Contains("emsg=sg_rel"))
                { next = "yahoo"; reason = "Google search page error"; }
            }
            else if (provider == "bing" && (response.Status >= 400 || captcha || html.Contains("this page can't be displayed")))
            { next = "yahoo"; reason = "Bing search page error"; }

            if (next == null) return false;
            target = next == "bing"
                ? new Uri("https://www.bing.com/search?q=" + Uri.EscapeDataString(query))
                : new Uri("https://search.yahoo.com/search?p=" + Uri.EscapeDataString(query));
            return true;
        }

        static bool TryReadSearch(Uri uri, out string provider, out string query)
        {
            provider = null;
            query = null;
            if (uri == null) return false;
            string host = uri.Host.ToLowerInvariant();
            string key;
            if ((host == "google.com" || host == "www.google.com") && uri.AbsolutePath == "/search")
            { provider = "google"; key = "q"; }
            else if ((host == "bing.com" || host == "www.bing.com") && uri.AbsolutePath == "/search")
            { provider = "bing"; key = "q"; }
            else if (host == "search.yahoo.com" && uri.AbsolutePath == "/search")
            { provider = "yahoo"; key = "p"; }
            else return false;

            foreach (string pair in uri.Query.TrimStart('?').Split('&'))
            {
                string[] parts = pair.Split(new[] { '=' }, 2);
                if (parts.Length != 2 || !Uri.UnescapeDataString(parts[0].Replace('+', ' ')).Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
                query = Uri.UnescapeDataString(parts[1].Replace('+', ' '));
                return query.Length > 0;
            }
            return false;
        }

        static bool IsCaptcha(Uri uri, string html)
        {
            return uri.AbsolutePath.StartsWith("/sorry/", StringComparison.OrdinalIgnoreCase) ||
                html.Contains("unusual traffic") ||
                html.Contains("captcha-form") ||
                html.Contains("g-recaptcha") ||
                html.Contains("recaptcha/api.js");
        }
    }
}
