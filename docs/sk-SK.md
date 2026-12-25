[Orbita](../README.md) · Slovenčina · Windows x64 · SE2 4.1.1.97

# Príručka hráča

## Inštalácia a spustenie

Hra pre jedného hráča vo Windowse. Zatvorte hru aj správcu doplnkov. Rozbaľte archív, skopírujte priečinok doplnku do uvedeného adresára a v SE2 Plugin Loader zapnite Orbita.dll. Načítajte svet a otvorte adresu v prehliadači na tom istom počítači.

```text
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\Orbita.dll
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\plugin.json
```

[http://127.0.0.1:18742/](http://127.0.0.1:18742/)

**Nastavenia** → **Jazyk mapy** → **Jazyk hry**

## Mapa a prieskum

Ťahaním myši mapu otáčate, s klávesom Shift ju posúvate a kolieskom meníte mierku. Výberom objektu zobrazíte údaje, pridáte značku GPS do hry alebo bod trasy. Čas príletu je odhad. Trasa loď neriadi.

**Nastavenia** → **Gravitačné zóny planét**

| Kláves | Akcia |
|---|---|
| `1` | Objekty |
| `2` | Obľúbené |
| `3` | Prieskum |
| `4` | Navigácia |
| `5` | Taktika |
| `J` | Denník prieskumu |
| `L` | Flotila |
| `K` | Sklad a logistika |
| `B` | Obľúbené |
| `/` | Hľadať |
| `F` | Zobraziť všetky objekty |
| `Space` | k hráčovi |
| `,` | Nastavenia |

### Prieskum

Priblížte zapnutý detektor rúd k asteroidu. Výberom asteroidu uprednostníte bunky v dosahu. Porovnajte hĺbku a zvyšné zásoby s tepelnou mapou. Prázdne miesto môže byť nepreskúmané. Po vŕtaní počítajte s odstupom aspoň piatich minút medzi meraniami.

## Radar a rádiové spojenie

Režim a dosah nastavte v termináli antény. Pasívny radar šetrí energiu, aktívny odhalí menšie ciele. Elektronický boj znižuje viditeľnosť. Ak vzdialená základňa nevysiela, skontrolujte napájanie, vysielanie a spojenie s hráčom. Stratené kontakty ukazujú poslednú známu polohu.

Zbrane a korisť možno rozpoznať do 1 km od hráča. Aktívny radar ich rozpozná aj do polovice nastaveného dosahu od antény, najmenej však do 1 km. Pri dosahu 10 km rozpozná aktívny radar ciele do 5 km od antény. Pasívny radar dosah rozpoznania nezvyšuje.

Vyberte stratenú loď a zobrazte odhad jej polohy. Prerušovaná kružnica sa zobrazí iba vtedy, ak mala loď pri poslednom kontakte napájanie a pohybovala sa rýchlosťou aspoň 0,1 m/s. Konštrukcie s najviac piatimi blokmi sa po strate kontaktu neukladajú. Po potvrdení zničenia značka zmizne.

- Iba anténa · Pasívny radar · Aktívny radar · Elektronický boj
- Povoliť vysielanie
- **Správca** → **Nastavenia** → **Vyžadovať rádiové spojenie**

## Flotila a upozornenia

Sledujte batérie, plyny, poškodenia a muníciu vlastných lodí. Nájdite náklad a porovnajte zásoby s plánom. Pravidlá iba zobrazujú upozornenia. V bežnom režime si nastavenia antén na mape môžete iba prezerať.

## Správa

Potvrdenie platí pre všetky karty. Pred úpravami svet zálohujte. Pred odstránením lode skontrolujte číslo, vzdialenosť a počet blokov. Prídete o celý náklad. Hromadné čistenie vynechá konštrukcie s vlastníkom. Potom režim správcu vypnite.

**Správca** → **administratíva** → **Odstrániť loď**

## Diagnostika a údaje

Ak sa stránka neotvorí, skontrolujte verziu hry, správcu doplnkov a denník. Po aktualizácii reštartujte SE2 a obnovte stránku. Nezverejňujte miestny port. Pre zálohu zatvorte hru a skopírujte nasledujúci priečinok. Predvoľby zobrazenia a obľúbené položky ukladá prehliadač. Doplnok vypnete v správcovi.

```text
%APPDATA%\SpaceEngineers2\Orbita\
%APPDATA%\SpaceEngineers2\Orbita\map.log
```

## Zostavenie zo zdrojových kódov

PowerShell 7 · .NET SDK 9 · [Orbita.csproj](../Orbita.csproj)

```powershell
$env:SE2Bin = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
./Build.ps1
./Test.ps1
./Package.ps1
```
