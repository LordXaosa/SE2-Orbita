[Orbita](../README.md) · English · Windows x64 · SE2 4.1.1.97

# Player guide

## Install and launch

Windows single-player. Close the game and loader. Extract the release, copy the plugin folder to the directory below and enable Orbita.dll in SE2 Plugin Loader. Load a world and open the address in a browser on the same PC.

```text
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\Orbita.dll
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\plugin.json
```

[http://127.0.0.1:18742/](http://127.0.0.1:18742/)

**Settings** → **Map language** → **Use game language**

## Map and surveys

Drag to rotate, hold Shift and drag to pan, and scroll to zoom. Select an object to inspect it, add an in-game GPS marker or plot a waypoint. ETA is an estimate. Routes never steer your ship.

**Settings** → **Planetary gravity zones**

| Key | Action |
|---|---|
| `1` | Objects |
| `2` | Favorites |
| `3` | Survey |
| `4` | Navigation |
| `5` | Tactics |
| `J` | Survey log |
| `L` | Fleet |
| `K` | Storage and logistics |
| `B` | Favorites |
| `/` | Search |
| `F` | Fit all objects |
| `Space` | Center on player |
| `,` | Settings |

### Survey

Bring a powered ore detector close to the asteroid. Select it to prioritize reachable cells. Compare depth and remaining ore with the heat map. A blank area may be unexplored. After drilling, allow at least five minutes between measurements.

## Radar and radio

Set mode and range in your antenna's game terminal. Passive radar saves power. Active radar detects smaller targets. Electronic warfare reduces visibility. For a silent outpost check power, broadcasting and the antenna path to your position. Lost contacts show the last known position.

Weapons and loot are identified within 1 km of the player. Active radar also identifies them within half its configured range from the antenna, with a minimum radius of 1 km. At a range of 10 km, active radar identifies targets up to 5 km from the antenna. Passive radar does not extend identification range.

Select a lost ship to see its projected position. The dashed circle appears only if the ship had power and was moving at least 0.1 m/s when last seen. Grids with five blocks or fewer leave no lost contact. Confirmed destruction removes the marker.

- Antenna only · Passive radar · Active radar · Electronic warfare
- Enable broadcasting
- **Admin** → **Settings** → **Require radio link**

## Fleet and alerts

Watch your ships for battery levels, gases, damage and ammunition. Search storage and compare supplies against a blueprint. Rules only send notifications. Antenna controls on the normal map are read-only.

## Administration

Confirming the switch affects every tab. Back up the world before editing. Before deleting a ship, verify its number, distance and block count. All cargo will be lost. Bulk cleanup excludes owned grids. Switch admin off afterwards.

**Admin** → **Administration** → **Delete ship**

## Troubleshooting and data

If the page is unavailable, check the game version, loader and log. Restart SE2 and reload the page after updates. Keep the local port private. Close the game and copy the directory below for backups. Display preferences and favorites live in your browser. Disable the plugin in the loader to stop it.

```text
%APPDATA%\SpaceEngineers2\Orbita\
%APPDATA%\SpaceEngineers2\Orbita\map.log
```

## Build from source

PowerShell 7 · .NET SDK 9 · [Orbita.csproj](../Orbita.csproj)

```powershell
$env:SE2Bin = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
./Build.ps1
./Test.ps1
./Package.ps1
```
