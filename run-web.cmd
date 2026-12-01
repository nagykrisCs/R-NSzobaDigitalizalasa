@echo off
rem =====================================================================
rem  Merőszobaterkep inditasa NuGet / internet NELKUL (vallalati proxy mellett is).
rem  A restore egy ures helyi mappat hasznal csomagforraskent, igy nem probal
rem  a nuget.org-hoz kapcsolodni (a projektnek nincs NuGet-csomagja).
rem  Bongeszo: http://localhost:5080    Leallitas: Ctrl+C
rem =====================================================================
setlocal
cd /d "%~dp0" || goto :error
if not exist ".offline-nuget-source" mkdir ".offline-nuget-source"

echo [1/2] Visszaallitas (offline)...
dotnet restore --source "%~dp0.offline-nuget-source" || goto :error

echo [2/2] Inditas: http://localhost:5080
start "" "http://localhost:5080"
dotnet run --no-restore --no-launch-profile
goto :eof

:error
echo.
echo HIBA: az inditas nem sikerult. A fenti uzenet mutatja az okat.
pause
exit /b 1
