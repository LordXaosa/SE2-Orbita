# Orbita 1.23.3

## Lost contacts

- Select a lost ship to see its projected position. The dashed circle appears only if the ship had power and was moving at least 0.1 m/s when last seen.
- Grids with five blocks or fewer remain visible while detected. They no longer leave markers when contact is lost. Older records for these fragments are cleared when the archive loads.
- Removing the last block or triggering a grid explosion clears the marker and any queued reports for that grid. Losing radio contact with a larger grid still preserves its last known position.

Updated the player guides in all 13 supported languages.

# Orbita 1.23.2

## Radar identification

- Active radar now shows whether a ship or station has weapons or loot within half the configured range, measured from the antenna. The minimum identification radius is 1 km. For example, a 10 km radar detects targets up to 10 km away and identifies weapons and loot up to 5 km away.
- Passive radar still detects distant contacts, but only personal observation within 1 km of the player reveals weapons and loot unless an active radar also identifies the target.
- Only radars that detect the target and can report to the player contribute identification data. A disconnected outpost cannot reveal equipment through another radar's contact.
- Contact cards now explain why weapons and loot may appear as **Unknown**. Detailed inventories and block lists remain restricted to your own grids in normal mode.

## Localization

- Corrected English and other translations for survey status, power, thrust, cargo, radar messages and faction relations.
- Updated the identification hint and player guides in all 13 supported languages.
