# Flight Tools for DCS: security notes

Flight Tools is a companion app for DCS World. This file explains what it can touch, where the trust lines are,
and how each one is defended. Review date: 21 Nov 2026.

## What runs where

| Part | Runs as | Touches |
| --- | --- | --- |
| `FlightTools.exe` (the app) | you, no admin | its own files in `%LOCALAPPDATA%\FlightTools`, reads DCS logs and Saved Games, starts programs you chose |
| Admin helper (`FlightTools.exe --cleanup ...`) | admin, one run per Windows prompt | Windows services on the safe list, startup-program on/off flags, the standby memory list |
| Admin helper (`FlightTools.exe --standby-loop <pid>`) | admin, until the app closes | the standby memory list only |
| `FlightToolsExport.lua` / `FlightToolsHook.lua` | inside DCS | send-only UDP to 127.0.0.1; write two small text files (mission name, kill totals); on the host only, a count-only kill listener in the mission |
| `FlightToolsWaypoints.lua` / `FlightToolsWaypointsHook.lua` (CH-47F and A-10C II waypoints) | inside DCS | no network; read/write small text files in `Saved Games\DCS\Scripts\FlightTools\waypoints`; press keys from a fixed list only while you are in that aircraft: CH-47F CDU (devices 2 and 3) and inner MFD bezel (6 and 8), A-10C II CDU (device 9) and its CDU page knob (22), F-16C ICP (device 17) |

## Rules

