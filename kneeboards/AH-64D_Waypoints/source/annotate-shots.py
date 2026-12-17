# Makes the guide's cockpit pictures from in-game screenshots (taken by the maintainer in DCS).
# Orange rings with step numbers mark the buttons to press. Usage: python3 annotate-shots.py <folder with the 6 screenshots>
import sys, os
from PIL import Image, ImageDraw, ImageFont

src = sys.argv[1]
W = 900
FONT = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", 26)
ORANGE = (255, 140, 0)

def load(name):
    im = Image.open(os.path.join(src, name)).convert("RGB")
    h = round(im.height * W / im.width)
    return im.resize((W, h), Image.LANCZOS)

def mark(im, marks, out):
    im = im.copy(); d = ImageDraw.Draw(im)
    for n, (x, y) in marks:
        d.ellipse((x - 34, y - 34, x + 34, y + 34), outline=ORANGE, width=7)
        # Number badge: left of buttons on the left edge (so stacked buttons don't overlap), else above.
        tx, ty = (x - 52, y) if x < 200 else (x + 24, y - 52)
        d.ellipse((tx - 19, ty - 19, tx + 19, ty + 19), fill=ORANGE, outline=(0, 0, 0), width=2)
        d.text((tx, ty), str(n), font=FONT, fill=(0, 0, 0), anchor="mm")
    im.save(out, quality=88, optimize=True)

add, ku, point, dele, rte = load("Add-L2.png"), load("4.KU.png"), load("Point.png"), load("5.png"), load("6.png")
mark(add,   [(1, (637, 750)), (2, (97, 321)), (3, (104, 387)), (4, (90, 245))], "shot-add.jpg")
mark(ku,    [(5, (650, 657))], "shot-ku.jpg")
mark(point, [(1, (637, 752)), (2, (117, 518))], "shot-store.jpg")
mark(point, [(1, (637, 752)), (2, (92, 250)), (3, (104, 388))], "shot-edit.jpg")
mark(dele,  [(1, (652, 797)), (2, (70, 243)), (3, (82, 466)), (4, (78, 396))], "shot-delete.jpg")
mark(rte,   [(1, (570, 797)), (2, (83, 540)), (3, (840, 465))], "shot-direct.jpg")
mark(rte,   [(1, (570, 797)), (2, (73, 323)), (3, (840, 465))], "shot-rte-add.jpg")
mark(rte,   [(1, (570, 797)), (2, (80, 466)), (3, (840, 465))], "shot-rte-del.jpg")
