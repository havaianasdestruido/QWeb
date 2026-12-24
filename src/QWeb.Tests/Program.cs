using QWeb.Browsing;
using QWeb.Controls;
using QWeb.DOM.Duckling;
using QWeb.Rendering;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

class Program
{
    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (Array.IndexOf(args, "--perf") >= 0) { PerformanceBenchmark.Run(); return; }
        int siteIndex = Array.IndexOf(args, "--site");
        if (siteIndex >= 0 && siteIndex + 1 < args.Length)
        {
            int waitIndex = Array.IndexOf(args, "--wait");
            int delay = waitIndex >= 0 && waitIndex + 1 < args.Length && int.TryParse(args[waitIndex + 1], out int ms) ? Math.Max(1, ms) : 1500;
            RenderSite(args[siteIndex + 1], delay); return;
        }
        if (Array.IndexOf(args, "--render") >= 0) { RenderSite("https://havaianasdestruido.github.io/"); return; }
        if (Array.IndexOf(args, "--search") >= 0) { RenderSite("test"); return; }
        Check(QWebView.ResolveInput("test").AbsoluteUri == "https://www.google.com/search?q=test", "Google search URL");
        float responsive = 0, minimum = 0, invalid = 0;
        Check(CssValues.TryLength("clamp(100px, calc(50% - 2 * 10px), 400px)", 16, 600, out responsive) && Math.Abs(responsive - 280) < 0.01f, "nested CSS math");
        Check(CssValues.TryLength("min(20vw, max(10px, 2em))", 16, 600, out minimum) && minimum > 0, "CSS min and max");
        Check(!CssValues.TryLength("calc(10px / 0)", 16, 600, out invalid), "CSS division by zero");
        Check(CssValues.ParseColor("#ff000080").Value.A == 128 && CssValues.ParseColor("rgba(0, 0, 255, 50%)").Value.A == 128 && CssValues.ParseColor("hsl(120 100% 50% / 0.25)").Value.A == 64, "CSS color alpha");
        int oldWidth = CssValues.ViewportWidth, oldHeight = CssValues.ViewportHeight;
        CssValues.ViewportWidth = 800; CssValues.ViewportHeight = 600;
        var media = CssParser.Parse("@media (width >= 700px) and (orientation: landscape) { a { color:red } } @media (max-height: 500px) { b { color:blue } } @media (unknown: value) { c { color:red } }");
        Check(media.Rules.Count == 1, "media ranges and orientation");
        CssValues.ViewportWidth = oldWidth; CssValues.ViewportHeight = oldHeight;
        var legendDoc = HtmlParser.Parse("<fieldset style='width:250px'><legend>Top 5 · <strong>most starred</strong></legend></fieldset>");
        StyleEngine.Apply(legendDoc, new List<CssStylesheet>());
        using (var root = new RenderingDuckling(new RenderContext { Doc = legendDoc, Form = new FormState() }).Build(500, out int legendHeight))
        {
            var runs = new List<Rectangle>();
            CollectTextRuns(root, runs);
            Check(runs.Count >= 2 && Math.Abs(runs[0].Top - runs[1].Top) < 4, "mixed-font legend stays on one line");
        }
        var justifyDoc = HtmlParser.Parse("<div style='width:130px;text-align:justify'>one two three four five six seven eight nine ten</div>");
        StyleEngine.Apply(justifyDoc, new List<CssStylesheet>());
        using (var root = new RenderingDuckling(new RenderContext { Doc = justifyDoc, Form = new FormState() }).Build(500, out int justifyHeight))
        {
            var runs = new List<Rectangle>();
            CollectTextRuns(root, runs);
            Check(runs.Count > 2 && runs[0].Top == runs[1].Top, "justified wrapped line");
            int right = 0;
            foreach (Rectangle bounds in runs) if (bounds.Top == runs[0].Top) right = Math.Max(right, bounds.Right);
            Check(right >= 128, "justified line fills width");
        }
        var implicitHead = HtmlParser.Parse("<title>Example</title><style>p{color:red}</style><p>Body</p>");
        Check(implicitHead.Head.FirstDescendant("title") != null && implicitHead.Body.FirstDescendant("p") != null,
            "implicit head and body");
        var noScript = HtmlParser.Parse("<noscript><meta http-equiv='refresh' content='0;url=/retry'></noscript>");
        Check(QWebView.InsideNoScript(noScript.Root.FirstDescendant("meta")), "noscript refresh ignored");
        Check(HtmlParser.Parse("<p>&nbsp</p>").Body.TextContent() == "\u00a0", "semicolonless HTML entity");
        var gradientDoc = HtmlParser.Parse("<div id='gradient' style='width:100px;height:40px;background:linear-gradient(to right, red, lime 50%, blue)'></div>");
        var svgDoc = HtmlParser.Parse("<svg id='icon' width='40' height='40' viewBox='0 0 20 20'><path fill='red' d='M0 0 H20 V20 H0 Z'/></svg>");
        StyleEngine.Apply(svgDoc, new List<CssStylesheet>());
        using (var root = new RenderingDuckling(new RenderContext { Doc = svgDoc, Form = new FormState() }).Build(100, out int svgHeight))
        {
            Control icon = FindControl(root, svgDoc.GetElementById("icon"));
            Check(icon != null, "SVG control");
            using (var bitmap = new Bitmap(icon.Width, icon.Height))
            {
                icon.DrawToBitmap(bitmap, icon.ClientRectangle);
                Check(bitmap.GetPixel(icon.Width / 2, icon.Height / 2).R > 200 && bitmap.GetPixel(icon.Width / 2, icon.Height / 2).G < 50, "native SVG path");
            }
        }
        StyleEngine.Apply(gradientDoc, new List<CssStylesheet>());
        using (var root = new RenderingDuckling(new RenderContext { Doc = gradientDoc, Form = new FormState() }).Build(500, out int gradientHeight))
        {
            Control box = FindControl(root, gradientDoc.GetElementById("gradient"));
            Check(box != null, "gradient box");
            using (var bitmap = new Bitmap(box.Width, box.Height))
            {
                box.DrawToBitmap(bitmap, box.ClientRectangle);
                Check(bitmap.GetPixel(5, 20).R > bitmap.GetPixel(5, 20).B && bitmap.GetPixel(95, 20).B > bitmap.GetPixel(95, 20).R, "gradient direction");
            }
        }
        var layoutDoc = HtmlParser.Parse("<div id='parent' style='position:relative;width:200px;height:100px'><div id='child' style='position:absolute;left:12px;top:9px;width:30px;height:20px'></div></div>");
        StyleEngine.Apply(layoutDoc, new List<CssStylesheet>());
        var layout = new RenderingDuckling(new RenderContext { Doc = layoutDoc, Form = new FormState() });
        using (var root = layout.Build(500, out int height))
        {
            Control parent = FindControl(root, layoutDoc.GetElementById("parent"));
            Control child = FindControl(root, layoutDoc.GetElementById("child"));
            Check(parent != null && child != null, "positioned boxes");
            int x = 0, y = 0;
            for (Control c = child; c != parent && c != null; c = c.Parent) { x += c.Left; y += c.Top; }
            Check(x == 12 && y == 9, "absolute containing block");
            Rectangle childBounds = layout.GetElementBounds(layoutDoc.GetElementById("child"));
            Check(childBounds.Width == 30 && childBounds.Height == 20, "DOM block geometry");
        }
        var flexDoc = HtmlParser.Parse("<div style='display:flex;width:300px;gap:10px'><div id='a' style='position:relative;flex:1'></div><div id='b' style='position:relative;flex:2'></div></div>");
        StyleEngine.Apply(flexDoc, new List<CssStylesheet>());
        using (var root = new RenderingDuckling(new RenderContext { Doc = flexDoc, Form = new FormState() }).Build(500, out int height))
        {
            Control a = FindControl(root, flexDoc.GetElementById("a"));
            Control b = FindControl(root, flexDoc.GetElementById("b"));
            Check(a != null && b != null && a.Width >= 96 && b.Width >= 192, "flex growth");
        }
        var gridDoc = HtmlParser.Parse("<div style='display:grid;width:300px;grid-template-columns:repeat(3, 1fr);gap:10px'><div id='a' style='position:relative;height:20px'></div><div id='b' style='position:relative;height:20px'></div><div id='c' style='position:relative;height:20px'></div></div>");
        StyleEngine.Apply(gridDoc, new List<CssStylesheet>());
        using (var root = new RenderingDuckling(new RenderContext { Doc = gridDoc, Form = new FormState() }).Build(500, out int height))
        {
            Control a = FindControl(root, gridDoc.GetElementById("a"));
            Control b = FindControl(root, gridDoc.GetElementById("b"));
            Check(a != null && b != null && a.Width >= 93 && b.Parent.Left > a.Parent.Left, "grid tracks");
        }
        var doc = HtmlParser.Parse("<html><head><title>Before</title></head><body><button id='b'>Go</button><p id='p'>Old</p></body></html>");
        doc.BaseUri = new Uri("https://example.test/page");
        int changes = 0;
        using (var runtime = new JsDuckling(doc, new FormState(), () => changes++))
        {
            runtime.Activate();
            runtime.Execute("document.title = 'After'; let p = document.querySelector('#p'); p.textContent = 'New';");
            Check(doc.Title == "After", "document title");
            Check(doc.GetElementById("p").TextContent() == "New", "text mutation");
            runtime.Execute("document.getElementById('b').addEventListener('click', e => { p.textContent = 'Clicked'; e.preventDefault(); });");
            Check(!runtime.Dispatch(doc.GetElementById("b"), "click"), "cancel click");
            Check(doc.GetElementById("p").TextContent() == "Clicked", "event handler");
            runtime.Execute("let el = document.createElement('span'); el.classList.add('added'); document.body.appendChild(el);");
            Check(doc.Body.FirstDescendant("span")?.HasClass("added") == true, "create and append");
            runtime.Execute("let frag = document.createDocumentFragment(); let one = document.createElement('i'); let two = document.createElement('b'); frag.append(one, two); document.body.appendChild(frag); one.classList.add('old'); one.classList.replace('old', 'new');");
            Check(doc.Body.FirstDescendant("i")?.HasClass("new") == true && doc.Body.FirstDescendant("b") != null, "fragment insertion and tokens");
            runtime.Execute("if (frag.childNodes.length !== 0) throw Error('fragment not drained'); two.replaceWith(document.createTextNode('replacement'));");
            Check(doc.Body.FirstDescendant("b") == null, "node replacement");
            runtime.Execute("let lifecycle = []; class SampleElement extends HTMLElement { static get observedAttributes() { return ['value']; } constructor() { super(); lifecycle.push('construct'); } connectedCallback() { lifecycle.push('connect'); } disconnectedCallback() { lifecycle.push('disconnect'); } attributeChangedCallback() { lifecycle.push('attribute'); } } customElements.define('sample-element', SampleElement); let sample = document.createElement('sample-element'); sample.setAttribute('value', 'a'); document.body.appendChild(sample); sample.remove(); document.title = lifecycle.join(',');");
            Check(doc.Title == "construct,attribute,connect,disconnect", "custom element lifecycle");
            runtime.Execute("let seen = 0; let observer = new MutationObserver(records => { seen += records.length; document.title = String(seen); }); observer.observe(document.body, {attributes:true, subtree:true}); p.setAttribute('data-test', '1');");
            var observerWait = Stopwatch.StartNew();
            while (doc.Title != "1" && observerWait.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
            Check(doc.Title == "1", "mutation observer delivery");
            runtime.Execute("observer.disconnect(); document.title = p.getBoundingClientRect().width + ':' + matchMedia('(min-width: 1px)').matches;");
            Check(doc.Title.EndsWith(":true"), "DOM geometry and media query APIs");
            runtime.Execute("let next = one.nextSibling; document.body.insertBefore(one, one); if (one.nextSibling !== next) throw Error('self insertion moved node');");
            Check(changes > 0, "mutation notification");
            runtime.Execute("document.title = new URL('/path?q=test', 'https://example.com/').hostname + ':' + new URLSearchParams({q:'a b'}).toString();");
            Check(doc.Title == "example.com:q=a+b", "URL polyfills");
            runtime.Execute("document.title = String(new TextDecoder().decode(new TextEncoder().encode('hello')));");
            Check(doc.Title == "hello", "UTF-8 polyfills");
            runtime.Execute("p.dataset.exampleValue = 'ok'; document.title = p.closest('body') && p.dataset.exampleValue;");
            Check(doc.Title == "ok", "DOM conveniences");
            runtime.Execute("document.title = atob(btoa('hello')) + ':' + document.querySelector('body > p').id;");
            Check(doc.Title == "hello:p", "base64 and child selector");
            runtime.Execute("let order = []; document.body.addEventListener('sample', () => order.push('capture'), true); p.addEventListener('sample', () => order.push('target'), {once:true}); document.body.addEventListener('sample', () => order.push('bubble')); p.dispatchEvent(new Event('sample', {bubbles:true})); document.title = order.join(',');");
            Check(doc.Title == "capture,target,bubble", "event propagation");
            runtime.Execute("let copy = p.cloneNode(true); copy.id = 'copy'; document.body.append(copy, 'tail'); document.title = copy.isConnected + ':' + copy.textContent;");
            Check(doc.Title == "true:Clicked", "clone and append");
            runtime.Execute("let u = new URL('https://example.test/'); u.searchParams.set('q', 'two words'); localStorage.setItem('key', 'value'); document.title = u.search + ':' + localStorage.getItem('key');");
            Check(doc.Title == "?q=two+words:value", "URL parameters and storage");
            runtime.Execute("p.style.backgroundColor = 'red';");
            Check(doc.GetElementById("p").GetAttribute("style").Contains("background-color:red"), "style mutation");
            runtime.Execute("fetch('data:text/plain,hello').then(r => r.text()).then(t => document.title = t);");
            var fetchWait = Stopwatch.StartNew();
            while (doc.Title != "hello" && fetchWait.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
            Check(doc.Title == "hello", "fetch promise");
            runtime.Execute("let xhr = new XMLHttpRequest(); xhr.open('GET', 'data:text/plain,hello'); xhr.responseType = 'blob'; xhr.onprogress = e => { if (!e.lengthComputable || e.loaded !== 5) document.title = 'bad progress'; }; xhr.onload = () => document.title = xhr.response.size + ':' + xhr.status; xhr.send();");
            fetchWait.Restart();
            while (doc.Title != "5:200" && fetchWait.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
            Check(doc.Title == "5:200", "XHR binary response");
            runtime.Execute("let canvas = document.createElement('canvas'); canvas.id = 'paint'; canvas.width = 20; canvas.height = 20; let ctx = canvas.getContext('2d'); ctx.fillStyle = 'red'; ctx.fillRect(0, 0, 20, 20); document.body.appendChild(canvas); document.title = String(ctx.measureText('hello').width);");
            var canvasImage = (Bitmap)runtime.CanvasImage(doc.GetElementById("paint"));
            Check(canvasImage.GetPixel(10, 10).R > 200 && double.Parse(doc.Title, System.Globalization.CultureInfo.InvariantCulture) > 0, "native canvas drawing and text metrics");
            runtime.Execute("let dynamic = document.createElement('script'); dynamic.src = 'data:text/javascript,document.title%3D%22dynamic%20loaded%22'; document.head.appendChild(dynamic);");
            fetchWait.Restart();
            while (doc.Title != "dynamic loaded" && fetchWait.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
            Check(doc.Title == "dynamic loaded", "dynamic script loading");
            runtime.Execute("document.title = [typeof Window, typeof DOMException, typeof NodeFilter, typeof document.implementation, document.defaultView === window].join(',');");
            Check(doc.Title == "function,function,object,object,true", "browser document primitives");
            bool done = false;
            runtime.ExecuteModule("https://example.test/main.js",
                "import {value} from 'data:text/javascript,export%20const%20value%20%3D%2042'; document.title = String(value);",
                () => done = true);
            var wait = Stopwatch.StartNew();
            while (!done && wait.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
            Check(done && doc.Title == "42", "module import");
        }
        Console.WriteLine("JavaScript DOM checks passed.");
    }

    static Control FindControl(Control root, DomElement element)
    {
        if (root.Tag == element) return root;
        foreach (Control child in root.Controls)
        {
            Control found = FindControl(child, element);
            if (found != null) return found;
        }
        return null;
    }

    static void CollectTextRuns(Control root, List<Rectangle> runs)
    {
        if (root is HtmlLabel label) runs.Add(label.Bounds);
        if (root is QWeb.Controls.NativeTextLayer layer)
            for (int i = 0; i < layer.RunCount; i++) runs.Add(layer.GetRunBounds(i));
        foreach (Control child in root.Controls) CollectTextRuns(child, runs);
    }

    static void RenderSite(string address, int delay = 1500)
    {
        using (var watchdog = new System.Threading.CancellationTokenSource())
        {
            System.Threading.Tasks.Task.Run(async () =>
            {
                try { await System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(65), watchdog.Token); }
                catch (OperationCanceledException) { return; }
                Console.Error.WriteLine("Site smoke test timed out while the UI thread was blocked: " + address);
                Environment.Exit(2);
            });
            Trace.Listeners.Add(new TextWriterTraceListener(Console.Error));
            Trace.AutoFlush = true;
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            using (var form = new Form { ClientSize = new Size(1280, 800), TopMost = true, StartPosition = FormStartPosition.CenterScreen })
            using (var view = new QWebView { Dock = DockStyle.Fill })
            using (var timeout = new System.Windows.Forms.Timer { Interval = 60000 })
            using (var settle = new System.Windows.Forms.Timer { Interval = delay })
            {
                Application.ThreadException += (s, e) => { Console.Error.WriteLine(e.Exception); Environment.ExitCode = 1; form.Close(); };
                form.Controls.Add(view);
                timeout.Tick += (s, e) => { Environment.ExitCode = 1; form.Close(); };
                settle.Tick += (sender, args) =>
                {
                    settle.Stop();
                    timeout.Stop();
                    if (view.ClientSize.Width > 0 && view.ClientSize.Height > 0)
                    {
                        using (var bitmap = new Bitmap(view.ClientSize.Width, view.ClientSize.Height))
                        {
                            view.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                            bitmap.Save("native-render.png");
                        }
                    }
                    form.Close();
                };
                view.Navigated += (s, e) =>
                {
                    Console.WriteLine("Navigated: " + view.Url + " | " + view.DocumentTitle);
                    settle.Stop();
                    settle.Start();
                };
                form.Shown += (s, e) => { timeout.Start(); Console.WriteLine("Navigating: " + address); view.Navigate(address); };
                try { Application.Run(form); }
                finally { watchdog.Cancel(); }
            }
        }
    }
}
