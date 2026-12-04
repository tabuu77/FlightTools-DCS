# Which DCS aircraft could get the waypoint loader

Drafted 2026-12-02. The loader works by pressing cockpit keys, so it only works where the cockpit has a way to **type coordinates on a keypad** (CDU, UFC, DED, keyboard unit and so on).

This list comes from my knowledge of the DCS store and modules (my knowledge runs to mid-2026), plus the modules installed on this PC. Modules released or changed after that may be missing. Before writing the loader for any aircraft, read its manual and cockpit scripts first, as was done for the A-10C II and F-16C.

Legend: ✅ done · 🟢 good candidate (keypad coordinate entry) · 🟡 possible but limited or awkward · ⛔ no way to type in coordinates · 💾 installed on this PC

## Done

| Aircraft | Maker | How points go in |
|---|---|---|
| CH-47F 💾 | ED | CDU: ACP list + FPLN ✅ |
| A-10C II 💾 | ED | CDU: WAYPOINT page, new mission waypoints ✅ |
| F-16C Viper 💾 | ED | ICP/DED: DEST DIR, steerpoints 1-25 ✅ |

## Good candidates (keypad coordinate entry)

| Aircraft | Maker | Entry system | Notes |
|---|---|---|---|
| F/A-18C Hornet 💾 | ED | HSI DATA page + UFC (POSN, lat/long, elevation) | Very common in waypoint tools. Uses the MFD/AMPCD and UFC keys. |
| AH-64D Apache 💾 | ED | Keyboard Unit (KU) + TSD point pages | Pilot and CPG seats. Points have IDENT and free text. |
| OH-58D Kiowa 💾 | Polychop | MFD keyboard, waypoint pages | Keypad entry on the MFD |
| C-130J Hercules 💾 | (2025 module) | FMS / CNI-MU (CDU-style) | CDU workflow like the Chinook |
| Ka-50 III Black Shark 💾 | ED | PVI-800 nav keypad (waypoints 1-6, fix points, targets) | Small fixed slots, own coordinate format |
| F-14A/B Tomcat 💾 | Heatblur | RIO CAP keyboard (waypoints, FP, IP, ST, HB) | **RIO seat** only. The pilot seat can't type points. |
| F-4E Phantom 💾 | Heatblur | WSO ARN-101 nav computer keypad | **WSO seat** only |
| SA342 Gazelle 💾 | Polychop | NADIR nav computer keypad | Coordinates on the NADIR keypad |
| F-15E Strike Eagle | Razbam | UFC (two seats) | Supported by other waypoint tools. Note Razbam's support status. |
| AV-8B Harrier | Razbam | EHSD + ODU/UFC | Supported by other waypoint tools |
| M-2000C | Razbam | PCN keypad (lat/long per waypoint) | Supported by other waypoint tools |
| JF-17 Thunder | Deka | UFCP keypad | Supported by other waypoint tools |
| Mirage F1 EE / M | Aerges | ULISS INS keypad | The F1CE versions have no INS keypad (⛔) |
| AJS-37 Viggen | Heatblur | Nav data panel keypad | Its own coordinate format (grid/lat-long) |

## Possible but limited

| Aircraft | Maker | Why limited |
|---|---|---|
| Mi-24P Hind 💾 | ED | Doppler (DISS) map-coordinate setting, no real waypoint list |
| Mi-8MTV2 💾 | ED | Doppler (DISS-15) coordinates only, a few points |
| MB-339 | IndiaFoxtEcho | Depends on the version's nav kit. Check the manual. |
| MiG-29 Fulcrum (full fidelity) | ED | Nav entry unconfirmed. Check the manual. |

## No keypad waypoint entry (not possible)

- **Warbirds:** P-47D 💾, P-51D/TF-51D 💾, Spitfire 💾, Bf 109, Fw 190, Mosquito, F4U Corsair, I-16
- **Early jets:** F-86F 💾, F-100D 💾, MiG-15, MiG-19, F-5E 💾
- **Others:**
  - MiG-21bis: RSBN beacons only
  - L-39, C-101: beacons and TACAN only
  - A-10A 💾, Su-25T 💾, Su-33 💾, F-15C, Su-27, MiG-29 (Flaming Cliffs): ED's simplified "FC" cockpits
  - UH-1H 💾, Yak-52, Christen Eagle II

## Suggested order

Based on what's installed here and on effort:
1. F/A-18C: very popular, installed, and a well-known entry flow.
2. AH-64D: installed. Two seats and KU typing, similar to the Chinook.
3. C-130J: installed, and the CDU flow is close to the Chinook's.
4. OH-58D, Ka-50 III, F-14 (RIO), F-4E (WSO), Gazelle: all installed. Each needs its own research pass.
5. Not installed here, so they can't be tested on this PC: F-15E, AV-8B, M-2000C, JF-17, Mirage F1, Viggen.
