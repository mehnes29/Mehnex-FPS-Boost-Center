@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo ===================================================
echo   KONTROL PANEL - TEK TIKLA DERLEME VE PAKETLEME
echo ===================================================
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
echo.
pause
