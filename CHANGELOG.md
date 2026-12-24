# Flight Tools update notes
<!-- Shown on the app's Update notes tab. Newest first. Add a line under the top date for every change that ships;
     start a new "## " date heading when the date changes. Keep each line short and plain. -->

## 24 Dec 2026
- If DCS is missing the Flight Tools scripts, the top bar now says so and shows a Set up button, so the Logbook doesn't just sit on "Waiting for DCS".

## 22 Dec 2026
- Flight Tools is now 0.9 beta, ready for its first public release on ED User Files.

## 20 Dec 2026
- Performance: new VR page with three DCS VR presets (Smooth, Balanced, Sharp), a view of your current DCS settings, and an exact Restore of your own settings.
- VR page: a clear note that presets are used with DCS closed.
- VR page: new Quest Link / Air Link presets (Cable, Air Link) with an exact Restore.
- The Cleanup tab now comes before Performance.
- VR page: Quad Views presets (Wide, Balanced, Fast) for the free Quad Views Foveated add-on, DCS only, with an exact Restore.
- VR page: new "Check my VR setup" button that spots common VR problems and gives a tip for each. It changes nothing.
- VR page: new My VR profiles bar. Save your DCS, Link and Quad Views picks under one name and switch them all with one click.
- Help: new Get my logs button. It saves your logs in one zip on the Desktop to share when you need help.
- Launcher: new My server log box. Get dcs.log from your own DCS server (home network folder, SSH or FTP) in one click.
- Every page with side-by-side boxes now has drag bars: drag to resize, double-click to reset. Sizes are remembered.

## 17 Dec 2026
- Kneeboard: the Apache waypoint guide now uses real cockpit screenshots, with orange rings and step numbers on the buttons to press.
- Help: new Credits page.

## 9 Dec 2026
- Help: new DCS patch notes page. Press Load to read the newest DCS updates from ED's website, with a button to open each one on ED's site. Nothing is fetched until you press Load.

## 8 Dec 2026
- Website: new front page at downloads.openhangar.net.
- Website: downloads are now counted (totals only; addresses are never stored).

