@echo off
cd /d "%~dp0"
"C:\Program Files\dotnet\dotnet.exe" build AniGames.sln --configuration Debug
pause