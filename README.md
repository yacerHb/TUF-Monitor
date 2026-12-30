# TUF Monitor

Application de monitoring et de contrôle local pour Windows (ASUS TUF Gaming F15 FX506LH comme machine de référence).

## Fonctionnalités V1.1

- Tableau de bord CPU, RAM, GPU et disque, processus, matériel et export CSV.
- Volume de la sortie audio par défaut et mode muet via Windows Core Audio.
- Luminosité de l'écran intégré lorsque le pilote expose WMI, sans valeur fictive.
- Touches multimédias et lancement de Chrome, Explorateur, Calculatrice, Bloc-notes.
- Verrouillage, veille, redémarrage et arrêt ; confirmation pour veille/redémarrage/arrêt.
- Les curseurs sont appliqués par le bouton Appliquer, afin de ne pas multiplier les appels système pendant le déplacement.

L'application s'exécute sans élévation et sans service permanent. Elle ne modifie ni BIOS, ni tension, ni profils ASUS, ni courbes de ventilation. Le contrôle des paramètres ASUS et des écrans externes n'est pas inclus dans cette version.

## Build sous Windows

Nécessite .NET Framework 4.8 côté exécution et un SDK .NET 10 côté compilation.

```powershell
dotnet build tests/TufMonitor.Tests/TufMonitor.Tests.csproj -c Release
& .\tests\TufMonitor.Tests\bin\Release\net48\TUF-Monitor.Tests.exe
```

Compiler les projets directement : la compilation de la solution SLNX reste un problème connu sur certaines installations.

GitHub Actions produit un artefact ZIP TUF-Monitor-windows-x64 après la compilation et les tests. Les tests de commandes d'alimentation utilisent un faux service ; ils ne changent pas l'alimentation du runner. Les mesures dépendantes des capteurs physiques peuvent être ignorées explicitement si le capteur n'est pas disponible.

## Validation sur une vraie machine

Les tests automatisés ne garantissent pas la compatibilité des pilotes. Vérifier l'audio, la luminosité, les raccourcis et les confirmations sur l'ASUS réel avant la publication. Les fonctions non prises en charge affichent leur indisponibilité.
