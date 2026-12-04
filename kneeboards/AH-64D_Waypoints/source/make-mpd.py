#!/usr/bin/env python3
"""Draws the MPD pictures for the AH-64D Waypoints guide. Our own drawings (simplified, not to scale);
never trace or paste pictures from ED's manuals here, the project is open source.

Run: python3 make-mpd.py   -> writes mpd-*.svg next to this file. guide.html shows them.
Layout of the MPD (simplified): knobs top left/right, T1-T6 along the top, * at the top right,
L1-L6 and R1-R6 down the sides, FCR/WPN lower left, VID/COM lower right, and along the bottom
TSD, B1 (M), B2-B6, A/C. Every button to press gets an orange box and its step number.
"""
import math
from html import escape

W, H = 620, 680
SX, SY, SS = 122, 104, 376          # screen x, y, size
STEP = SS / 7                       # 6 buttons per side, evenly spaced
GAP = 44                            # button centre distance from the screen edge
ORANGE, GREEN, INK = "#ff7a1a", "#1fd14a", "#06240f"

DEFS = f"""<defs>
<linearGradient id="bezel" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#4f5458"/><stop offset="0.5" stop-color="#34383b"/><stop offset="1" stop-color="#25282a"/></linearGradient>
<linearGradient id="key" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#e2e8ef"/><stop offset="1" stop-color="#9eacba"/></linearGradient>
<linearGradient id="well" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#101214"/><stop offset="1" stop-color="#2a2d30"/></linearGradient>
<radialGradient id="knob" cx="0.4" cy="0.35" r="0.7"><stop offset="0" stop-color="#6d7277"/><stop offset="1" stop-color="#1b1d1f"/></radialGradient>
<filter id="shadow" x="-10%" y="-10%" width="120%" height="130%"><feDropShadow dx="0" dy="2" stdDeviation="1.5" flood-opacity="0.55"/></filter>
<clipPath id="scr"><rect x="{SX}" y="{SY}" width="{SS}" height="{SS}"/></clipPath>
</defs>"""


def side_xy(pos):
    side, n = pos[0], int(pos[1:])
    t = STEP * n
    v = SY + 8 + 46 * n             # side columns sit higher, FCR/WPN and VID/COM go below them
    return {"T": (SX + t, SY - GAP), "B": (SX + t, SY + SS + GAP),
            "L": (SX - GAP, v), "R": (SX + SS + GAP, v)}[side]


# fixed buttons (text on the key)
BY = SY + SS + GAP
FIXED = {"TSD": (SX - GAP, BY), "A/C": (SX + SS + GAP, BY),
         "FCR": (SX - GAP, SY + 330), "WPN": (SX - GAP, SY + 376),
         "VID": (SX + SS + GAP, SY + 330), "COM": (SX + SS + GAP, SY + 376),
         "*": (SX + SS + GAP, SY + 8)}


def xy(pos):
    return FIXED[pos] if pos in FIXED else side_xy(pos)


def label_xy(pos):
    side, n = pos[0], int(pos[1:])
    t = STEP * n
    v = SY + 8 + 46 * n + 5
    return {"T": (SX + t, SY + 22, "middle"), "B": (SX + t, SY + SS - 12, "middle"),
            "L": (SX + 10, v, "start"), "R": (SX + SS - 10, v, "end")}[side]


def tick(pos):
    """White line from a side button to the screen edge, as on the real bezel."""
    side = pos[0]
    x, y = side_xy(pos)
    if side == "T": return f'<line x1="{x}" y1="{y+20}" x2="{x}" y2="{SY-9}" stroke="#e8e8e8" stroke-width="2"/>'
    if side == "B": return f'<line x1="{x}" y1="{y-20}" x2="{x}" y2="{SY+SS+9}" stroke="#e8e8e8" stroke-width="2"/>'
    if side == "L": return f'<line x1="{x+20}" y1="{y}" x2="{SX-9}" y2="{y}" stroke="#e8e8e8" stroke-width="2"/>'
    return f'<line x1="{x-20}" y1="{y}" x2="{SX+SS+9}" y2="{y}" stroke="#e8e8e8" stroke-width="2"/>'


