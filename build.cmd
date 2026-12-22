@echo off
rem Needs .NET SDK 6+ (or VS 2022) and the .NET Framework 4.6.2 developer pack.
dotnet build NativeBrowser.sln -c Release || exit /b 1
echo.
echo Output: src\NativeBrowser\bin\Release\NativeBrowser.exe
