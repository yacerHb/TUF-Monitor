# Feuille de route et reprise du projet

Référence fonctionnelle : `TUF_Monitor_Feuille_de_route_V1.0-V2.0.docx` (fourni par Yacer, hors dépôt).
Ce fichier permet à une autre personne ou à un autre agent de reprendre le projet.

## État

| Version | Branche | Pull Request | Code | Tests CI | Validation FX506LH |
|---|---|---|---|---|---|
| 1.0, 1.1 | `main` | #1 | terminé | oui | **validée** |
| 1.2 Contrôle ASUS | `v1.2-asus-control` | #2 | terminé | oui | **à faire** |
| 1.3 Gaming | `v1.3-gaming` | #3 | terminé | oui | **à faire** |
| 1.4 iPhone | `v1.4-remote` | #4 | terminé | oui | **à faire** |
| 1.5 Automatisation | `v1.5-automation` | #5 | terminé | oui | **à faire** |
| 1.6 Diagnostic | `v1.6-diagnostics` | #6 | terminé | oui | **à faire** |
| 1.7 Personnalisation | `v1.7-personalization` | #7 | terminé | oui | **à faire** |
| 2.0 Distribution | `v2.0-release` | #8 | terminé | oui | **à faire** |

Les branches sont empilées : chaque Pull Request vise la branche précédente. La branche `v2.0-release` contient tout : **un seul essai de la V2.0 couvre les huit versions**.

## Prochaines tâches, dans l'ordre
1. Exécuter `docs/TESTS_ASUS.md` avec la V2.0 sur le FX506LH, l'iPhone récent et l'iPhone 6 Plus.
2. Corriger les écarts sur `v2.0-release`.
3. Après accord de Yacer, fusionner de #2 à #8 dans l'ordre, avec des *merge commits* (un *squash* casserait l'empilement).
4. Sur `main` : Actions > **Prepare release** crée un brouillon ; le relire et le publier à la main.
5. Choisir une licence : le dépôt est public sans licence, donc juridiquement tous droits réservés.

## À trancher après le test matériel
- Le FX506LH expose-t-il le profil `0x00120075` ou seulement l'ancien mode `0x00110018` ?
- La limite de charge `0x00120057` est-elle relisible ? Sinon elle reste désactivée. L'accepter en écriture seule serait une décision de Yacer.
- `nvmlDeviceGetUtilizationRates` répond-il sur la GTX 1650 ? La photo de la V1.0 montrait « — » ; le repli PDH couvre ce cas.

## Architecture
- `Monitoring/` capteurs · `Services/` configuration, journal, thèmes, langue · `Gaming/` · `Remote/` · `Automation/` · `Diagnostics/` · `Views/` WPF.
- `Services/AppServices.cs` relie tout. Une seule boucle de mesure (`MainViewModel`) cadence jeux, règles et alertes par `Publish`.
- Les pages ajoutées depuis la V1.3 sont créées à la première visite (`MainWindow.CreatePage`).
- Tests : `tests/TufMonitor.Tests`, sans framework externe. Ajouter `[shots]` au message de commit imprime les captures dans le journal CI.
- Traductions : `Assets/en.tsv`. Un test échoue s'il reste du français dans l'interface anglaise.

## Règles à respecter
- C#, WPF, .NET Framework 4.8, x64, aucune dépendance NuGet à l'exécution, aucun service Windows.
- Jamais de valeur inventée : `null` en interne, « — » à l'écran, cellule vide en CSV.
- Toute écriture firmware : état lisible avant, relecture après. Ni tension, ni PL1/PL2, ni courbes de ventilation.
- Actions sensibles confirmées. Aucun secret dans le dépôt (il est public).
- Aucune fusion dans `main` ni publication sans l'accord de Yacer.
