$ErrorActionPreference = 'Stop'
$dll = Join-Path $env:USERPROFILE '.nuget\packages\desktoptoast\0.7.0-alpha\lib\net452\DesktopToast.dll'
$assembly = [Reflection.Assembly]::LoadFrom($dll)
foreach ($type in $assembly.GetExportedTypes()) {
    Write-Output $type.FullName
    foreach ($method in $type.GetMethods([Reflection.BindingFlags]'Public,Static,Instance,DeclaredOnly')) { Write-Output ("  $($method.ToString())") }
    foreach ($property in $type.GetProperties()) { Write-Output ("  PROPERTY $($property.Name): $($property.PropertyType.Name)") }
}
