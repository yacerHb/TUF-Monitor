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
