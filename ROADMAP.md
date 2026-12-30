# Feuille de route et reprise du projet

Référence fonctionnelle : `TUF_Monitor_Feuille_de_route_V1.0-V2.0.docx` (fourni par Yacer, hors dépôt).
Ce fichier est tenu à jour à chaque version pour qu'une autre personne ou un autre agent puisse reprendre.

## État

| Version | Branche | Base | Code | Tests CI | Validation FX506LH |
|---|---|---|---|---|---|
| 1.0 / 1.1 | `main` | — | terminé | oui | **validée** |
| 1.2 Contrôle ASUS | `v1.2-asus-control` | `main` | terminé | oui | à faire |
| 1.3 Gaming | `v1.3-gaming` | 1.2 | terminé | oui, FPS réels Direct3D compris | à faire |
| 1.4 iPhone | `v1.4-remote` | 1.3 | terminé | oui, navigateur mobile émulé | à faire (iPhone réel) |
| 1.5 Automatisation | `v1.5-automation` | 1.4 | terminé | oui | à faire |
| 1.6 Diagnostic | `v1.6-diagnostics` | 1.5 | terminé | oui | à faire |
| 1.7 Personnalisation | `v1.7-personalization` | 1.6 | terminé | oui, trois thèmes et anglais compris | à faire |
| 2.0 Distribution | `v2.0-release` | 1.7 | à faire | | |

Les branches sont empilées : chaque Pull Request vise la branche précédente. Fusionner dans l'ordre, après accord de Yacer.

## Règles à respecter
- C#, WPF, .NET Framework 4.8, x64, aucune dépendance NuGet à l'exécution, aucun service Windows.
- Jamais de valeur inventée : `null` en interne, « — » à l'écran, cellule vide en CSV.
- Toute écriture firmware : état lisible avant, relecture après. Ni tension, ni PL1/PL2, ni courbes de ventilation.
- Actions sensibles confirmées. Aucun secret dans le dépôt (il est public).
- Aucune fusion dans `main` sans l'accord de Yacer.

## Points à trancher après le test matériel
- Le FX506LH expose-t-il le profil `0x00120075`, ou seulement l'ancien mode `0x00110018` ? (ligne « Profil » de la carte Compatibilité)
- La limite de charge `0x00120057` est-elle relisible ? Si non, elle reste désactivée.
