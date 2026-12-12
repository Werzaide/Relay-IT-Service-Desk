@echo off
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
  echo Install .NET 10 SDK: https://dotnet.microsoft.com/download/dotnet/10.0
  pause
  exit /b 1
)
where npm >nul 2>nul
if errorlevel 1 (
  echo Install Node.js 22 LTS ^(22.12 or later^): https://nodejs.org/
  pause
  exit /b 1
)
call npm --prefix frontend install
if errorlevel 1 goto failed
call npm --prefix frontend run build
if errorlevel 1 goto failed
echo Open http://localhost:5080 after the server starts.
dotnet run --project src\ServiceDesk.Web\ServiceDesk.Web.csproj --launch-profile Local
if errorlevel 1 goto failed
exit /b 0
:failed
echo Relay could not start. Review the error above.
pause
exit /b 1
