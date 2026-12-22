$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$source = @'
using System;
using System.Runtime.InteropServices;
public static class IeIconExtractor {
    [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
    public static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint count);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
}
'@
Add-Type -TypeDefinition $source
$dll = 'C:\Windows\System32\ieframe.dll'
$outputDirectory = Join-Path $PSScriptRoot '..\src\QWeb\Assets'
New-Item -ItemType Directory -Force $outputDirectory | Out-Null
$icons = @{ 'ie-home.ico' = 0; 'ie-favorites.ico' = 19; 'ie-tools.ico' = 32 }
foreach ($entry in $icons.GetEnumerator()) {
    $large = New-Object IntPtr[] 1
    $small = New-Object IntPtr[] 1
    [void][IeIconExtractor]::ExtractIconEx($dll, $entry.Value, $large, $small, 1)
    $handle = if ($large[0] -ne [IntPtr]::Zero) { $large[0] } else { $small[0] }
    if ($handle -eq [IntPtr]::Zero) { throw "No IE toolbar resource at index $($entry.Value)" }
    $icon = [Drawing.Icon]::FromHandle($handle)
    $stream = [IO.File]::Create((Join-Path $outputDirectory $entry.Key))
    try { $icon.Save($stream) }
    finally {
        $stream.Dispose()
        $icon.Dispose()
        if ($large[0] -ne [IntPtr]::Zero) { [IeIconExtractor]::DestroyIcon($large[0]) | Out-Null }
        if ($small[0] -ne [IntPtr]::Zero) { [IeIconExtractor]::DestroyIcon($small[0]) | Out-Null }
    }
}
