@echo off
setlocal
set "test=%TEMP%\KcsRosterTests-%RANDOM%-%RANDOM%.exe"
if exist "%test%" exit /b 1
"%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe" /nologo /codepage:65001 /warnaserror /out:"%test%" "%~dp0..\AtomicFile.cs" "%~dp0..\Roster.cs" "%~dp0LegacyRoster.cs" "%~dp0..\EventPlan.cs" "%~dp0..\TrainingState.cs" "%~dp0..\FleetHistory.cs" "%~dp0..\HistoryStore.cs" "%~dp0..\RosterUpdate.cs" "%~dp0RosterTests.cs" "%~dp0ActivityTests.cs"
if errorlevel 1 exit /b 1
"%test%" "%~dp0..\..\KanmutsuListGBK.csv"
set "result=%errorlevel%"
del /q "%test%"
exit /b %result%
