[Orbita](../README.md) · Polski · Windows x64 · SE2 4.1.1.97

# Poradnik gracza

## Instalacja i uruchamianie

Tryb jednoosobowy w systemie Windows. Zamknij grę i program ładujący. Rozpakuj archiwum, skopiuj folder wtyczki do wskazanego katalogu i włącz Orbita.dll w SE2 Plugin Loader. Wczytaj świat i otwórz adres w przeglądarce na tym samym komputerze.

```text
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\Orbita.dll
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\plugin.json
```

[http://127.0.0.1:18742/](http://127.0.0.1:18742/)

**Ustawienia** → **Język mapy** → **Język gry**

## Mapa i poszukiwanie złóż

Przeciągaj myszą, aby obracać mapę. Z klawiszem Shift przesuwasz widok, a kółkiem zmieniasz skalę. Wybierz obiekt, aby zobaczyć szczegóły, dodać znacznik GPS w grze lub punkt trasy. Czas dotarcia jest szacunkowy. Trasa nie steruje statkiem.

**Ustawienia** → **Strefy grawitacji planet**

| Klawisz | Działanie |
|---|---|
| `1` | Obiekty |
| `2` | Ulubione |
| `3` | Badanie |
| `4` | Nawigacja |
| `5` | Taktyka |
| `J` | Dziennik badań |
| `L` | Flota |
| `K` | Magazyn i logistyka |
| `B` | Ulubione |
| `/` | Szukaj |
| `F` | Pokaż wszystkie obiekty |
| `Space` | Do gracza |
| `,` | Ustawienia |

### Badanie

Zbliż zasilany wykrywacz rud do asteroidy. Wybierz ją, aby nadać priorytet obszarom w zasięgu. Porównaj głębokość i pozostałe zasoby z mapą cieplną. Pusty obszar może być niezbadany. Po wierceniu zachowaj co najmniej pięć minut odstępu między pomiarami.

## Radar i łączność

Ustaw tryb i zasięg w terminalu anteny. Radar pasywny oszczędza energię, a aktywny wykrywa małe cele. Walka elektroniczna utrudnia wykrycie. Jeśli placówka milczy, sprawdź zasilanie, nadawanie i połączenia radiowe z graczem. Utracone kontakty pokazują ostatnią znaną pozycję.

Broń i łupy można rozpoznać w promieniu 1 km od gracza. Aktywny radar rozpoznaje je też wokół anteny w promieniu równym połowie ustawionego zasięgu, ale nie mniejszym niż 1 km. Przy zasięgu 10 km aktywny radar rozpoznaje cele do 5 km od anteny. Pasywny radar nie zwiększa zasięgu rozpoznania.

Wybierz utracony statek, aby zobaczyć jego przewidywaną pozycję. Przerywany okrąg pojawia się tylko wtedy, gdy przy ostatnim kontakcie statek miał zasilanie i poruszał się z prędkością co najmniej 0,1 m/s. Konstrukcje z maksymalnie pięciu bloków nie są zapisywane po utracie kontaktu. Potwierdzenie zniszczenia usuwa znacznik.

- Tylko antena · Radar pasywny · Radar aktywny · Walka elektroniczna
- Włącz nadawanie
- **Admin** → **Ustawienia** → **Wymagaj łączności radiowej**

## Flota i powiadomienia

Obserwuj baterie, gazy, uszkodzenia i amunicję swoich statków. Wyszukaj ładunek i porównaj zapasy z projektem. Reguły tylko wysyłają powiadomienia. W zwykłym trybie ustawienia anten na mapie są tylko do odczytu.

## Administracja

Zmiana po potwierdzeniu obejmuje wszystkie karty. Przed edycją zrób kopię świata. Przed usunięciem statku sprawdź numer, odległość i liczbę bloków. Cały ładunek przepadnie. Zbiorowe czyszczenie pomija konstrukcje z właścicielem. Na koniec wyłącz tryb administratora.

**Admin** → **Administracja** → **Usuń statek**

## Diagnostyka i dane

W razie problemów sprawdź wersję gry, program ładujący i dziennik. Po aktualizacji uruchom grę ponownie i odśwież stronę. Nie udostępniaj portu lokalnego. Aby zrobić kopię, zamknij grę i skopiuj poniższy folder. Ustawienia widoku i ulubione pozostają w przeglądarce. Wyłącz wtyczkę w programie ładującym.

```text
%APPDATA%\SpaceEngineers2\Orbita\
%APPDATA%\SpaceEngineers2\Orbita\map.log
```

## Kompilacja ze źródeł

PowerShell 7 · .NET SDK 9 · [Orbita.csproj](../Orbita.csproj)

```powershell
$env:SE2Bin = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
./Build.ps1
./Test.ps1
./Package.ps1
```
