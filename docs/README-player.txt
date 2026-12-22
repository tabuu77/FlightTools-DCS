FLIGHT TOOLS FOR DCS  -  beta
=============================

A free companion app for DCS World on Windows, for VR and flat-screen pilots.
Open source (MIT licence): https://github.com/tabuu77/FlightTools-DCS
Download page and updates: https://downloads.openhangar.net/dcs-flight-tools/


WHAT IT DOES
------------
- Logbook: records every sortie by itself (flight time, takeoffs, landings,
  air-to-air and air-to-ground kills) and grades your takeoffs and landings.
- Waypoints: mark spots on the F10 map and Flight Tools types them into the
  aircraft for you, with an in-game bar that works in VR. F-16C, F/A-18C,
  A-10C / A-10C II, AH-64D, CH-47F, OH-58D, F-15E and C-130J.
- Kneeboard: extra guide pages for your in-game kneeboard.
- Mods & Config: switch mods on and off, and back up / restore your whole
  setup (controls, options, logbook) for a new PC or a Windows reinstall.
- Launcher: start DCS in VR or 2D together with SRS, Tacview, VoiceAttack
  and your other tools.
- Performance: live readings, a recorder to find stutters, and a VR page with
  one-click DCS, Quest Link and Quad Views presets (always with a Restore).
- Help!: explains every tab in plain words.


INSTALL
-------
1. Run FlightTools-Setup-<version>.exe from this zip.
2. Windows may show a blue "Windows protected your PC" box, because the app
   is new and not code-signed yet. Click "More info", then "Run anyway".
3. Start Flight Tools. On first start it offers to set up its DCS script
   (one added line in Saved Games\DCS\Scripts\Export.lua). Say yes.
4. Fly. The logbook fills in by itself.

To check the download is genuine, compare the SHA-256 in SHA256.txt with:
   Get-FileHash .\FlightTools-Setup-<version>.exe
(in PowerShell), and with the one on the download page.

Flight Tools updates itself from the download page; you don't need to come
back here for new versions.


UNINSTALL
---------
Windows Settings > Apps > Flight Tools > Uninstall.


PRIVACY
-------
Your logbook and settings stay on your PC. No accounts, no tracking, no ads.
It only goes online to check for updates, to send a Feedback message when
you press Send, and to read ED's DCS changelog when you press Load.


THIS IS A BETA
--------------
Found a bug or have an idea? Use the Feedback tab in the app. If something
breaks, press "Get my logs" on the Help! tab and attach the zip it puts on
your Desktop.

Not affiliated with or endorsed by Eagle Dynamics. DCS World is a trademark
of Eagle Dynamics SA.
