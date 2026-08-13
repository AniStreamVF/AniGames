@echo off
echo ========================================
echo Build AniGames (Release + Clean DB)
echo ========================================
echo.

cd /d "%~dp0"

echo [1/3] Suppression de la base de donnees...
set DBPATH=%LOCALAPPDATA%\AniGames\anigames.db
if exist "%DBPATH%" (
    del /f /q "%DBPATH%"
    echo Base de donnees supprimee: %DBPATH%
) else (
    echo Base de donnees non trouvee (OK pour premiere utilisation)
)
echo.

echo [2/3] Compilation en Release...
"C:\Program Files\dotnet\dotnet.exe" publish "src\AniGames.App\AniGames.App.csproj" --configuration Release --output "build\Release" --self-contained false
if errorlevel 1 (
    echo.
    echo ERREUR: La compilation a echoue!
    pause
    exit /b 1
)
echo.

echo [3/3] Compilation terminee!
echo.
echo Executable disponible dans: build\Release\AniGames.App.exe
echo.
echo Lancement de l'application...
echo.
start "" "build\Release\AniGames.App.exe"
