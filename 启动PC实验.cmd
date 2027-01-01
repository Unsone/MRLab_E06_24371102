@echo off
setlocal
set "PC_EXE=%~dp0Builds\Release\PC\ElephantToothpaste.exe"
if not exist "%PC_EXE%" set "PC_EXE=%~dp0Builds\PC\ElephantToothpaste.exe"
if not exist "%PC_EXE%" (
  echo PC build not found. Please obtain the complete Builds\PC folder.
  pause
  exit /b 1
)
for %%I in ("%PC_EXE%") do start "" /D "%%~dpI" "%PC_EXE%"

