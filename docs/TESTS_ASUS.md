# Protocole de validation sur le FX506LH

Fermer Armoury Crate et G-Helper avant les essais. Noter OK, KO ou « indisponible » pour chaque ligne et joindre une capture en cas de KO.
« Indisponible » n'est pas un échec : le firmware n'expose simplement pas la fonction.

**Une seule installation suffit** : la V2.0 contient toutes les versions précédentes. Comptez environ 45 minutes. Priorités : V1.2 étape 1, V1.3 étape 3, V1.4 étapes 2 et 5.

## V1.2 — Contrôle ASUS
1. Ouvrir **Contrôle ASUS**, puis relever le bloc « Compatibilité du firmware » en entier (ligne « Accès » comprise). C'est l'information la plus utile.
2. Ventilateurs : les deux vitesses changent-elles sous charge ?
3. Batterie : charge, watts, cycles et santé plausibles, sur secteur puis débranché.
4. Profil : Silencieux, Performance, puis Turbo sur secteur. Le message doit être « État demandé confirmé par le firmware ».
5. Débrancher : le bouton Turbo doit être grisé après actualisation.
6. Limite de charge : choisir 80 %, actualiser, puis redémarrer et relire.
7. Clavier : quatre niveaux.
8. Tableau de bord : la fréquence CPU dépasse-t-elle 2,50 GHz sous charge ?

## V1.3 — Gaming
1. **Gaming** > « Rechercher Steam et Epic », ou « Ajouter un jeu ».
2. « Autoriser la mesure des FPS » : accepter l'UAC. Pour éviter cette demande à l'avenir, exécuter une fois dans un PowerShell administrateur, puis rouvrir la session Windows :
   `Add-LocalGroupMember -SID S-1-5-32-559 -Member $env:USERNAME`
3. Lancer un jeu en **plein écran sans bordure**. L'overlay apparaît-il ? Les FPS concordent-ils avec le compteur du jeu ou de Steam ?
4. Attribuer le profil Turbo à un jeu, sur secteur : le profil change-t-il au lancement, puis revient-il à la fermeture ?
5. Jouer plus d'une minute, quitter : la session figure-t-elle dans l'historique ?
6. Noter le jeu et son API graphique si les FPS restent à « — ».

## V1.4 — iPhone
1. **iPhone** > activer. Accepter la demande du pare-feu Windows pour les réseaux **privés**.
2. « Associer un appareil », scanner le QR code. La page s'ouvre-t-elle, « Connecté à … » s'affiche-t-il ?
3. Volume, luminosité, lecture/pause, profil, ouverture du Bloc-notes, verrouillage.
4. Mettre en veille : une confirmation doit apparaître. « Annuler » ne doit rien faire.
5. Safari > Partager > « Sur l'écran d'accueil », puis ouvrir depuis l'icône : l'association est-elle conservée ?
6. Redémarrer le PC, rouvrir TUF Monitor : le téléphone se reconnecte-t-il seul ?
7. Refaire 2 à 5 sur l'**iPhone 6 Plus**.
8. « Révoquer » l'appareil sur le PC : le téléphone doit perdre l'accès.

## V1.5 — Automatisation
1. **Automatisation** > cliquer sur « Nuit », puis « Études » : luminosité, volume et clavier changent-ils ? Lire le journal en cas d'action ignorée.
2. Activer « Chargeur débranché », débrancher : la règle apparaît-elle dans le journal ?
3. Raccourci Ctrl+Alt+Haut → « Volume +5 % » : fonctionne-t-il dans une autre application ?
4. « Suspendre toutes les automatisations », rebrancher puis débrancher : rien ne doit se produire.
5. « Mode d'alimentation absent de ce PC » peut s'afficher : Windows 11 masque parfois ce mode. Pour l'ajouter : `powercfg -duplicatescheme a1841308-3541-4fab-bc81-f71556f20b4a`.

## V1.6 — Diagnostic
1. **Diagnostic** : les constats correspondent-ils à l'état réel du PC ? Attendre quelques secondes au premier affichage.
2. SSD : le journal SMART est-il lu, ou « Non exposé sans droits administrateur » ?
3. Débrancher, « Analyser » : la consommation en watts apparaît-elle ?
4. Démarrage : désactiver un programme sans importance, vérifier dans le Gestionnaire des tâches, le réactiver.
5. Réseau : comparer les débits pendant un téléchargement ; lancer « Tester la connexion ».
6. Exporter un rapport et l'ouvrir.
7. Processus : ouvrir le Bloc-notes, le fermer depuis TUF Monitor.

## V1.7 — Personnalisation
1. **Paramètres** : essayer les trois thèmes et une couleur libre.
2. Masquer puis réordonner des cartes, activer la carte Batterie, redémarrer l'application : la disposition est-elle conservée ?
3. Ajouter un widget, le déplacer, redémarrer : reprend-il sa place ?
4. « Lancer avec Windows, en icône » : redémarrer le PC, vérifier que l'icône apparaît sans fenêtre.
5. « Fermer la fenêtre garde TUF Monitor actif » : fermer, puis rouvrir depuis l'icône.
6. Exporter, modifier un réglage, importer : l'ancien réglage revient-il ?
7. Passer en anglais et redémarrer l'application.

## V2.0 — Distribution
1. Installer avec `Setup.exe`. Aucune demande d'administrateur ne doit apparaître. SmartScreen peut avertir : l'application n'est pas signée.
2. Vérifier que les réglages survivent à un redémarrage du PC.
3. Laisser l'application réduite dix minutes : relever sa consommation dans le Gestionnaire des tâches.
4. **Paramètres** > « Rechercher une mise à jour » : « Aucune version publiée » est normal avant la première publication.
5. Mettre le PC en veille puis le réveiller : les mesures et l'iPhone reprennent-ils ?
6. Désinstaller : le programme disparaît, les réglages restent dans `%LOCALAPPDATA%\TUFMonitor`.
