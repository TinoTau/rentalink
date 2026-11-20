@echo off
rem Start only the Rentalink media-service (port 8010). start-dev.cmd starts this plus the web server.
where ffmpeg >nul 2>nul || echo [!] ffmpeg not found. Processing new uploads needs it: winget install Gyan.FFmpeg
cd /d "%~dp0media-service"
python -m pip install -q -r requirements.txt
python -m uvicorn app.main:app --host 127.0.0.1 --port 8010
pause