## 6 Dec 2026
- Performance has three pages now: Live, Recorder and replay, and My PC.
- Live: new disk, network, CPU clock, graphics card clock, power and fan readings, plus video memory, disk and network graphs.
- Recorder: saves CPU, GPU, memory, disk, network and DCS frame times to a log (every 1, 5 or 10 seconds) in Documents\Flight Tools\Performance logs. It can record every DCS session by itself.
- Replay: play a log back as a time-lapse, see min, average and max, and jump to the biggest stutters.
- My PC: processor, motherboard and BIOS, each memory stick (with the maker's rated timings), graphics card, drives, screens and Windows. Copy report leaves out serial numbers. No driver is installed.
- My PC: each drive shows its maker, and NVMe drives say SSD. Dates show one way (2024-06-27). Graphics built into the processor is labelled, and virtual screens (like a VR link) are left out.
- Help: friendlier wording about CPU-Z and HWiNFO, the go-to tools for live RAM timings.

## 5 Dec 2026
- Fewer questions: Flight Tools now only asks before deleting sorties, restoring a setup backup, building a route in the cockpit, clearing or forgetting waypoints, and the first-start setup. Everything else just does it and says what happened.
- Removed the Start with Windows tick box. Flight Tools takes out the startup entry if you had ticked it.
- New: Flight Tools can live in the system tray. Under Window and tray on the Launcher tab, tick what you want: tray icon (its colour shows waiting, logging or logbook off), hide while DCS runs, X button hides to the tray, and start with Windows in the tray. Right-click the tray icon to start DCS in VR or 2D, switch logging, open Flight Tools or exit.
- No more pop-up windows: questions and results now show in a bar at the top of the page, with the answer buttons right next to them.
- Starting Flight Tools again now brings up the copy that is already running.
- Mods & Config: what each mod switch did now shows right under the buttons, with the time.
- Security: Restore my setup no longer brings back Launcher settings (program paths), so a shared backup can't make Start DCS run something else. The Launcher re-finds your programs on this PC.
- Security: the Launcher only starts real programs on this PC (DCS must be bin\DCS.exe), with plain start options.
- Security: install-folder mods ask for admin only when the DCS folder needs it (not for Steam or D:\DCS), refuse folder links, and never replace DCS's MissionScripting.lua.
- Security: logbook entries with an odd ID are skipped, so a file can't be written outside the logbook.
- Security: uninstalling leaves alone any linked folder in Saved Games.

## 3 Dec 2026
- Mods & Config: new Back up my setup / Restore my setup. One file holds your DCS controls for every aircraft (modifiers too), options, views, kneeboards and logbook. On a new computer or after a Windows reinstall, Restore gives your sticks their new IDs by itself. New, so keep your backup file until you have checked your controls in DCS.
- Help!: how to back up and restore your setup.
- Launcher: when DCS is already running, a line under the grey Fly buttons now says why they are off.
- Kneeboard: the Apache waypoint guide now uses our own drawings of the screen buttons, with orange boxes and step numbers.
- New Help! tab: simple step-by-step help for every tab.
- New Feedback tab: send us a bug, idea or question straight from the app. It shows exactly what is sent, and nothing goes out until you press Send.
- Waypoints: the in-game bar buttons are now in the order Mark, Dot, Undo, Clear, Route, Stop, Append.
- Waypoints: mark more points in the air and press Route again. In the same aircraft only the new points are added after the ones already in (Append). Switch to Replace on the in-game bar or the Waypoints tab to type the whole list again. A new aircraft, or a changed list, always gets the whole list. Works in every aircraft except the C-130J.
- Waypoints: DCS now picks up updated Flight Tools waypoint scripts by itself, without rejoining.
- Waypoints: your saved points now also come back when you leave a server and rejoin it without restarting DCS.
- Flight Tools now checks for updates by itself and lights up the button when one is ready (it never installs without your click). Untick Auto next to the button to turn this off.
- Waypoints: the help at the top of the tab is now short steps with bigger text, plus an Aircraft notes picker that opens on the aircraft you are flying.
- Waypoints: your points are now saved per server. Every time Route finishes, Flight Tools keeps them for that server, map and aircraft, and puts them back in the list when you join again. See and delete them under Saved per server.
- The status light at the top right is now amber while DCS is off (green when flying).
- Waypoints: pick your own hotkey for the in-game bar. Click the Hotkey box and press the keys you want.
- Mods & Config: clicking Manage on several mods quickly no longer loses one of them.
- Kneeboard: removed the Preview button (the preview is always showing on the right).
- Waypoints: OH-58D Kiowa support. Route writes your points over waypoints 1W, 2W and so on from your seat's MFD, and makes them Route 1. In the left seat, set the bar's R MFD button to L MFD.
- After an update, Flight Tools now refreshes its DCS scripts by itself (no need to press Install DCS scripts again).
- Launcher: the CPU preset you last turned on now comes back on by itself every time DCS starts.
- Logbook: the on/off switch now sounds like a real cockpit switch.
- Update notes: tidied the version line at the top of this page.

## 2 Dec 2026 (versions 0.2.3 to 0.2.5)
- Flight Tools now updates itself: press "Check for updates" next to the app name. Updates come from our own server, are signed, and are checked before they install.
- Small updates: a normal update is about 6 MB instead of the full 48 MB installer.
- New download page to share with friends, with the installer's SHA-256 fingerprint.
- New Update notes tab (this page), in 0.2.5.
- Waypoints: C-130J support (new route 1 from where you are, custom waypoints, LEGS), tuned for speed.
- Waypoints: AH-64D, F/A-18C, F-15E and the original A-10C supported.
- Waypoints: Route overwrites from the first waypoint in every aircraft except the A-10s. Mark your home field first if you want it in the route.
- Waypoints: the Grab button is now called Mark.
- Logbook simplified: kills, flight time and graded takeoffs and landings, with JSON/CSV export and import.

## 2 Dec 2026 (earlier)
- New Waypoints tab: mark spots on the F10 map and Flight Tools types them into the cockpit for you.
- First aircraft: CH-47F, A-10C II and F-16C, with optional point names.
- Small in-game bar for VR (Ctrl+Shift+W): Mark, Undo, Clear, Route and Stop without leaving the cockpit. Drag it by the green square.

## 30 Nov 2026
- Mods: mods that replace files in the DCS install folder, with the originals kept for Off.
- Mods: finds mods you installed by hand and leaves them alone.

## 26 Nov 2026
- Launcher now holds the DCS status, frame times, CPU presets, shader caches and standby memory.
- Pages fit the window on big and small screens.

## 23 Nov 2026
- Kneeboard tab: install or remove guide packs. First pack: AH-64D Waypoints.

## 21 Nov 2026
- Windows installer with the .NET runtime bundled, so there's nothing else to install.
- Launcher: Fly in VR / Fly 2D start your companion programs, then DCS. Force-close Meta Link.
- Works on any PC: finds DCS, Steam libraries, VR software and your programs by itself.
- Mods & Config: mod manager with safe unpacking and backups.
- First-start setup installs the DCS export and hook scripts.
- Logbook on/off key, and sorties are saved if DCS crashes.
- Security hardening for the admin helpers.

## 20 Nov 2026
- Buttons light up gold with a green LED when active. CPU presets are toggles and are remembered.

## 16 Nov 2026
- Cleanup tab: switch off unneeded updaters and startup programs, with an exact Restore.
- Performance: standby memory size, Clear button and auto-clear timer.

## 1 Nov 2026
- First version: career logbook with stat tiles, flight timeline, starred and deleted sorties.
- Performance tab: live CPU, GPU, memory and DCS frame times, CPU presets and shader cache cleanup.
- App icon and the black, silver and flag look.
