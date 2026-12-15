CYBER X 0.6 - Personnalisation avancée
======================================

LANCEMENT
1. Extraire tout le dossier.
2. Installer le SDK .NET 8 : https://dotnet.microsoft.com/download/dotnet/8.0
3. Vérifier la présence de Microsoft Edge WebView2 Runtime.
4. Double-cliquer sur LANCER_CYBER_X.bat.

PERSONNALISATION (⚙ Paramètres)
Les réglages sont rangés par catégories dans des onglets :
- Arrière-plan : 6 ambiances pour la page d'accueil (rouge néon, bleu cyber, violet, océan, forêt, noir minimal), ou importation d'une image personnelle (PNG, JPG, WEBP, BMP, GIF). L'image est copiée dans le profil local CYBER X.
- Texte : 6 polices, 7 tailles, couleur automatique/blanc/gris/cyan/vert et option gras.
- Interface : thème sombre/noir profond/clair, largeur des onglets et affichage de la barre latérale. La couleur des logos latéral et central est automatiquement définie par le style du fond : le réglage indépendant de couleur du logo a été supprimé.
- Navigation : choix entre Google, Bing, DuckDuckGo, Brave Search et Qwant.
- Confidentialité : effacement de l'historique à la fermeture et choix du dossier de téléchargement.
- Compte : accès à la connexion Google. La synchronisation CYBER X n'est pas encore intégrée.

Les préférences sont enregistrées dans %LOCALAPPDATA%\CyberX\settings.json et réappliquées au prochain démarrage.

AUTRES FONCTIONS
- Onglets classiques et privés visuellement distincts.
- Favoris : ajout, ouverture et suppression individuelle.
- Historique local et effacement manuel.
- Téléchargements avec choix de destination ou dossier Téléchargements.
- Raccourcis : Ctrl+T nouvel onglet, Ctrl+W fermer, Ctrl+L adresse, Ctrl+D favori, Ctrl+H historique, Ctrl+J téléchargements, Ctrl+Maj+N onglet privé.

LIMITES
- Les extensions, la synchronisation Google, le gestionnaire de mots de passe et la restauration de session ne sont pas encore implémentés.
- La personnalisation porte sur l'interface CYBER X et sa page d'accueil, pas sur les couleurs internes des sites web visités.
- Le SDK .NET 8 et WebView2 Runtime sont nécessaires.
- Cette version n'a pas pu être compilée dans l'environnement de génération : compilation à vérifier sur le PC Windows.

VERSION 0.8 - Barre latérale
- Le réglage « Afficher la barre latérale » a été retiré de la fenêtre Personnalisation.
- Un bouton permanent a été ajouté juste sous les onglets : « Masquer la barre latérale » / « Afficher la barre latérale ».
- Le bouton reste accessible lorsque la barre latérale est masquée.
- L'état affiché/masqué est enregistré automatiquement et restauré au prochain lancement.

VERSION 0.9.2 - MISE À JOUR DU MOTEUR WEBVIEW2

VERSION 0.9.3 - CORRECTIONS GRAPHIQUES
- Barre de navigation recalculée lors du changement d'onglet et du redimensionnement.
- Indicateur de navigation privée placé dans une zone réservée, sans chevauchement avec l'adresse.
- Boutons facultatifs masqués lorsque la largeur disponible devient trop faible.
- Largeur des onglets ajustée à l'espace disponible.
- Espacement vertical réduit dans la page Paramètres > Mises à jour.
- Contrôle au démarrage de la présence et de la version de Microsoft Edge WebView2 Runtime.
- Vérification facultative de la dernière version stable publiée par Microsoft.
- Proposition d'installation ou de mise à jour via le bootstrapper officiel Microsoft.
- En cas d'absence de réseau ou d'échec de vérification, CYBER X tente de démarrer sans bloquer sur le contrôle.
- Les mises à jour de CYBER X restent séparées de celles du moteur WebView2.
- L'interface de personnalisation de la version 0.8 est conservée.
- Ajout d'un onglet « Mises à jour » dans les paramètres.
- Ajout du bouton de recherche manuelle de mise à jour.
- Ajout de l'accès à la gestion des versions précédentes / rollback.
- Le branchement GitHub, le téléchargement sécurisé et le remplacement de version ne sont pas encore activés : ils nécessitent la création du dépôt public et la définition de son propriétaire/nom.
- Le rollback réel nécessite également le programme d'installation/mise à jour qui conservera les versions précédentes. Les boutons affichent donc pour l'instant une information explicite et ne prétendent pas effectuer une opération non configurée.

GÉNÉRER L'APPLICATION WINDOWS
- Double-cliquer sur GENERER_EXE.bat.
- Le fichier sera produit dans dist\CYBER_X\CYBER_X.exe.
- Publication autonome .NET pour Windows x64 ; le runtime Microsoft Edge WebView2 doit être installé.


VERSION 0.9.4 - GESTION DES EXTENSIONS WEBVIEW2
- Activation de la prise en charge des extensions dans le profil normal WebView2.
- Ajout d'un accès « Extensions » dans la barre latérale.
- Installation d'extensions Chromium décompressées depuis un dossier contenant manifest.json.
- Liste des extensions installées avec activation, désactivation et désinstallation.
- Accès direct au Chrome Web Store pour consulter les extensions.
- Les extensions sont conservées dans le profil normal WebView2.
- Les extensions ne sont pas installées dans les sessions privées.
- L'installation directe depuis le Chrome Web Store et les fichiers .crx n'est pas prise en charge par WebView2 : l'extension doit être décompressée et compatible.
