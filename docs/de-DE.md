[Orbita](../README.md) · Deutsch · Windows x64 · SE2 4.1.1.97

# Spielanleitung

## Installation und Start

Für Einzelspieler unter Windows. Spiel und Loader schließen. Das Release entpacken, den Plugin-Ordner in das unten angegebene Verzeichnis kopieren und Orbita.dll im SE2 Plugin Loader aktivieren. Eine Welt laden und die Adresse im Browser auf demselben PC öffnen.

```text
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\Orbita.dll
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\plugin.json
```

[http://127.0.0.1:18742/](http://127.0.0.1:18742/)

**Einstellungen** → **Kartensprache** → **Wie im Spiel**

## Karte und Erkundung

Ziehen dreht die Karte, Umschalt und Ziehen verschiebt sie. Das Mausrad zoomt. Ein Objekt auswählen, um Details zu sehen, im Spiel eine GPS-Marke zu setzen oder einen Wegpunkt hinzuzufügen. Die Ankunftszeit ist geschätzt. Das Schiff wird nicht automatisch gesteuert.

**Einstellungen** → **Gravitationszonen der Planeten**

| Taste | Aktion |
|---|---|
| `1` | Objekte |
| `2` | Favoriten |
| `3` | Erkundung |
| `4` | Navigation |
| `5` | Taktik |
| `J` | Erkundungslog |
| `L` | Flotte |
| `K` | Lager und Logistik |
| `B` | Favoriten |
| `/` | Suche |
| `F` | Alle Objekte anzeigen |
| `Space` | Für den Spieler |
| `,` | Einstellungen |

### Erkundung

Einen eingeschalteten Erzdetektor an den Asteroiden heranbringen. Seine Auswahl priorisiert erreichbare Bereiche. Tiefe und Restmenge mit der Wärmekarte vergleichen. Leere Stellen können unerforscht sein. Nach dem Bohren liegen zwischen zwei Messungen mindestens fünf Minuten.

## Radar und Funk

Modus und Reichweite im Antennenterminal einstellen. Passives Radar spart Strom, aktives erkennt kleinere Ziele. Elektronische Kampfführung erschwert die Ortung. Fehlen Meldungen eines Außenpostens, Strom, Sendebetrieb und Funkstrecke zum Spieler prüfen. Verlorene Kontakte zeigen die letzte bekannte Position.

Waffen und Beute sind im Umkreis von 1 km um den Spieler erkennbar. Aktives Radar erkennt sie zusätzlich bis zur halben eingestellten Reichweite ab der Antenne, mindestens jedoch 1 km weit. Bei 10 km Reichweite erkennt aktives Radar die Ausrüstung bis zu 5 km von der Antenne entfernt. Passives Radar erhöht die Erkennungsreichweite nicht.

Wähle ein verlorenes Schiff aus, um seine geschätzte Position zu sehen. Der gestrichelte Kreis erscheint nur, wenn das Schiff beim letzten Kontakt Strom hatte und sich mit mindestens 0,1 m/s bewegte. Konstruktionen mit höchstens fünf Blöcken werden bei Kontaktverlust nicht gespeichert. Bei bestätigter Zerstörung verschwindet die Markierung.

- Nur Antenne · Passives Radar · Aktives Radar · Elektronische Kampfführung
- Senden aktivieren
- **Admin** → **Einstellungen** → **Funkverbindung voraussetzen**

## Flotte und Meldungen

Bei eigenen Schiffen Batterien, Gase, Schäden und Munition überwachen. Im Lager nach Fracht suchen und Vorräte mit dem Bauplan vergleichen. Regeln lösen nur Meldungen aus. Im normalen Kartenmodus lassen sich Antennen nur ablesen.

## Verwaltung

Der bestätigte Wechsel gilt für alle Tabs. Vor Änderungen die Welt sichern. Vor dem Löschen Schiffsnummer, Entfernung und Blockzahl prüfen. Die gesamte Ladung geht verloren. Die Sammelbereinigung verschont Konstruktionen mit Besitzer. Danach den Adminmodus ausschalten.

**Admin** → **Verwaltung** → **Schiff löschen**

## Fehlersuche und Daten

Bei Problemen Spielversion, Loader und Protokoll prüfen. Nach Updates SE2 neu starten und die Seite neu laden. Den lokalen Port nicht freigeben. Zur Sicherung das Spiel schließen und den folgenden Ordner kopieren. Anzeigeoptionen und Favoriten liegen im Browser. Zum Deaktivieren das Häkchen im Loader entfernen.

```text
%APPDATA%\SpaceEngineers2\Orbita\
%APPDATA%\SpaceEngineers2\Orbita\map.log
```

## Aus dem Quellcode bauen

PowerShell 7 · .NET SDK 9 · [Orbita.csproj](../Orbita.csproj)

```powershell
$env:SE2Bin = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
./Build.ps1
./Test.ps1
./Package.ps1
```
