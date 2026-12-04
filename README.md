# Flight Tools (working name)

A DCS World companion app. First module: a career logbook that records every sortie, flight time, air-to-air and air-to-ground kills, and graded takeoffs and landings (US Navy LSO scale), in single player and multiplayer. The logbook exports to .json (re-importable) or .csv (spreadsheets).

## Layout

- `dcs/Scripts/FlightTools/FlightToolsExport.lua`: the DCS export script. It sends telemetry to the app on 127.0.0.1 only and never receives anything.
- `kneeboards/<pack>/`: kneeboard guide packs. `pages/` holds the PNGs that are built into the exe and installed by the Kneeboard tab, and `source/` holds the HTML they are made from. First pack: `AH-64D_Waypoints` (also released on its own as a DCS User Files download).
- `tools/listen.py`: a test listener for checking the data before the app exists.

## Security rules

1. No internet except the update check (automatic unless you untick Auto; nothing is downloaded without a click).
2. DCS talks to the app on localhost only.
3. DCS scripts only send data; they never accept commands.
4. Nothing in the DCS install folder changes; Export.lua gets one added line.
5. No admin rights needed.
6. Minimal, pinned dependencies.
7. Releases ship with a checksum.

## Licence

MIT, see [LICENSE](LICENSE). The Apache kneeboard drawings are our own; nothing from Eagle Dynamics manuals is included.
