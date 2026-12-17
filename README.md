# Flight Tools for DCS

A free, open-source companion app for DCS World on Windows, for VR and flat-screen pilots.

**Download:** https://downloads.openhangar.net/dcs-flight-tools/

## What it does

- **Logbook**: records every sortie by itself (flight time, takeoffs, landings, air-to-air and air-to-ground kills) and grades your takeoffs and landings. Export to .json or .csv.
- **Waypoints**: mark spots on the F10 map and let Flight Tools type them into the jet's navigation system for you, with an in-game bar that works in VR. Works in the F-16, F/A-18C, A-10C/A-10C II, AH-64D, CH-47F, OH-58D, F-15E and C-130J.
- **Kneeboard**: adds guide pages (like the Apache waypoint guide) to your in-game kneeboard.
- **Mods & Config**: turn mods on and off safely, and **Back up / Restore my setup** (your controls for every aircraft, options and logbook) for a new PC or a Windows reinstall.
- **Launcher**: start DCS, with CPU presets and VR options.
- **Performance** and **Cleanup**: see what slows your PC down, and switch off unneeded startup apps, with a button that puts everything back.
- **Help!** explains every tab, and **Feedback** sends a note to the developer.

## Privacy

Your logbook and settings stay on your PC. Flight Tools only goes online to check for updates (untick **Auto** to stop the automatic check) to send a Feedback message when you press Send, and to read ED's DCS changelog when you press Load under Help > DCS patch notes. No accounts, no tracking, no ads. Full details are on the [download page](https://downloads.openhangar.net/dcs-flight-tools/) under Privacy.

## Security rules

1. Online only for the update check, a Feedback message you send, the Launcher's tool check, and ED's changelog when you press Load (shown as plain text).
2. Updates are signed; the app refuses any update whose signature doesn't match the key built into it.
3. DCS talks to the app on 127.0.0.1 only. The waypoint script accepts only waypoint entries from the app, nothing else.
4. Nothing in the DCS install folder changes; Saved Games\DCS\Scripts\Export.lua gets one added line.
5. Admin rights only for installing and for Cleanup's Apply/Restore, and Windows asks you first.
6. Minimal, pinned dependencies. Releases ship with a SHA-256 checksum.

See [SECURITY.md](SECURITY.md) to report a problem.

## Code signing policy

Windows releases are not code-signed yet, so Windows may show "Unknown publisher". We plan to reapply for free signing from the [SignPath Foundation](https://signpath.org/) once the project is better known. Until then, check each installer's SHA-256 against the one on the Releases page.

- Committers and reviewers: tabuu77
- Approvers: tabuu77

Every release is built by GitHub Actions from this repository and waits for the maintainer's approval (a required reviewer on the "production" environment) before it is published.

## Building

Windows, .NET 10 SDK and Inno Setup 6: `tools/build-installer.ps1`. The app is in `app/`, the DCS scripts in `dcs/`, kneeboard packs in `kneeboards/`.

## Licence

MIT, see [LICENSE](LICENSE). Exception: the Apache kneeboard's cockpit pictures (`kneeboards/AH-64D_Waypoints`, the `shot-*.jpg` files and the pages made from them) are in-game screenshots of the DCS AH-64D, © Eagle Dynamics, included to help players and not covered by the MIT licence. Nothing from Eagle Dynamics manuals is included. DCS World is a trademark of Eagle Dynamics; this project is not affiliated with them.
