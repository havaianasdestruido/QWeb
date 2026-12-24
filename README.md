# QWeb (QuackWeb)

.NET Framework 4.6.2 browser. IE11-style chrome. Every DOM element becomes a real Win32 control.

My original intent with this project if to write a browser from scratch and make it be able to daily drive modern, Web 3.0 websites, even on low-end hardware on EOL systems.

In other words, my play is to make this behave like Chrome on Windows 7 and use less than half a gigabyte of RAM. <!-- half a gigabyte of Dedotated Wam -->

This browser main idea is to make a Internet Explorer-like UI but with a better engine and with many baked-in additions, the main additions i added that its a MUST USE are:

- Built-in Adblocker, using the same lists as UBlock Origin
- Cookie backup support and cross-browser importing
- many others...

_Also, did i mention that all DOM is rendered as WIN32 controls?_

Build: `build.cmd` (needs .NET SDK 6+ or VS 2022, plus the 4.6.2 developer pack). Run `src\QWeb\bin\x64\Release\QWeb.exe`. Try `about:test`.


## Screenshots

| Home | IE-style interface | QWeb home page |
|---|---|---|
| ![Home](docs/img/home.png) | ![IE-style interface](docs/img/home_ie-like.png) | ![QWeb home page](docs/img/home_qweb.png) |

| Previous interface | Hacker News | Wikipedia |
|---|---|---|
| ![Previous interface](docs/img/home_old-ui.png) | ![Hacker News](docs/img/hackernews.png) | ![Wikipedia](docs/img/wikipedia.png) |

| LiteDDG search | My website |
|---|---|
| ![LiteDDG search](docs/img/liteddgsearch.png) | ![My website](docs/img/myownwebsite.png) |

## Layout
- `QWeb.DOM.Duckling` (C#): DOM, tolerant HTML parser, CSS parser, cascade (UA sheet, hints, specificity, `var()`, shorthands, `@media` width).
- `QWeb` (C#): chrome, networking, history, renderer.
  - `Rendering/RenderingDuckling*.cs`: block, inline, table layout -> controls.
  - `Browsing/QWebView.cs`: load pipeline, history, scrolling, zoom, images, favicons, form submit.
  - `Browsing/JsDuckling.cs`: JS Duckling, powered by Jint, with per-document runtimes, timers, modules and requests.
  - `Browsing/BrowserDom.js`: JavaScript DOM and event bindings.

## JavaScript

Inline and external classic scripts, deferred scripts and ES modules run through Jint.
The DOM bindings support element creation, text and HTML changes, attributes, classes,
inline styles, basic selectors, events, form values, timers and basic fetch responses.
Console output goes to the debugger trace.

Run the automated runtime checks with `dotnet run --project tests/QWeb.Tests -c Release`.

The browser API is incomplete. Script execution follows the completed HTML parse,
and async script ordering, selectors, fetch options and DOM behavior cover a subset
of the web platform. Canvas, workers, service workers, WebAssembly and many other
browser APIs remain unimplemented.

## Cookies and backups

Cookie policy is configurable under **Tools → Privacy and data**: allow all cookies (including third-party cookies), allow first-party cookies only, or block cookies. Cookies and the policy persist in the local QWeb profile. The privacy menu exports/restores a QWeb JSON backup containing cookies, policy, and favorites. It also imports and exports Netscape `cookies.txt`, which can be produced by other browsers or cookie export tools.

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
# QWeb filtering

`QWeb.Filtering` provides the shared ABP-style network rule parser and matcher. `QWeb.AdBlock` owns the browser preset, saved lists, custom rules, and asynchronous updates. The browser checks image, stylesheet, script, and XHR requests before fetching them. The QWeb.FilterCheck C++/CLI console app uses the same managed engine; launch it without arguments for its URL dialog or pass a URL for a console result.

The default Basic, Balanced, and Strict presets use [EasyList](https://easylist.to/easylist/easylist.txt), [EasyPrivacy](https://easylist.to/easylist/easyprivacy.txt), and [Fanboy's Annoyance List](https://secure.fanboy.co.nz/fanboy-annoyance.txt), respectively. Lists and settings are stored under `%LOCALAPPDATA%\QWeb\filters`.

This is a network-filtering foundation, not full uBlock Origin parity. It currently skips cosmetic filters, HTML filters, scriptlets, redirects, CSP/header modifiers, and advanced dynamic-firewall rules. Unsupported rule options are ignored when a list is loaded. The native checker reports against the same loaded rules as the browser.

## TODO

- [ ] Profile page load stages (network, HTML/CSS parsing, JavaScript, style cascade, layout and painting), then optimize the measured bottleneck.
- [ ] Port the most expensive rendering work to C++ where benchmarks show a clear improvement; record before/after timings and visual regressions.
- [ ] Expand real-site compatibility checks for navigation, forms, sign-in, media, and JavaScript-heavy pages, and fix reproducible failures.
- [ ] Improve stability and security: handle network/script failures, bound per-page resource use, and prevent a broken tab from taking down the browser.
- [ ] Keep regression cases for working pages and compare rendering results, FPS, load time, and CPU use after changes.
- [ ] Fully support modern pages like (modern) Google, YouTube, GMail, X, etc.
- [ ] Use libs/deps to support formats like JPEG XL/AVIF/etc.
- [ ] Include example projects that uses the QWeb.Core as dep.
- - [ ] Examples of usage with VB.Net
- - [ ] Examples of usage with Rust
- - [ ] Examples of usage with Go
- - [ ] Examples of usage with Python
- [ ] Support modern browser APIs
- - [ ] IndexedDB
- - [ ] Service Workers
- - [ ] MediaDevices API (Camera, microphone, and media-device selection)
- - [ ] Canvas API (Image editing, drawing, pixel manipulation, game rendering)
- - [ ] WebRTC (Video calls, screen sharing, peer-to-peer communication)
- - [ ] Gamepad API (for games, mostly)
