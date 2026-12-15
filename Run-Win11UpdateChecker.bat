@echo off
setlocal
set "EXE=%~dp0Win11UpdateChecker\bin\Release\net10.0-windows\Win11UpdateChecker.exe"
set "STAGED=%~dp0Win11UpdateChecker\bin\Release\net10.0-windows-new\Win11UpdateChecker.exe"

if exist "%STAGED%" (
    xcopy /Y /Q "%~dp0Win11UpdateChecker\bin\Release\net10.0-windows-new\*" "%~dp0Win11UpdateChecker\bin\Release\net10.0-windows\" >nul 2>&1
    if not errorlevel 1 rmdir /S /Q "%~dp0Win11UpdateChecker\bin\Release\net10.0-windows-new" >nul 2>&1
)

if not exist "%EXE%" (
    echo Building Win11UpdateChecker (Release)...
    dotnet build "%~dp0Win11UpdateChecker.sln" -c Release
    if errorlevel 1 (
        echo Build failed. Make sure .NET 10 SDK is installed.
        pause
        exit /b 1
    )
)

start "" "%EXE%"
