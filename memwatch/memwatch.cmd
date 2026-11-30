@echo off
rem Double-click to start the memory monitor (logs to log.csv in this folder every minute).
title Memory monitor
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0memwatch.ps1"
pause
