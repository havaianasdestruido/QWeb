# Rendering backend benchmark

Measured on the workspace machine using `QWeb.Tests --perf`, Release build, 1280×800 viewport, 30 synthetic article cards, 185 DOM elements, 330 text runs, and five measured samples after one warmup. Times are medians.

| Phase | C# controls | C++ GDI text | Change |
| --- | ---: | ---: | ---: |
| HTML + CSS parse + cascade | 4.85 ms | 4.56 ms | 6.0% faster |
| Layout and control creation | 95.71 ms | 90.04 ms | 5.9% faster |
| Viewport paint | 181.88 ms | 68.16 ms | 62.5% faster |
| Combined | 282.44 ms | 162.76 ms | 42.4% faster |
| Physical WinForms controls | 301 | 121 | 59.8% fewer |

The parity sample found 1 different pixel out of 40,000. The same benchmark ran with the x86 build and native x86 DLL. The native backend only replaces text drawing and batches text runs into fewer WinForms controls; DOM, CSS, geometry, forms, images, and event routing remain in the C# renderer. The benchmark is synthetic and does not predict every website's gain.

The browser keeps **C# controls** selected by default. Choose **Tools → Rendering backend → C++ GDI text (experimental)** to opt in. Both x86 and x64 native DLLs are copied when Visual Studio C++ build tools are available; otherwise QWeb uses C# controls.
