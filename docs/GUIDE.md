# Guide d'utilisation

## Mesurer les FPS
Windows réserve cette mesure aux administrateurs. Deux possibilités :
- cliquer sur **Autoriser la mesure des FPS** dans Gaming et accepter la demande, à chaque lancement de TUF Monitor ;
- ou, une fois pour toutes, exécuter dans un PowerShell administrateur puis rouvrir la session :
  `Add-LocalGroupMember -SID S-1-5-32-559 -Member $env:USERNAME`

Jouez en plein écran **sans bordure** : l'overlay n'apparaît pas en plein écran exclusif. « 1 % low » correspond aux FPS du 99ᵉ centile des temps d'image ; il révèle les saccades que la moyenne masque.

## Utiliser l'iPhone
1. Ouvrir **iPhone**, activer le contrôle, autoriser TUF Monitor sur les réseaux **privés** si Windows le demande.
2. **Associer un appareil**, puis scanner le QR code.
3. Dans Safari : Partager > Sur l'écran d'accueil.

Après un redémarrage du PC, le téléphone se reconnecte dès que TUF Monitor est ouvert ; activez « Lancer avec Windows » pour l'automatiser. Si l'adresse IP du PC change, ouvrez l'adresse en `.local` affichée sur la page.

**Sécurité.** Le code d'association ne circule pas sur le réseau et chaque commande est signée. Le trafic n'est pas chiffré : une personne sur le même Wi-Fi peut lire les mesures, et un attaquant actif pourrait modifier la page. Sur un réseau partagé (résidence, université), utilisez le partage de connexion du téléphone ou votre propre box. L'adresse enregistrée sur l'écran d'accueil contient la clé du téléphone : ne la partagez pas. En cas de doute, **Révoquer** l'appareil sur le PC.

## Automatiser
Les règles suggérées sont désactivées. Activez-en une, puis consultez le journal pour voir ce qui a été fait ou refusé. Une règle ne peut jamais éteindre, redémarrer ou mettre en veille le PC. Si un jeu a son propre profil ASUS dans Gaming, inutile d'activer aussi la règle « Lancement d'un jeu ».

Exemples de raccourcis : Ctrl+Alt+Haut et Ctrl+Alt+Bas pour le volume, Ctrl+Alt+PageHaut et PageBas pour la luminosité, sans la touche Fn.

## Diagnostiquer
L'analyse porte sur les deux dernières minutes environ : lancez-la pendant ou juste après le problème. Désactiver un programme au démarrage est réversible. Les services sont affichés pour information seulement.

## Données
`%LOCALAPPDATA%\TUFMonitor`, ou `data` en version portable : `config.json` (réglages), `sessions.json`, `battery.json`, `automation-journal.json`, `devices.json` (téléphones, clés chiffrées pour votre compte Windows) et `logs`. La désinstallation conserve ce dossier.

## En cas de problème
| Symptôme | À vérifier |
|---|---|
| Contrôle ASUS indisponible | Pilote « ASUS System Control Interface » installé ; ligne « Accès » de la carte Compatibilité |
| Le téléphone ne trouve pas le PC | Même réseau, réseau Windows défini comme **privé**, pare-feu autorisé, box sans isolation Wi-Fi |
| FPS à « — » | Jeu présent dans la bibliothèque, autorisation accordée, jeu au premier plan |
| Profil d'usage partiel | Journal des automatisations : la fonction ignorée y est nommée |
