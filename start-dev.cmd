@echo off
rem Double-click to start Rentalink: media-service (port 8010) in its own window, then the web dev server.
rem Phones on the same Wi-Fi: open the "Network" address shown below.
where ffmpeg >nul 2>nul || echo [!] ffmpeg not found. Panorama processing needs it: winget install Gyan.FFmpeg
start "Rentalink media-service" cmd /k "cd /d %~dp0media-service && python -m pip install -q -r requirements.txt && python -m uvicorn app.main:app --host 127.0.0.1 --port 8010"
cd /d "%~dp0frontend"
call npm install
ipconfig > node_modules\.lan-ip.txt
call npm run dev
pause