def key(x, y, text=""):
    o = (f'<rect x="{x-20}" y="{y-20}" width="40" height="40" rx="5" fill="url(#well)" stroke="#0c0d0e" stroke-width="1.5"/>'
         f'<rect x="{x-14}" y="{y-14}" width="28" height="28" rx="4" fill="url(#key)" stroke="#5c6a78" filter="url(#shadow)"/>')
    if text:
        o += f'<text x="{x}" y="{y+5}" fill="#111" font-size="{13 if len(text) < 3 else 11}" font-weight="bold" text-anchor="middle">{escape(text)}</text>'
    return o


def knob(x, y, angle, label):
    a = math.radians(angle)
    return (f'<circle cx="{x}" cy="{y}" r="18" fill="url(#knob)" stroke="#0c0d0e" stroke-width="1.5" filter="url(#shadow)"/>'
            f'<line x1="{x}" y1="{y}" x2="{x+15*math.cos(a):.1f}" y2="{y+15*math.sin(a):.1f}" stroke="#f2f2f2" stroke-width="3.5" stroke-linecap="round"/>'
            f'<text x="{x}" y="{y+36}" fill="#e0e0e0" font-size="11" font-weight="bold" text-anchor="middle">{label}</text>')


def gtext(x, y, text, anchor="start", size=15, mono=False):
    """Green symbology text with a dark halo so it reads on the light map."""
    fam = ' font-family="DejaVu Sans Mono, monospace"' if mono else ""
    return (f'<text x="{x}" y="{y}" font-size="{size}" font-weight="bold" text-anchor="{anchor}"{fam} '
            f'fill="{GREEN}" stroke="{INK}" stroke-width="3.2" paint-order="stroke" stroke-linejoin="round">{escape(text)}</text>')


