@echo off
rem Put a .NET 10 SDK first on PATH for this window (called by start-dev.cmd and seed-demo.cmd).
rem The system dotnet may still be 9.x; .NET 10 is often installed per user under %LOCALAPPDATA%\Microsoft\dotnet (same as Trailink).
set "DN="
for %%d in ("%LOCALAPPDATA%\Microsoft\dotnet" "%USERPROFILE%\.dotnet" "%ProgramFiles%\dotnet") do (
  if not defined DN dir /b /ad "%%~d\sdk\10.*" >nul 2>nul && set "DN=%%~d"
)
if not defined DN (
  echo [!] .NET SDK 10 not found. Install it from https://dotnet.microsoft.com/download/dotnet/10.0
  exit /b 1
)
set "PATH=%DN%;%PATH%"
set "DOTNET_ROOT=%DN%"
echo Using .NET SDK in %DN%
exit /b 0
