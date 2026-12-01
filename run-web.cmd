@echo off
rem =====================================================================
rem  Merőszobaterkep inditasa NuGet / internet NELKUL (vallalati proxy mellett is).
rem  A restore egy ures helyi mappat hasznal csomagforraskent, igy nem probal
rem  a nuget.org-hoz kapcsolodni. Ezekhez a projektekhez nem kell csomag.
rem  Bongeszo: http://localhost:5080    Leallitas: Ctrl+C
rem =====================================================================
setlocal
set "ROOT=%~dp0"
set "EMPTY_SOURCE=%ROOT%.offline-nuget-source"
if not exist "%EMPTY_SOURCE%" mkdir "%EMPTY_SOURCE%"

cd /d "%ROOT%src\ZeissMeasurementTracking.Web" || goto :error

echo [1/2] Visszaallitas (offline)...
dotnet restore --source "%EMPTY_SOURCE%" || goto :error

echo [2/2] Inditas: http://localhost:5080
start "" "http://localhost:5080"
dotnet run --no-restore --no-launch-profile
goto :eof

:error
echo.
echo HIBA: az inditas nem sikerult. A fenti uzenet mutatja az okat.
pause
exit /b 1
