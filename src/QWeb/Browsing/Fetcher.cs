using Microsoft.Win32;
using QWeb.AdBlock;
using QWeb.Filtering;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace QWeb.Browsing
{
    public sealed class NavRequest
    {
        public Uri Uri;
        public string Method = "GET";
        public byte[] Body;
        public string ContentType;
        public Uri Referrer;
        public IDictionary<string, string> Headers;
        public Action<long, long, int> Progress;
        public Uri PageUri;
        public ResourceKind ResourceKind = ResourceKind.Other;
    }

    public sealed class FetchResult
    {
        public Uri FinalUri;
        public byte[] Data;
        public string MediaType = "";
        public string Charset;
        public int Status = 200;
        public string StatusText = "OK";
        public IDictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Loads http(s), file, data and about: resources.</summary>
    public static class Fetcher
    {
        public const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) QWeb/1.0";
        const int MaxBytes = 40 * 1024 * 1024;

        static Fetcher()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)12288; }
            catch (NotSupportedException) { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; }
            ServicePointManager.DefaultConnectionLimit = 24;
            ServicePointManager.Expect100Continue = false;
        }

        public static Task<FetchResult> FetchAsync(NavRequest req, CancellationToken ct)
        {
            return Task.Run(() => Fetch(req, ct), ct);
        }

        static FetchResult Html(Uri uri, string html)
        {
            return new FetchResult { FinalUri = uri, Data = Encoding.UTF8.GetBytes(html), MediaType = "text/html", Charset = "utf-8" };
        }

        public static FetchResult Fetch(NavRequest req, CancellationToken ct)
        {
            Uri uri = req.Uri;
            if ((uri.Scheme == "http" || uri.Scheme == "https") && req.ResourceKind != ResourceKind.Document)
            {
                FilterDecision decision = AdBlockService.Shared.Check(uri, req.PageUri ?? req.Referrer, req.ResourceKind);
                if (decision.IsBlocked)
                {
                    BrowserLog.Write("filter", "Blocked " + uri + " kind=" + req.ResourceKind + " rule=" + decision.Rule + " list=" + decision.List);
                    throw new WebException("Blocked by QWeb filter: " + decision.Rule + " [" + decision.List + "]", WebExceptionStatus.RequestCanceled);
                }
            }
            switch (uri.Scheme)
            {
                case "about":
                    return AboutResource(uri);
                case "file":
                    return FetchFile(uri);
                case "data":
                    return FetchData(uri);
                case "http":
                case "https":
                    return FetchHttp(req, ct);
                default:
                    throw new NotSupportedException("The '" + uri.Scheme + ":' protocol is not supported.");
            }
        }

        static FetchResult AboutResource(Uri uri)
        {
            string key = uri.AbsoluteUri;
            if (key.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                using (var bmp = new Bitmap(96, 48))
                using (var g = Graphics.FromImage(bmp))
                using (var ms = new MemoryStream())
                {
                    using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 96, 48), Color.FromArgb(255, 160, 40), Color.FromArgb(40, 120, 220), 0f)) g.FillRectangle(b, 0, 0, 96, 48);
                    using (var f = new Font("Segoe UI", 12f, FontStyle.Bold)) g.DrawString("PNG", f, Brushes.White, 30, 12);
                    bmp.Save(ms, ImageFormat.Png);
                    return new FetchResult { FinalUri = uri, Data = ms.ToArray(), MediaType = "image/png" };
                }
            }
            return Html(uri, BuiltInPages.Get(key));
        }

        static string MimeFor(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".htm": case ".html": case ".xhtml": return "text/html";
                case ".shtml": case ".shtm": return "text/html";
                case ".txt": case ".log": case ".md": case ".cs": case ".vb": case ".json": case ".xml": case ".js": case ".css": return "text/plain";
                case ".png": return "image/png";
                case ".jpg": case ".jpeg": case ".jfif": return "image/jpeg";
                case ".gif": return "image/gif";
                case ".bmp": return "image/bmp";
                case ".ico": return "image/x-icon";
                case ".tif": case ".tiff": return "image/tiff";
                case ".svg": return "image/svg+xml";
                case ".svgz": return "image/svg+xml+gzip";
                case ".webp": return "image/webp";
                case ".avif": return "image/avif";
                case ".heic": case ".heif": return "image/heic";
                case ".pdf": return "application/pdf";
                case ".mp4": return "video/mp4";
                case ".m4v": return "video/x-m4v";
                case ".webm": return "video/webm";
                case ".mov": return "video/quicktime";
                case ".avi": return "video/x-msvideo";
                case ".mkv": return "video/x-matroska";
                case ".mpg": case ".mpeg": return "video/mpeg";
                case ".m2v": return "video/mpeg2";
                case ".wmv": return "video/x-ms-wmv";
                case ".asf": return "video/x-ms-asf";
                case ".3gp": case ".3gpp": return "video/3gpp";
                case ".3g2": return "video/3gpp2";
                case ".ts": case ".m2ts": return "video/mp2t";
                case ".ogv": return "video/ogg";
                case ".flv": return "video/x-flv";
                case ".mpg4": case ".m4p": return "video/mp4";
                case ".mp3": return "audio/mpeg";
                case ".m4a": return "audio/mp4";
                case ".aac": return "audio/aac";
                case ".wav": return "audio/wav";
                case ".ogg": return "audio/ogg";
                case ".opus": return "audio/opus";
                case ".flac": return "audio/flac";
                case ".wma": return "audio/x-ms-wma";
                case ".mid": case ".midi": return "audio/midi";
                case ".aif": case ".aiff": return "audio/aiff";
                case ".amr": return "audio/amr";
                case ".ape": return "audio/ape";
                case ".ac3": return "audio/ac3";
                case ".dts": return "audio/vnd.dts";
                case ".ra": case ".ram": return "audio/vnd.rn-realaudio";
                case ".mka": return "audio/x-matroska";
                case ".m3u": case ".m3u8": return "application/vnd.apple.mpegurl";
                case ".pls": return "audio/x-scpls";
                case ".cue": return "application/x-cue";
                default: return RegisteredMime(path) ?? "application/octet-stream";
            }
        }

        static string RegisteredMime(string path)
        {
            try
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(Path.GetExtension(path)))
                {
                    if (key == null) return null;
                    string type = key.GetValue("Content Type") as string;
                    if (!string.IsNullOrWhiteSpace(type)) return type;
                    string perceived = key.GetValue("PerceivedType") as string;
                    if (string.Equals(perceived, "image", StringComparison.OrdinalIgnoreCase)) return "image/x-windows-registered";
                    if (string.Equals(perceived, "audio", StringComparison.OrdinalIgnoreCase)) return "audio/x-windows-registered";
                    if (string.Equals(perceived, "video", StringComparison.OrdinalIgnoreCase)) return "video/x-windows-registered";
                    return null;
                }
            }
            catch (Exception) { return null; }
        }

        static FetchResult FetchFile(Uri uri)
        {
            string path = uri.LocalPath;
            if (Directory.Exists(path))
            {
                var sb = new StringBuilder("<html><head><title>" + WebUtility.HtmlEncode(path) + "</title></head><body style='font-family:Segoe UI,Arial'><h2>" + WebUtility.HtmlEncode(path) + "</h2><ul>");
                var parent = Directory.GetParent(path);
                if (parent != null) sb.Append("<li><a href='" + new Uri(parent.FullName).AbsoluteUri + "'>[..]</a></li>");
                foreach (string d in Directory.GetDirectories(path)) sb.Append("<li><a href='" + new Uri(d).AbsoluteUri + "'>[" + WebUtility.HtmlEncode(Path.GetFileName(d)) + "]</a></li>");
                foreach (string f in Directory.GetFiles(path)) sb.Append("<li><a href='" + new Uri(f).AbsoluteUri + "'>" + WebUtility.HtmlEncode(Path.GetFileName(f)) + "</a></li>");
                sb.Append("</ul></body></html>");
                return Html(uri, sb.ToString());
            }
            byte[] data = File.ReadAllBytes(path);
            string mediaType = MimeFor(path);
            if (mediaType == "image/svg+xml+gzip")
            {
                using (var input = new MemoryStream(data))
                using (var gzip = new GZipStream(input, CompressionMode.Decompress))
                using (var output = new MemoryStream()) { gzip.CopyTo(output); data = output.ToArray(); }
                mediaType = "image/svg+xml";
            }
            return new FetchResult { FinalUri = uri, Data = data, MediaType = mediaType };
        }

        static FetchResult FetchData(Uri uri)
        {
            string s = uri.OriginalString.Substring(5);
            int comma = s.IndexOf(',');
            if (comma < 0) throw new FormatException("Invalid data: URI");
            string meta = s.Substring(0, comma), body = s.Substring(comma + 1);
            bool b64 = meta.EndsWith(";base64", StringComparison.OrdinalIgnoreCase);
            string mt = (b64 ? meta.Substring(0, meta.Length - 7) : meta).Split(';')[0].Trim().ToLowerInvariant();
            byte[] data = b64 ? Convert.FromBase64String(Uri.UnescapeDataString(body)) : Encoding.UTF8.GetBytes(Uri.UnescapeDataString(body));
            return new FetchResult { FinalUri = uri, Data = data, MediaType = mt.Length == 0 ? "text/plain" : mt };
        }

        static FetchResult FetchHttp(NavRequest req, CancellationToken ct)
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            BrowserLog.Write("network", req.Method + " " + req.Uri + " kind=" + req.ResourceKind +
                (req.Referrer == null ? "" : " referrer=" + req.Referrer));
            var wr = (HttpWebRequest)WebRequest.Create(req.Uri);
            wr.Method = req.Method;
            wr.UserAgent = UserAgent;
            Uri pageUri = req.PageUri ?? (req.ResourceKind == ResourceKind.Document ? req.Uri : req.Referrer ?? req.Uri);
            CookieContainer cookies = BrowserCookies.ForRequest(req.Uri, pageUri);
            bool persistCookies = BrowserCookies.IsPersistent(cookies);
            wr.CookieContainer = cookies;
            wr.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            wr.AllowAutoRedirect = true;
            wr.MaximumAutomaticRedirections = 12;
            // A stalled TLS handshake must not leave the UI on "Connecting" for
            // half a minute. Keep normal certificate validation and report the
            // request failure through the browser's existing error page.
            wr.Timeout = 10000;
            wr.ReadWriteTimeout = 10000;
            wr.Accept = "text/html,application/xhtml+xml,application/xml;q=0.9,image/*,*/*;q=0.8";
            wr.Headers[HttpRequestHeader.AcceptLanguage] = CultureInfo.CurrentUICulture.Name + ",en;q=0.6";
            if (req.Headers != null)
                foreach (var header in req.Headers)
                    if (!string.IsNullOrWhiteSpace(header.Key) && header.Value != null &&
                        !header.Key.Equals("Host", StringComparison.OrdinalIgnoreCase) &&
                        !header.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) &&
                        !header.Key.Equals("User-Agent", StringComparison.OrdinalIgnoreCase))
                        wr.Headers[header.Key] = header.Value;
            if (req.Referrer != null) { try { wr.Referer = req.Referrer.AbsoluteUri; } catch (Exception) { } }
            if (req.Body != null)
            {
                wr.ContentType = req.ContentType ?? "application/x-www-form-urlencoded";
                wr.ContentLength = req.Body.Length;
                using (Stream s = wr.GetRequestStream()) s.Write(req.Body, 0, req.Body.Length);
            }
            using (ct.Register(() => wr.Abort()))
            {
                HttpWebResponse resp;
                try { resp = (HttpWebResponse)wr.GetResponse(); }
                catch (WebException ex) when (ex.Response is HttpWebResponse)
                {
                    resp = (HttpWebResponse)ex.Response;
                }
                catch (WebException ex)
                {
                    ct.ThrowIfCancellationRequested();
                    BrowserLog.Write("network", "Request failed " + req.Uri + " status=" + ex.Status +
                        " elapsedMs=" + elapsed.ElapsedMilliseconds, ex);
                    throw;
                }
                using (resp)
                using (Stream rs = resp.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    if (resp.Headers[HttpResponseHeader.SetCookie] != null) BrowserCookies.Capture(resp.ResponseUri, persistCookies);
                    var buf = new byte[16384];
                    int n;
                    var progressClock = System.Diagnostics.Stopwatch.StartNew();
                    long lastProgress = -100;
                    while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                    {
                        ms.Write(buf, 0, n);
                        if (req.Progress != null && progressClock.ElapsedMilliseconds - lastProgress >= 50)
                        {
                            lastProgress = progressClock.ElapsedMilliseconds;
                            req.Progress(ms.Length, resp.ContentLength, (int)resp.StatusCode);
                        }
                        if (ms.Length > MaxBytes) break;
                    }
                    req.Progress?.Invoke(ms.Length, resp.ContentLength, (int)resp.StatusCode);
                    ct.ThrowIfCancellationRequested();
                    string ctype = resp.ContentType ?? "";
                    var res = new FetchResult
                    {
                        FinalUri = resp.ResponseUri,
                        Data = ms.ToArray(),
                        Status = (int)resp.StatusCode,
                        StatusText = resp.StatusDescription,
                        Headers = CopyHeaders(resp.Headers),
                        MediaType = ctype.Split(';')[0].Trim().ToLowerInvariant()
                    };
                    BrowserLog.Write("network", res.Status + " " + res.StatusText + " " + res.FinalUri +
                        " contentType=" + ctype + " bytes=" + res.Data.Length + " elapsedMs=" + elapsed.ElapsedMilliseconds +
                        (res.FinalUri != req.Uri ? " redirectedFrom=" + req.Uri : ""));
                    Match m = Regex.Match(ctype, @"charset\s*=\s*[""']?([\w\-]+)", RegexOptions.IgnoreCase);
                    if (m.Success) res.Charset = m.Groups[1].Value;
                    return res;
                }
            }
        }

        static IDictionary<string, string> CopyHeaders(WebHeaderCollection headers)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in headers.AllKeys)
                if (!string.IsNullOrEmpty(key)) result[key] = headers[key];
            return result;
        }

        /// <summary>Decodes bytes using BOM, HTTP charset, meta charset, then UTF-8 / Windows-1252.</summary>
        public static string Decode(byte[] data, string charset)
        {
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) return Encoding.UTF8.GetString(data, 3, data.Length - 3);
            if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE) return Encoding.Unicode.GetString(data, 2, data.Length - 2);
            if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);
            if (charset == null)
            {
                string head = Encoding.GetEncoding(28591).GetString(data, 0, Math.Min(data.Length, 2048));
                Match m = Regex.Match(head, @"<meta[^>]+charset\s*=\s*[""']?([\w\-]+)", RegexOptions.IgnoreCase);
                if (m.Success) charset = m.Groups[1].Value;
            }
            if (charset != null)
            {
                try { return Encoding.GetEncoding(charset).GetString(data); } catch (ArgumentException) { }
            }
            try { return new UTF8Encoding(false, true).GetString(data); }
            catch (DecoderFallbackException) { return Encoding.GetEncoding(1252).GetString(data); }
        }
    }
}
