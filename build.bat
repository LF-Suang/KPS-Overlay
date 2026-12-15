@echo off
setlocal
pushd "%~dp0"
set "PATH=C:\mingw64\bin;%PATH%"
set "res=%TEMP%\KPSOverlay-%RANDOM%-%RANDOM%.o"
windres -i KPSOverlay.rc -O coff -o "%res%"
if errorlevel 1 goto done
g++ -std=c++17 -O2 -DNDEBUG -static -s -municode -mwindows main.cpp "%res%" -o KPSOverlay.exe -lwinhttp -lws2_32 -lshell32 -luser32 -ladvapi32 -lcrypt32 -lbcrypt
:done
set "result=%errorlevel%"
if exist "%res%" del /q "%res%"
popd
exit /b %result%
