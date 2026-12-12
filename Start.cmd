@echo off
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
  echo Install the .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0
  pause
  exit /b 1
)
echo Open http://localhost:5080 after the server starts.
dotnet run --project src\ServiceDesk.Web\ServiceDesk.Web.csproj --launch-profile Local
pause
