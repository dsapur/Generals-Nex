@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe
set TESTEXE=%TEMP%\GeneralQoLTests-%RANDOM%-%RANDOM%.exe
"%CSC%" /nologo /r:System.Core.dll /r:System.Web.Extensions.dll /out:"%TESTEXE%" "%~dp0..\BigArchiveTool.cs" "%~dp0..\TranslatorService.cs" "%~dp0..\RotrHanpatchMerge.cs" "%~dp0LauncherTests.cs"
if errorlevel 1 exit /b 1
"%TESTEXE%"
set RESULT=%ERRORLEVEL%
del "%TESTEXE%"
exit /b %RESULT%
