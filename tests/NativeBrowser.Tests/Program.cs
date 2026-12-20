using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using NativeBrowser.Browsing;
using NativeBrowser.Core;

class Program
{
    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
    }

    [STAThread]
    static void Main()
    {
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
}
