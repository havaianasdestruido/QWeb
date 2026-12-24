$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path "C:\Users\mcmco\Downloads\NativeBrowser\src\QWeb\bin\Debug\win-x64\QWeb.exe").Path)
# Force-load DesktopToast
$dt = [Reflection.Assembly]::Load("DesktopToast, Version=0.7.0.0, Culture=neutral, PublicKeyToken=null")
"DesktopToast=$($dt.FullName)"
$req = New-Object DesktopToast.ToastRequest
$req.ToastTitle = "Test"
$req.ToastBody = "Body"
"ToastRequest ok"
# Logger factory
$pt = $asm.GetType("QWeb.Browsing.NotificationPresenter")
$lfType = $pt.GetNestedType("NoOpLoggerFactory",[Reflection.BindingFlags]"NonPublic")
"LoggerFactoryType=$lfType"
$lf = [Activator]::CreateInstance($lfType)
$tm = New-Object DesktopToast.ToastManager($lf)
"ToastManager ok"
