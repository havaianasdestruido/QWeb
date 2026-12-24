using QWeb.DOM.Duckling;
using QWeb.Filtering;
using QWeb.Rendering;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QWeb.Browsing
{
    public sealed partial class QWebView
    {
        // ------------------------------------------------------------------ favicon

        async Task LoadFaviconAsync(PageData p, int gen)
        {
            if (!p.FinalUri.IsAbsoluteUri || !p.FinalUri.Scheme.StartsWith("http")) return;
            Uri icon = null;
            foreach (DomElement l in p.Doc.Root.Descendants())
            {
                if (l.TagName != "link" || !(l.GetAttribute("rel") ?? "").ToLowerInvariant().Contains("icon")) continue;
                Uri u;
                if (Uri.TryCreate(p.Doc.BaseUri, l.GetAttribute("href") ?? "", out u) && u.Scheme.StartsWith("http")) { icon = u; break; }
            }
            if (icon == null) Uri.TryCreate(p.FinalUri, "/favicon.ico", out icon);
            if (icon == null) return;
            try
            {
                FetchResult r = await Fetcher.FetchAsync(new NavRequest { Uri = icon, Referrer = p.FinalUri }, imgCts.Token);
                if (gen != docGen || IsDisposed) return;
                Image im = DecodeImage(r.Data);
                if (im == null) return;
                var bmp = new Bitmap(16, 16);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(im, 0, 0, 16, 16);
                }
                im.Dispose();
                Favicon = bmp;
                FaviconChanged?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex) { BrowserLog.Write("favicon", "Failed to load favicon", ex); }
        }

        // ------------------------------------------------------------------ images

        static Image DecodeImage(byte[] data)
        {
            try { return Image.FromStream(new MemoryStream(data)); }
            catch (Exception ex)
            {
                try { return new Icon(new MemoryStream(data)).ToBitmap(); }
                catch (Exception decodeError) { BrowserLog.Write("image", "Image decode failed", decodeError); return null; }
            }
        }

        bool OpenImageWithWindows(FetchResult result)
        {
            string name = Path.GetFileName(result.FinalUri.LocalPath);
            if (string.IsNullOrWhiteSpace(name)) name = "image" + ImageExtension(result.MediaType);
            string path = Path.Combine(Path.GetTempPath(), "QWeb-" + Guid.NewGuid().ToString("N") + "-" + name);
            try
            {
                File.WriteAllBytes(path, result.Data);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" });
                return true;
            }
            catch (Exception) { try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } return false; }
        }

        static string ImageExtension(string type)
        {
            switch ((type ?? "").ToLowerInvariant())
            {
                case "image/jpeg": return ".jpg";
                case "image/png": return ".png";
                case "image/gif": return ".gif";
                case "image/bmp": return ".bmp";
                case "image/tiff": return ".tif";
                case "image/webp": return ".webp";
                case "image/avif": return ".avif";
                case "image/heic": return ".heic";
                case "image/svg+xml": return ".svg";
                default: return ".img";
            }
        }

        static string ImageKey(Uri u) { return u.IsAbsoluteUri && u.Scheme == "data" ? u.OriginalString : u.AbsoluteUri; }

        Image GetImage(Uri u)
        {
            string key = ImageKey(u);
            Image img;
            if (images.TryGetValue(key, out img)) return img;
            if (failed.Contains(key)) return null;
            if (u.Scheme == "data")
            {
                try
                {
                    FetchResult r = Fetcher.Fetch(new NavRequest { Uri = u }, CancellationToken.None);
                    img = DecodeImage(r.Data);
                }
                catch (Exception ex) { BrowserLog.Write("image", "Failed data image " + key, ex); img = null; }
                if (img != null) images[key] = img; else failed.Add(key);
                return img;
            }
            if (u.Scheme != "http" && u.Scheme != "https" && u.Scheme != "file" && u.Scheme != "about") { failed.Add(key); return null; }
            if (pending.Add(key))
            {
                int gen = docGen;
                CancellationToken token = imgCts.Token;
                Uri referrer = page != null ? page.FinalUri : null;
                var ignore = Task.Run(async () =>
                {
                    Image result = null;
                    try
                    {
                        await imgSem.WaitAsync(token);
                        try
                        {
                            FetchResult r = await Fetcher.FetchAsync(new NavRequest { Uri = u, Referrer = referrer, PageUri = referrer, ResourceKind = ResourceKind.Image }, token);
                            result = DecodeImage(r.Data);
                        }
                        finally { imgSem.Release(); }
                    }
                    catch (Exception ex) { BrowserLog.Write("image", "Failed " + u, ex); result = null; }
                    if (token.IsCancellationRequested) { if (result != null) result.Dispose(); return; }
                    try { BeginInvoke(new Action(() => OnImageLoaded(key, result, gen))); }
                    catch (Exception) { if (result != null) result.Dispose(); }
                });
            }
            return null;
        }

        void OnImageLoaded(string key, Image img, int gen)
        {
            if (gen != docGen || IsDisposed) { if (img != null) img.Dispose(); return; }
            pending.Remove(key);
            if (img != null) images[key] = img; else failed.Add(key);
            if (img == null) BrowserLog.Write("image", "Decode failed " + key);
            relayoutTimer.Stop();
            relayoutTimer.Start();
        }

        // ------------------------------------------------------------------ rendering

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            if (page != null && IsHandleCreated)
            {
                page.Runtime?.Resize();
                relayoutTimer.Stop();
                relayoutTimer.Start();
            }
        }

        RenderContext MakeContext()
        {
            return new RenderContext
            {
                Doc = page.Doc,
                BaseUri = page.Doc.BaseUri,
                Form = page.Form,
                Dispatch = (el, type) => page?.Runtime?.Dispatch(el, type) ?? true,
                Zoom = zoom,
                GetImage = GetImage,
                GetCanvas = el => page?.Runtime?.CanvasImage(el),
                ImageFailed = u => failed.Contains(ImageKey(u)),
                LinkClicked = OnLinkClicked,
                FormSubmitted = SubmitForm,
                FormReset = f => { page.Form.Reset(f); Render(ScrollY); },
                HoverText = t => SetStatus(t ?? (IsLoading ? "Loadingâ€¦" : "Done"))
            };
        }

        void RestyleIfNeeded()
        {
            if (!page.HasMedia || Math.Abs(ClientSize.Width - lastStyleWidth) < 8) return;
            lastStyleWidth = ClientSize.Width;
            CssValues.ViewportWidth = Math.Max(320, (int)(ClientSize.Width / zoom));
            page.Sheets = ParseSheets(page.Sources);
            StyleEngine.Apply(page.Doc, page.Sheets);
        }

        void Render(int scrollY)
        {
            if (page == null || IsDisposed || !IsHandleCreated || ClientSize.Width < 50) return;
            var renderClock = Stopwatch.StartNew();
            DomElement focused = renderer?.FocusedElement();
            int[] selection = renderer?.FocusSelection(focused) ?? new[] { -1, 0 };
            RestyleIfNeeded();
            int sbw = SystemInformation.VerticalScrollBarWidth;
            int fullW = ClientSize.Width + (VScroll ? sbw : 0);
            int viewH = ClientSize.Height;
            RenderContext ctx = MakeContext();
            ctx.UseCppTextRenderer = UseCppTextRenderer;

            bool needScroll = lastNeededScroll;
            int h;
            var r = new RenderingDuckling(ctx);
            Panel root = r.Build(needScroll ? fullW - sbw : fullW, out h);
            if (!needScroll && h > viewH)
            {
                root.Dispose();
                needScroll = true;
                r = new RenderingDuckling(ctx);
                root = r.Build(fullW - sbw, out h);
            }
            else if (needScroll && h <= viewH)
            {
                root.Dispose();
                needScroll = false;
                r = new RenderingDuckling(ctx);
                root = r.Build(fullW, out h);
            }
            lastNeededScroll = needScroll;

            SuspendLayout();
            Panel oldRoot = contentRoot;
            Controls.Add(root);
            root.Location = new Point(0, 0);
            contentRoot = root;
            renderer = r;
            BackColor = r.PageBackground;
            if (oldRoot != null) { Controls.Remove(oldRoot); oldRoot.Dispose(); }
            ResumeLayout(true);
            if (scrollY > 0) AutoScrollPosition = new Point(0, scrollY);
            BrowserLog.Write("render", "url=" + page.FinalUri + " viewport=" + ClientSize.Width + "x" + viewH +
                " contentHeight=" + h + " scroll=" + needScroll + " controls=" + r.ControlCount +
                " textBackend=" + (ctx.UseCppTextRenderer ? "cpp-gdi" : "csharp-controls") +
                " elapsedMs=" + renderClock.ElapsedMilliseconds);
            renderer?.ScrollFixed(ScrollY);
            renderer?.RestoreFocus(focused, selection[0], selection[1]);
        }

    }
}
