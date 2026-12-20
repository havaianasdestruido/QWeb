using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using System.Threading.Tasks;
using NativeBrowser.Browsing;
using NativeBrowser.Core;

class Program
{
    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (Array.IndexOf(args, "--chromium") >= 0)
        {
            RunChromiumCheck();
            return;
        }
        var doc = HtmlParser.Parse("<html><head><title>Before</title></head><body><button id='b'>Go</button><p id='p'>Old</p></body></html>");
        int changes = 0;
        using (var runtime = new ScriptRuntime(doc, new FormState(), () => changes++))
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
            Check(changes > 0, "mutation notification");
            runtime.Execute("p.style.backgroundColor = 'red';");
            Check(doc.GetElementById("p").GetAttribute("style").Contains("background-color:red"), "style mutation");
            runtime.Execute("fetch('data:text/plain,hello').then(r => r.text()).then(t => document.title = t);");
            var fetchWait = Stopwatch.StartNew();
            while (doc.Title != "hello" && fetchWait.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
            Check(doc.Title == "hello", "fetch promise");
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

    static void RunChromiumCheck()
    {
        int exitCode = 1;
        using (var form = new Form { Width = 1280, Height = 800, Text = "Chromium compatibility check" })
        using (var view = new WebView2 { Dock = DockStyle.Fill })
        {
            form.Controls.Add(view);
            form.Shown += async (s, e) =>
            {
                try
                {
                    await view.EnsureCoreWebView2Async();
                    var loaded = new TaskCompletionSource<bool>();
                    view.NavigationCompleted += (sender, args) => loaded.TrySetResult(args.IsSuccess);
                    view.CoreWebView2.Navigate("https://havaianasdestruido.github.io/");
                    if (await Task.WhenAny(loaded.Task, Task.Delay(30000)) != loaded.Task || !await loaded.Task)
                        throw new Exception("Site navigation failed.");
                    await view.ExecuteScriptAsync(@"(() => {
                        let start, frames = 0;
                        window.measuredFps = 0;
                        function frame(t) {
                            if (start === undefined) start = t;
                            frames++;
                            if (t - start < 2000) requestAnimationFrame(frame);
                            else window.measuredFps = frames * 1000 / (t - start);
                        }
                        requestAnimationFrame(frame);
                    })()");
                    await Task.Delay(2500);
                    string result = await view.ExecuteScriptAsync("window.measuredFps");
                    Console.WriteLine("Animation frames per second: " + result);
                    Check(double.TryParse(result, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double fps) && fps >= 24, "24 FPS minimum");
                    await view.ExecuteScriptAsync("document.querySelector('button[onclick*=\"openLegacyPopover\"]').click()");
                    string visible = await view.ExecuteScriptAsync("document.querySelector('.legacy-popover[aria-hidden=false]') !== null");
                    Check(visible == "true", "Popover opens");
                    exitCode = 0;
                }
                catch (Exception ex) { Console.Error.WriteLine(ex.Message); }
                finally { form.Close(); }
            };
            Application.Run(form);
        }
        Environment.ExitCode = exitCode;
    }
}
