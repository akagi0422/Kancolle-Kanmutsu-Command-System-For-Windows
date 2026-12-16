@echo off
setlocal
cd /d "%~dp0"
set "builder=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe"
if not exist "%builder%" (
  echo Install .NET Framework 4.x with MSBuild to compile the desktop UI.
  exit /b 1
)
"%builder%" KCS.UI.csproj /nologo /verbosity:minimal /target:Build
if errorlevel 1 exit /b 1
echo Built "%~dp0..\build\KCS.UI.exe"
