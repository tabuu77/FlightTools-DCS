# Rebuilding the AH-64D Waypoints pages

0. Cockpit pictures (`shot-*.jpg`) are in-game screenshots taken in DCS by the maintainer, marked up by `python3 annotate-shots.py <screenshot folder>` (orange rings + step numbers). They are (c) Eagle Dynamics and not MIT; see the README's Licence section.
1. Edit `guide.html`. The cursor and TADS pictures (`mpd-cursor.svg`, `mpd-tads.svg`) are our own drawings made by `python3 make-mpd.py`; edit that script to change them. Never paste pictures from ED's manuals in here (the project is open source).
2. Make the PDF (7.5 x 10 in pages) with Playwright/Chromium: `node make-pdf.js <abs path>/guide.html out.pdf`
3. Make the kneeboard PNGs at 150 dpi (1125 x 1500): `pdftoppm -r 150 -png out.pdf kb`
4. Rename them to `AH64D_Waypoints_01.png` ... `_06.png` and copy them into `../pages/`. If the page count changes, update `KneeboardPacks.cs`.
