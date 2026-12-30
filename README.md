# TUF Monitor

Surveillance, contrôle et diagnostic pour ordinateurs portables ASUS TUF, conçu sur un TUF Gaming F15 FX506LH.
Gratuit, hors ligne, sans compte, sans service Windows ni pilote supplémentaire.

![Tableau de bord](docs/images/dashboard.jpg)

> **État** : la V1.1 est validée sur le FX506LH. Les versions 1.2 à 2.0 sont développées et testées automatiquement, mais leur validation sur le vrai matériel reste à faire. Voir [ROADMAP.md](ROADMAP.md).

## Fonctions

| | |
|---|---|
| **Surveillance** | CPU, GPU, mémoire, stockage, températures, fréquence effective, processus, historique et export CSV |
| **Contrôle du PC** | Volume, luminosité, multimédia, applications, alimentation avec confirmation |
| **Contrôle ASUS** | Profils Silencieux, Performance et Turbo, ventilateurs, batterie, limite de charge, clavier |
| **Gaming** | FPS et 1 % low sans injection, overlay, bibliothèque, profil par jeu, sessions, alertes |
| **iPhone** | Télécommande Safari sur le réseau local, association par QR code |
| **Automatisation** | Règles, profils d'usage, raccourcis globaux, journal |
| **Diagnostic** | SSD, batterie, limitations, démarrage, services, réseau, pilotes, rapport |
| **Personnalisation** | Thèmes, widgets, mode compact, zone de notification, français et anglais |

<p><img src="docs/images/gaming.jpg" width="49%" alt="Page Gaming"> <img src="docs/images/remote-pairing.jpg" width="49%" alt="Association d'un téléphone"></p>
<p><img src="docs/images/diagnostics.jpg" width="49%" alt="Page Diagnostic"> <img src="docs/images/theme-purple.jpg" width="49%" alt="Thème Violet néon"></p>

## Installer

Windows 10 1809 ou plus récent, 64 bits. .NET Framework 4.8 est déjà présent dans Windows 11.

- **Installateur** : `TUF-Monitor-x.y.z-Setup.exe`, pour l'utilisateur courant, sans droits administrateur.
- **Portable** : décompresser l'archive et lancer `TUF-Monitor.exe`. Les données restent dans `data`.

Tant qu'aucune version n'est publiée, ces fichiers se trouvent dans l'artefact `TUF-Monitor-windows-x64` de la dernière exécution réussie de [GitHub Actions](https://github.com/yacerHb/TUF-Monitor/actions) (connexion GitHub requise). L'application n'est pas signée : SmartScreen peut afficher un avertissement au premier lancement. `SHA256SUMS.txt` permet de vérifier les fichiers.

## Principes

- Une valeur absente s'affiche « — » ; rien n'est estimé ni inventé.
- Une commande matérielle n'est activée que si le firmware expose un état lisible, relu après écriture.
- Ni tension, ni limite de puissance, ni courbe de ventilation ne sont modifiées.
- Aucune télémétrie. Les seules connexions sortantes sont la recherche de mise à jour et le test de connexion, à votre demande.

## Documentation

[Guide d'utilisation](docs/GUIDE.md) · [Compatibilité et fonctions expérimentales](docs/COMPATIBILITE.md) · [Tests sur le PC](docs/TESTS_ASUS.md) · [Journal des modifications](CHANGELOG.md) · [Choix techniques](docs/CHOIX_TECHNIQUE.md)

## Compiler

SDK .NET 10 et Windows :

```powershell
dotnet build tests/TufMonitor.Tests/TufMonitor.Tests.csproj -c Release
& .\tests\TufMonitor.Tests\bin\Release\net48\TUF-Monitor.Tests.exe
.\tools\package.ps1   # facultatif, nécessite Inno Setup 6
```

La suite lance l'application, ouvre des fenêtres et crée brièvement une entrée de démarrage de test, qu'elle retire. Aucun test n'éteint le PC ni n'écrit dans le firmware.
