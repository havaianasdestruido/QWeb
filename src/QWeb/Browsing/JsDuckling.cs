using QWeb.DOM.Duckling;
using QWeb.Filtering;
using QWeb.JS.Duckling;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Timer = System.Windows.Forms.Timer;

namespace QWeb.Browsing
{
    sealed class JsDuckling : IDisposable
    {
        readonly JavaScriptEngine engine;
        readonly Dictionary<int, Timer> timers = new Dictionary<int, Timer>();
        readonly ScriptDom dom;
        readonly Timer pump = new Timer { Interval = 30 };
        Action pollModule;
        readonly Dictionary<int, Task<FetchResult>> requests = new Dictionary<int, Task<FetchResult>>();
        readonly Dictionary<int, Tuple<Task<FetchResult>, bool>> dynamicScripts = new Dictionary<int, Tuple<Task<FetchResult>, bool>>();
        readonly Dictionary<int, CancellationTokenSource> requestTokens = new Dictionary<int, CancellationTokenSource>();
        readonly HashSet<int> binaryRequests = new HashSet<int>();
        readonly ConcurrentQueue<Tuple<int, long, long, int>> progress = new ConcurrentQueue<Tuple<int, long, long, int>>();
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        readonly Uri baseUri;
        readonly Action<Uri> navigate;
        readonly Action<BrowserNotificationEventArgs> notification;
        readonly Func<string, string> requestNotificationPermission;
        readonly Func<Point> screenPosition;
        static readonly Dictionary<string, Dictionary<string, string>> storage =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        bool active;
        bool disposed;

        public JsDuckling(DomDocument document, FormState form, Action changed, Action<DomElement> focus = null,
            Action titleChanged = null, Action<Uri> navigate = null, Func<DomElement, Rectangle> geometry = null,
            Func<Size> viewport = null, Action<BrowserNotificationEventArgs> notification = null,
            Func<string, string> requestNotificationPermission = null, Func<Point> screenPosition = null,
            PopupWindowManager popupHost = null, string windowId = "", string openerId = "")
        {
            this.navigate = navigate;
            this.notification = notification;
            this.requestNotificationPermission = requestNotificationPermission;
            this.screenPosition = screenPosition;
            dom = new ScriptDom(document, form, changed, focus, titleChanged, geometry);
            baseUri = document.BaseUri ?? new Uri("about:blank");
            engine = new JavaScriptEngine(baseUri, LoadModuleAsync);
            pump.Tick += (s, e) =>
            {
                try { engine.ProcessTasks(); pollModule?.Invoke(); CompleteProgress(); CompleteRequests(); CompleteScripts(); }
                catch (Exception ex) { BrowserLog.Write("javascript-pump", "Task pump failed", ex); }
            };
            engine.SetValue("__dom", new Func<string, int, string, string, string>(dom.Call));
            engine.SetValue("__log", new Action<string>(s => BrowserLog.Write("javascript-console", s)));
            engine.SetValue("__schedule", new Action<int, int, bool>(Schedule));
            engine.SetValue("__cancel", new Action<int>(Cancel));
            engine.SetValue("__resolve", new Func<string, string>(Resolve));
            engine.SetValue("__url", new Func<string, string, string>(ResolveUrl));
            engine.SetValue("__location", baseUri.AbsoluteUri);
            engine.SetValue("__userAgent", Fetcher.UserAgent);
            engine.SetValue("__viewport", new Func<string, int>(axis =>
            {
                Size size = viewport != null ? viewport() : new Size(CssValues.ViewportWidth, CssValues.ViewportHeight);
                return axis == "width" ? size.Width : size.Height;
            }));
            engine.SetValue("__screenX", new Func<int>(() => FindScreenPosition().X));
            engine.SetValue("__screenY", new Func<int>(() => FindScreenPosition().Y));
            System.Windows.Forms.Screen screen = System.Windows.Forms.Screen.PrimaryScreen;
            Rectangle screenBounds = screen == null ? new Rectangle(0, 0, 1920, 1080) : screen.Bounds;
            Rectangle workArea = screen == null ? new Rectangle(0, 0, 1920, 1040) : screen.WorkingArea;
            engine.SetValue("__screenWidth", screenBounds.Width);
            engine.SetValue("__screenHeight", screenBounds.Height);
            engine.SetValue("__screenAvailLeft", workArea.Left);
            engine.SetValue("__screenAvailTop", workArea.Top);
            engine.SetValue("__screenAvailWidth", workArea.Width);
            engine.SetValue("__screenAvailHeight", workArea.Height);
            engine.SetValue("__windowId", windowId ?? "");
            engine.SetValue("__openerId", openerId ?? "");
            engine.SetValue("__popupOpen", new Func<string, string, string, string>((url, name, features) =>
                popupHost == null ? "" : popupHost.Open(windowId, Resolve(url), name, features)));
            engine.SetValue("__popupAction", new Func<string, string, string, string>((id, action, value) =>
                popupHost == null ? (action == "closed" ? "true" : "") : popupHost.Action(id, action, value)));
            engine.SetValue("__postMessage", new Action<string, string, string>((target, json, targetOrigin) =>
            {
                if (popupHost != null) popupHost.PostMessage(target, windowId, json, targetOrigin);
            }));
            engine.SetValue("__navigate", new Action<string>(Navigate));
            engine.SetValue("__storage", new Func<string, string, string, string>(Storage));
            engine.SetValue("__fetch", new Action<int, string, string, string>(Fetch));
            engine.SetValue("__loadScript", new Action<int, string, string, bool>(LoadScript));
            engine.SetValue("__abortFetch", new Action<int>(id =>
            {
                if (requestTokens.TryGetValue(id, out var token)) token.Cancel();
            }));
            engine.SetValue("__fetchBinary", new Action<int, string, string, string>((id, url, method, body) =>
            {
                binaryRequests.Add(id);
                Fetch(id, url, method, body);
            }));
            engine.SetValue("__notificationPermission", new Func<string, string>(GetNotificationPermission));
            engine.SetValue("__requestNotificationPermission", new Func<string, string>(RequestNotificationPermission));
            engine.SetValue("__notificationShow", new Action<int, string, string, string>((id, title, body, tag) =>
            {
                var message = new BrowserNotificationEventArgs(baseUri.GetLeftPart(UriPartial.Authority), title, body, tag);
                this.notification?.Invoke(message);
            }));
            engine.SetValue("__notificationClose", new Action<int>(id => { }));
            string[] browserDomModules =
            {
                "BrowserDom.js",
                "BrowserDom.Network.js",
                "BrowserDom.Platform.js",
                "BrowserDom.Messaging.js"
            };
            foreach (string module in browserDomModules)
            {
                string resource = "QWeb.Browsing." + module;
                using (Stream stream = typeof(JsDuckling).Assembly.GetManifestResourceStream(resource))
                {
                    if (stream == null) throw new InvalidOperationException("Missing browser DOM module: " + resource);
                    BrowserLog.Write("javascript-init", "Loading " + module);
                    using (var reader = new StreamReader(stream)) engine.Execute(reader.ReadToEnd());
                    BrowserLog.Write("javascript-init", "Loaded " + module);
                }
            }
        }

