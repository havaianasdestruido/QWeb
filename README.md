# QWeb (QuackWeb)

.NET Framework 4.6.2 browser with an IE11-style interface. The renderer composes pages from WinForms controls backed by Win32; ordinary DOM nodes do not each get their own native window.

My original intent with this project is to write a browser from scratch and make it usable for everyday browsing, including modern websites, on low-end hardware and older Windows systems.

The long-term goal is Chrome-like compatibility on Windows 7 while using less than half a gigabyte of RAM. Those are goals, not current compatibility or memory guarantees. <!-- half a gigabyte of Dedotated Wam -->

This browser main idea is to make a Internet Explorer-like UI but with a better engine and with many baked-in additions, the main additions i added that its a MUST USE are:

- Built-in ad blocker with EasyList, EasyPrivacy, and Fanboy list options; it does not implement full uBlock Origin behavior
- Cookie backup support and cross-browser importing
- many others...

_Also, did i mention that page rendering is composed from native Windows controls?_

Build: `build.cmd` (Windows, Visual Studio 2022 C++ tools, and the .NET Framework 4.6.2 and 4.8 developer packs). QWeb itself targets .NET Framework 4.6.2; the C++/CLI filter checker targets 4.8. Run `src\QWeb\bin\x64\Release\QWeb.exe`. Try `about:test`.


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

Run the automated runtime checks with `dotnet run --project src/QWeb.Tests/QWeb.Tests.csproj -c Release`.

The browser API is incomplete. Script execution follows the completed HTML parse,
and async script ordering, selectors, fetch options and DOM behavior cover a subset
of the web platform. Canvas has partial 2D drawing support; workers, service workers,
WebAssembly and many other browser APIs remain unimplemented.

## Cookies and backups

Cookie policy is configurable under **Tools → Privacy and data**: allow all cookies (including third-party cookies), allow first-party cookies only, or block cookies. Cookies and the policy persist in the local QWeb profile. The privacy menu exports/restores a QWeb JSON backup containing cookies, policy, and favorites. It also imports and exports Netscape `cookies.txt`, which can be produced by other browsers or cookie export tools.

## DOM -> Win32
| HTML | Control |
|---|---|
| text run | WinForms text control, GDI text |
| `a` | text control with hand cursor and link handling |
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
| `iframe`, `video`, `audio`, `object` | placeholder panel in page layout |
| `canvas` | `PictureBox` backed by the partial 2D canvas implementation |

## Limits
- Layout is a subset: flexbox, grid, floats, and positioning have partial implementations. `calc()`, `min()`, `max()`, and `clamp()` work in supported length contexts; browser-wide CSS behavior is incomplete.
- Native windows are heavy. Cap: 6000 controls per page, then truncation notice.
- SVG rendering supports a subset of SVG. Image decoding depends on the formats supported by the current Windows imaging path; WebP and newer formats are not reliably supported. No multipart upload.
- Not DPI-aware.
# QWeb filtering

`QWeb.Filtering` provides the shared ABP-style network rule parser and matcher. `QWeb.AdBlock` owns the browser preset, saved lists, custom rules, and asynchronous updates. The browser checks image, stylesheet, script, and XHR requests before fetching them. The QWeb.FilterCheck C++/CLI console app uses the same managed engine; launch it without arguments for its URL dialog or pass a URL for a console result.

The default Basic, Balanced, and Strict presets use [EasyList](https://easylist.to/easylist/easylist.txt), [EasyPrivacy](https://easylist.to/easylist/easyprivacy.txt), and [Fanboy's Annoyance List](https://secure.fanboy.co.nz/fanboy-annoyance.txt), respectively. Lists and settings are stored under `%LOCALAPPDATA%\QWeb\filters`.

This is a network-filtering foundation, not full uBlock Origin parity. It currently skips cosmetic filters, HTML filters, scriptlets, redirects, CSP/header modifiers, and advanced dynamic-firewall rules. Unsupported rule options are ignored when a list is loaded. The native checker reports against the same loaded rules as the browser.

## TODO

- [ ] Extend profiling to representative live pages and measure painting separately. An initial synthetic benchmark (2,105 DOM elements) measured layout/control composition at about 1.36 s (93% of the measured phases) and style/cascade at about 96 ms (6.6%); this is not a live-site load-time result.
- [ ] Port the most expensive rendering work to C++ where benchmarks show a clear improvement; record before/after timings and visual regressions.
- [ ] Expand real-site compatibility checks for navigation, forms, sign-in, media, and JavaScript-heavy pages, and fix reproducible failures.
- [ ] Improve stability and security: handle network/script failures, bound per-page resource use, and prevent a broken tab from taking down the browser.
- [ ] Keep regression cases for working pages and compare rendering results, FPS, load time, and CPU use after changes.
- [ ] Test modern public pages without paywalls or required sign-in:
  - [ ] [Wikipedia](https://en.wikipedia.org/wiki/Main_Page) and [Hacker News](https://news.ycombinator.com/) for text and navigation.
  - [ ] [Flexbox Froggy](https://flexboxfroggy.com/) and [CSS Grid Garden](https://cssgridgarden.com/) for CSS layout.
  - [ ] [TodoMVC](https://todomvc.com/) and [JavaScript.info](https://javascript.info/) for JavaScript and DOM behavior.
  - [ ] [Unsplash](https://unsplash.com/) and [NASA](https://www.nasa.gov/) for images and scrolling.
  - [ ] [Wikimedia Commons](https://commons.wikimedia.org/) for public media files.
  - [ ] [BrowserLeaks JavaScript](https://browserleaks.com/javascript), [Speedometer 3.1](https://browserbench.org/Speedometer3.1/), and [TestUFO](https://testufo.com/) for browser behavior and performance.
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

- From now on, include all reusable test scripts in scripts/tests/, following the existing Python, PowerShell, and Bash examples.
