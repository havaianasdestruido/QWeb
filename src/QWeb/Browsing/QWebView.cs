using QWeb.DOM.Duckling;
using QWeb.Filtering;
using QWeb.Rendering;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QWeb.Browsing
{
    /// <summary>
    /// The "WebBrowser control" of this project: fetches a document, parses HTML/CSS (C# core),
    /// then converts the DOM into native Win32 controls hosted inside this scrollable panel.
    /// </summary>
    public sealed partial class QWebView : Panel
    {
        public static bool UseCppTextRenderer { get; set; } = true;
        sealed class CssSource { public string Text; public Uri Base; }
        sealed class ScriptSource { public string Text; public string SourceUrl; public bool Deferred; public string ModuleUrl; }

        sealed class PageData
        {
            public DomDocument Doc;
            public List<CssSource> Sources = new List<CssSource>();
            public List<CssStylesheet> Sheets = new List<CssStylesheet>();
            public Uri FinalUri;
            public NavRequest Request;
            public string Title;
            public string Fragment;
            public FormState Form = new FormState();
            public bool HasMedia;
            public List<ScriptSource> Scripts = new List<ScriptSource>();
            public JsDuckling Runtime;
            public Dictionary<string, Image> Preloaded = new Dictionary<string, Image>();
        }

        sealed class HistoryItem
        {
            public Uri Uri;
            public NavRequest Request;
            public string Title;
            public PageData Page;
            public int ScrollY;
        }

        readonly List<HistoryItem> history = new List<HistoryItem>();
        int index = -1;
        PageData page;
        CancellationTokenSource cts;
        CancellationTokenSource imgCts = new CancellationTokenSource();
        Panel contentRoot;
        RenderingDuckling renderer;
        bool lastNeededScroll;
        int lastStyleWidth;
        int docGen;
        float zoom = 1f;

        Dictionary<string, Image> images = new Dictionary<string, Image>();
        readonly HashSet<string> pending = new HashSet<string>();
        readonly HashSet<string> failed = new HashSet<string>();
        readonly SemaphoreSlim imgSem = new SemaphoreSlim(6);
        readonly System.Windows.Forms.Timer relayoutTimer = new System.Windows.Forms.Timer { Interval = 150 };
        readonly System.Windows.Forms.Timer refreshTimer = new System.Windows.Forms.Timer();
        Uri refreshTarget;
        int refreshHops;
        readonly System.Windows.Forms.Timer scriptTimer = new System.Windows.Forms.Timer { Interval = 50 };
        readonly HashSet<PageData> scriptPages = new HashSet<PageData>();
        readonly PopupWindowManager popupHost;
        readonly string windowId;
        readonly string openerId;
        readonly bool ownsPopupHost;
        readonly bool isPopup;

        public Uri Url { get; private set; }
        public string DocumentTitle { get; private set; }
        public bool IsLoading { get; private set; }
        public Image Favicon { get; private set; }
        public bool CanGoBack { get { return index > 0; } }
        public bool CanGoForward { get { return index >= 0 && index < history.Count - 1; } }

        public event EventHandler<Uri> Navigating;
        public event EventHandler Navigated;
        public event EventHandler<string> TitleChanged;
        public event EventHandler<string> StatusTextChanged;
        public event EventHandler LoadingChanged;
        public event EventHandler<Uri> NewWindowRequested;
        public event EventHandler FaviconChanged;
        public event EventHandler ZoomChanged;
        public event EventHandler<BrowserNotificationEventArgs> NotificationRequested;
        public Func<string, string> RequestNotificationPermission { get; set; }

        public QWebView() : this(null, null, null) { }

        internal QWebView(PopupWindowManager popupHost, string windowId, string openerId)
        {
            ownsPopupHost = popupHost == null;
            this.popupHost = popupHost ?? new PopupWindowManager();
            this.windowId = windowId ?? ("window-" + Guid.NewGuid().ToString("N"));
            this.openerId = openerId ?? "";
            isPopup = !string.IsNullOrEmpty(openerId);
            AutoScroll = !isPopup;
            if (ownsPopupHost) this.popupHost.RegisterRoot(this.windowId, this);
            AutoScroll = !isPopup;
            AllowDrop = true;
            BackColor = Color.White;
            DoubleBuffered = true;
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
            DragEnter += (s, e) =>
            {
                string input;
                e.Effect = DropInput.TryGet(e.Data, out input) ? DragDropEffects.Copy : DragDropEffects.None;
            };
            DragDrop += (s, e) =>
            {
                string input;
                DropInput.TryGet(e.Data, out input);
                if (!string.IsNullOrWhiteSpace(input)) Navigate(input.Trim());
            };
            relayoutTimer.Tick += (s, e) => { relayoutTimer.Stop(); Render(ScrollY); };
            refreshTimer.Tick += (s, e) =>
            {
                refreshTimer.Stop();
                if (refreshTarget == null) return;
                if (++refreshHops > 5) { SetStatus("Automatic redirect limit reached"); return; }
                Uri target = refreshTarget;
                refreshTarget = null;
                var ignored = LoadAsync(new NavRequest { Uri = target, Referrer = page?.FinalUri }, 0, null);
            };
            scriptTimer.Tick += (s, e) =>
            {
                scriptTimer.Stop();
                if (page == null) return;
                page.Title = string.IsNullOrEmpty(page.Doc.Title) ? page.FinalUri.AbsoluteUri : page.Doc.Title;
                if (DocumentTitle != page.Title)
                {
                    DocumentTitle = page.Title;
                    TitleChanged?.Invoke(this, page.Title);
                }
                StyleEngine.Apply(page.Doc, page.Sheets);
                Render(ScrollY);
            };
            ContextMenuStrip = BuildMenu();
            Url = new Uri("about:blank");
            DocumentTitle = "";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (cts != null) cts.Cancel();
                imgCts.Cancel();
                relayoutTimer.Dispose();
                refreshTimer.Dispose();
                scriptTimer.Dispose();
                foreach (PageData p in scriptPages) p.Runtime.Dispose();
                if (ownsPopupHost) popupHost.Dispose();
            }
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------------ public API

        public float ZoomFactor
        {
            get { return zoom; }
            set
            {
                float z = Math.Max(0.3f, Math.Min(5f, value));
                if (Math.Abs(z - zoom) < 0.001f) return;
                zoom = z;
                Render(ScrollY);
                ZoomChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public int ScrollY { get { return -AutoScrollPosition.Y; } }

        public void ScrollBy(int dy)
        {
            AutoScrollPosition = new Point(-AutoScrollPosition.X, Math.Max(0, -AutoScrollPosition.Y + dy));
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            renderer?.ScrollFixed(ScrollY);
        }

        public static Uri ResolveInput(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return new Uri("about:blank");
            string lower = text.ToLowerInvariant();
            if (lower.StartsWith("about:") || lower.StartsWith("view-source:") || lower.StartsWith("data:")) return new Uri(text);
            Uri u;
            if (Regex.IsMatch(text, @"^[a-zA-Z][a-zA-Z0-9+.\-]*://") && Uri.TryCreate(text, UriKind.Absolute, out u)) return u;
            if ((Regex.IsMatch(text, @"^[a-zA-Z]:[\\/]") || text.StartsWith(@"\\")) && Uri.TryCreate(text, UriKind.Absolute, out u)) return u;
            bool hostLike = !text.Contains(" ") && (text.Contains(".") || lower.StartsWith("localhost") || Regex.IsMatch(text, @"^[\w\-]+:\d+(/.*)?$"));
            if (hostLike && Uri.TryCreate("http://" + text, UriKind.Absolute, out u)) return u;
            return new Uri("https://www.google.com/search?q=" + Uri.EscapeDataString(text));
        }

        public void Navigate(string input) { Navigate(new NavRequest { Uri = ResolveInput(input) }); }

        public void Navigate(NavRequest req)
        {
            req.ResourceKind = ResourceKind.Document;
            req.PageUri = req.Uri;
            refreshHops = 0;
            if (page != null && req.Method == "GET" && req.Body == null && !string.IsNullOrEmpty(req.Uri.Fragment) && SameDocument(req.Uri, page.FinalUri))
            {
                ScrollToAnchor(req.Uri.Fragment.TrimStart('#'));
                Url = req.Uri;
                Navigated?.Invoke(this, EventArgs.Empty);
                return;
            }
            var ignore = LoadAsync(req, 0, null);
        }

        static bool SameDocument(Uri a, Uri b)
        {
            return string.Equals(a.GetLeftPart(UriPartial.Query), b.GetLeftPart(UriPartial.Query), StringComparison.OrdinalIgnoreCase);
        }

        public void GoBack() { if (CanGoBack) GoTo(history[index - 1]); }
        public void GoForward() { if (CanGoForward) GoTo(history[index + 1]); }

        void GoTo(HistoryItem t)
        {
            if (index >= 0) history[index].ScrollY = ScrollY;
            if (t.Page != null)
            {
                if (cts != null) cts.Cancel();
                SetLoading(false);
                ShowPage(t.Page, 1, t, t.ScrollY);
            }
            else { var ignore = LoadAsync(t.Request, 1, t); }
        }

        public new void Refresh()
        {
            if (index < 0) return;
            var ignore = LoadAsync(history[index].Request, 2, history[index]);
        }

        public void RefreshRenderer() { Render(ScrollY); }

        public void Stop()
        {
            if (cts != null) cts.Cancel();
            imgCts.Cancel();
            imgCts = new CancellationTokenSource();
            SetLoading(false);
            SetStatus("Stopped");
        }

        public string GetSourceUrl() { return page != null ? page.FinalUri.AbsoluteUri : null; }

        public void ScrollToAnchor(string id)
        {
            int y;
            if (renderer != null && renderer.Anchors.TryGetValue(id, out y)) AutoScrollPosition = new Point(0, y);
            else if (string.IsNullOrEmpty(id)) AutoScrollPosition = new Point(0, 0);
        }

        // ------------------------------------------------------------------ loading pipeline

        void SetStatus(string s) { StatusTextChanged?.Invoke(this, s); }

        void SetLoading(bool v)
        {
            if (IsLoading == v) return;
            IsLoading = v;
            LoadingChanged?.Invoke(this, EventArgs.Empty);
        }

        async Task LoadAsync(NavRequest req, int kind, HistoryItem target)
        {
            var navigationClock = Stopwatch.StartNew();
            BrowserLog.Write("navigation", "Start " + req.Method + " " + req.Uri + " historyMode=" + kind);
            if (cts != null) cts.Cancel();
            var mine = new CancellationTokenSource();
            cts = mine;
            CancellationToken ct = mine.Token;
            refreshTimer.Stop();
            if (kind == 0 && index >= 0) history[index].ScrollY = ScrollY;
            SetLoading(true);
            if (Navigating != null) Navigating(this, req.Uri);
            SetStatus("Connecting to " + (req.Uri.IsAbsoluteUri && req.Uri.Scheme.StartsWith("http") ? req.Uri.Host : req.Uri.Scheme) + "â€¦");

            PageData p;
            try
            {
                p = await BuildPageAsync(req, ct);
            }
            catch (OperationCanceledException) { BrowserLog.Write("navigation", "Cancelled " + req.Uri + " elapsedMs=" + navigationClock.ElapsedMilliseconds); return; }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested) return;
                BrowserLog.Write("navigation", "Failed " + req.Uri, ex);
                string kindText = ex is WebException ? "network" : ex is UriFormatException || ex is ArgumentException ? "address" : "unknown";
                string detail = ex is WebException web && web.Status == WebExceptionStatus.NameResolutionFailure ? "The server name could not be found." : ex.Message;
                p = await BuildErrorPage(req, kindText, 0, "Connection failed", detail, ct);
            }
            if (ct.IsCancellationRequested || IsDisposed) return;
            if (p == null) { SetLoading(false); SetStatus("Done"); return; }
            ShowPage(p, kind, target, kind == 1 && target != null ? target.ScrollY : 0);
            BrowserLog.Write("navigation", "Complete " + req.Uri + " title=" + p.Title + " elapsedMs=" + navigationClock.ElapsedMilliseconds);
            if (cts == mine) SetLoading(false);
            SetStatus("Done");
        }

        static bool PrintOnly(string media)
        {
            return media != null && media.Trim().ToLowerInvariant() == "print";
        }

        async Task<PageData> BuildPageAsync(NavRequest req, CancellationToken ct)
        {
            bool viewSource = req.Uri.OriginalString.StartsWith("view-source:", StringComparison.OrdinalIgnoreCase);
            NavRequest real = req;
            if (viewSource) real = new NavRequest { Uri = new Uri(req.Uri.OriginalString.Substring(12)) };

            FetchResult r = await Fetcher.FetchAsync(real, ct);
            ct.ThrowIfCancellationRequested();
            if (r.Status >= 400)
            {
                string category = r.Status >= 500 ? "server" : r.Status >= 400 && r.Status < 500 ? "user" : "unknown";
                string heading = HttpHeading(r.Status);
                string detail = string.IsNullOrWhiteSpace(r.StatusText) ? heading : r.StatusText;
                return await BuildErrorPage(req, category, r.Status, heading, detail, ct);
            }
            string mt = r.MediaType ?? "";
            string html;
            Image preload = null;
            string preKey = null;

            if (viewSource)
                html = "<html><head><title>view-source:" + WebUtility.HtmlEncode(r.FinalUri.AbsoluteUri) + "</title></head><body style='margin:6px;background:#fff'><pre>" +
                       WebUtility.HtmlEncode(Fetcher.Decode(r.Data, r.Charset)) + "</pre></body></html>";
            else if (mt == "image/svg+xml" || r.FinalUri.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                html = "<html><head><title>" + WebUtility.HtmlEncode(Path.GetFileName(r.FinalUri.LocalPath)) + "</title></head><body style='margin:0'>" + Fetcher.Decode(r.Data, r.Charset) + "</body></html>";
            else if (mt.StartsWith("image/"))
            {
                preload = DecodeImage(r.Data);
                if (preload == null)
                {
                    if (OpenImageWithWindows(r)) return null;
                    OfferDownload(r);
                    return null;
                }
                preKey = r.FinalUri.AbsoluteUri;
                html = "<html><head><title>" + WebUtility.HtmlEncode(Path.GetFileName(r.FinalUri.LocalPath)) + "</title></head><body style='margin:0;background:#222'><center><img src='" +
                       WebUtility.HtmlEncode(r.FinalUri.AbsoluteUri) + "'></center></body></html>";
            }
            else if (mt == "application/pdf" || r.FinalUri.AbsolutePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                ShowPdfActions(r);
                return null;
            }
            else if (mt.StartsWith("audio/") || mt.StartsWith("video/") || IsAudioVideoPath(r.FinalUri.AbsolutePath))
            {
                ShowMediaActions(r);
                return null;
            }
            else if (mt == "" || mt == "text/html" || mt == "application/xhtml+xml")
                html = Fetcher.Decode(r.Data, r.Charset);
            else if (mt.StartsWith("text/") || mt.Contains("json") || mt.Contains("xml") || mt.Contains("javascript"))
                html = "<html><head><title>" + WebUtility.HtmlEncode(r.FinalUri.AbsoluteUri) + "</title></head><body style='margin:6px'><pre>" + WebUtility.HtmlEncode(Fetcher.Decode(r.Data, r.Charset)) + "</pre></body></html>";
            else
            {
                OfferDownload(r);
                return null;
            }

            PageData p = await BuildHtmlPage(html, viewSource ? req.Uri : r.FinalUri, req, ct, r.FinalUri);
            if (preload != null) p.Preloaded[preKey] = preload;
            return p;
        }

        static string HttpHeading(int status)
        {
            switch (status)
            {
                case 400: return "Bad request";
                case 401: return "Authentication required";
                case 403: return "Access denied";
                case 404: return "Page not found";
                case 408: return "Request timed out";
                case 429: return "Too many requests";
                case 500: return "Internal server error";
                case 502: return "Bad gateway";
                case 503: return "Service unavailable";
                case 504: return "Gateway timed out";
                default: return "HTTP error";
            }
        }

        async Task<PageData> BuildErrorPage(NavRequest req, string category, int status, string heading, string detail, CancellationToken ct)
        {
            string html = BuiltInPages.Error(req.Uri, category, status, heading, detail);
            return await BuildHtmlPage(html, req.Uri, req, ct);
        }

        async Task<PageData> BuildHtmlPage(string html, Uri shownUri, NavRequest req, CancellationToken ct, Uri baseUri = null)
        {
            var parseClock = Stopwatch.StartNew();
            BrowserLog.Write("document", "Parsing " + shownUri + " htmlBytes=" + Encoding.UTF8.GetByteCount(html ?? ""));
            if (baseUri == null) baseUri = shownUri;
            DomDocument doc = await Task.Run(() => HtmlParser.Parse(html), ct);
            doc.BaseUri = baseUri;
            foreach (DomElement b in doc.Root.Descendants())
                if (b.TagName == "base" && b.GetAttribute("href") != null)
                {
                    Uri nb;
                    if (Uri.TryCreate(baseUri, b.GetAttribute("href"), out nb)) doc.BaseUri = nb;
                    break;
                }

            var p = new PageData { Doc = doc, FinalUri = shownUri, Request = req, Title = doc.Title };
            if (string.IsNullOrEmpty(p.Title)) p.Title = shownUri.IsAbsoluteUri ? shownUri.AbsoluteUri : shownUri.ToString();
            if (req.Uri.IsAbsoluteUri && !string.IsNullOrEmpty(req.Uri.Fragment)) p.Fragment = req.Uri.Fragment.TrimStart('#');

            var order = new List<object>();
            var scripts = new List<Task<ScriptSource>>();
            int linkCount = 0;
            foreach (DomElement el in doc.Root.Descendants())
            {
                if (InsideNoScript(el)) continue;
                if (el.TagName == "script")
                {
                    string type = (el.GetAttribute("type") ?? "").Trim().ToLowerInvariant();
                    bool module = type == "module";
                    if (!module && type != "" && type != "text/javascript" && type != "application/javascript") continue;
                    string src = el.GetAttribute("src");
                    bool deferred = module || (el.HasAttribute("defer") && src != null);
                    Uri u;
                    if (src != null && Uri.TryCreate(doc.BaseUri, src, out u) &&
                        (u.Scheme == "http" || u.Scheme == "https" || u.Scheme == "file" || u.Scheme == "data"))
                        scripts.Add(FetchScriptAsync(u, baseUri, deferred, module, ct));
                    else if (src == null)
                        scripts.Add(Task.FromResult(new ScriptSource
                        {
                            Text = el.TextContent(),
                            SourceUrl = "inline#" + scripts.Count,
                            Deferred = deferred,
                            ModuleUrl = module ? new UriBuilder(doc.BaseUri) { Fragment = "inline-module-" + scripts.Count }.Uri.AbsoluteUri : null
                        }));
                }
                else if (el.TagName == "style" && !PrintOnly(el.GetAttribute("media")))
                    order.Add(new CssSource { Text = el.TextContent(), Base = doc.BaseUri });
                else if (el.TagName == "link" && linkCount < 24 && (el.GetAttribute("rel") ?? "").ToLowerInvariant().Contains("stylesheet") && !PrintOnly(el.GetAttribute("media")))
                {
                    Uri u;
                    string href = el.GetAttribute("href");
                    if (href != null && Uri.TryCreate(doc.BaseUri, href, out u) && (u.Scheme == "http" || u.Scheme == "https" || u.Scheme == "file"))
                    {
                        order.Add(FetchCssAsync(u, baseUri, ct));
                        linkCount++;
                    }
                }
            }
            foreach (object o in order)
            {
                var task = o as Task<CssSource>;
                CssSource src = task != null ? await task : (CssSource)o;
                if (src != null && !string.IsNullOrEmpty(src.Text)) p.Sources.Add(src);
            }
            foreach (Task<ScriptSource> task in scripts)
            {
                ScriptSource script = await task;
                if (script != null) p.Scripts.Add(script);
            }
            ct.ThrowIfCancellationRequested();

            CssValues.ViewportWidth = Math.Max(1, (int)(ClientSize.Width / zoom));
            CssValues.ViewportHeight = Math.Max(1, (int)(ClientSize.Height / zoom));
            lastStyleWidth = ClientSize.Width;
            p.Sheets = await Task.Run(() => ParseSheets(p.Sources), ct);
            foreach (CssStylesheet s in p.Sheets) if (s.HasMedia) p.HasMedia = true;
            await Task.Run(() => StyleEngine.Apply(doc, p.Sheets), ct);
            BrowserLog.Write("document", "Prepared " + shownUri + " nodes=" + doc.Root.Descendants().Count() +
                " stylesheets=" + p.Sheets.Count + " scripts=" + p.Scripts.Count +
                " noscript=" + doc.Root.Descendants().Count(e => e.TagName == "noscript") +
                " elapsedMs=" + parseClock.ElapsedMilliseconds);
            return p;
        }

        static List<CssStylesheet> ParseSheets(List<CssSource> sources)
        {
            var l = new List<CssStylesheet>();
            foreach (CssSource s in sources) l.Add(CssParser.Parse(s.Text, s.Base));
            return l;
        }

        static async Task<CssSource> FetchCssAsync(Uri u, Uri referrer, CancellationToken ct)
        {
            var elapsed = Stopwatch.StartNew();
            try
            {
                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    linked.CancelAfter(15000);
                    FetchResult r = await Fetcher.FetchAsync(new NavRequest { Uri = u, Referrer = referrer, PageUri = referrer, ResourceKind = ResourceKind.Stylesheet }, linked.Token);
                    if (r.Status >= 400) { BrowserLog.Write("stylesheet", "HTTP " + r.Status + " " + u); return null; }
                    BrowserLog.Write("stylesheet", "Loaded " + r.FinalUri + " bytes=" + r.Data.Length + " elapsedMs=" + elapsed.ElapsedMilliseconds);
                    return new CssSource { Text = Fetcher.Decode(r.Data, r.Charset), Base = r.FinalUri };
                }
            }
            catch (Exception ex) { BrowserLog.Write("stylesheet", "Failed " + u, ex); return null; }
        }

        static async Task<ScriptSource> FetchScriptAsync(Uri u, Uri referrer, bool deferred, bool module, CancellationToken ct)
        {
            var elapsed = Stopwatch.StartNew();
            try
            {
                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    linked.CancelAfter(15000);
                    FetchResult r = await Fetcher.FetchAsync(new NavRequest { Uri = u, Referrer = referrer, PageUri = referrer, ResourceKind = ResourceKind.Script }, linked.Token);
                    BrowserLog.Write("script-resource", "Loaded " + r.FinalUri + " status=" + r.Status +
                        " bytes=" + r.Data.Length + " deferred=" + deferred + " module=" + module +
                        " elapsedMs=" + elapsed.ElapsedMilliseconds);
                    return new ScriptSource
                    {
                        Text = Fetcher.Decode(r.Data, r.Charset),
                        SourceUrl = r.FinalUri.AbsoluteUri,
                        Deferred = deferred,
                        ModuleUrl = module ? u.AbsoluteUri : null
                    };
                }
            }
            catch (Exception ex) { BrowserLog.Write("script-resource", "Failed " + u, ex); return null; }
        }

        void ShowPage(PageData p, int kind, HistoryItem target, int scrollY)
        {
            page?.Runtime?.Deactivate();
            scriptTimer.Stop();
            page = p;
            docGen++;
            Dictionary<string, Image> old = images;
            images = new Dictionary<string, Image>(p.Preloaded);
            pending.Clear();
            failed.Clear();
            imgCts.Cancel();
            imgCts = new CancellationTokenSource();
            Favicon = null;

            Uri shown = p.FinalUri;
            if (!string.IsNullOrEmpty(p.Fragment) && string.IsNullOrEmpty(shown.Fragment)) { Uri withFrag; if (Uri.TryCreate(shown.AbsoluteUri + "#" + p.Fragment, UriKind.Absolute, out withFrag)) shown = withFrag; }
            Url = shown;
            DocumentTitle = p.Title;

            if (kind == 0)
            {
                var hi = new HistoryItem { Uri = shown, Request = p.Request, Title = p.Title, Page = p };
                if (index < history.Count - 1) history.RemoveRange(index + 1, history.Count - index - 1);
                history.Add(hi);
                index = history.Count - 1;
            }
            else if (kind == 1 && target != null)
            {
                index = history.IndexOf(target);
                target.Page = p;
                target.Title = p.Title;
            }
            else if (index >= 0)
            {
                history[index].Page = p;
                history[index].Title = p.Title;
                history[index].Uri = shown;
            }
            for (int i = 0; i < index - 8; i++) history[i].Page = null;

            if (p.Runtime == null)
            {
                p.Runtime = new JsDuckling(p.Doc, p.Form, () =>
                {
                    if (page == p && !IsDisposed && !scriptTimer.Enabled) scriptTimer.Start();
                }, el =>
                {
                    if (page == p) renderer?.FocusElement(el);
                }, () =>
                {
                    if (page != p) return;
                    p.Title = p.Doc.Title;
                    DocumentTitle = p.Title;
                    TitleChanged?.Invoke(this, p.Title);
                }, uri =>
                {
                    if (page == p && !IsDisposed && IsHandleCreated)
                        BeginInvoke(new Action(() => { if (page == p) Navigate(new NavRequest { Uri = uri, Referrer = p.FinalUri }); }));
                }, el =>
                {
                    Rectangle rect = renderer == null || page != p ? Rectangle.Empty : renderer.GetElementBounds(el);
                    if (!rect.IsEmpty) rect.Offset(AutoScrollPosition.X, AutoScrollPosition.Y);
                    return Rectangle.Round(new RectangleF(rect.X / zoom, rect.Y / zoom, rect.Width / zoom, rect.Height / zoom));
                }, () => new Size(Math.Max(1, (int)(ClientSize.Width / zoom)), Math.Max(1, (int)(ClientSize.Height / zoom))),
                n => NotificationRequested?.Invoke(this, n),
                origin => RequestNotificationPermission == null ? "denied" : RequestNotificationPermission(origin),
                () => { Form owner = FindForm(); return owner == null ? Point.Empty : owner.Location; },
                popupHost, windowId, openerId);
                scriptPages.Add(p);
                p.Runtime.Activate();
                RunScripts(p);
                p.Title = string.IsNullOrEmpty(p.Doc.Title) ? shown.AbsoluteUri : p.Doc.Title;
                DocumentTitle = p.Title;
                StyleEngine.Apply(p.Doc, p.Sheets);
            }
            else p.Runtime.Activate();
            foreach (PageData stale in scriptPages.Where(s => !history.Any(h => h.Page == s)).ToList())
            {
                stale.Runtime.Dispose();
                scriptPages.Remove(stale);
            }

            Render(scrollY);
            if (!string.IsNullOrEmpty(p.Fragment) && kind != 1) ScrollToAnchor(p.Fragment);
            foreach (Image im in old.Values) im.Dispose();

            TitleChanged?.Invoke(this, p.Title);
            Navigated?.Invoke(this, EventArgs.Empty);
            var ignore = LoadFaviconAsync(p, docGen);
            ScheduleMetaRefresh(p);
        }

        internal void ReceiveMessage(string json, string origin)
        {
            if (page != null && page.Runtime != null) page.Runtime.ReceiveMessage(json, origin);
        }

        void RunScripts(PageData p)
        {
            var scripts = new Queue<ScriptSource>(p.Scripts.OrderBy(s => s.Deferred));
            Action next = null;
            next = () =>
            {
                if (page != p || IsDisposed) return;
                while (scripts.Count > 0)
                {
                    ScriptSource script = scripts.Dequeue();
                    BrowserLog.Write("javascript", "Execute source=" + script.SourceUrl + " bytes=" + Encoding.UTF8.GetByteCount(script.Text ?? "") +
                        " deferred=" + script.Deferred + " module=" + (script.ModuleUrl != null));
                    if (script.ModuleUrl != null)
                    {
                        p.Runtime.ExecuteModule(script.ModuleUrl, script.Text, next);
                        return;
                    }
                    p.Runtime.Execute(script.Text);
                }
                p.Runtime.Ready();
                scriptTimer.Stop();
                scriptTimer.Start();
            };
            next();
        }

        void ScheduleMetaRefresh(PageData p)
        {
            foreach (DomElement m in p.Doc.Root.Descendants())
            {
                if (InsideNoScript(m)) continue;
                if (m.TagName != "meta" || (m.GetAttribute("http-equiv") ?? "").ToLowerInvariant() != "refresh") continue;
                Match mt = Regex.Match(m.GetAttribute("content") ?? "", @"^\s*(\d+)\s*(?:[;,]\s*(?:url\s*=\s*)?['""]?([^'""]+))?", RegexOptions.IgnoreCase);
                Uri target;
                if (!mt.Success || !mt.Groups[2].Success || !Uri.TryCreate(p.Doc.BaseUri, mt.Groups[2].Value.Trim(), out target)) return;
                int seconds;
                if (!int.TryParse(mt.Groups[1].Value, out seconds)) return;
                refreshTarget = target;
                BrowserLog.Write("navigation", "Meta refresh delaySeconds=" + mt.Groups[1].Value + " target=" + target);
                refreshTimer.Interval = (int)Math.Max(100, Math.Min(86400000L, (long)seconds * 1000));
                refreshTimer.Start();
                return;
            }
        }

        internal static bool InsideNoScript(DomElement element)
        {
            for (DomElement p = element.Parent; p != null; p = p.Parent)
                if (p.TagName == "noscript") return true;
            return false;
        }

        // ------------------------------------------------------------------ interaction

        void OnLinkClicked(DomElement a, Uri target, Keys mods)
        {
            if (page?.Runtime != null && !page.Runtime.Dispatch(a, "click")) return;
            string scheme = target.IsAbsoluteUri ? target.Scheme : "";
            if (scheme == "javascript")
            {
                page?.Runtime?.Execute(Uri.UnescapeDataString(target.OriginalString.Substring(11)));
                return;
            }
            if (scheme == "mailto" || scheme == "tel")
            {
                try { Process.Start(target.ToString()); } catch (Exception) { }
                return;
            }
            bool newWin = (mods & Keys.Control) != 0 || string.Equals(a.GetAttribute("target"), "_blank", StringComparison.OrdinalIgnoreCase);
            if (newWin) { NewWindowRequested?.Invoke(this, target); return; }
            Navigate(new NavRequest { Uri = target, Referrer = page != null ? page.FinalUri : null });
        }

        void SubmitForm(DomElement form, DomElement submitter)
        {
            if (page == null) return;
            if (!page.Runtime.Dispatch(form, "submit")) return;
            var data = FormSupport.Collect(form, submitter, page.Form);
            string action = (submitter != null ? submitter.GetAttribute("formaction") : null) ?? form.GetAttribute("action");
            Uri target;
            Uri baseUri = page.Doc.BaseUri;
            if (string.IsNullOrWhiteSpace(action)) target = new Uri(page.FinalUri.GetLeftPart(UriPartial.Path) + (string.IsNullOrEmpty(page.FinalUri.Query) ? "" : page.FinalUri.Query));
            else if (!Uri.TryCreate(baseUri, action.Trim(), out target)) return;
            if (target.Scheme == "javascript") { page.Runtime.Execute(Uri.UnescapeDataString(target.OriginalString.Substring(11))); return; }
            string method = ((submitter != null ? submitter.GetAttribute("formmethod") : null) ?? form.GetAttribute("method") ?? "get").ToLowerInvariant();
            string q = FormSupport.Encode(data);
            if (method == "post")
                Navigate(new NavRequest { Uri = target, Method = "POST", Body = Encoding.UTF8.GetBytes(q), ContentType = "application/x-www-form-urlencoded", Referrer = page.FinalUri });
            else
            {
                var ub = new UriBuilder(target) { Fragment = "", Query = q };
                Navigate(new NavRequest { Uri = ub.Uri, Referrer = page.FinalUri });
            }
        }

        ContextMenuStrip BuildMenu()
        {
            var m = new ContextMenuStrip();
            var back = new ToolStripMenuItem("Back", null, (s, e) => GoBack());
            var fwd = new ToolStripMenuItem("Forward", null, (s, e) => GoForward());
            var refresh = new ToolStripMenuItem("Refresh", null, (s, e) => Refresh());
            var src = new ToolStripMenuItem("View source", null, (s, e) =>
            {
                string u = GetSourceUrl();
                if (u != null && NewWindowRequested != null) NewWindowRequested(this, new Uri("view-source:" + u));
            });
            m.Items.AddRange(new ToolStripItem[] { back, fwd, new ToolStripSeparator(), refresh, new ToolStripSeparator(), src });
            m.Opening += (s, e) =>
            {
                back.Enabled = CanGoBack;
                fwd.Enabled = CanGoForward;
                src.Enabled = page != null && page.FinalUri.Scheme.StartsWith("http");
                AttachExtensionMenu(m);
            };
            return m;
        }

        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.PageUp:
                case Keys.PageDown:
                case Keys.Home:
                case Keys.End:
                case Keys.Space:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            bool prevented = DispatchKeyboard("keydown", e);
            int page = Math.Max(40, ClientSize.Height - 40);
            if (!prevented) switch (e.KeyCode)
                {
                    case Keys.Down: ScrollBy(48); e.Handled = true; break;
                    case Keys.Up: ScrollBy(-48); e.Handled = true; break;
                    case Keys.PageDown: ScrollBy(page); e.Handled = true; break;
                    case Keys.PageUp: ScrollBy(-page); e.Handled = true; break;
                    case Keys.Space: ScrollBy(e.Shift ? -page : page); e.Handled = true; break;
                    case Keys.Home: if (!e.Alt) { AutoScrollPosition = new Point(0, 0); e.Handled = true; } break;
                    case Keys.End: AutoScrollPosition = new Point(0, 1000000); e.Handled = true; break;
                }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            DispatchKeyboard("keyup", e);
            base.OnKeyUp(e);
        }

        bool DispatchKeyboard(string type, KeyEventArgs e)
        {
            if (page == null || page.Runtime == null) return false;
            string key = e.KeyCode >= Keys.A && e.KeyCode <= Keys.Z ? e.KeyCode.ToString().ToLowerInvariant() :
                e.KeyCode == Keys.Up ? "ArrowUp" : e.KeyCode == Keys.Down ? "ArrowDown" :
                e.KeyCode == Keys.Left ? "ArrowLeft" : e.KeyCode == Keys.Right ? "ArrowRight" : e.KeyCode.ToString();
            return page.Runtime.DispatchKeyboard(type, key, e.KeyCode.ToString(), (int)e.KeyCode, e.Alt, e.Control, e.Shift);
        }

        public void PollNotifications()
        {
            foreach (var p in scriptPages.ToArray()) p.Runtime?.PollNotifications();
        }
    }
}