        Point FindScreenPosition()
        {
            // The script runtime is owned by QWebView; the containing top-level form
            // supplies the browser window's screen position when one exists.
            return screenPosition != null ? screenPosition() : Point.Empty;
        }


        string GetNotificationPermission(string origin)
        {
            if (baseUri.Scheme != Uri.UriSchemeHttps && !string.Equals(baseUri.Host, "localhost", StringComparison.OrdinalIgnoreCase)) return "denied";
            return NotificationPermissionStore.Get(origin);
        }

        string RequestNotificationPermission(string origin)
        {
            string current = GetNotificationPermission(origin);
            if (current != "default") return current;
            if (baseUri.Scheme != Uri.UriSchemeHttps && !string.Equals(baseUri.Host, "localhost", StringComparison.OrdinalIgnoreCase)) return "denied";
            return requestNotificationPermission == null ? "denied" : requestNotificationPermission(origin);
        }

        public void Activate()
        {
            active = true;
            pump.Start();
            foreach (Timer timer in timers.Values) timer.Start();
        }

        public void PollNotifications()
        {
            if (!active) return;
            try { engine.Invoke("__pollNotifications"); }
            catch (Exception ex) { BrowserLog.Write("javascript", "Notification poll failed", ex); }
        }

        public void Deactivate()
        {
            active = false;
            pump.Stop();
            foreach (Timer timer in timers.Values) timer.Stop();
        }

        public void Execute(string source)
        {
            try { engine.Execute(source); }
            catch (Exception ex)
            {
                string error = JavaScriptEngine.JavaScriptError(ex);
                if (error == null) { BrowserLog.Write("javascript", "Script execution failed", ex); return; }
                BrowserLog.Write("javascript", error);
                var loc = System.Text.RegularExpressions.Regex.Match(error, @"<anonymous>:(\d+):(\d+)");
                if (loc.Success && int.TryParse(loc.Groups[1].Value, out int line) && int.TryParse(loc.Groups[2].Value, out int column))
                {
                    string[] lines = source.Split('\n');
                    if (line > 0 && line <= lines.Length)
                    {
                        string text = lines[line - 1]; int start = Math.Max(0, column - 100);
                        if (start < text.Length) BrowserLog.Write("javascript", "Source location " + line + ":" + column);
                    }
                }
            }
        }

