@echo off
title CYBER X 0.9.2
cd /d "%~dp0"
echo ========================================
echo              CYBER X 0.9.2
echo ========================================
echo.
where dotnet >nul 2>nul
if errorlevel 1 (
  echo [ERREUR] Le SDK .NET 8 n'est pas installe.
  echo Installe-le ici : https://dotnet.microsoft.com/download/dotnet/8.0
  echo.
  pause
  exit /b 1
)
if not exist "bin\Release\net8.0-windows\CYBER_X.exe" (
  echo Compilation de CYBER X 0.9.2...
  dotnet restore
  if errorlevel 1 goto error
  dotnet build -c Release
  if errorlevel 1 goto error
)
start "" "bin\Release\net8.0-windows\CYBER_X.exe"
exit /b 0
:error
echo.
echo La compilation a echoue. Verifie le SDK .NET 8 et ta connexion internet.
pause
exit /b 1
