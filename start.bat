@echo off
setlocal
if exist "%~dp0KPSOverlay.next.exe" (
  move /Y "%~dp0KPSOverlay.next.exe" "%~dp0KPSOverlay.exe" >nul || (echo To finish updating, exit KPS Overlay from its tray menu and run start.bat again. & pause & exit /b 1)
)
if not exist "%~dp0KPSOverlay.exe" (echo KPSOverlay.exe not found & pause & exit /b 1)
start "" /D "%~dp0" "%~dp0KPSOverlay.exe"
