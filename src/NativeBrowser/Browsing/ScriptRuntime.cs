using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Jint;
using NativeBrowser.Core;

namespace NativeBrowser.Browsing
{
    sealed class ScriptRuntime : IDisposable
    {
        readonly Engine engine;
        readonly Dictionary<int, Timer> timers = new Dictionary<int, Timer>();
        readonly ScriptDom dom;
        bool active;

        public ScriptRuntime(DomDocument document, FormState form, Action changed)
        {
            dom = new ScriptDom(document, form, changed);
            engine = new Engine(options => options.TimeoutInterval(TimeSpan.FromSeconds(2)));
            engine.SetValue("__dom", new Func<string, int, string, string, string>(dom.Call));
            engine.SetValue("__log", new Action<string>(s => Trace.WriteLine("[JavaScript] " + s)));
            engine.SetValue("__schedule", new Action<int, int, bool>(Schedule));
            engine.SetValue("__cancel", new Action<int>(Cancel));
            using (Stream stream = typeof(ScriptRuntime).Assembly.GetManifestResourceStream("NativeBrowser.Browsing.BrowserDom.js"))
            using (var reader = new StreamReader(stream))
                engine.Execute(reader.ReadToEnd());
        }

        public void Activate()
        {
            active = true;
            foreach (Timer timer in timers.Values) timer.Start();
        }

        public void Deactivate()
        {
            active = false;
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
            Execute("document.dispatchEvent(new Event('DOMContentLoaded', {bubbles:true})); window.dispatchEvent(new Event('load'));");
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

        public void Dispose()
        {
            active = false;
            foreach (Timer timer in timers.Values) timer.Dispose();
            timers.Clear();
            engine.Dispose();
        }
    }
}
