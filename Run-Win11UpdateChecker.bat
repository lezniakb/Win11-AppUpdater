@echo off
setlocal
set "EXE=%~dp0Win11UpdateChecker\bin\Release\net10.0-windows\Win11UpdateChecker.exe"
if exist "%EXE%" goto :launch
echo Building Win11UpdateChecker (Release)...
dotnet build "%~dp0Win11UpdateChecker.sln" -c Release
if errorlevel 1 goto :buildfail
:launch
powershell.exe -NoProfile -WindowStyle Hidden -Command "Start-Process -FilePath '%EXE%' -Verb RunAs"
exit /b 0
:buildfail
echo.
echo Build failed. Make sure .NET 10 SDK is installed.
pause
exit /b 1
