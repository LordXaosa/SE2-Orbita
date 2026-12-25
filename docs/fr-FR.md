[Orbita](../README.md) · Français · Windows x64 · SE2 4.1.1.97

# Guide du joueur

## Installation et lancement

Mode solo sous Windows. Fermez le jeu et le lanceur. Décompressez la version, copiez le dossier du plugin dans le répertoire indiqué et activez Orbita.dll dans SE2 Plugin Loader. Chargez un monde et ouvrez l’adresse dans un navigateur sur le même PC.

```text
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\Orbita.dll
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\plugin.json
```

[http://127.0.0.1:18742/](http://127.0.0.1:18742/)

**Paramètres** → **Langue de la carte** → **Langue du jeu**

## Carte et prospection

Faites glisser la souris pour pivoter, maintenez Maj pour déplacer la carte et utilisez la molette pour zoomer. Sélectionnez un objet pour afficher sa fiche, poser un repère GPS dans le jeu ou ajouter une étape. L’heure d’arrivée est estimée. La carte ne pilote pas le vaisseau.

**Paramètres** → **Zones de gravité des planètes**

| Touche | Action |
|---|---|
| `1` | Objets |
| `2` | Favoris |
| `3` | Prospection |
| `4` | Navigation |
| `5` | Tactique |
| `J` | Journal de prospection |
| `L` | Flotte |
| `K` | Stockage et logistique |
| `B` | Favoris |
| `/` | Rechercher |
| `F` | Afficher tous les objets |
| `Space` | Aux joueurs |
| `,` | Paramètres |

### Prospection

Approchez un détecteur de minerai alimenté de l’astéroïde. Sélectionnez celui-ci pour donner la priorité aux cellules accessibles. Comparez profondeur et réserves avec la carte thermique. Une zone vide peut être inexplorée. Après forage, comptez au moins cinq minutes entre deux mesures.

## Radar et radio

Réglez le mode et la portée dans le terminal de l’antenne. Le radar passif économise l’énergie, le radar actif repère les petites cibles. La guerre électronique réduit la visibilité. Si un poste distant reste muet, vérifiez son alimentation, son émission et les relais. Un contact perdu indique la dernière position connue.

Les armes et le butin sont identifiables à 1 km ou moins du joueur. Le radar actif les identifie aussi autour de l’antenne dans un rayon égal à la moitié de la portée réglée, avec un minimum de 1 km. Un radar actif réglé sur 10 km identifie les cibles jusqu’à 5 km de l’antenne. Le radar passif n’étend pas la portée d’identification.

Sélectionnez un vaisseau perdu pour voir sa position estimée. Le cercle en pointillés apparaît uniquement si le vaisseau était alimenté et se déplaçait à au moins 0,1 m/s au dernier contact. Les constructions de cinq blocs ou moins ne sont pas conservées après perte du contact. La destruction confirmée efface le repère.

- Antenne seule · Radar passif · Radar actif · Guerre électronique
- Activer la diffusion
- **Admin** → **Paramètres** → **Exiger une liaison radio**

## Flotte et alertes

Surveillez les batteries, les gaz, les dégâts et les munitions de vos vaisseaux. Cherchez les cargaisons et comparez les stocks au plan de construction. Les règles envoient seulement des notifications. En mode normal, les antennes sont en lecture seule sur la carte.

## Administration

La confirmation concerne tous les onglets. Sauvegardez le monde avant toute modification. Vérifiez le numéro, la distance et le nombre de blocs avant de supprimer un vaisseau. Toute la cargaison sera perdue. Le nettoyage collectif exclut les constructions ayant un propriétaire. Quittez ensuite le mode administrateur.

**Admin** → **Administration** → **Supprimer le vaisseau**

## Dépannage et données

En cas de problème, vérifiez la version du jeu, le lanceur et le journal. Après une mise à jour, redémarrez SE2 et rechargez la page. Gardez le port local privé. Pour une sauvegarde, fermez le jeu et copiez le dossier ci-dessous. Le navigateur conserve les préférences et les favoris. Désactivez le plugin dans le lanceur.

```text
%APPDATA%\SpaceEngineers2\Orbita\
%APPDATA%\SpaceEngineers2\Orbita\map.log
```

## Compilation des sources

PowerShell 7 · .NET SDK 9 · [Orbita.csproj](../Orbita.csproj)

```powershell
$env:SE2Bin = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
./Build.ps1
./Test.ps1
./Package.ps1
```
