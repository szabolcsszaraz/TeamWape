@echo off
cd /d "%~dp0"
python tools\save_editor.py
if errorlevel 1 pause
