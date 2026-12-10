@echo off
setlocal
cd /d "%~dp0"

rem Reuse a running HotelWeb instance instead of starting a second server.
powershell -NoProfile -Command "try { if ((Invoke-RestMethod 'http://127.0.0.1:5077/api/version' -TimeoutSec 2).release -eq 5) { exit 0 } } catch {}; exit 1" >nul 2>&1
if not errorlevel 1 (
  echo HotelWeb is already running. Opening the website.
  start "" "http://127.0.0.1:5077/"
  exit /b 0
)

netstat -ano -p TCP | findstr /C:"127.0.0.1:5077" | findstr /C:"LISTENING" >nul
if not errorlevel 1 (
  echo Port 5077 is in use by another process. Close it and try again.
  timeout /t 8 /nobreak >nul
  exit /b 1
)

echo Starting HotelWeb at http://127.0.0.1:5077/
echo Keep this window open while using the website.
dotnet HotelWeb.dll
echo HotelWeb has stopped.
timeout /t 5 /nobreak >nul