        public bool Dispatch(DomElement element, string type, bool bubbles = true, bool cancelable = true)
        {
            if (!active) return true;
            // Resolve through the same node IDs used by the JavaScript wrappers.
            int id = dom.NodeId(element);
            try { return engine.InvokeBoolean("__dispatch", id, type, bubbles, cancelable); }
            catch (Exception ex) { BrowserLog.Write("javascript-event", "Event dispatch failed: " + type, ex); return true; }
        }

        public void Ready()
        {
            Execute("__readyState = 'interactive'; document.dispatchEvent(new Event('DOMContentLoaded', {bubbles:true})); __readyState = 'complete'; window.dispatchEvent(new Event('load'));");
        }

        public void Resize()
        {
            if (active) Execute("__resize()");
        }

        public void ReceiveMessage(string json, string origin)
        {
            if (!active) return;
            try { engine.Invoke("__receiveMessage", json ?? "null", origin ?? "null"); }
            catch (Exception ex) { BrowserLog.Write("javascript-message", "Message dispatch failed", ex); }
        }

        public bool DispatchKeyboard(string type, string key, string code, int keyCode, bool alt, bool control, bool shift)
        {
            if (!active) return false;
            try { return engine.InvokeBoolean("__keyboard", type, key, code, keyCode, alt, control, shift); }
            catch (Exception ex) { BrowserLog.Write("javascript-event", "Keyboard event dispatch failed: " + type, ex); return false; }
        }

        public Image CanvasImage(DomElement element) => dom.CanvasImage(element);

        public void ExecuteModule(string url, string source, Action completed)
        {
            try
            {
                engine.AddModule(url, source);
                var operation = engine.StartImport(url);
                pollModule = () =>
                {
                    if (!operation.IsCompleted) return;
                    pollModule = null;
                    try { operation.GetResult(); }
                    catch (Exception ex) { BrowserLog.Write("javascript-module", "Module evaluation failed " + url, ex); }
                    completed();
                };
                pollModule();
            }
            catch (Exception ex)
            {
                BrowserLog.Write("javascript-module", "Module load failed " + url, ex);
                completed();
            }
        }

        async Task<string> LoadModuleAsync(Uri uri, CancellationToken cancellationToken)
        {
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                linked.CancelAfter(15000);
                FetchResult result = await Fetcher.FetchAsync(new NavRequest { Uri = uri, Referrer = baseUri }, linked.Token);
                if (result.Status >= 400) throw new InvalidOperationException("Module request failed.");
                return Fetcher.Decode(result.Data, result.Charset);
            }
        }

        void Schedule(int id, int delay, bool repeat)
        {
            var timer = new Timer { Interval = Math.Max(1, delay) };
            timers[id] = timer;
            timer.Tick += (s, e) =>
            {
                if (!repeat) Cancel(id);
                try { engine.Invoke("__tick", id, repeat); }
                catch (Exception ex) { BrowserLog.Write("javascript-timer", "Timer callback failed", ex); }
            };
            if (active) timer.Start();
        }

        void Cancel(int id)
        {
            Timer timer;
            if (!timers.TryGetValue(id, out timer)) return;
            timers.Remove(id);
            timer.Dispose();
        }

        string Resolve(string url)
        {
            Uri result;
            return Uri.TryCreate(baseUri, url, out result) ? result.AbsoluteUri : "";
        }

        static string ResolveUrl(string url, string basis)
        {
            Uri result;
            if (!string.IsNullOrEmpty(basis) && Uri.TryCreate(new Uri(basis, UriKind.Absolute), url, out result))
                return result.AbsoluteUri;
            return Uri.TryCreate(url, UriKind.Absolute, out result) ? result.AbsoluteUri : "";
        }

        void Navigate(string url)
        {
            Uri target;
            if (navigate != null && Uri.TryCreate(Resolve(url), UriKind.Absolute, out target)) navigate(target);
        }

        string Storage(string op, string key, string value)
        {
            if (baseUri.Scheme != "http" && baseUri.Scheme != "https") return null;
            string origin = baseUri.GetLeftPart(UriPartial.Authority);
            Dictionary<string, string> items;
            if (!storage.TryGetValue(origin, out items)) storage[origin] = items = new Dictionary<string, string>();
            switch (op)
            {
                case "get": return items.TryGetValue(key, out string found) ? found : null;
                case "set": items[key] = value; break;
                case "remove": items.Remove(key); break;
                case "clear": items.Clear(); break;
                case "length": return items.Count.ToString();
                case "key": return int.TryParse(key, out int index) ? items.Keys.Skip(index).FirstOrDefault() : null;
            }
            return "";
        }

