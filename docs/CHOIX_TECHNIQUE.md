# Choix technique — TUF Monitor

> Document de la V1.0. Le choix de WPF et .NET Framework 4.8 reste valable. Depuis, l'application peut, à la demande de l'utilisateur, créer une entrée de démarrage, ouvrir un port local ou lancer un module de mesure élevé : voir le [CHANGELOG](../CHANGELOG.md).

## Décision

**WPF (Windows Presentation Foundation) en C#, ciblant .NET Framework 4.8, compilé en x64, avec appels natifs Win32 / PDH / NVML.**

## Pourquoi ce choix est le plus adapté

| Critère | WPF .NET Framework 4.8 (retenu) | Electron | WinUI 3 / MAUI | Python + Tkinter | C++ Win32 |
|---|---|---|---|---|---|
| Poids livré | Exécutable de quelques centaines de Ko, 0 dépendance tierce | > 100 Mo embarqués | Dépendances runtime / packaging | Python + modules à embarquer | Très léger |
| Mémoire au repos | Faible pour une UI native .NET | Très élevée (Chromium + Node) | Moyenne à élevée | Moyenne | Très faible |
| Présence sur la machine cible | .NET Framework 4.8 inclus dans Windows 10/11 | À télécharger/embarquer | Runtime à installer | Python à installer | Outillage C++ absent ici |
| Accès capteurs | P/Invoke direct, sans processus externe | Ponts Node/Addon | P/Invoke possible | ctypes / WMI plus lents | Direct |
| UI sombre moderne | Native, accélérée GPU, virtualisation | Web | Native | Dataviz limitée | Coût de développement élevé |
| Développement et tests | SDK .NET 10 présent, compilation hors ligne vérifiée | Lourd | Complexe hors ligne | Simple | Impossible sans compilateur installé |

### Alternatives écartées

- **Electron** : exclu par la demande et par son empreinte (plusieurs centaines de Mo, plusieurs processus).
- **WinUI 3 / MAUI / Avalonia** : nécessitent des paquets NuGet et/ou un runtime supplémentaires ; le réseau NuGet est indisponible et le gain face à WPF est nul pour cette application.
- **Python + Tkinter + PyInstaller** : runtime Python à embarquer, accès capteurs moins direct, UI moins fluide et archive plus lourde.
- **C++ Win32** : aucun compilateur C++ n’est installé et le coût de développement d’une UI sombre complète serait disproportionné.
- **Rust/Tauri** : Rust/Cargo absents ; Tauri embarque WebView2 et une couche web superflue.

## Pourquoi .NET Framework 4.8 plutôt que .NET 10

- Le SDK 10.0.405 est installé et sait compiler net48 avec les assemblies de référence déjà présentes dans le cache NuGet local (`Microsoft.NETFramework.ReferenceAssemblies.net48` 1.0.3).
- Le runtime .NET Framework 4.8 est **déjà partie intégrante de Windows 10/11** : l’exécutable fonctionne sans installer le moindre runtime .NET 10 sur le poste cible.
- Un exécutable net48 WPF fait quelques centaines de Ko au lieu de dizaines de Mo pour une publication .NET 10 autonome.
- Aucune API récente de .NET 10 n’est nécessaire : le code utilise C#, WPF, `System.Management` (inclus dans .NET Framework) et P/Invoke.
- `PlatformTarget=x64` impose le processus 64 bits, nécessaire pour charger `nvml.dll` (System32) et pour la disposition mémoire des compteurs PDH.

## Capteurs : pourquoi ces API

| Besoin | API | Justification |
|---|---|---|
| Charge CPU | `GetSystemTimes` | Compteur noyau fiable, sans WMI ni PerformanceCounter managé. |
| Fréquence CPU | `CallNtPowerInformation` | Lecture directe des MHz courants, sans privilège. |
| Cœurs physiques | `GetLogicalProcessorInformationEx` | Disponible sans WMI. |
| RAM | `GlobalMemoryStatusEx`, `GetPhysicallyInstalledSystemMemory` | Direct, en octets, sans allocation. |
| GPU | NVML (`nvml.dll` fourni par le pilote NVIDIA) | Charge, VRAM, température, puissance et version pilote en quelques appels ; pas de processus `nvidia-smi` à lancer à chaque cycle. |
| Repli GPU | PDH `\GPU Engine(*)\Utilization Percentage` | Fonctionne sans NVML (GPU Intel ou autre) ; agrégation par type de moteur. |
| Température CPU | PDH `\Thermal Zone Information(*)\High Precision Temperature` | Zone thermique ACPI exposée par le firmware ; lisible sans pilote ni droits admin. |
| Disques | PDH `\PhysicalDisk(_Total)\*`, `DriveInfo` | Activité et débits réels ; capacités/volumes via l’API .NET. |
| Processus | `EnumProcesses`, `OpenProcess`, `GetProcessTimes`, `GetProcessMemoryInfo`, `QueryFullProcessImageName` | Liste et deltas rapides, sans WMI. |
| Matériel | Registre Windows + API natives ; WMI optionnel | Démarrage rapide et fiable ; WMI enrichit (barrettes, modèle de disque) quand il est autorisé. |

### Pourquoi ne pas utiliser LibreHardwareMonitor ou un pilote noyau

- Ces bibliothèques ajoutent une dépendance externe et, pour les températures CPU fines, chargent souvent un pilote noyau (Ring0), ce qui sort du périmètre demandé (pas d’installation, pas de droits admin, pas de modification système).
- La température CPU est donc celle de la **zone thermique ACPI** fournie par le firmware, affichée avec sa source. Si elle n’est pas exposée, TUF Monitor affiche `Indisponible` plutôt qu’une valeur inventée.

## Sobriété et respect du système

- Aucun service Windows, aucune tâche planifiée, aucune clé de démarrage, aucune modification du registre.
- Manifeste `asInvoker` : l’application ne demande jamais d’élévation.
- Seule écriture : `%LOCALAPPDATA%\TUFMonitor\settings.ini` (intervalle de rafraîchissement) et le fichier CSV choisi par l’utilisateur.
- Boucle unique, pas de chevauchement ; échantillonnage des processus uniquement sur leur page ; graphiques dessinés sur mesure (`OnRender`) ; historique limité à 3 600 points ; aucune animation ; aucune bibliothèque de graphiques.
- 1 s par défaut ; 0,5 s disponible pour ceux qui veulent plus de réactivité, 10 s pour une empreinte minimale.

## Limites connues

- La température CPU est une température de zone ACPI (souvent proche du CPU sur ce portable), pas une mesure par cœur Intel DTS.
- NVML ne couvre que le GPU NVIDIA ; l’activité de l’Intel UHD n’est pas affichée quand NVML répond.
- Les processus protégés par Windows sont ignorés ; le CPU par processus est normalisé sur la capacité totale (0–100 %).
- L’historique est conservé en mémoire pour la session et n’est pas restauré au redémarrage.
