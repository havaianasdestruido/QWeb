$ErrorActionPreference = 'Stop'
$ieExecutable = Join-Path $env:ProgramFiles 'Internet Explorer\iexplore.exe'
if (-not (Test-Path -LiteralPath $ieExecutable)) {
    throw "Internet Explorer was not found at $ieExecutable"
}

$outputDirectory = Join-Path $PSScriptRoot '..\src\QWeb\Assets'
New-Item -ItemType Directory -Force $outputDirectory | Out-Null
$outputPath = Join-Path $outputDirectory 'internet-explorer.ico'
Add-Type -AssemblyName System.Drawing
$icon = [Drawing.Icon]::ExtractAssociatedIcon($ieExecutable)
if ($null -eq $icon) { throw "No associated icon resource was found in $ieExecutable" }
$stream = [IO.File]::Create($outputPath)
try { $icon.Save($stream) }
finally { $stream.Dispose(); $icon.Dispose() }
Write-Output "Extracted Internet Explorer application icon to $outputPath"
