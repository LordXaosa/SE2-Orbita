[Orbita](../README.md) · Italiano · Windows x64 · SE2 4.1.1.97

# Guida del giocatore

## Installazione e avvio

Per giocatore singolo su Windows. Chiudi il gioco e il programma di caricamento. Estrai l’archivio, copia la cartella del plugin nella directory indicata e attiva Orbita.dll in SE2 Plugin Loader. Carica un mondo e apri l’indirizzo nel browser dello stesso PC.

```text
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\Orbita.dll
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\plugin.json
```

[http://127.0.0.1:18742/](http://127.0.0.1:18742/)

**Impostazioni** → **Lingua della mappa** → **Lingua del gioco**

## Mappa e prospezione

Trascina per ruotare la mappa, tieni premuto Maiusc per spostarla e usa la rotellina per lo zoom. Seleziona un oggetto per vedere la scheda, creare un segnale GPS nel gioco o aggiungere una tappa. L’arrivo è stimato. La rotta non guida la nave.

**Impostazioni** → **Zone di gravità dei pianeti**

| Tasto | Azione |
|---|---|
| `1` | Oggetti |
| `2` | Preferiti |
| `3` | Esplorazione |
| `4` | Navigazione |
| `5` | Tattica |
| `J` | Diario di esplorazione |
| `L` | Flotta |
| `K` | Magazzino e logistica |
| `B` | Preferiti |
| `/` | Cerca |
| `F` | Mostra tutti gli oggetti |
| `Space` | A giocatore |
| `,` | Impostazioni |

### Esplorazione

Avvicina un rilevatore di minerali alimentato all’asteroide. Seleziona l’asteroide per dare priorità alle celle raggiungibili. Confronta profondità e quantità residue con la mappa di calore. Un’area vuota può essere inesplorata. Dopo lo scavo attendi almeno cinque minuti tra le misurazioni.

## Radar e radio

Regola modalità e portata dal terminale dell’antenna. Il radar passivo consuma meno, quello attivo rileva bersagli piccoli. La guerra elettronica riduce la visibilità. Se un avamposto non comunica, verifica alimentazione, trasmissione e collegamenti radio. I contatti persi indicano l’ultima posizione nota.

Armi e bottino sono identificabili entro 1 km dal giocatore. Il radar attivo li identifica anche intorno all’antenna entro metà della portata impostata, con un raggio minimo di 1 km. Con una portata di 10 km, il radar attivo identifica i bersagli fino a 5 km dall’antenna. Il radar passivo non estende il raggio di identificazione.

Seleziona una nave persa per vederne la posizione stimata. Il cerchio tratteggiato appare solo se all’ultimo contatto la nave era alimentata e si muoveva ad almeno 0,1 m/s. Le strutture di cinque blocchi o meno non vengono conservate dopo la perdita del contatto. La conferma della distruzione rimuove il segnalino.

- Solo antenna · Radar passivo · Radar attivo · Guerra elettronica
- Attiva trasmissione
- **Admin** → **Impostazioni** → **Richiedi collegamento radio**

## Flotta e avvisi

Controlla batterie, gas, danni e munizioni delle tue navi. Cerca il carico e confronta le scorte con il progetto. Le regole inviano solo avvisi. In modalità normale la mappa permette soltanto di consultare le antenne.

## Amministrazione

La conferma vale per tutte le schede del browser. Salva una copia del mondo prima delle modifiche. Prima di eliminare una nave verifica numero, distanza e quantità di blocchi. Perderai tutto il carico. La pulizia collettiva esclude le strutture con proprietario. Al termine disattiva la modalità amministratore.

**Admin** → **amministrazione** → **Elimina nave**

## Diagnostica e dati

In caso di problemi verifica versione del gioco, caricatore e registro. Dopo un aggiornamento riavvia SE2 e ricarica la pagina. Non esporre la porta locale. Per il backup chiudi il gioco e copia la cartella sottostante. Preferenze e preferiti restano nel browser. Disattiva il plugin nel caricatore.

```text
%APPDATA%\SpaceEngineers2\Orbita\
%APPDATA%\SpaceEngineers2\Orbita\map.log
```

## Compilazione dai sorgenti

PowerShell 7 · .NET SDK 9 · [Orbita.csproj](../Orbita.csproj)

```powershell
$env:SE2Bin = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
./Build.ps1
./Test.ps1
./Package.ps1
```
