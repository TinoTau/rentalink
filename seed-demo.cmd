@echo off
rem Reset the local database and App_Data to demo data (owner tino, password Passw0rd!; cars alphard and vellfire).
rem Stop the API window first.
cd /d "%~dp0"
call tools\use-dotnet10.cmd || (pause & exit /b 1)
cd backend\Rentalink.Api
dotnet run -- --seed-demo
pause
