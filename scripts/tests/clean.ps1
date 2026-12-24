$path = Join-Path $env:APPDATA "QWeb\notification-permissions.txt"
if (Test-Path $path) {
  $lines = Get-Content $path | Where-Object { $_ -notmatch 'cXdlYi10ZXN0LmludmFsaWQ' -and $_ -notmatch 'ZXhhbXBsZS50ZXN0' }
  Set-Content -Path $path -Value $lines -Encoding ASCII
  "cleaned"
} else { "no file" }
