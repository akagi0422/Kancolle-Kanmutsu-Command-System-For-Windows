@echo off
setlocal
cd /d "%~dp0..\.."
set "framework=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
if not exist "ui\obj" mkdir "ui\obj"
"%framework%\csc.exe" /nologo /codepage:65001 /warnaserror /out:"ui\obj\TestStandalone.exe" /lib:"%framework%\WPF" /r:WindowsBase.dll,PresentationFramework.dll,PresentationCore.dll,System.Xaml.dll,System.Xml.Linq.dll /r:"build\KCS.UI.exe" "ui\tests\TestStandalone.cs"
if errorlevel 1 exit /b 1
"ui\obj\TestStandalone.exe" "%~1"
exit /b %errorlevel%
