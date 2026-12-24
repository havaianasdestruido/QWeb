$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path "C:\Users\mcmco\Downloads\NativeBrowser\src\QWeb\bin\Debug\win-x64\QWeb.exe").Path)
$pt = $asm.GetType("QWeb.Browsing.NotificationPresenter")
$p = $pt.GetProperty("UseLegacyBalloon",[Reflection.BindingFlags]"Static,Public,NonPublic")
"UseLegacyBalloon=" + $p.GetValue($null,$null)
$evt = New-Object ($asm.GetType("QWeb.Browsing.BrowserNotificationEventArgs").FullName) -ArgumentList @("https://example.com","Hello","Body","tag1")
$evt.Origin; $evt.Title; $evt.Body; $evt.Tag
