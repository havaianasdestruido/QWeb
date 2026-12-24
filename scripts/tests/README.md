# Test scripts

The PowerShell and Python scripts in this folder were moved from the workspace `tmp/` folder. They cover notification permission storage, DesktopToast inspection, and cleanup of test notification data. Review each script before running it because `clean.ps1` edits the current user's QWeb notification store.

Run the rendering benchmark from the repository root with:

```powershell
dotnet run --project src/QWeb.Tests/QWeb.Tests.csproj -c Release -- --perf
```

The benchmark compares the default C# label renderer with the optional C++ GDI text backend, including layout, WinForms control count, viewport painting, and a small pixel comparison. See [render-backend-benchmark.md](render-backend-benchmark.md) for the measured run.
