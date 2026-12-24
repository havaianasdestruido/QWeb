using QWeb.Browsing;
using QWeb.Controls;
using QWeb.DOM.Duckling;
using QWeb.Rendering;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

internal static class PerformanceBenchmark
{
    const int Warmups = 1;
    const int Samples = 5;
    const int Cards = 30;

    public static void Run()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string html = MakeHtml();
        string css = MakeCss();
        int elements = 0, controls = 0;
        foreach (bool cpp in new[] { false, true })
        {
            var parseDom = new List<double>();
            var parseCss = new List<double>();
            var style = new List<double>();
            var render = new List<double>();
            var paint = new List<double>();
            int physicalControls = 0;
            for (int i = 0; i < Warmups + Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                DomDocument doc = HtmlParser.Parse(html);
                double domMs = ElapsedMs(start);
                elements = doc.Root.Descendants().Count();

                start = Stopwatch.GetTimestamp();
                CssStylesheet sheet = CssParser.Parse(css);
                double cssMs = ElapsedMs(start);

                start = Stopwatch.GetTimestamp();
                StyleEngine.Apply(doc, new[] { sheet });
                double styleMs = ElapsedMs(start);

                start = Stopwatch.GetTimestamp();
                var renderer = new RenderingDuckling(new RenderContext
                {
                    Doc = doc,
                    BaseUri = new Uri("https://perf.qweb.invalid/"),
                    Form = new FormState(),
                    Zoom = 1,
                    UseCppTextRenderer = cpp
                });
                Panel root = renderer.Build(1280, out int height);
                double renderMs = ElapsedMs(start);
                controls = renderer.ControlCount;
                physicalControls = CountControls(root);
                using (var bitmap = new Bitmap(1280, 800))
                {
                    start = Stopwatch.GetTimestamp();
                    root.DrawToBitmap(bitmap, new Rectangle(0, 0, 1280, 800));
                    double paintMs = ElapsedMs(start);
                    if (i >= Warmups) paint.Add(paintMs);
                }
                if (i >= Warmups)
                {
                    parseDom.Add(domMs);
                    parseCss.Add(cssMs);
                    style.Add(styleMs);
                    render.Add(renderMs);
                }
                root.Dispose();
            }

            double total = Median(parseDom) + Median(parseCss) + Median(style) + Median(render) + Median(paint);
            Console.WriteLine("\nBackend: " + (cpp ? "C++ native text layer" : "C# WinForms labels"));
            Print("HTML parse", parseDom, total);
            Print("CSS parse", parseCss, total);
            Print("Style/cascade", style, total);
            Print("Layout + controls", render, total);
            Print("Viewport paint", paint, total);
            Console.WriteLine("Physical WinForms controls: " + physicalControls + "; native GDI loaded: " + NativeTextLayer.NativeBackendAvailable);
        }
        Console.WriteLine("\nDOM elements: " + elements + "; text runs: " + controls + "; HTML chars: " + html.Length + "; CSS chars: " + css.Length);
        using (Bitmap csharp = RenderParitySample(false))
        using (Bitmap cpp = RenderParitySample(true))
        {
            long differing = 0, totalPixels = (long)csharp.Width * csharp.Height;
            for (int y = 0; y < csharp.Height; y++)
                for (int x = 0; x < csharp.Width; x++)
                    if (csharp.GetPixel(x, y).ToArgb() != cpp.GetPixel(x, y).ToArgb()) differing++;
            Console.WriteLine("Visual parity sample: " + differing + "/" + totalPixels + " pixels differ; native GDI loaded: " + NativeTextLayer.NativeBackendAvailable);
        }
    }

    static Bitmap RenderParitySample(bool cpp)
    {
        DomDocument doc = HtmlParser.Parse("<html><body><p>QWeb text baseline <strong>bold</strong></p><p><a href='/'>linked text</a></p></body></html>");
        StyleEngine.Apply(doc, new[] { CssParser.Parse("body{font:16px Arial;color:#223} p{margin:10px 0} a{color:#06c;text-decoration:underline}") });
        var renderer = new RenderingDuckling(new RenderContext { Doc = doc, BaseUri = new Uri("https://perf.qweb.invalid/"), Form = new FormState(), UseCppTextRenderer = cpp });
        Panel root = renderer.Build(500, out int height);
        var bitmap = new Bitmap(500, Math.Max(80, height));
        root.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
        root.Dispose();
        return bitmap;
    }

    static string MakeHtml()
    {
        var html = new StringBuilder("<!doctype html><html><head><title>QWeb perf</title></head><body><main class='catalog'>");
        for (int i = 0; i < Cards; i++)
            html.Append("<article class='card card-").Append(i % 8).Append("' data-index='").Append(i)
                .Append("'><h2>Item ").Append(i).Append("</h2><p class='summary'>A representative card with <strong>formatted</strong> text and some content to wrap.</p><a href='/item/")
                .Append(i).Append("'>Open item</a><span class='tag'>Category ").Append(i % 13).Append("</span></article>");
        return html.Append("</main></body></html>").ToString();
    }

    static string MakeCss()
    {
        var css = new StringBuilder("body{font:14px Arial;color:#223} .catalog{width:1180px} .card{display:block;width:340px;margin:8px;padding:10px;border:1px solid #ddd;background:#fff} .summary{color:#555;line-height:1.4} .tag{display:inline-block;background:#eef;padding:2px 5px} a[href]{color:#06c}");
        for (int i = 0; i < 40; i++)
            css.Append(" .card-").Append(i % 8).Append(":nth-child(").Append(i + 1).Append("n){border-color:#")
                .Append((i * 123457).ToString("x6").Substring(0, 6)).Append("} .card-").Append(i % 8)
                .Append(" .summary strong{font-weight:").Append(i % 2 == 0 ? "bold" : "normal").Append("}");
        return css.ToString();
    }

    static double ElapsedMs(long start) => (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
    static int CountControls(Control root)
    {
        int count = 1;
        foreach (Control child in root.Controls) count += CountControls(child);
        return count;
    }
    static double Median(List<double> values) => values.OrderBy(x => x).ElementAt(values.Count / 2);
    static void Print(string name, List<double> values, double total)
    {
        double median = Median(values);
        Console.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0,-29} {1,8:F2} ms ({2,5:F1}%)  range {3:F2}..{4:F2}", name, median, median / total * 100,
            values.Min(), values.Max()));
    }
}
