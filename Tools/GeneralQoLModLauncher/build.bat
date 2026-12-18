@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo [ERROR] .NET Framework 4.x csc.exe not found.
    exit /b 1
)
set OUT_DIR=%~dp0..\..\build\win32
if not exist "%OUT_DIR%" mkdir "%OUT_DIR%"
"%CSC%" /nologo /target:winexe /optimize+ ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ^
  /out:"%OUT_DIR%\GeneralQoLModLauncher.exe" ^
  "%~dp0RotrHanpatchMerge.cs" "%~dp0Program.cs" "%~dp0BigArchiveTool.cs" "%~dp0TranslatorService.cs" "%~dp0ModTranslatorForm.cs"
if errorlevel 1 exit /b 1
echo [OK] Built %OUT_DIR%\GeneralQoLModLauncher.exe
