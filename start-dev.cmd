@echo off
rem Double-click to start Rentalink for local testing:
rem   1. PostgreSQL in Docker (port 5434)
rem   2. Backend API (port 5180) in its own window, with keys from .env
rem   3. Web dev server (port 5174). Phones on the same Wi-Fi: open the "Network" address shown below.
cd /d "%~dp0"
call tools\use-dotnet10.cmd || (pause & exit /b 1)
where docker >nul 2>nul || (echo [!] Docker Desktop not found. & pause & exit /b 1)
where ffmpeg >nul 2>nul || echo [!] ffmpeg not found. Interior panorama processing needs it: winget install Gyan.FFmpeg
where python >nul 2>nul || echo [!] python not found. Interior panorama processing needs Python 3.

if exist ".env" (
  for /f "usebackq eol=# tokens=1,* delims==" %%a in (".env") do if not "%%b"=="" set "%%a=%%b"
) else (
  echo [i] No .env file: AI recognition is off. Copy .env.example to .env and fill in Recognition__ApiKey.
)

rem Docker Desktop must be running. Start it if needed and wait up to 2 minutes.
docker info >nul 2>nul && goto docker_ready
echo Starting Docker Desktop...
if exist "%ProgramFiles%\Docker\Docker\Docker Desktop.exe" (start "" "%ProgramFiles%\Docker\Docker\Docker Desktop.exe") else (echo [!] Please start Docker Desktop manually.)
for /l %%i in (1,1,60) do (
  timeout /t 2 /nobreak >nul
  docker info >nul 2>nul && goto docker_ready
)
echo [!] Docker Desktop is not ready. Open it, wait until it says "Engine running", then run this again.
pause & exit /b 1
:docker_ready
docker compose up -d postgres || (pause & exit /b 1)
python -m pip install -q -r tools\pano\requirements.txt

rem The API upgrades the database itself on start (no dotnet ef needed).
start "Rentalink API" cmd /k "cd /d %~dp0backend\Rentalink.Api && dotnet run --launch-profile http"

rem Wait until the API answers (first start compiles, up to 3 minutes), so the web page doesn't load before it.
echo Waiting for the API on http://127.0.0.1:5180 ...
for /l %%i in (1,1,90) do (
  curl -s -o nul http://127.0.0.1:5180/api/health && goto api_ready
  timeout /t 2 /nobreak >nul
)
echo [!] The API did not start. Check the "Rentalink API" window for errors.
:api_ready

cd /d "%~dp0frontend"
call npm install
call npm run dev
pause