1. **Almost no internet.** Flight Tools goes online only for its own update check, when you press the Launcher's
   check button, when you press *Send* on the Feedback tab, and when you press *Load* under Help > DCS patch notes.

   *Feedback* sends one message (kind, your text, an optional contact, and, if ticked, the app version, current
   aircraft and Windows version) to `https://downloads.openhangar.net/dcs-flight-tools/feedback/`. The tab shows
   exactly what is sent. The server (`deploy/feedback/index.php`) takes POST + JSON only (16 KB cap, fixed fields,
   control characters stripped), rate-limits by a salted hash of the sender's address (the address itself is not
   stored), caps the inbox at 5 MB, and appends one JSON line to `~/dcsflighttools_feedback/` outside the website
   folder. No mail, shell or database. Messages are read privately by the maintainer and treated as untrusted text.
   The maintainer reads them on a private page (`deploy/inbox/index.php`) behind Cloudflare Access; the page also
   verifies the Access sign-in token itself (RS256 signature, issuer, audience, expiry, allowed email), stays locked
   when not configured, escapes all player text, allows no scripts (strict CSP) and sends no mail: Reply opens the
   maintainer's own email.

   *Check for updates* (next to the app name) updates Flight Tools itself from our own update folder. With *Auto*
   ticked (the default) it also checks by itself 20 seconds after start and every 6 hours, and only lights up the
   button when there is a newer version; downloading and installing always wait for a click. Untick *Auto* and it
   checks only when you press the button. The update folder:
   (`SelfUpdate.UpdateBase`, behind Cloudflare). HTTPS only, one fixed address, redirects refused, no cookies.
   It reads `latest.json` and `latest.json.sig` (16 KB cap each) and trusts them only if the ECDSA P-256 signature
   checks out against a public key built into the app (`Assets/update-signing.pub`: the release key and an offline
   backup key). The release key's private half exists only as a GitHub Actions secret (environment `production`,
   main branch only) plus an offline copy; it is never on the web server, a PC, or in the repo, so a hacked server or
   CDN can't push an update. Installers are fetched from the same folder by fixed-shape file names, must match the
   signed size and SHA-256 (the file is locked before the check and stays locked until the app exits), and are
   deleted if they don't; only then are they started (Windows asks for admin, and Flight Tools stays in Program
   Files). The small update (`FlightTools-Update-*.exe`, only Flight Tools' own files) is used only when the
   installed copy runs on exactly the .NET it was built for; it refuses to install otherwise. A version that isn't
   newer than the installed one, or than the newest one this PC has seen, is refused, so old signed files can't be
   replayed to downgrade you.

   The Launcher's *Check for updates (online)* button checks other programs.
   It is HTTPS-only, goes only to `api.github.com/repos/<fixed project>/releases/latest`, refuses redirects,
   sends no cookies or credentials, reads at most 1 MB, uses only the version tag, and downloads or runs nothing.
   "Download page" opens a fixed, hard-coded project page, never a link from the answer.

   *DCS patch notes* (Help tab) reads ED's public changelog page `https://www.digitalcombatsimulator.com/en/news/changelog/`
   (and the newest 3 updates' own pages under `/en/news/changelog/`) only when you press *Load* (`Launcher/DcsChangelog.cs`). HTTPS only, no cookies or credentials, redirects followed
   only on that same host over HTTPS, 3 MB cap. The page is never rendered as a web page and nothing from it runs:
   tags are stripped and the notes are shown as plain text. "Open on ED's site" links are rebuilt from the version
   number (digits and dots only) and checked to be `https://www.digitalcombatsimulator.com/en/news/changelog/...`
   before the browser opens them.
2. **DCS link is localhost only and one-way.** The UDP listener binds to 127.0.0.1, drops packets from any other
   address or over 16 KB, and never sends anything back. The Lua side never reads from the socket.
   The CH-47F waypoint loader takes its requests from a file instead (`waypoints\request.txt`): only fixed words
   (grab, undo, clear, load, route, stop, seat left/right) are accepted, nothing is run as code, and the point list
   is parsed as numbers and A-Z/0-9 names. A program running as you could write that file and make DCS type into
   the Chinook's CDU; it cannot do anything else through it.
3. **Admin rights only on a click, only for a fixed list.** The normal app never runs as admin. Apply / Restore /
   Clear standby memory ask Windows once (UAC). The helper:
   - re-checks every request against a hard-coded safe list (security, firewall, driver and core services can
     never be changed, even if a request file asks for them; tested with WinDefend);
   - reads each item's original state from Windows itself, never from a file;
   - keeps its records and results only in `%ProgramData%\FlightTools`, created admin-only
     (Administrators/SYSTEM write, Users read). A folder found there that is a link, or that an administrator did
     not create, is locked down and emptied before use;
   - writes by creating a new file and swapping it in, so it never writes through a planted hard link;
   - never writes or deletes in your user folders (it only reads the request, the stop switch and the interval);
   - only accepts exact argument shapes (a 32-character random token, a process id) and refuses anything else.
4. **Windows DLLs from System32 only.** All native calls are pinned to System32
   (`DefaultDllImportSearchPaths`), and the admin helpers also call `SetDefaultDllDirectories(System32)`,
   so a DLL dropped next to the exe is not loaded.
5. **Reversible changes.** Services are set back exactly as recorded; startup programs are switched with the same
   flag Task Manager uses (nothing deleted); shader caches go to the Recycle Bin; sorties go to a `deleted` folder.
6. **The DCS install folder is never written to.** It is read (version, loadout names) and `DCS.exe` /
   `DCS_updater.exe` are started, nothing else.
7. **No extra packages.** Everything is the .NET base library and built-in Windows calls.

## Known limits (to fix before a public release)

- **Install location.** Use the installer (`installer\FlightTools.iss`, built by `tools\build-installer.ps1`), which puts Flight Tools in `C:\Program Files\Flight Tools`, a folder only admins can change.
  While the exe sits in a folder you can write to (like the repo's `bin` folder), any program running as you could
  replace `FlightTools.exe`, and the next admin prompt would run the replacement. Windows shows the prompt, but it
  cannot tell the two apart. A signed installer into Program Files closes this.
- **Code signing.** Releases are not signed yet, so the admin prompt says "unknown publisher". Sign releases and
  publish SHA-256 checksums.
- **Local spoofing.** Any program on this PC can send fake telemetry to 127.0.0.1:47820 and add a fake sortie to
  your logbook. It cannot do more than that: packets are parsed as plain data and shown as text.
- **Launcher programs** are started as you, from paths saved in your own settings file. A program running as you
  could change that file; it could equally start those programs itself, so this is not a new privilege.
