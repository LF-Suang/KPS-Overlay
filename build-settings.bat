@echo off
rem Build the KPS Overlay settings editor (standalone WinForms via stock .NET Framework csc).
setlocal
pushd "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo .NET Framework 4.x csc.exe not found.
  pause
  exit /b 1
)
"%CSC%" /nologo /target:winexe /win32icon:KPSOverlay.ico /codepage:65001 /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:KPSOverlaySettings.exe settings\*.cs
set "result=%errorlevel%"
popd
exit /b %result%