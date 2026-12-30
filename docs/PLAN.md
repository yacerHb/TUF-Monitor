# Plan de développement — TUF Monitor

## 1. Objectif

Application Windows de bureau, légère et silencieuse, dédiée au suivi en temps réel de l’ASUS TUF Gaming F15 FX506LH (i5-10300H, GTX 1650, 16 Go).

## 2. Analyse de l’environnement (30/12/2026)

| Élément | Constat |
|---|---|
| Machine | ASUS TUF Gaming F15 FX506LH_TUF566LH, i5-10300H, 8 processeurs logiques, 16 Go, GTX 1650 4 Go + Intel UHD Graphics |
| Système | Windows 10 Pro 26H2, build 26300.10253, x64, session console active |
| SDK | .NET SDK 10.0.405 ; runtimes .NET Framework 4.8.10008 et .NET 10 |
| Outils absents | Rust/Cargo, GCC/Clang/CL, Node présent mais sans débouché natif léger |
| Réseau NuGet | Indisponible dans la sandbox ; les assemblies de référence net48 1.0.3 sont déjà en cache local |
| Capteurs testés | NVML OK (GTX 1650 : 41 °C, charge, VRAM, puissance) ; PDH OK (PhysicalDisk, GPU Engine, Thermal Zone) ; WMI refusé dans la sandbox |
| Écran | 1536 × 864 (zone utile 1536 × 816) |

## 3. Choix technologique

**WPF / C# sur .NET Framework 4.8, cible x64, livré en un seul exécutable.**

- WPF est inclus dans Windows 10/11 : aucun runtime à installer, aucun service, aucune dépendance tierce à l’exécution.
- Aucune dépendance NuGet à l’exécution ; le paquet d’assemblies de référence net48 ne sert qu’à compiler.
- Accès direct aux API natives (Win32, PDH, NVML) sans processus intermédiaire.
- Rendu matériel WPF, virtualisation des listes, pas de WebView ni de moteur de navigateur.
- Détails et alternatives écartées : voir [CHOIX_TECHNIQUE.md](CHOIX_TECHNIQUE.md).

## 4. Architecture

```
tuf-monitor/
  src/TufMonitor.App/
    Assets/           icône de l’application
    Controls/         LineChart (graphique natif WPF, sans bibliothèque)
    Models/           instantanés de mesures, matériel, processus
    Monitoring/       capteurs natifs : CPU, RAM, NVML, PDH, disques, thermique, processus, matériel
    Services/         formatage, historique borné, export CSV, réglages, filtrage des processus
    ViewModels/       MainViewModel, lignes d’historique et de processus, cartes matérielles
    Views/            MainWindow (coquille + 4 pages)
    Themes/           thème sombre (couleurs, styles, DataGrid, cases à cocher)
  tests/TufMonitor.Tests/   runner de tests sans dépendance externe + tests unitaires et d’intégration
  docs/               plan, choix technique, vérification, captures
  dist/               exécutable publié et archive
```

### Flux de données

1. Une boucle asynchrone unique s’exécute à l’intervalle choisi (1 s par défaut, 0,5 / 1 / 2 / 5 / 10 s).
2. Les échantillonneurs natifs produisent un `SystemSnapshot` immuable ; les capteurs indisponibles renvoient `null` avec une raison.
3. Le snapshot est ajouté à un historique borné (3 600 points) puis poussé au fil d’interface via le Dispatcher.
4. Les cartes, les 4 graphiques (120 derniers points), le tableau Processus et l’historique sont mis à jour.
5. Les processus ne sont échantillonnés que lorsque la page Processus est visible.
6. L’export CSV écrit tout l’historique de session (UTF-8 BOM, séparateur `;`, décimales françaises, cellules vides si capteur absent).

## 5. Sources de mesures et honnêteté

| Mesure | Source | Si inaccessible |
|---|---|---|
| CPU % | `GetSystemTimes` (delta noyau+utilisateur) | `—` |
| Fréquence CPU | `CallNtPowerInformation(ProcessorInformation)` | non affichée |
| RAM | `GlobalMemoryStatusEx` | `—` |
| GPU (charge, VRAM, puissance, température) | NVML (`nvml.dll`) | repli charge : PDH GPU Engine ; sinon `Indisponible` |
| Température CPU | PDH Thermal Zone Information (zone ACPI, p. ex. `\_TZ.THRM`) | `Indisponible` |
| Stockage (activité, lecture, écriture) | PDH PhysicalDisk `_Total` + `DriveInfo` pour les volumes | débits `—`, capacités toujours visibles |
| Processus (CPU, RAM) | `EnumProcesses`, `OpenProcess`, `GetProcessTimes`, `GetProcessMemoryInfo` | processus protégés ignorés, premier cycle CPU `—` |
| Matériel / système | Registre Windows, API natives, WMI optionnel (barrettes, modèle de disque) | mention explicite « non accessible » |

Règle transversale : **aucune valeur n’est estimée, extrapolée ou remplacée par zéro**. Une mesure absente est `null` en interne, `—` ou `Indisponible` à l’écran, et cellule vide en CSV.

## 6. Étapes de réalisation

1. [x] Analyse de l’environnement et sondage des capteurs.
2. [x] Plan et choix technologique.
3. [ ] Modèles, services (formatage, historique, CSV, réglages) et échantillonneurs natifs.
4. [ ] Interface WPF sombre : tableau de bord, processus, matériel, historique.
5. [ ] Tests unitaires et d’intégration, exécution et corrections.
6. [ ] Publication de l’exécutable et lancement via Computer Use.
7. [ ] Vérification visuelle, captures, mesure de l’empreinte réelle, documentation finale.

## 7. Critères d’acceptation

- Les 4 jauges et 4 graphiques progressent en temps réel ; l’intervalle est modifiable et mémorisé.
- Les processus affichent nom, PID, CPU et mémoire, avec recherche et tri CPU décroissant.
- La page Matériel décrit la machine réelle sans valeur inventée.
- L’export CSV produit un fichier ouvrable, avec en-têtes, horodatage et cellules vides pour les capteurs absents.
- Aucun droit administrateur, aucun service, aucune tâche planifiée, aucune modification du registre ou des paramètres système.
- L’exécutable se lance, consomme peu et son interface est vérifiée par capture d’écran.

## 8. Risques et parades

- **Capteur absent ou refusé** : abstraction par échantillonneur, `null` propagé, teste d’intégration avec skip explicite.
- **WMI inaccessible** : les informations de base viennent du registre et des API natives ; WMI n’est qu’un enrichissement optionnel.
- **Processus protégés** : ignorés proprement, jamais de blocage.
- **Intervalle court (0,5 s)** : aucun chevauchement de cycles (boucle séquentielle), listes virtualisées, historique borné.
- **Lenteur WMI** : chargement matériel en tâche de fond, l’interface reste réactive.
- **Build hors ligne** : seul le paquet d’assemblies de référence net48 (déjà en cache) est nécessaire ; aucune restauration réseau à l’exécution.
