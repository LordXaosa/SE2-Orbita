# Orbita · Space Engineers 2

A local, interactive map for single-player Space Engineers 2 on Windows. View the world in 3D or along three planes, track contacts from your antennas, survey ore deposits and plan routes. Inspect your fleet, monitor supplies and set notification rules. The browser never needs an external map service.

## Player guides

[English](docs/en-US.md) · [Deutsch](docs/de-DE.md) · [Français](docs/fr-FR.md) · [Español](docs/es-ES.md) · [Italiano](docs/it-IT.md) · [Polski](docs/pl-PL.md) · [Português (Brasil)](docs/pt-BR.md) · [Čeština](docs/cz-CZ.md) · [Slovenčina](docs/sk-SK.md) · [Türkçe](docs/tr-TR.md) · [Українська](docs/uk-UA.md) · [简体中文](docs/zh-CN.md) · [Русский](docs/ru-RU.md)

## Quick start

1. Use a built package or build from source below. A source checkout does not contain the plugin DLL.
2. With SE2 and the loader closed, copy the `se2-orbita` directory containing `Orbita.dll` and `plugin.json` to `%APPDATA%\SpaceEngineers2\PluginLoader\Plugins`. Enable Orbita in [SE2 Plugin Loader](https://se2pl.dev/about). Alternatively run `./Install.ps1` in PowerShell 7 with a configured loader. It backs up the loader configuration and replaced plugin files.
3. Load a single-player world and open [the map](http://127.0.0.1:18742/) on the same computer. Press `,` for settings.

The loopback server has no login. Keep it private. Normal mode follows radar coverage and limits inspection of other grids. Admin mode is shared by all local tabs for the session and can permanently alter the world. Make a backup before using it. Multiplayer support is pending.

## Build and test

Tested against SE2 4.1.1.97 on Windows x64. Use PowerShell 7 and the .NET 9 SDK. Set `SE2Bin` to your own Game2 directory. No game binaries are included.

```powershell
$env:SE2Bin = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
./Build.ps1
./Test.ps1
./Package.ps1
```

`Orbita.csproj` accepts `SE2Bin` or `Game2Dir`. The local tests use ports 18743 and 18744. Browser tests use Node.js, Playwright and Chrome. With those installed, run `node tests/Desk.cjs` and `node tests/Hybrid.cjs`. Test data stays local. The release script writes the installer package, a standalone demo and a loader archive to the parent directory.

## Releases

Run `./Release.ps1` on a Windows build host. The [tag workflow](.github/workflows/release.yml) uses a dedicated Windows runner labelled `se2` with the SDK and game files available locally. Only attach an isolated runner for trusted builds. It creates a draft release for review. A catalog submission is a separate step requiring a public repository, pinned commit and `Orbita.csproj` for [source review](https://se2pl.dev/about).
