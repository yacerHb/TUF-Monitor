# Protocole de validation sur le FX506LH

Fermer Armoury Crate et G-Helper avant les essais. Noter OK, KO ou « indisponible » pour chaque ligne et joindre une capture en cas de KO.
« Indisponible » n'est pas un échec : le firmware n'expose simplement pas la fonction.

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
