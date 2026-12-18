@echo off
setlocal
cd /d "%~dp0"
set "MSBUILD=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe"
if not exist "%MSBUILD%" exit /b 1
"%MSBUILD%" AirSpeedFTP.csproj /t:Rebuild /p:Configuration=Release /p:CodePage=65001 /nologo
if errorlevel 1 exit /b 1
"%MSBUILD%" AirSpeedFTP.Tests.csproj /t:Rebuild /p:Configuration=Release /p:CodePage=65001 /nologo
if errorlevel 1 exit /b 1
bin\Release\AirSpeedFTP.Tests.exe
if errorlevel 1 exit /b 1
copy /y config.example.xml bin\Release\config.example.xml >nul
exit /b 0
