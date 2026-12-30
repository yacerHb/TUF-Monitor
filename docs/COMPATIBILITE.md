# Compatibilité

TUF Monitor interroge le firmware au lieu de se fier au nom du modèle. La carte « Compatibilité du firmware » de la page Contrôle ASUS liste ce qui est réellement exposé.

| Fonction | Point d'accès | FX506LH | Autres TUF et ROG |
|---|---|---|---|
| Profils | `0x00120075` | à confirmer | si l'état est lisible |
| Ancien mode de ventilation | `0x00110018` | à confirmer | TUF anciens, après confirmation |
| Ventilateurs CPU, GPU, central | `0x00110013`, `14`, `31` | CPU et GPU à confirmer | selon le modèle |
| Limite de charge | `0x00120057` | à confirmer | si relisible |
| Rétroéclairage | `0x00050021` | à confirmer | TUF |
| Température CPU | `0x00120094` | à confirmer | sinon zone ACPI |

Accès par `\\.\ATKACPI` (pilote ASUS System Control Interface), sinon WMI. Identifiants recoupés avec le noyau Linux (`asus-wmi.h`) et G-Helper. Éviter d'utiliser Armoury Crate ou G-Helper en même temps.

Sur un ordinateur d'une autre marque, tout fonctionne sauf la page Contrôle ASUS.

## Fonctions expérimentales : décision

Aucune n'est implémentée. La règle du projet exige une compatibilité et une sécurité établies.

| Piste | Décision | Raison |
|---|---|---|
| Courbes de ventilation | Non | [Le développeur de G-Helper](https://github.com/seerge/g-helper/discussions/4546) indique qu'elles n'existent pas sur ce modèle |
| Undervolting CPU | Non | Exige un pilote noyau et l'accès aux registres MSR, souvent verrouillés par le BIOS ; risque d'instabilité |
| PL1/PL2 | Non | Même contrainte ; aucun point d'accès ASUS confirmé sur ce modèle |
| Fréquences GPU | Non | Aucune interface publique NVIDIA documentée pour l'overclocking sur portable |
| Assistant IA | Non | Contraire à l'usage hors ligne et sans abonnement, sauf modèle local optionnel |
| Wake-on-LAN | À étudier | Ne demande aucun réglage dangereux ; dépend du BIOS et d'une connexion Ethernet |
