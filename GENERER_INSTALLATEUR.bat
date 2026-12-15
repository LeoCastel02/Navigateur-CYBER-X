@echo off
setlocal
chcp 65001 >nul
title CYBER X - Création de l'installateur Windows
cd /d "%~dp0"
echo ================================================
echo       CYBER X 0.9.3 - INSTALLATEUR WINDOWS
echo ================================================
echo.
where dotnet >nul 2>nul
if errorlevel 1 (
  echo [ERREUR] Le SDK .NET 8 est requis.
  echo https://dotnet.microsoft.com/download/dotnet/8.0
  pause
  exit /b 1
)
set "ISCC="
if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if "%ISCC%"=="" (
  echo [ERREUR] Inno Setup 6 est requis pour fabriquer le fichier Setup.exe.
  echo Telecharge-le ici : https://jrsoftware.org/isdl.php
  echo Installe Inno Setup 6 puis relance ce fichier.
  pause
  exit /b 1
)
echo [1/3] Restauration des dependances...
dotnet restore CYBER_X.csproj
if errorlevel 1 goto error
echo.
echo [2/3] Publication autonome Windows x64...
dotnet publish CYBER_X.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o "dist\CYBER_X"
if errorlevel 1 goto error
echo.
echo [3/3] Creation de l'installateur...
"%ISCC%" "installer\CYBER_X_Setup.iss"
if errorlevel 1 goto error
echo.
echo ================================================
echo INSTALLATEUR CREE AVEC SUCCES
echo dist\installer\CYBER_X_Setup_0.9.3_x64.exe
echo ================================================
explorer "%~dp0dist\installer"
pause
exit /b 0
:error
echo.
echo [ERREUR] La creation a echoue. Consulte les messages ci-dessus.
pause
exit /b 1