        void Fetch(int id, string url, string method, string body)
        {
            Uri uri;
            if (!Uri.TryCreate(Resolve(url), UriKind.Absolute, out uri) ||
                (uri.Scheme != "http" && uri.Scheme != "https" && uri.Scheme != "data" && uri.Scheme != "file"))
            {
                requests[id] = Task.FromException<FetchResult>(new InvalidOperationException("Invalid URL"));
                return;
            }
            var token = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            requestTokens[id] = token;
            requests[id] = Fetcher.FetchAsync(new NavRequest
            {
                Uri = uri,
                Method = method,
                Referrer = baseUri,
                PageUri = baseUri,
                ResourceKind = ResourceKind.XmlHttpRequest,
                Body = body.Length == 0 ? null : Encoding.UTF8.GetBytes(body),
                ContentType = "text/plain;charset=UTF-8",
                Progress = binaryRequests.Contains(id) ? (Action<long, long, int>)((loaded, total, status) =>
                    progress.Enqueue(Tuple.Create(id, loaded, total, status))) : null
            }, token.Token);
        }

        void CompleteProgress()
        {
            while (progress.TryDequeue(out var item))
                engine.Invoke("__xhrProgress", item.Item1, item.Item2, item.Item3, item.Item4);
        }

        void LoadScript(int id, string url, string source, bool module)
        {
            if (dynamicScripts.ContainsKey(id)) return;
            if (string.IsNullOrEmpty(url))
            {
                dynamicScripts[id] = Tuple.Create(Task.FromResult(new FetchResult
                { Data = Encoding.UTF8.GetBytes(source ?? ""), Charset = "utf-8", FinalUri = baseUri }), module);
                return;
            }
            if (!Uri.TryCreate(Resolve(url), UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "http" && uri.Scheme != "data" && uri.Scheme != "file")) return;
            dynamicScripts[id] = Tuple.Create(Fetcher.FetchAsync(new NavRequest { Uri = uri, Referrer = baseUri }, lifetime.Token), module);
        }

        void CompleteScripts()
        {
            foreach (int id in dynamicScripts.Where(p => p.Value.Item1.IsCompleted).Select(p => p.Key).ToList())
            {
                var entry = dynamicScripts[id]; dynamicScripts.Remove(id);
                try
                {
                    FetchResult result = entry.Item1.GetAwaiter().GetResult();
                    if (result.Status >= 400) { engine.Invoke("__scriptDone", id, false); continue; }
                    string source = Fetcher.Decode(result.Data, result.Charset);
                    if (entry.Item2) ExecuteModule(result.FinalUri.AbsoluteUri, source, () => engine.Invoke("__scriptDone", id, true));
                    else
                    {
                        engine.Invoke("__scriptStart", id);
                        try { Execute(source); } finally { engine.Invoke("__scriptEnd"); }
                        engine.Invoke("__scriptDone", id, true);
                    }
                }
                catch (Exception ex) { BrowserLog.Write("javascript-resource", "Dynamic script failed", ex); engine.Invoke("__scriptDone", id, false); }
            }
        }

        void CompleteRequests()
        {
            foreach (int id in requests.Where(r => r.Value.IsCompleted).Select(r => r.Key).ToList())
            {
                Task<FetchResult> task = requests[id];
                requests.Remove(id);
                if (requestTokens.TryGetValue(id, out var token)) { requestTokens.Remove(id); token.Dispose(); }
                try
                {
                    FetchResult result = task.GetAwaiter().GetResult();
                    if (binaryRequests.Remove(id))
                        engine.Invoke("__fetchBinaryDone", id, result.Status, Convert.ToBase64String(result.Data), result.FinalUri.AbsoluteUri);
                    else engine.Invoke("__fetchDone", id, result.Status, Fetcher.Decode(result.Data, result.Charset), result.FinalUri.AbsoluteUri);
                }
                catch (Exception ex)
                {
                    BrowserLog.Write("javascript-fetch", "Fetch failed", ex);
                    if (binaryRequests.Remove(id)) engine.Invoke("__fetchBinaryDone", id, 0, "", "");
                    else engine.Invoke("__fetchDone", id, 0, "", "");
                }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            active = false;
            lifetime.Cancel();
            foreach (var token in requestTokens.Values) token.Dispose();
            requestTokens.Clear();
            lifetime.Dispose();
            pump.Dispose();
            foreach (Timer timer in timers.Values) timer.Dispose();
            timers.Clear();
            dom.Dispose();
            engine.Dispose();
        }
    }
}
