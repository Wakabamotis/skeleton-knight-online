@echo off
chcp 65001 >nul
title 《骷髅小兵打狗头骑士》网络版服务器 + SQLite数据库
cd /d "%~dp0"
echo 正在启动游戏服务器与 SQLite 数据库...
echo 启动后可在浏览器打开 http://127.0.0.1:8080/admin 查看实时在线客户端与数据库表！
echo.
python game_server.py
pause
