@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo Starting Skeleton Knight Online Server + SQLite...
echo Web Admin: http://127.0.0.1:18088/admin
echo.
python game_server.py
pause
