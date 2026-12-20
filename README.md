# NativeBrowser

.NET Framework 4.8.1 browser. IE11-style chrome. Every DOM element becomes a real Win32 control.

Build: `build.cmd` (needs .NET SDK 6+ or VS 2022, plus the 4.8.1 developer pack). Run `src\NativeBrowser\bin\Release\NativeBrowser.exe`. Try `about:test`.

## Layout
- `NativeBrowser.Core` (VB.NET): DOM, tolerant HTML parser, CSS parser, cascade (UA sheet, hints, specificity, `var()`, shorthands, `@media` width).
- `NativeBrowser` (C#): chrome, networking, history, renderer.
  - `Rendering/NativeRenderer*.cs`: block, inline, table layout -> controls.
  - `Browsing/NativeWebView.cs`: load pipeline, history, scrolling, zoom, images, favicons, form submit.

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
- No JavaScript. `<script>` ignored.
- Layout is a subset: no real flex/grid (flex row = inline-blocks), floats = inline-blocks, no positioning, no `calc()`.
- Native windows are heavy. Cap: 6000 controls per page, then truncation notice.
- No SVG/WebP images. No multipart upload.
- Not DPI-aware.
