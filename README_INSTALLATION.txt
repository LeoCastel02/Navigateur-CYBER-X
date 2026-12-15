CYBER X 0.9.2 - INSTALLATEUR WINDOWS
===================================

Ce projet permet de fabriquer un véritable installateur Windows x64 :
CYBER_X_Setup_0.9.2_x64.exe

PRE-REQUIS POUR FABRIQUER L'INSTALLATEUR
- Windows 10/11 64 bits
- SDK .NET 8 : https://dotnet.microsoft.com/download/dotnet/8.0
- Inno Setup 6 : https://jrsoftware.org/isdl.php

CREATION
1. Décompresser toute l'archive dans un dossier.
2. Installer les deux prérequis ci-dessus.
3. Double-cliquer sur GENERER_INSTALLATEUR.bat.
4. Le Setup sera créé dans dist\installer\.

INSTALLATION SUR LE PC UTILISATEUR
- L'installateur demande les droits administrateur.
- CYBER X est installé dans Program Files\CYBER X.
- Un raccourci est ajouté au menu Démarrer.
- Le raccourci Bureau est proposé et coché par défaut.
- L'utilisateur peut lancer CYBER X à la fin de l'installation.
- La désinstallation est disponible dans les applications installées de Windows.

WEBVIEW2
CYBER X utilise Microsoft Edge WebView2. Le runtime Evergreen doit être présent
sur le PC utilisateur. Au premier démarrage, CYBER X vérifie le runtime et peut proposer son installation ou sa mise à jour via Microsoft. En cas d'échec, l'installation reste disponible ici :
https://developer.microsoft.com/microsoft-edge/webview2/

DONNEES UTILISATEUR
L'installateur ne touche pas au profil %LOCALAPPDATA%\CyberX.
La désinstallation ne supprime pas les favoris, l'historique ou les paramètres.

IMPORTANT
Le fichier Setup.exe est fabriqué sur Windows par Inno Setup. Il n'est pas
précompilé dans cette archive. La compilation de l'application et de
l'installateur doit être exécutée sur un PC Windows avec les prérequis.
