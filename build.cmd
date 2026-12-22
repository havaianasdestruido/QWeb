@echo off
rem Visual Studio MSBuild is required to build the C++/CLI rule checker.
set "MSBUILD=%ProgramFiles%\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe"
if not exist "%MSBUILD%" set "MSBUILD=%ProgramFiles(x86)%\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
if exist "%MSBUILD%" (
  "%MSBUILD%" QWeb.sln /m /p:Configuration=Release /p:Platform=x64
) else (
  dotnet build src\QWeb\QWeb.csproj -c Release -p:Platform=x64
)
if errorlevel 1 exit /b 1
echo.
echo Output: src\QWeb\bin\x64\Release\QWeb.exe
