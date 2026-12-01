@echo off
rem =====================================================================
rem  A beepitett tesztek futtatasa (NuGet nelkul):  dotnet run -- --selftest
rem =====================================================================
setlocal
cd /d "%~dp0" || goto :error
if not exist ".offline-nuget-source" mkdir ".offline-nuget-source"
dotnet restore --source "%~dp0.offline-nuget-source" || goto :error
dotnet run --no-restore --no-launch-profile -- --selftest
set RESULT=%ERRORLEVEL%
pause
exit /b %RESULT%

:error
echo HIBA: a forditas nem sikerult.
pause
exit /b 1
