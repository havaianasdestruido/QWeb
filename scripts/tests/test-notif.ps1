Add-Type -Path "src/QWeb/bin/Debug/QWeb.exe"
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path "src/QWeb/bin/Debug/QWeb.exe"))
$t = $asm.GetType("QWeb.Browsing.NotificationPermissionStore")
$m = $t.GetMethod("Get", [Reflection.BindingFlags]"Static,Public,NonPublic")
$r = $m.Invoke($null, @("https://example.com"))
"Get(default)=$r"
$m2 = $t.GetMethod("Set", [Reflection.BindingFlags]"Static,Public,NonPublic")
$m2.Invoke($null, @("https://example.test","granted"))
$r2 = $m.Invoke($null, @("https://example.test"))
"Get(after set)=$r2"
# cleanup
$path = Join-Path $env:APPDATA "QWeb\notification-permissions.txt"
if (Test-Path $path) { "store file exists: $path" }
