"""Draws the 富甲三国 map in the blue-green style of old Chinese maps: silk, ink, azurite and malachite mountains.

Writes wwwroot/img/three-kingdoms/map-drawn.webp. The sea is left
transparent: the table moves waves behind it. Also writes Games/ThreeKingdoms/TkRivers.cs, the rivers' courses, so that the
table can make them flow. The boats and clouds are in Components/ThreeKingdoms/TkSky.razor.
The road and the cities are not in the picture: the table draws them on top. This reads their places from
Games/ThreeKingdoms/TkRoute.cs, and keeps mountains and trees clear of them.
Needs Pillow and Microsoft Edge or Chrome (which turns the drawing into a picture).

    python GameWeb/Resources/draw_three_kingdoms_map.py
"""
import io
import os
import random
import re
import subprocess
import sys
import tempfile

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
FOLDER = os.path.join(HERE, "..", "wwwroot", "img", "three-kingdoms")
BROWSERS = [r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", r"C:\Program Files\Google\Chrome\Application\chrome.exe"]

with io.open(os.path.join(HERE, "..", "Games", "ThreeKingdoms", "TkRoute.cs"), encoding="utf-8") as f:
    source = f.read()
SPACES = [(float(a), float(b)) for a, b in re.findall(r"\(([\d.]+), ([\d.]+)\)", source[source.index("Points ="):source.index("];")])]
with io.open(os.path.join(HERE, "..", "Games", "ThreeKingdoms", "TkBoard.cs"), encoding="utf-8") as f:
    source = f.read()
SHORTCUTS = [(int(a), int(b)) for a, b in re.findall(r'new\((\d+), (\d+), "', source[source.index("Shortcuts ="):])][:3]  # the fourth goes by sea
assert len(SPACES) == 36 and len(SHORTCUTS) == 3

# Everything below is placed on the table's map, 160 wide and 100 high.
W, H = 160, 100
SIZE = 1
TILE = (12, 11)
random.seed(208)  # the same drawing every time


def X(u): return u * W / 160
def Y(v): return v * H / 100


def smooth(points, close=""):
    """A soft curve through points on the map."""
    p = [(X(a), Y(b)) for a, b in points]
    d = "M%.1f %.1f" % p[0]
    for i in range(len(p) - 1):
        a, b, c, e = p[max(i - 1, 0)], p[i], p[i + 1], p[min(i + 2, len(p) - 1)]
        d += "C%.1f %.1f %.1f %.1f %.1f %.1f" % (b[0] + (c[0] - a[0]) / 6, b[1] + (c[1] - a[1]) / 6, c[0] - (e[0] - b[0]) / 6, c[1] - (e[1] - b[1]) / 6, c[0], c[1])
    return d + close


def sample(points, closed=False):
    """Points every so often along the same curve, to measure distances to."""
    n = len(points)
    out = []
    for i in range(n if closed else n - 1):
        a, b, c, e = (points[(i - 1) % n], points[i], points[(i + 1) % n], points[(i + 2) % n]) if closed else (points[max(i - 1, 0)], points[i], points[i + 1], points[min(i + 2, n - 1)])
        for k in range(12):
            t = k / 12.0
            q = [(1 - t) ** 3 * b[j] + 3 * (1 - t) ** 2 * t * (b[j] + (c[j] - a[j]) / 6) + 3 * (1 - t) * t * t * (c[j] - (e[j] - b[j]) / 6) + t ** 3 * c[j] for j in (0, 1)]
            out.append((X(q[0]), Y(q[1])))
    return out


for i, a in enumerate(SPACES):
    for j, b in enumerate(SPACES[:i]):
        assert abs(a[0] - b[0]) >= TILE[0] - .8 or abs(a[1] - b[1]) >= TILE[1], "spaces %d and %d overlap" % (j, i)

COAST = [(144, -4), (141, 4), (133.5, 7), (134, 13), (139, 17), (136, 21), (130.5, 21.5), (131, 27), (140, 27), (146, 30.5), (138, 35), (128, 39), (124, 45), (125, 51), (128, 57),
         (131, 63), (127, 68), (131, 73), (128, 80), (129, 87), (121, 92), (114, 95.5), (108, 99), (100, 108)]
RIVERS = [
    ("river", 1.7, [(-4, 24), (8, 25.5), (17, 23.5), (19, 10), (33, 6), (50, 9), (59, 9), (59, 20), (60, 32), (64, 40), (76, 40.5), (88, 37.2), (99, 37), (104.5, 30), (106, 20), (115, 17.5), (126, 19), (134, 19.5)]),
    ("river", .9, [(29, 38), (38, 36), (46, 29.5), (56, 29.5), (60, 31)]),
    ("water", 2.1, [(-4, 71), (6, 73), (24, 73.5), (32, 82), (46, 83), (55, 79), (57.5, 71), (66, 69.5), (76, 71.5), (86, 73.5), (100, 72.5), (110, 71.5), (120, 71.5), (132, 68.5)]),
    ("water", 1.0, [(38, 51), (48, 56), (63, 56.2), (77, 58.5), (80, 66), (81, 71.5)]),
    ("water", 1.0, [(84, 53), (95, 57.5), (112, 57.6), (127, 54)]),
    ("water", .9, [(82, 97), (82, 86), (80, 79), (82, 73)]),
    ("water", .9, [(106, 92), (107.5, 83), (106, 72.5)]),
    ("water", 1.0, [(38, 97), (56, 95), (70, 97.5), (95, 96), (111, 98)]),
    ("water", .8, [(27, 57), (26, 66), (25, 73)]),
]
LAND_EDGE = sample(COAST)
ROADS = sample(SPACES, True) + [(X(SPACES[a][0] + (SPACES[b][0] - SPACES[a][0]) * k / 14.0), Y(SPACES[a][1] + (SPACES[b][1] - SPACES[a][1]) * k / 14.0)) for a, b in SHORTCUTS for k in range(15)]
WATER = [p for _, _, r in RIVERS for p in sample(r)]
WALL = [(1, 5), (10, 3.5), (22, 5), (34, 2.5), (47, 4.5), (60, 3), (73, 3.5), (88, 4), (101, 2.5), (117, 1.8), (131, 4)]
# Names written on top by the table (x, y, half width, half height).
NAMES = [(28, 74.5, 4, 4), (109, 23, 4, 4), (103, 86, 4, 4), (37, 37.3, 5, 1.6), (75.7, 79.5, 5, 1.6), (100, 41.5, 5, 1.6)]


def peak(x, y, w, h):
    """One mountain of the blue-green school: azurite top, malachite body, fading into mist, with ink creases."""
    w *= random.uniform(.88, 1.12)
    h *= random.uniform(.85, 1.15)
    tilt = random.uniform(-.1, .1) * w
    pts = [(-.5, 0), (-.38, -.3), (-.27, -.42), (-.2, -.72), (-.08, -.92), (.02, -1), (.1, -.86), (.17, -.62), (.29, -.5), (.38, -.24), (.5, 0)]
    pts = [(x + a * w + tilt * -b, y + b * h + random.uniform(-.03, .03) * h) for a, b in pts]
    d = "M%.1f %.1f" % pts[0]
    for i in range(1, len(pts) - 1):
        mx, my = (pts[i][0] + pts[i + 1][0]) / 2, (pts[i][1] + pts[i + 1][1]) / 2
        d += "Q%.1f %.1f %.1f %.1f" % (pts[i][0], pts[i][1], mx, my)
    d += "L%.1f %.1f" % pts[-1]
    top = pts[5]
    out = '<path d="%sZ" fill="url(#%s)"/>' % (d, random.choice(["blue", "green", "green"]))
    out += '<path d="%s" class="ink" stroke-width=".42"/>' % d
    for k in (-.26, -.13, .02, .15, .27):
        x0, y0 = top[0] + k * w * .45, top[1] + h * (.12 + abs(k) * 1.5)
        out += '<path d="M%.1f %.1fq%.1f %.1f %.1f %.1f" class="ink" stroke-width=".24" opacity=".6"/>' % (x0, y0, k * w * .1 - .3, h * .2, k * w * .5, h * random.uniform(.32, .46))
    return y, out


def pine(x, y, s=1):
    out = '<path d="M%.1f %.1fq.5 -2 0 -4.4" class="ink" stroke-width=".5"/>' % (x, y)
    for dx, dy, r in ((-1.1, -2.9, 1.3), (1.2, -3.5, 1.3), (0, -4.8, 1.5)):
        out += '<ellipse cx="%.1f" cy="%.1f" rx="%.1f" ry="%.1f" fill="#3f6b50" stroke="#2b3a2c" stroke-width=".25"/>' % (x + dx * s, y + dy * s, r * s, r * .52 * s)
    return y, out


def wall():
    """The Great Wall: a double line with battlements and beacon towers."""
    line = WALL
    d = smooth(line)
    out = '<path d="%s" fill="none" stroke="#4a3420" stroke-width="2"/><path d="%s" fill="none" stroke="#d9b987" stroke-width="1.25"/><path d="%s" fill="none" stroke="#4a3420" stroke-width="2.1" stroke-dasharray=".35 1.3" opacity=".75"/>' % (d, d, d)
    for lon, lat in line[::2] + [line[-1]]:
        x, y = X(lon), Y(lat)
        out += '<path d="M%.1f %.1fv-3.400h-.5v-1h.9v.5h.8v-.5h.8v.5h.8v-.5h.9v1h-.5v3.400z" fill="#d9b987" stroke="#4a3420" stroke-width=".35"/>' % (x - 1.6, y + 1.6)
    return out


def far(x, y, points, distance):
    return all((x - a) ** 2 + (y - b) ** 2 >= distance * distance for a, b in points)


def fits(x, y, w, h):
    """Whether something this wide and high, standing on (x, y), is on land and clear of cities, roads, rivers and names."""
    for a, b in SPACES:
        if abs(X(a) - x) < X(TILE[0]) / 2 + w * .42 and Y(b) - Y(TILE[1]) / 2 - .6 < y and y - h < Y(b) + Y(TILE[1]) / 2 + .3:
            return False
    for a, b, rx, ry in NAMES:
        if abs(X(a) - x) < X(rx) + w * .45 and Y(b - ry) < y and y - h < Y(b + ry):
            return False
    if y > H - 1 or y - h < Y(6.5):
        return False
    body = [(x - w * .32, y - h * .15), (x, y - h * .15), (x + w * .32, y - h * .15), (x, y - h * .55)]
    if not all(far(a, b, ROADS, 1.9 * SIZE) and far(a, b, WATER, 1.7 * SIZE) for a, b in body):
        return False
    edge = min(LAND_EDGE, key=lambda p: abs(p[1] - y))[0]
    return x + w * .5 < edge - 1


things, taken = [], []
# How mountainous each part is: the far west and Shu most, then the ranges of the north-west and the south; the plains hardly.
ZONES = [(0, 0, 60, 60, .95), (0, 60, 60, 100, .9), (84, 14, 94, 36, .9), (56, 76, 125, 100, .75), (60, 0, 160, 60, .28), (60, 55, 125, 76, .35)]
for _ in range(9000):
    u, v = random.uniform(0, 158), random.uniform(6, 99)
    amount = next(z[4] for z in ZONES if z[0] <= u <= z[2] and z[1] <= v <= z[3]) if any(z[0] <= u <= z[2] and z[1] <= v <= z[3] for z in ZONES) else .3
    if random.random() > amount * amount:
        continue
    x, y = X(u), Y(v)
    size = random.choice([1, .85, .7, .55]) * SIZE
    w, h = 7.5 * size, 7 * size
    if fits(x, y, w, h) and all(abs(x - a) > (w + c) * .3 or abs(y - b) > 2.2 * SIZE for a, b, c in taken):
        things.append(peak(x, y, w, h))
        taken.append((x, y, w))
for _ in range(2500):
    x, y = X(random.uniform(1, 130)), Y(random.uniform(8, 98))
    if len(taken) < 400 and fits(x, y, 3.2 * SIZE, 5 * SIZE) and all(abs(x - a) > c * .5 + 2 * SIZE or abs(y - b) > 5 * SIZE for a, b, c in taken):
        things.append(pine(x, y, .85 * SIZE))
        taken.append((x, y, 9 * SIZE))
things.sort(key=lambda t: t[0])

land = smooth(COAST) + "L-6 %d L-6 -6Z" % (H + 8)
rivers = ""
for kind, width, points in RIVERS:
    d = smooth(points)
    width *= SIZE
    ink, colour = ("#7d5a1e", "#d3a54b") if kind == "river" else ("#2c5561", "#7fb0b4")
    rivers += '<path d="%s" stroke="%s" stroke-width="%.2f"/><path d="%s" stroke="%s" stroke-width="%.2f"/>' % (d, ink, width + .5, d, colour, width)
lakes = "".join('<ellipse cx="%.1f" cy="%.1f" rx="%.1f" ry="%.1f" fill="#7fb0b4" stroke="#2c5561" stroke-width=".35"/>' % (X(a), Y(b), rx * SIZE, ry * SIZE)
                for a, b, rx, ry in ((81, 80.5, 2.2, 1.5), (107.5, 85, 1.6, 2.3)))

SVG = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 WIDE HIGH" width="PXW" height="PXH"><defs>
<radialGradient id="silk" cx=".5" cy=".45" r=".75"><stop offset="0" stop-color="#ecdcb4"/><stop offset=".65" stop-color="#e2cc98"/><stop offset="1" stop-color="#c7a566"/></radialGradient>
<linearGradient id="blue" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#2f6184"/><stop offset=".45" stop-color="#5b93a0"/><stop offset="1" stop-color="#d9cc9c" stop-opacity=".9"/></linearGradient>
<linearGradient id="green" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#3b7567"/><stop offset=".5" stop-color="#7ba47c"/><stop offset="1" stop-color="#decb95" stop-opacity=".9"/></linearGradient>
<clipPath id="land"><path d="LAND"/></clipPath>
<filter id="paper" x="0" y="0" width="1" height="1"><feTurbulence type="fractalNoise" baseFrequency=".9 .55" numOctaves="3" seed="4"/><feColorMatrix values="0 0 0 0 .32  0 0 0 0 .2  0 0 0 0 .06  0 0 0 -1.1 .72"/></filter>
<filter id="stain" x="0" y="0" width="1" height="1"><feTurbulence type="fractalNoise" baseFrequency=".018" numOctaves="4" seed="9"/><feColorMatrix values="0 0 0 0 .42  0 0 0 0 .25  0 0 0 0 .07  0 0 0 -2.2 1.150"/></filter>
<filter id="brush" x="-5%" y="-5%" width="110%" height="110%"><feTurbulence type="fractalNoise" baseFrequency=".22" numOctaves="2" seed="2"/><feDisplacementMap in="SourceGraphic" scale="1.1"/></filter>
<style>.ink{fill:none;stroke:#2f2a20;stroke-linecap:round;stroke-linejoin:round}</style></defs>
<g filter="url(#brush)"><g fill="none" stroke="#e9dcb8" stroke-width="3.6" opacity=".7"><path d="LAND"/></g>
<g fill="url(#silk)" stroke="#4b3a22" stroke-width=".8"><path d="LAND"/></g>
<g fill="none" stroke-linecap="round" stroke-linejoin="round">RIVERS</g>LAKES WALL THINGS</g>
<g clip-path="url(#land)"><rect width="WIDE" height="HIGH" filter="url(#stain)" opacity=".3"/><rect width="WIDE" height="HIGH" filter="url(#paper)" opacity=".5"/></g>
</svg>"""
high = 1000
wide = high * W // H
for key, value in (("LAND", land), ("RIVERS", rivers), ("LAKES", lakes), ("WALL", wall()), ("THINGS", "".join(t[1] for t in things)),
                   ("WIDE", str(W)), ("HIGH", str(H)), ("PXW", str(wide)), ("PXH", str(high))):
    SVG = SVG.replace(key, value)

with tempfile.TemporaryDirectory() as folder:
    page, shot = os.path.join(folder, "map.html"), os.path.join(folder, "map.png")
    with io.open(page, "w", encoding="utf-8") as f:
        f.write('<body style="margin:0">' + SVG)
    browser = next(b for b in BROWSERS if os.path.exists(b))
    subprocess.run([browser, "--headless=new", "--disable-gpu", "--hide-scrollbars", "--default-background-color=00000000", "--user-data-dir=" + os.path.join(folder, "profile"),
                    "--window-size=%d,%d" % (wide, high + 100), "--screenshot=" + shot, "file:///" + page.replace("\\", "/")], check=True, timeout=60, stderr=subprocess.DEVNULL)
    picture = Image.open(shot).convert("RGBA").crop((0, 0, wide, high))
    os.makedirs(FOLDER, exist_ok=True)
    target = os.path.join(FOLDER, "map-drawn.webp")
    picture.save(target, quality=76, method=6)
print("%s: %d KB, %d mountains and trees" % (os.path.basename(target), os.path.getsize(target) // 1024, len(things)))
with io.open(os.path.join(HERE, "..", "Games", "ThreeKingdoms", "TkRivers.cs"), "w", encoding="utf-8", newline="\n") as f:
    f.write("namespace GameWeb.Games.ThreeKingdoms;\n\n/// <summary>The rivers on the drawn map, each flowing downstream. Written by Resources/draw_three_kingdoms_map.py: don't edit.</summary>\n"
            "public static class TkRivers\n{\n    public static readonly IReadOnlyList<string> Courses =\n    [\n"
            + "".join('        "%s",\n' % smooth(points) for _, _, points in RIVERS) + "    ];\n}\n")
