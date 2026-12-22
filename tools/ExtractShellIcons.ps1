$ErrorActionPreference = 'Stop'
$source = @'
using System;
using System.Runtime.InteropServices;
public static class NativeStockIcons {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct Info {
        public uint cbSize;
        public IntPtr hIcon;
        public int imageIndex;
        public int iconIndex;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string path;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHGetStockIconInfo(uint id, uint flags, ref Info info);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
}
'@
Add-Type -TypeDefinition $source -ReferencedAssemblies System.Drawing
$output = Join-Path $PSScriptRoot '..\src\QWeb\Assets'
New-Item -ItemType Directory -Force $output | Out-Null
$icons = @{ 'ie-home.ico' = 26; 'ie-favorites.ico' = 40; 'ie-settings.ico' = 71 }
foreach ($entry in $icons.GetEnumerator()) {
    $info = New-Object NativeStockIcons+Info
    $info.cbSize = [Runtime.InteropServices.Marshal]::SizeOf($info)
    $result = [NativeStockIcons]::SHGetStockIconInfo([uint32]$entry.Value, 0x100, [ref]$info)
    if ($result -ne 0 -or $info.hIcon -eq [IntPtr]::Zero) { throw "Shell icon extraction failed for $($entry.Key): $result" }
    $icon = [Drawing.Icon]::FromHandle($info.hIcon)
    $stream = [IO.File]::Create((Join-Path $output $entry.Key))
    try { $icon.Save($stream) }
    finally { $stream.Dispose(); $icon.Dispose(); [NativeStockIcons]::DestroyIcon($info.hIcon) | Out-Null }
}
