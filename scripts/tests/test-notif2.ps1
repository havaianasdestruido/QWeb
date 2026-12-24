$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path "C:\Users\mcmco\Downloads\NativeBrowser\src\QWeb\bin\Debug\win-x64\QWeb.exe").Path)
$t = $asm.GetType("QWeb.Browsing.NotificationPermissionStore")
"Type=$t"
$t.GetMethods([Reflection.BindingFlags]"Static,Public,NonPublic,DeclaredOnly") | ForEach-Object { $_.ToString() }