def chart():
    """A made-up paper map: tan land, contours, forest, a river and lake, roads and two towns."""
    o = [f'<g clip-path="url(#scr)">', f'<rect x="{SX}" y="{SY}" width="{SS}" height="{SS}" fill="#e9e2c8"/>']
    o.append(f'<path d="M{SX-10} {SY+90} C {SX+70} {SY+60}, {SX+140} {SY+120}, {SX+230} {SY+70} S {SX+340} {SY+40}, {SX+390} {SY+90} L {SX+390} {SY-10} L {SX-10} {SY-10} Z" fill="#cfdcae"/>')
    o.append(f'<path d="M{SX+250} {SY+260} C {SX+300} {SY+230}, {SX+360} {SY+250}, {SX+390} {SY+240} L {SX+390} {SY+390} L {SX+230} {SY+390} C {SX+220} {SY+330}, {SX+230} {SY+290}, {SX+250} {SY+260} Z" fill="#c4d6a0"/>')
    for i, r in enumerate((70, 52, 34, 18)):
        o.append(f'<ellipse cx="{SX+90}" cy="{SY+300}" rx="{r*1.4:.0f}" ry="{r}" fill="none" stroke="#b48a52" stroke-width="1" opacity="{0.5+0.1*i:.1f}"/>')
    for i, r in enumerate((60, 40, 22)):
        o.append(f'<ellipse cx="{SX+320}" cy="{SY+70}" rx="{r*1.2:.0f}" ry="{r}" fill="none" stroke="#b48a52" stroke-width="1" opacity="0.6"/>')
    o.append(f'<path d="M{SX-10} {SY+235} C {SX+60} {SY+215}, {SX+110} {SY+165}, {SX+185} {SY+178} S {SX+255} {SY+205}, {SX+278} {SY+196}" stroke="#5a8fc8" stroke-width="5" fill="none"/>')
    o.append(f'<ellipse cx="{SX+312}" cy="{SY+192}" rx="40" ry="22" fill="#9cc3e6" stroke="#5a8fc8" stroke-width="1.5"/>')
    o.append(f'<path d="M{SX} {SY+128} L {SX+SS} {SY+156}" stroke="#c0392b" stroke-width="3" fill="none" opacity="0.75"/>')
    o.append(f'<path d="M{SX+92} {SY} L {SX+136} {SY+SS}" stroke="#d68a2a" stroke-width="2.5" fill="none" opacity="0.8"/>')
    o.append(f'<path d="M{SX+230} {SY} C {SX+215} {SY+120}, {SX+262} {SY+262}, {SX+330} {SY+SS}" stroke="#7a6a50" stroke-width="1.5" stroke-dasharray="6 4" fill="none"/>')
    for (x, y, w, h) in ((118, 126, 20, 14), (142, 132, 14, 11), (124, 143, 12, 10), (268, 286, 16, 12), (286, 292, 12, 10)):
        o.append(f'<rect x="{SX+x}" y="{SY+y}" width="{w}" height="{h}" fill="#e2a77f" stroke="#a0604a" stroke-width="1"/>')
    o.append(f'<text x="{SX+164}" y="{SY+124}" fill="#5b4632" font-size="10" font-style="italic">Kordon</text>')
    for i in range(1, 6):
        o.append(f'<line x1="{SX}" y1="{SY+i*SS/6:.1f}" x2="{SX+SS}" y2="{SY+i*SS/6:.1f}" stroke="#8a8a8a" stroke-width="0.6" opacity="0.6"/>')
        o.append(f'<line x1="{SX+i*SS/6:.1f}" y1="{SY}" x2="{SX+i*SS/6:.1f}" y2="{SY+SS}" stroke="#8a8a8a" stroke-width="0.6" opacity="0.6"/>')
    # route: points W01-W03, labels set off the line
    pts = [(SX+150, SY+214, "W01", 14, 18), (SX+212, SY+150, "W02", 14, -4), (SX+272, SY+112, "W03", -44, -12)]
    o.append(f'<polyline points="{SX+190},{SY+296} ' + " ".join(f"{x},{y}" for x, y, *_ in pts) + f'" stroke="{INK}" stroke-width="5" fill="none"/>')
    o.append(f'<polyline points="{SX+190},{SY+296} ' + " ".join(f"{x},{y}" for x, y, *_ in pts) + f'" stroke="{GREEN}" stroke-width="2.5" fill="none"/>')
    for x, y, t, dx, dy in pts:
        o.append(f'<circle cx="{x}" cy="{y}" r="6" fill="none" stroke="{INK}" stroke-width="5"/><circle cx="{x}" cy="{y}" r="6" fill="none" stroke="{GREEN}" stroke-width="2.5"/>')
        o.append(gtext(x + dx, y + dy, t, size=12))
    ox, oy = SX + 190, SY + 300
    o.append(f'<path d="M{ox} {oy-16} L {ox+5} {oy-2} L {ox+18} {oy+4} L {ox+5} {oy+5} L {ox+3} {oy+14} L {ox} {oy+12} L {ox-3} {oy+14} L {ox-5} {oy+5} L {ox-18} {oy+4} L {ox-5} {oy-2} Z" fill="{GREEN}" stroke="{INK}" stroke-width="2" paint-order="stroke"/>')
    o.append('</g>')
    return "".join(o)


def data_box(lines):
    h = 20 * len(lines) + 12
    y0 = SY + SS - 38 - h
    o = f'<rect x="{SX+52}" y="{y0}" width="{SS-104}" height="{h}" rx="4" fill="#06140b" fill-opacity="0.88" stroke="{GREEN}" stroke-width="2"/>'
    for i, t in enumerate(lines):
        o += gtext(SX + 64, y0 + 24 + 20 * i, t, size=14, mono=True)
    return o


