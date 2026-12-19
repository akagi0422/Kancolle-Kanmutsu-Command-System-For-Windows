@echo off
setlocal
set "framework=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
set "test=%TEMP%\KcsUi-%RANDOM%-%RANDOM%"
set "csv=%~dp0..\..\KanmutsuListGBK.csv"
if exist "%~dp0..\..\build\KanmutsuListGBK.csv" set "csv=%~dp0..\..\build\KanmutsuListGBK.csv"
set "result=1"
mkdir "%test%" || exit /b 1
copy /b "%~dp0..\..\build\KCS.UI.exe" "%test%\KCS.UI.exe" >nul || goto cleanup
copy /b "%csv%" "%test%\KanmutsuListGBK.csv" >nul || goto cleanup
"%framework%\csc.exe" /nologo /codepage:65001 /warnaserror /out:"%test%\TestUi.exe" /lib:"%framework%\WPF" /r:WindowsBase.dll,PresentationFramework.dll,PresentationCore.dll,System.Xaml.dll,System.Xml.Linq.dll /r:"%test%\KCS.UI.exe" "%~dp0TestUi.cs" "%~dp0TestPerformance.cs" "%~dp0TestCapabilities.cs" "%~dp0TestPlanning.cs" "%~dp0TestActivity.cs" "%~dp0TestInteraction.cs" "%~dp0TestWorkbook.cs" "%~dp0TestAbilities.cs" "%~dp0TestStart2.cs" "%~dp0TestTraining.cs"
if errorlevel 1 goto cleanup
"%test%\TestUi.exe" "%~1" "%~2" "%~3"
set "result=%errorlevel%"
:cleanup
for %%f in (TestUi.exe KCS.UI.exe KCS.UI.theme KanmutsuListGBK.csv KanmutsuListGBK.csv.bak KanmutsuListGBK.csv.kcs.xml KanmutsuListGBK.csv.kcs.history) do if exist "%test%\%%f" del /q "%test%\%%f"
rmdir "%test%"
exit /b %result%
