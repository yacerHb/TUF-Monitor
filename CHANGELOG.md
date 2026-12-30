# Journal des modifications

Format inspiré de [Keep a Changelog](https://keepachangelog.com/fr/). Une version n'est « validée » qu'après essai sur le FX506LH.

## [2.0.0] — en attente de validation matérielle

### Ajouté
- Installateur Windows par utilisateur, sans droits administrateur, et archive portable.
- Recherche de mise à jour sur GitHub, à la demande ou chaque semaine si l'option est activée. Rien n'est téléchargé automatiquement.
- Détection des fonctions propres à chaque ASUS TUF ou ROG, ventilateur central compris.
- Workflow de publication qui prépare un brouillon de version, à publier manuellement.
- Guide d'utilisation, notes de compatibilité et étude des fonctions expérimentales.

### Amélioré
- Affichage suspendu quand la fenêtre est masquée ou réduite ; les mesures continuent.
- Erreurs inattendues consignées dans un journal local borné.
- Empreinte relevée en CI : environ 1 % du processeur et 75 Mo fenêtre ouverte, 0,2 % réduite.

## [1.7.0] — en attente de validation matérielle

### Ajouté
- Thèmes Sombre, Violet néon et Clair, huit accents et couleur libre ; contraste vérifié automatiquement.
- Tableau de bord : cartes masquables et réorganisables, carte Batterie, graphiques facultatifs.
- Widgets flottants, mode compact, icône de notification avec menu, lancement avec Windows.
- Notifications : seuils et messages personnalisables pour la batterie, la mémoire et le disque ; silence en jeu.
- Export et import des réglages, sans les téléphones associés.
- Interface française et anglaise, page mobile comprise.

### Sécurité
- Un import demande confirmation, annonce les programmes qu'il permettrait de lancer et désactive le contrôle distant.

### Limites
- Changer de langue demande un redémarrage de l'application. L'export CSV conserve des en-têtes français.

## [1.6.0] — en attente de validation matérielle

### Ajouté
- Page Diagnostic : constats classés par gravité et rapport HTML autonome, sans donnée personnelle.
- SSD : état Windows et journal SMART NVMe (vie, température, écritures, erreurs) lorsque Windows l'autorise.
- Batterie : consommation, cycles, relevé quotidien de capacité.
- Détection des limitations CPU (plafond Windows, fréquence sous la base) et GPU (motifs NVML).
- Programmes au démarrage : désactivation réversible, compatible avec le Gestionnaire des tâches.
- Services Windows et ASUS avec leur rôle, en lecture seule.
- Réseau : débits, adresses, latence, pertes, applications connectées. Inventaire des pilotes.
- Processus : colonne et tri GPU, fermeture normale ou forcée après confirmation ; processus vitaux protégés.

### Limites
- Débit réseau par application non affiché : Windows le réserve aux administrateurs.

## [1.5.0] — en attente de validation matérielle

### Ajouté
- Règles « condition → actions » : jeu, application, chargeur, batterie, températures, inactivité, heure ; plage horaire facultative.
- Neuf règles suggérées par la feuille de route, livrées désactivées.
- Profils d'usage Études, Gaming, Nuit et Batterie, modifiables, accessibles aussi depuis l'iPhone.
- Raccourcis clavier globaux, dont volume et luminosité sans la touche Fn.
- Journal daté et suspension générale.

### Sécurité
- Une règle ne peut ni éteindre, ni redémarrer, ni mettre en veille. Le démarrage de l'application ne déclenche rien.
- Hystérésis de 5 °C et délai minimal de 10 s entre deux déclenchements.

## [1.4.0] — en attente de validation matérielle

### Ajouté
- Page iPhone et serveur local intégré, désactivé par défaut, sans service ni droits administrateur.
- Interface Safari compatible iOS 12 (iPhone 6 Plus) : suivi, graphiques, volume, luminosité, multimédia, profils ASUS, clavier, applications, jeux, alimentation.
- Association par QR code ou code de 16 caractères, à usage unique, valable cinq minutes.
- Requêtes et réponses signées HMAC-SHA256, protection contre le rejeu, blocage après échecs répétés, révocation par appareil.
- Veille, arrêt et redémarrage : deux requêtes signées et confirmation sur le téléphone.
- Raccourci sur l'écran d'accueil et reconnexion automatique.

### Limites
- Le trafic est authentifié mais pas chiffré : un certificat local serait refusé par iOS en mode écran d'accueil. À éviter sur un Wi-Fi partagé.

## [1.3.0] — en attente de validation matérielle

### Ajouté
- FPS, frametime, moyenne, minimum, maximum et 1 % low par ETW, la méthode de PresentMon. Rien n'est injecté dans les jeux.
- Module de mesure élevé, lancé uniquement à la demande (UAC). Il n'accepte aucune commande et s'arrête avec l'application.
- Overlay transparent aux clics : FPS, CPU, GPU, RAM, VRAM ; position et opacité réglables.
- Bibliothèque Steam, Epic et manuelle ; détection du jeu au premier plan ; lancement rapide.
- Profil ASUS par jeu, restauré à la fermeture sauf changement manuel.
- Historique et comparaison de sessions ; alertes thermiques avec délai.
- Pages créées à la première visite, instance unique, journal de diagnostic local.

### Limites
- Overlay invisible en plein écran exclusif.
- Vulkan et OpenGL : comptage par le noyau graphique, à confirmer sur le PC.

## [1.2.0] — en attente de validation matérielle

### Ajouté
- Onglet Contrôle ASUS : profils, ventilateurs, batterie, limite de charge, clavier.
- Accès direct au pilote ASUS `\\.\ATKACPI`, sans droits administrateur ; WMI n'est plus qu'un repli.
- Température CPU du contrôleur ASUS lorsqu'elle est exposée, sinon zone thermique ACPI.
- Batterie lue par IOCTL : capacités, cycles, puissance de charge ou de décharge.
- Mise en évidence du profil, de la limite et du niveau actifs.
- Ancien mode de ventilation ASUS accepté après confirmation, si le profil moderne est absent.
- Captures d'écran de toutes les pages produites par la CI.

### Corrigé
- Fréquence CPU figée à la valeur de base (2,50 GHz) : la fréquence effective, Turbo Boost compris, est désormais calculée.
- Ventilateurs affichés « — » sur les firmwares qui n'envoient pas le bit de présence.
- La CI s'exécute sur toutes les branches de version et toutes les Pull Requests.

## [1.1.0] — 2026-12-30 — validée
- Volume, sourdine, luminosité, multimédia, raccourcis d'applications, alimentation avec confirmations.

## [1.0.0] — 2026-12-30 — validée
- Tableau de bord temps réel, processus, matériel, historique et export CSV.
