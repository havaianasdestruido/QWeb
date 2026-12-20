using System;
using System.Net;

namespace NativeBrowser.Browsing
{
    /// <summary>about: pages. HTML uses single quotes so it can live in C# verbatim strings.</summary>
    public static class BuiltInPages
    {
        public static string Get(string uri)
        {
            switch (uri.ToLowerInvariant())
            {
                case "about:blank": return "<html><head><title>about:blank</title></head><body></body></html>";
                case "about:test": return Test;
                default: return Home;
            }
        }

        public static string Error(Uri uri, string message)
        {
            string u = WebUtility.HtmlEncode(uri.OriginalString);
            return @"<html><head><title>Can't reach this page</title></head>
<body style='font-family:Segoe UI,Arial;background:#fff;color:#222;margin:0'>
<div style='margin:60px 80px'>
<h1 style='font-size:26px;font-weight:normal;color:#1c5aa6'>This page can't be displayed</h1>
<p style='color:#555'>" + WebUtility.HtmlEncode(message) + @"</p>
<h3 style='font-size:15px;margin-top:28px'>What you can try:</h3>
<ul>
<li>Make sure the web address <b>" + u + @"</b> is correct.</li>
<li>Look for the page with your search engine.</li>
<li>Refresh the page in a few minutes.</li>
</ul>
<p><a href='about:home'>Go to the start page</a></p>
</div></body></html>";
        }

        const string Home = @"<html><head><title>Start page</title>
<style>
body{font-family:'Segoe UI',Arial,sans-serif;background:#f3f6fb;margin:0}
.wrap{width:640px;margin:70px auto;text-align:center}
h1{font-size:34px;font-weight:normal;color:#1c5aa6;margin-bottom:6px}
.sub{color:#667;margin-bottom:26px}
.tiles a{display:inline-block;width:150px;padding:14px 6px;margin:6px;background:#fff;border:1px solid #c5d3e8;color:#234;text-decoration:none}
</style></head>
<body><div class='wrap'>
<h1>NativeBrowser</h1>
<div class='sub'>Every element on every page is a real Win32 control.</div>
<form action='https://lite.duckduckgo.com/lite/' method='get'>
<input type='text' name='q' size='46' placeholder='Search the web'> <input type='submit' value='Search'>
</form>
<div class='tiles' style='margin-top:30px'>
<a href='about:test'>Native control test page</a>
<a href='http://example.com/'>example.com</a>
<a href='http://info.cern.ch/'>info.cern.ch</a>
<a href='https://news.ycombinator.com/'>Hacker News</a>
<a href='https://text.npr.org/'>NPR text</a>
<a href='https://lite.duckduckgo.com/lite/'>DuckDuckGo Lite</a>
</div>
<p style='color:#889;margin-top:30px'>No JavaScript engine: pages are rendered from HTML + CSS only.</p>
</div></body></html>";

        const string Test = @"<html><head><title>Native control test page</title>
<style>
body{font-family:'Segoe UI',Arial,sans-serif;background:#ffffff}
.card{border:1px solid #9bb3d6;background:#f4f8fd;padding:10px;margin:10px 0}
.round{border:2px solid #c0392b;border-radius:12px;background:#fdeceb;padding:8px;width:320px}
td,th{border:1px solid #888;padding:4px 8px}
th{background:#dde8f6}
</style></head>
<body>
<h1>DOM to Win32 test page</h1>
<p>Plain text becomes <b>Label</b> windows. A <a href='about:home'>link</a> is a hand-cursor label, <i>italic</i>, <u>underlined</u>, <s>struck</s> and <span style='color:#c00'>coloured</span> runs are separate fonts.</p>
<hr>
<form action='https://lite.duckduckgo.com/lite/' method='get'>
<div class='card'>
<h3>Form controls</h3>
<p>Text: <input type='text' name='q' value='hello' placeholder='type here'> Password: <input type='password' name='pw'> Number: <input type='number' name='n' value='3' min='0' max='10'></p>
<p><input type='checkbox' name='c1' checked> checkbox <input type='checkbox' name='c2'> another &nbsp; <input type='radio' name='r' value='a' checked> radio A <input type='radio' name='r' value='b'> radio B</p>
<p>Select: <select name='s'><option>First</option><option selected>Second</option><option>Third</option></select>
List: <select name='m' multiple size='3'><option>One</option><option>Two</option><option>Three</option><option>Four</option></select></p>
<p>Range: <input type='range' name='rg' min='0' max='100' value='40'> Date: <input type='date' name='d'> Color: <input type='color' name='col' value='#3366cc'></p>
<p>File: <input type='file' name='f'></p>
<p><textarea name='t' rows='3' cols='40'>Multiline
TextBox</textarea></p>
<p>Progress: <progress value='60' max='100'></progress> Meter: <meter value='0.4'></meter></p>
<p><input type='submit' value='Submit (Button)'> <input type='reset' value='Reset'> <button type='button'>A &lt;button&gt;</button></p>
</div>
<fieldset><legend>Fieldset becomes GroupBox</legend>
<p>Content inside a native group box.</p><input type='text' value='inside'>
</fieldset>
</form>
<div class='round'>CSS border-radius + background on a panel</div>
<h3>Lists</h3>
<ul><li>Bullet one<ul><li>Nested</li><li>Nested two</li></ul></li><li>Bullet two</li></ul>
<ol><li>First</li><li>Second</li><li>Third</li></ol>
<h3>Table</h3>
<table>
<tr><th>Name</th><th>Control</th><th>Note</th></tr>
<tr><td>button</td><td>Button</td><td rowspan='2'>rowspan</td></tr>
<tr><td>input</td><td>TextBox</td></tr>
<tr><td colspan='3' style='background:#fff7d6'>colspan across all columns</td></tr>
</table>
<h3>Preformatted</h3>
<pre>int main() {
    return 0;   // monospaced, whitespace kept
}</pre>
<h3>Image</h3>
<p><img src='about:sample.png' alt='sample'> generated PNG shown in a PictureBox</p>
</body></html>";
    }
}