def mpd(name, labels, steps, boxed=(), extra=""):
    """labels: {button: text} on the screen; steps: [(number, [buttons])]; boxed: labels drawn with a box."""
    o = [f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}" font-family="DejaVu Sans, sans-serif">', DEFS,
         f'<rect x="2" y="2" width="{W-4}" height="{H-4}" rx="26" fill="url(#bezel)" stroke="#141618" stroke-width="3"/>']
    for (x, y) in ((22, 22), (W-22, 22), (22, H-22), (W-22, H-22)):
        o.append(f'<circle cx="{x}" cy="{y}" r="6" fill="#25282b" stroke="#6a7075"/><line x1="{x-4}" y1="{y}" x2="{x+4}" y2="{y}" stroke="#6a7075" stroke-width="1.5"/>')
    o.append(knob(46, 44, -135, "VID"))
    o.append(knob(104, 44, -90, "BRT"))
    o.append(knob(W - 50, 44, -60, "DAY/NT"))
    o.append(f'<rect x="{SX-9}" y="{SY-9}" width="{SS+18}" height="{SS+18}" rx="10" fill="#0b0c0d"/>')
    o.append(chart())
    o.append(gtext(SX + SS - 10, SY + 44, "5KM", "end", 12))
    o.append(extra)
    for side in "TBLR":
        for n in range(1, 7):
            pos = f"{side}{n}"
            o.append(tick(pos))
            o.append(key(*side_xy(pos), "M" if pos == "B1" else ""))
    for k, (x, y) in FIXED.items():
        if k == "*" and "T6" in labels: pass
        o.append(key(x, y, k) if k in ("*",) else
                 f'<rect x="{x-27}" y="{y-18}" width="54" height="36" rx="5" fill="url(#well)" stroke="#0c0d0e" stroke-width="1.5"/>'
                 f'<rect x="{x-22}" y="{y-13}" width="44" height="26" rx="4" fill="#1d2023" stroke="#5c6a78" filter="url(#shadow)"/>'
                 f'<text x="{x}" y="{y+5}" fill="#f0f0f0" font-size="13" font-weight="bold" text-anchor="middle">{escape(k)}</text>')
    for pos, text in labels.items():
        x, y, anchor = label_xy(pos)
        o.append(gtext(x, y, text, anchor, 13 if pos[0] in "TB" else 15))
        if pos in boxed:
            w = (8.4 if pos[0] in "TB" else 9.6) * len(text) + 10
            bx = x - w / 2 if anchor == "middle" else (x - 5 if anchor == "start" else x - w + 5)
            o.append(f'<rect x="{bx:.1f}" y="{y-17}" width="{w:.1f}" height="23" fill="none" stroke="{INK}" stroke-width="4.5"/>'
                     f'<rect x="{bx:.1f}" y="{y-17}" width="{w:.1f}" height="23" fill="none" stroke="{GREEN}" stroke-width="2"/>')
    # orange boxes on every button to press, and a numbered badge outside each one
    badges = []
    for num, places in steps:
        for pos in places:
            x, y = xy(pos)
            w = 62 if pos in FIXED and pos != "*" else 50
            o.append(f'<rect x="{x-w/2}" y="{y-24}" width="{w}" height="48" rx="7" fill="none" stroke="{ORANGE}" stroke-width="3.5"/>')
        p0 = places[0]
        x, y = xy(p0)
        if p0 in ("FCR", "WPN"): d = (-46, 0)
        elif p0 in ("VID", "COM"): d = (46, 0)
        elif p0 in ("TSD", "A/C") or p0[0] == "B": d = (0, 40)
        elif p0 == "*" or p0[0] == "T": d = (0, -38)
        elif p0[0] == "L": d = (-44, 0)
        else: d = (44, 0)
        badges.append((x + d[0], y + d[1], num))
    for cx, cy, num in badges:
        cx, cy = max(18, min(W - 18, cx)), max(18, min(H - 18, cy))
        o.append(f'<circle cx="{cx}" cy="{cy}" r="15" fill="{ORANGE}" stroke="#fff" stroke-width="2" filter="url(#shadow)"/>')
        o.append(f'<text x="{cx}" y="{cy+6}" fill="#fff" font-size="17" font-weight="bold" text-anchor="middle">{num}</text>')
    o.append("</svg>")
    open(f"mpd-{name}.svg", "w").write("\n".join(o))


