[Orbita](../README.md) · Čeština · Windows x64 · SE2 4.1.1.97

# Příručka hráče

## Instalace a spuštění

Hra pro jednoho hráče ve Windows. Zavřete hru i správce pluginů. Rozbalte archiv, zkopírujte složku pluginu do uvedeného adresáře a v SE2 Plugin Loader zapněte Orbita.dll. Načtěte svět a otevřete adresu v prohlížeči na stejném počítači.

```text
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\Orbita.dll
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\plugin.json
```

[http://127.0.0.1:18742/](http://127.0.0.1:18742/)

**Nastavení** → **Jazyk mapy** → **Jazyk hry**

## Mapa a průzkum

Tažením myši mapu otáčíte, s klávesou Shift ji posouváte a kolečkem měníte měřítko. Vyberte objekt pro zobrazení údajů, přidání značky GPS do hry nebo bodu trasy. Čas příletu je odhad. Trasa loď neřídí.

**Nastavení** → **Gravitační zóny planet**

| Klávesa | Akce |
|---|---|
| `1` | Objekty |
| `2` | Oblíbené |
| `3` | Průzkum |
| `4` | Navigace |
| `5` | Taktika |
| `J` | Deník průzkumu |
| `L` | Flotila |
| `K` | Sklad a logistika |
| `B` | Oblíbené |
| `/` | Hledat |
| `F` | Zobrazit všechny objekty |
| `Space` | K hráčům |
| `,` | Nastavení |

### Průzkum

Přibližte zapnutý detektor rud k asteroidu. Výběrem asteroidu upřednostníte buňky v dosahu. Porovnejte hloubku a zbývající zásoby s tepelnou mapou. Prázdné místo může být neprozkoumané. Po vrtání počítejte s odstupem alespoň pěti minut mezi měřeními.

## Radar a rádiové spojení

Režim a dosah nastavte v terminálu antény. Pasivní radar šetří energii, aktivní odhalí menší cíle. Elektronický boj snižuje viditelnost. Pokud vzdálená základna nevysílá, ověřte napájení, vysílání a cestu signálu k hráči. Ztracené kontakty ukazují poslední známou polohu.

Zbraně a kořist lze rozpoznat do 1 km od hráče. Aktivní radar je také rozpozná do poloviny nastaveného dosahu od antény, nejméně však do 1 km. Při dosahu 10 km rozpozná aktivní radar cíle do 5 km od antény. Pasivní radar dosah rozpoznání nezvyšuje.

Vyberte ztracenou loď a zobrazte odhad její polohy. Přerušovaná kružnice se zobrazí jen tehdy, pokud měla loď při posledním kontaktu napájení a pohybovala se rychlostí alespoň 0,1 m/s. Konstrukce s nejvýše pěti bloky se po ztrátě kontaktu neukládají. Po potvrzení zničení značka zmizí.

- Pouze anténa · Pasivní radar · Aktivní radar · Elektronický boj
- Zapnout vysílání
- **Správce** → **Nastavení** → **Vyžadovat rádiové spojení**

## Flotila a upozornění

Sledujte baterie, plyny, poškození a munici vlastních lodí. Vyhledejte náklad a porovnejte zásoby s plánem. Pravidla pouze zobrazují upozornění. V běžném režimu lze na mapě nastavení antén jen prohlížet.

## Správa

Potvrzení platí pro všechny karty. Před změnami svět zálohujte. Před odstraněním lodě zkontrolujte číslo, vzdálenost a počet bloků. Veškerý náklad bude ztracen. Hromadné čištění vynechá konstrukce s vlastníkem. Nakonec režim správce vypněte.

**Správce** → **Administrace** → **Odstranit loď**

## Diagnostika a data

Pokud se stránka neotevře, zkontrolujte verzi hry, správce pluginů a protokol. Po aktualizaci restartujte SE2 a obnovte stránku. Nezpřístupňujte místní port ostatním. Pro zálohu zavřete hru a zkopírujte následující složku. Předvolby zobrazení a oblíbené položky ukládá prohlížeč. Plugin vypnete ve správci.

```text
%APPDATA%\SpaceEngineers2\Orbita\
%APPDATA%\SpaceEngineers2\Orbita\map.log
```

## Sestavení ze zdrojových kódů

PowerShell 7 · .NET SDK 9 · [Orbita.csproj](../Orbita.csproj)

```powershell
$env:SE2Bin = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
./Build.ps1
./Test.ps1
./Package.ps1
```
