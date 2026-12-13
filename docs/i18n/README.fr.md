# VisualPing

[![CI](https://github.com/Shahabs2004/VisualPing/actions/workflows/ci.yml/badge.svg)](https://github.com/Shahabs2004/VisualPing/actions/workflows/ci.yml)
[![Release](https://github.com/Shahabs2004/VisualPing/actions/workflows/release.yml/badge.svg)](https://github.com/Shahabs2004/VisualPing/actions/workflows/release.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows-0078D6)](https://www.microsoft.com/windows)
[![License](https://img.shields.io/badge/license-not%20specified-lightgrey)](#license)

🌐 **Langues :** [English](../../README.md) · [Persian (فارسی)](README.fa.md) · [Français](README.fr.md) · [中文](README.zh.md)

VisualPing est un outil de bureau Windows qui sonde une cible réseau et affiche chaque échantillon sous forme de carte thermique en direct.
Chaque cellule de 4x4 pixels correspond à un échantillon. La couleur de la cellule indique la qualité de cet échantillon.

Il prend en charge cinq types de sondes : ping, connexion TCP, HTTPS, DNS et gigue.
Vous pouvez exécuter plusieurs graphiques à la fois, chacun avec sa propre sonde et sa cible.

## Fonctionnalités

- Cinq types de sondes sur une carte thermique : ping, TCP, HTTPS, DNS, gigue.
- Plusieurs graphiques à la fois. Ajouter, supprimer, nommer et trier les graphiques.
- Quatre mises en page : automatique, horizontale, verticale, en tuiles.
- Cliquez sur un graphique pour ouvrir sa fenêtre d'informations. Elle affiche la cible, le nombre d'échantillons, le pourcentage de réussite, la perte et les statistiques complètes.
- Fenêtre de réglages par graphique (intervalle, délai d'attente, taille de l'historique, phases HTTPS).
- Importer des adresses depuis un fichier texte. Exporter tous les graphiques vers un seul fichier CSV.
- Enregistrer et charger tous les réglages dans un fichier XML. Les anciens fichiers de réglages se chargent toujours.
- Mode affichage pur : la carte remplit la fenêtre et vous pouvez déplacer la fenêtre avec la souris.
- Démarrage automatique, grille, toujours au premier plan, taille des pixels, seuil de latence.
- Légende des couleurs qui suit la sonde sélectionnée.

## Sondes

| Sonde | Ce qu'elle mesure | Valeur de la carte thermique |
| --- | --- | --- |
| Ping | Temps d'aller-retour vers un hôte | Temps d'aller-retour |
| TCP | Temps pour ouvrir une connexion TCP, puis le socket se ferme | Temps de connexion |
| HTTPS | DNS, connexion TCP, TLS et premier octet, puis le total. Envoie HEAD et utilise GET si HEAD est refusé. Suit au plus deux redirections. | Total, DNS, TLS ou premier octet (vous choisissez) |
| DNS | Temps pour résoudre un hôte. Utilise le résolveur du système, ou une requête UDP vers le serveur que vous tapez. | Temps de requête |
| Gigue | Écart temporel entre de petits paquets UDP envoyés à débit fixe, plus la perte d'envoi. Pour les vérifications SIP et RTP. | Écart entre les paquets |

Notes :

- Une sonde échouée produit un échantillon échoué. L'exécution continue.
- HTTPS signale un statut non 2xx comme échantillon échoué et affiche le code de statut.
- La sonde de gigue envoie des datagrammes UDP simples. Elle n'utilise pas les en-têtes RTP, les serveurs d'écho, STUN ou les tests NAT. Elle ne voit la perte que lorsque le socket signale une erreur, par exemple lorsque le port est fermé. Pour une vraie qualité d'appel, pointez-la vers un point de terminaison d'écho RTP.
- L'application n'envoie de données nulle part ailleurs que vers la cible que vous saisissez.

## Légende des couleurs

La légende sous la carte nomme les couleurs pour la sonde actuelle :

- Vert clair : rapide. Le vert s'assombrit jusqu'au vert foncé à mesure que la valeur monte jusqu'au délai d'attente.
- Rouge : échantillon échoué.
- Bleu cadet : réseau de destination inaccessible (ping uniquement).
- Magenta : hôte de destination inaccessible (ping uniquement).
- Noir : cellule vide.

Pour la gigue, le vert signifie que l'écart était proche de l'intervalle choisi. Le premier paquet n'a pas encore d'écart et est affiché comme à l'heure.

Pour HTTPS coloré par temps total, l'échelle est quatre fois le délai d'attente, car le délai s'applique à chacun de DNS, connexion TCP, TLS et premier octet.

## Vues

- La carte remplit le côté gauche. La règle de couleur suit la sonde sélectionnée.
- Statistiques à droite : nombre d'échantillons, valeur actuelle, moyenne, perte de paquets, durée, et les nombres adaptés à la sonde.
  - TCP : temps de connexion.
  - HTTPS : DNS, connexion TCP, TLS, premier octet.
  - DNS : nombre d'adresses.
  - Gigue : écart moyen et perte.
- Réglages rapides : intervalle, délai d'attente, capacité de l'historique (100 à 50 000), démarrage automatique, grille, toujours au premier plan.
- Double-cliquez sur la carte pour passer en mode affichage pur. En mode affichage pur, la carte remplit la fenêtre et vous pouvez déplacer la fenêtre avec la souris.
- Le sélecteur de sonde et ses champs sont dans la barre du bas. Seuls les champs de la sonde sélectionnée sont affichés.
- Changer de sonde efface l'historique en mémoire, donc une carte contient un seul type d'échantillon.

## Plusieurs graphiques

- Le premier graphique est le graphique principal. Il pilote les statistiques globales et la sélection principale de la sonde.
- Ajoutez d'autres graphiques avec le bouton d'ajout. Supprimez un graphique avec son bouton de suppression. Le graphique principal ne peut pas être supprimé.
- Donnez un nom à un graphique. Si aucun nom n'est défini, la cible est affichée.
- Triez les graphiques par nom, adresse IP ou type de sonde.
- Chaque graphique possède son propre historique, sa sonde et ses réglages.
- Cliquez sur un graphique pour ouvrir sa fenêtre d'informations. Cliquez en dehors de la fenêtre pour la fermer.

## Import et export

- Importer des adresses depuis un fichier texte. Une adresse par ligne. Les lignes commençant par `#` et les lignes vides sont ignorées.
- Un préfixe optionnel définit le type de sonde : `ping:`, `tcp:`, `https:`, `dns:`, `jitter:`. Sans préfixe, le type de sonde sélectionné est utilisé.
- `tcp` / `jitter` : hôte ou hôte:port (ports par défaut 80 et 5060).
- `dns` : hôte ou hôte,serveur.
- `https` : URL complète.
- `ping` : hôte.
- Ajoutez `| Nom` pour donner un nom au graphique.
- `import-sample.txt` est livré avec l'application et montre le format.
- Exporter tous les graphiques vers un seul fichier CSV. Le CSV contient une ligne par échantillon : indice du graphique, cible, horodatage, type, succès, latence, DNS, connexion, TLS, premier octet, nombre d'adresses, code de statut et erreur.

## Réglages

Enregistrer les réglages et charger les réglages écrivent un fichier XML. Ces clés sont enregistrées :

- `Address`, `IntervalMilliseconds`, `TimeoutMilliseconds`, `HistoryCapacity`, `AutoStart`, `ShowGrid`, `AlwaysOnTop`
- `LastProbe`, `HttpsColorMetric`
- `TcpHost`, `TcpPort`
- `HttpsUrl`
- `DnsHost`, `DnsServer`
- `JitterHost`, `JitterPort`

Les anciens fichiers de réglages restent valides. Un fichier sans les nouvelles clés se charge avec les valeurs par défaut.

## Compilation

```sh
dotnet build -c Release
dotnet test tests/VisualPing.Tests/VisualPing.Tests.csproj -c Release
```

L'application cible .NET 10 pour Windows. Lancez-la depuis Visual Studio, ou démarrez le `VisualPing.exe` compilé.

Le flux de publication (`.github/workflows/release.yml`) publie uniquement `VisualPing.csproj`. Le projet de tests ne fait pas partie d'une publication.

## Tests

Le projet de tests utilise xUnit. Il couvre :

- le tampon d'historique et les statistiques,
- l'aller-retour des réglages et les anciens fichiers de réglages,
- les calculs de temps de chaque sonde,
- la construction d'échantillons indépendante des redirections avec un transport factice,
- le format des paquets DNS.

Les tests utilisent uniquement `127.0.0.1`, `192.0.2.x`, `203.0.113.x` et `example.com` comme substituts. Les tests réseau réels dans `ManualNetworkTests.cs` sont marqués `Skip` et doivent être exécutés à la main.

## CI et publications

- `.github/workflows/ci.yml` compile et teste à chaque push et pull request.
- `.github/workflows/release.yml` publie lors d'un push de tag, ou par déclenchement manuel avec un tag existant.
- Pousser un tag comme `v2.5.0` déclenche une publication avec trois fichiers zip : multi-fichier, fichier unique et fichier unique autonome.

## Licence

Aucun fichier de licence n'est inclus dans ce dépôt. Tous les droits sont réservés par défaut. Contactez l'auteur avant toute réutilisation.