# NativeBrowser

.NET Framework 4.8.1 browser with IE11-style chrome. HTTP and HTTPS pages use
Microsoft Edge WebView2, which supplies Chromium rendering and JavaScript.
Internal pages use the native Win32 renderer.

Build: `build.cmd` (needs .NET SDK 6+ or VS 2022, plus the 4.8.1 developer pack). Run `src\NativeBrowser\bin\Release\NativeBrowser.exe`. Try `about:test`.

Install the Microsoft Edge WebView2 Evergreen Runtime for Chromium pages.
If initialization fails, the browser falls back to the native renderer, which
has limited web compatibility.

Run `dotnet run --project tests/NativeBrowser.Tests -c Release -- --chromium`
to check site navigation, popover behavior and animation frame rate.
The check opens a temporary window and needs network access and WebView2.

## Layout
- `NativeBrowser.Core` (VB.NET): DOM, tolerant HTML parser, CSS parser, cascade (UA sheet, hints, specificity, `var()`, shorthands, `@media` width).
- `NativeBrowser` (C#): chrome, networking, history, renderer.
  - `Rendering/NativeRenderer*.cs`: block, inline, table layout -> controls.
  - `Browsing/NativeWebView.cs`: load pipeline, history, scrolling, zoom, images, favicons, form submit.
  - `Browsing/ScriptRuntime.cs`: per-document Jint runtime, timers, modules and requests.
  - `Browsing/BrowserDom.js`: JavaScript DOM and event bindings.

## JavaScript

Inline and external classic scripts, deferred scripts and ES modules run through Jint.
The DOM bindings support element creation, text and HTML changes, attributes, classes,
inline styles, basic selectors, events, form values, timers and basic fetch responses.
Console output goes to the debugger trace.

Run the automated runtime checks with `dotnet run --project tests/NativeBrowser.Tests -c Release`.

The browser API is incomplete. Script execution follows the completed HTML parse,
and async script ordering, selectors, fetch options and DOM behavior cover a subset
of the web platform. Canvas, workers, service workers, WebAssembly and many other
browser APIs remain unimplemented.

## DOM -> Win32
| HTML | Control |
|---|---|
| text run | `HtmlLabel` (Label window, GDI text) |
| `a` | `HtmlLabel`, hand cursor |
| `button`, `input` submit/reset/button | `Button` (`FlatStyle.System`) |
| `input` text/password/email/search/url/tel | `TextBox` (+ native cue banner for `placeholder`) |
| `textarea` | multiline `TextBox` |
| `input` checkbox / radio | `CheckBox` / `RadioButton` (grouped by `name`) |
| `select` | `ComboBox` / `ListBox` (multiple, size>1) |
| `input` range / number / date / time / color / file | `TrackBar` / `NumericUpDown` / `DateTimePicker` / `Button`+`ColorDialog` / `Button`+`OpenFileDialog` |
| `progress`, `meter` | `ProgressBar` |
| `fieldset` + `legend` | `GroupBox` |
| `img` | `PictureBox` |
| `div`, `td`, ... with border/background | `BoxPanel` (borders, radius, bg image) |
| `table` | cells as `BoxPanel`, colspan/rowspan, auto column widths |
| `hr`, list markers | `BoxPanel`, `HtmlLabel` |
| `iframe`, `video`, `audio`, `canvas`, `object` | placeholder panel |

## Limits
- Layout is a subset: no real flex/grid (flex row = inline-blocks), floats = inline-blocks, no positioning, no `calc()`.
- Native windows are heavy. Cap: 6000 controls per page, then truncation notice.
- No SVG/WebP images. No multipart upload.
- Not DPI-aware.
