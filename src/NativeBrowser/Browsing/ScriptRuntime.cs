using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;
using Jint;
using NativeBrowser.Core;

namespace NativeBrowser.Browsing
{
    sealed class ScriptRuntime : IDisposable
    {
        readonly Engine engine;
        readonly Dictionary<int, Timer> timers = new Dictionary<int, Timer>();
        readonly ScriptDom dom;
        readonly ScriptModules modules;
        readonly Timer pump = new Timer { Interval = 30 };
        Action pollModule;
        readonly Dictionary<int, Task<FetchResult>> requests = new Dictionary<int, Task<FetchResult>>();
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        readonly Uri baseUri;
        readonly Action<Uri> navigate;
        static readonly Dictionary<string, Dictionary<string, string>> storage =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        bool active;
        bool disposed;

        public ScriptRuntime(DomDocument document, FormState form, Action changed, Action<DomElement> focus = null,
            Action titleChanged = null, Action<Uri> navigate = null)
        {
            this.navigate = navigate;
            dom = new ScriptDom(document, form, changed, focus, titleChanged);
            baseUri = document.BaseUri ?? new Uri("about:blank");
            modules = new ScriptModules(baseUri);
            engine = new Engine(options =>
            {
                options.TimeoutInterval(TimeSpan.FromSeconds(2));
                options.EnableModules(modules);
            });
            pump.Tick += (s, e) =>
            {
                try { engine.Advanced.ProcessTasks(); pollModule?.Invoke(); CompleteRequests(); }
                catch (Exception ex) { Trace.WriteLine("[JavaScript] " + ex.Message); }
            };
            engine.SetValue("__dom", new Func<string, int, string, string, string>(dom.Call));
            engine.SetValue("__log", new Action<string>(s => Trace.WriteLine("[JavaScript] " + s)));
            engine.SetValue("__schedule", new Action<int, int, bool>(Schedule));
            engine.SetValue("__cancel", new Action<int>(Cancel));
            engine.SetValue("__resolve", new Func<string, string>(Resolve));
            engine.SetValue("__url", new Func<string, string, string>(ResolveUrl));
            engine.SetValue("__location", baseUri.AbsoluteUri);
            engine.SetValue("__navigate", new Action<string>(Navigate));
            engine.SetValue("__storage", new Func<string, string, string, string>(Storage));
            engine.SetValue("__fetch", new Action<int, string, string, string>(Fetch));
            using (Stream stream = typeof(ScriptRuntime).Assembly.GetManifestResourceStream("NativeBrowser.Browsing.BrowserDom.js"))
            using (var reader = new StreamReader(stream))
                engine.Execute(reader.ReadToEnd());
        }

        public void Activate()
        {
            active = true;
            pump.Start();
            foreach (Timer timer in timers.Values) timer.Start();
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
            catch (Exception ex) { Trace.WriteLine("[JavaScript] " + ex.Message); }
        }

        public bool Dispatch(DomElement element, string type, bool bubbles = true, bool cancelable = true)
        {
            if (!active) return true;
            // Resolve through the same node IDs used by the JavaScript wrappers.
            int id = dom.NodeId(element);
            try { return engine.Invoke("__dispatch", id, type, bubbles, cancelable).AsBoolean(); }
            catch (Exception ex) { Trace.WriteLine("[JavaScript] " + ex.Message); return true; }
        }

        public void Ready()
        {
            Execute("__readyState = 'interactive'; document.dispatchEvent(new Event('DOMContentLoaded', {bubbles:true})); __readyState = 'complete'; window.dispatchEvent(new Event('load'));");
        }

        public void ExecuteModule(string url, string source, Action completed)
        {
            try
            {
                modules.Add(url, source);
                var operation = engine.Modules.StartImport(url);
                pollModule = () =>
                {
                    if (!operation.IsCompleted) return;
                    pollModule = null;
                    try { operation.GetResult(); }
                    catch (Exception ex) { Trace.WriteLine("[JavaScript] " + ex.Message); }
                    completed();
                };
                pollModule();
            }
            catch (Exception ex)
            {
                Trace.WriteLine("[JavaScript] " + ex.Message);
                completed();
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
                catch (Exception ex) { Trace.WriteLine("[JavaScript] " + ex.Message); }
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
            requests[id] = Fetcher.FetchAsync(new NavRequest
            {
                Uri = uri, Method = method, Referrer = baseUri,
                Body = body.Length == 0 ? null : Encoding.UTF8.GetBytes(body),
                ContentType = "text/plain;charset=UTF-8"
            }, lifetime.Token);
        }

        void CompleteRequests()
        {
            foreach (int id in requests.Where(r => r.Value.IsCompleted).Select(r => r.Key).ToList())
            {
                Task<FetchResult> task = requests[id];
                requests.Remove(id);
                try
                {
                    FetchResult result = task.GetAwaiter().GetResult();
                    engine.Invoke("__fetchDone", id, result.Status, Fetcher.Decode(result.Data, result.Charset), result.FinalUri.AbsoluteUri);
                }
                catch (Exception) { engine.Invoke("__fetchDone", id, 0, "", ""); }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            active = false;
            lifetime.Cancel();
            lifetime.Dispose();
            pump.Dispose();
            foreach (Timer timer in timers.Values) timer.Dispose();
            timers.Clear();
            engine.Dispose();
        }
    }
}