TOP = {"T1": "PAN", "T2": "SHOW", "T4": "COORD", "T5": "UTIL"}
BOTTOM = {"B2": "PHASE", "B3": "BAM", "B4": "MAP", "B5": "RTE", "B6": "POINT"}
SIDE = {"R3": "CTR", "R4": "FRZ"}
POINT = {**TOP, **BOTTOM, **SIDE}
TYPES = {"L3": "WP", "L4": "HZ", "L5": "CM", "L6": "TG"}
cursor = (f'<g stroke="#fff" stroke-width="3.5"><line x1="{SX+252}" y1="{SY+232}" x2="{SX+272}" y2="{SY+252}"/>'
          f'<line x1="{SX+272}" y1="{SY+232}" x2="{SX+252}" y2="{SY+252}"/></g>'
          f'<g stroke="#000" stroke-width="1.2"><line x1="{SX+252}" y1="{SY+232}" x2="{SX+272}" y2="{SY+252}"/>'
          f'<line x1="{SX+272}" y1="{SY+232}" x2="{SX+252}" y2="{SY+252}"/></g>')

mpd("add", {**POINT, "L1": "IDENT>", "L2": "ADD", **TYPES},
    [(1, ["TSD"]), (1, ["B6"]), (2, ["L2"]), (3, ["L3", "L4", "L5", "L6"]), (4, ["L1"])],
    boxed=("B6", "L2"), extra=data_box(["C51 CP ***"]))
mpd("cursor", {**POINT, "L2": "ADD", **TYPES},
    [(1, ["TSD"]), (1, ["B6"]), (1, ["L2"]), (2, ["L3", "L4", "L5", "L6"])],
    boxed=("B6", "L2"), extra=cursor)
mpd("store", {**POINT, "L1": "NOW", "L5": "STO", "L6": "TYPE WP"},
    [(1, ["TSD"]), (1, ["B6"]), (1, ["L5"]), (2, ["L6"]), (3, ["L1"])], boxed=("B6", "L5"))
mpd("tads", {**POINT, "L5": "STO", "L6": "TYPE WP"},
    [(3, ["TSD"]), (3, ["B6"]), (3, ["L5"]), (4, ["L6"])], boxed=("B6", "L5"))
mpd("edit", {**POINT, "L1": "POINT>", "L2": "ADD", "L3": "EDIT", "L4": "DEL", "L5": "STO"},
    [(1, ["TSD"]), (1, ["B6"]), (2, ["L1"]), (3, ["L3"])], boxed=("B6",),
    extra=data_box(["W11 WP  FREE: HB", "37S CV 7896 5981", "ALT 412 FT"]))
mpd("delete", {**POINT, "L1": "POINT>", "L3": "YES", "L4": "NO"},
    [(1, ["TSD"]), (1, ["B6"]), (2, ["L1"]), (4, ["L3"])], boxed=("B6",),
    extra=data_box(["W11 WP", "DELETE POINT?"]))
RTE = {**TOP, **BOTTOM, "R1": "▲", "R2": "W01", "R3": "W02", "R4": "W03", "R5": "END", "R6": "▼"}
mpd("direct", {**RTE, "L1": "POINT>", "L2": "ADD", "L4": "DEL", "L5": "DIR"},
    [(1, ["TSD"]), (1, ["B5"]), (1, ["L5"]), (2, ["L1"]), (2, ["R2", "R3", "R4", "R5"])], boxed=("B5", "L5"))
mpd("rte-add", {**RTE, "L1": "POINT>", "L2": "ADD", "L4": "DEL", "L5": "DIR"},
    [(1, ["TSD"]), (1, ["B5"]), (1, ["L2"]), (2, ["L1"]), (3, ["R2", "R3", "R4", "R5"])], boxed=("B5", "L2"))
mpd("rte-del", {**RTE, "L1": "POINT>", "L2": "ADD", "L4": "DEL", "L5": "DIR"},
    [(1, ["TSD"]), (1, ["B5"]), (1, ["L4"]), (2, ["R2", "R3", "R4", "R5"])], boxed=("B5", "L4"))
print("done")
