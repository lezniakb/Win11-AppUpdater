@echo off
setlocal
set "DIR=%~dp0Win11UpdateChecker\bin\Release\net10.0-windows"
set "NEW=%~dp0Win11UpdateChecker\bin\Release\net10.0-windows-new"
set "EXE=%DIR%\Win11UpdateChecker.exe"
if not exist "%NEW%\Win11UpdateChecker.exe" goto :checkexe
xcopy /Y /Q "%NEW%\*" "%DIR%\" >nul 2>&1
if not errorlevel 1 rmdir /S /Q "%NEW%" >nul 2>&1
:checkexe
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
