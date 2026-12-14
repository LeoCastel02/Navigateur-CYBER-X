@echo off
setlocal
 title CYBER X - Generation Windows
 cd /d "%~dp0"
 echo ========================================
 echo       CYBER X 0.9.1 - GENERATION
 echo ========================================
 echo.
 where dotnet >nul 2>nul
 if errorlevel 1 (
   echo [ERREUR] Le SDK .NET 8 est requis.
   echo Installe-le : https://dotnet.microsoft.com/download/dotnet/8.0
   pause
   exit /b 1
 )
 echo Publication autonome Windows x64...
 dotnet publish CYBER_X.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "dist\CYBER_X"
 if errorlevel 1 goto error
 echo.
 echo Generation terminee : dist\CYBER_X\CYBER_X.exe
 echo Microsoft Edge WebView2 Runtime doit etre present sur le PC.
 pause
 exit /b 0
:error
 echo.
 echo La generation a echoue. Verifie le SDK .NET 8 et la connexion internet.
 pause
 exit /b 1
