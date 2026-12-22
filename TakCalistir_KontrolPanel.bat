@echo off
chcp 65001 >nul
cd /d "%~dp0"
if not exist "%~dp0dist\KontrolPanel.exe" (
    echo KontrolPanel.exe bulunamadi, otomatik derleniyor...
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
)
start "" "%~dp0dist\KontrolPanel.exe"
