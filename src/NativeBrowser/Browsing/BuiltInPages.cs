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
            return Error(uri, "unknown", 0, "This page can’t be reached", message);
        }

        public static string Error(Uri uri, string category, int status, string heading, string detail)
        {
            string u = WebUtility.HtmlEncode(uri == null ? "(unknown address)" : uri.OriginalString);
            string reason, advice;
            switch (category)
            {
                case "user": reason = "The request was rejected. Check the address, sign in if required, or contact the site owner if you think you should have access."; advice = "Check the web address and your access to this page."; break;
                case "server": reason = "The website’s server reported a problem. The issue is usually temporary and is outside this browser’s control."; advice = "Try again later, or contact the website owner."; break;
                case "network": reason = "The browser could not get a response from the website. Check your internet connection and the address, then try again."; advice = "Check your connection and make sure the web address is correct."; break;
                case "address": reason = "The web address is invalid or uses a protocol this browser cannot open."; advice = "Check the web address and try again."; break;
                default: reason = "The browser could not determine why this page failed to load."; advice = "Check your connection and address, then try again."; break;
            }
            return @"<!doctype html><html><head><meta charset='utf-8'><title>" + WebUtility.HtmlEncode(heading) + @"</title>
<style>body{margin:0;background:#fff;color:#202124;font:14px Arial,sans-serif}.wrap{width:600px;max-width:calc(100% - 48px);margin:150px auto 0}.icon{width:42px;height:52px;border:2px solid #9aa0a6;border-radius:3px;position:relative;margin-bottom:28px}.icon:after{content:' ';position:absolute;right:-2px;top:-2px;border-left:14px solid transparent;border-bottom:14px solid #9aa0a6}h1{font-size:24px;font-weight:500;margin:0 0 16px}p{line-height:1.55;color:#5f6368;margin:10px 0}.url{font-size:13px;overflow-wrap:anywhere;color:#3c4043;margin-top:18px}.code{font-size:12px;color:#80868b;margin-top:24px}.actions{margin-top:28px}button{border:0;border-radius:4px;background:#1a73e8;color:white;padding:10px 18px;font-size:14px;cursor:pointer}a{color:#1a73e8;text-decoration:none;margin-left:18px}</style></head>
<body><main class='wrap'><div class='icon'></div><h1>" + WebUtility.HtmlEncode(heading) + @"</h1><p>" + WebUtility.HtmlEncode(reason) + @"</p><p>" + WebUtility.HtmlEncode(advice) + @"</p><div class='url'>" + u + @"</div>" + (status > 0 ? "<div class='code'>HTTP " + status.ToString() + ": " + WebUtility.HtmlEncode(detail) + "</div>" : "<div class='code'>" + WebUtility.HtmlEncode(detail) + "</div>") + @"<div class='actions'><button onclick='location.reload()'>Reload</button><a href='about:home'>Go to start page</a></div></main></body></html>";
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
