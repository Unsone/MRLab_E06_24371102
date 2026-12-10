@echo off
cd /d "%~dp0"
start "" "D:\Blender 4.2\blender.exe" "%~dp0final\pouring.blend" --python "%~dp0open_interactive.py"
