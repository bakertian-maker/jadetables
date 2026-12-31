# -*- coding: utf-8 -*-
"""Makes the big map of 富甲三国 from the painting in Art/ThreeKingdoms/map.png.

    python GameWeb/Resources/build_three_kingdoms_map.py

The painting is enlarged to twice its size and sharpened. Then come more hills and trees taken from the painting itself,
wide rivers and lakes (their courses are in Games/ThreeKingdoms/TkRoute.cs, where the moving water reads them too), and
fields, villages, camps, herds, reeds and mist, all kept clear of the road and the cities. Also draws the clouds.
Writes map.webp, map-phone.webp (smaller), map-sea.webp and cloud-1 to cloud-3.webp in wwwroot/img/three-kingdoms. Needs Pillow, numpy and Microsoft Edge.
"""
import math
import os
import random
import re
import shutil
import subprocess
import tempfile
from concurrent.futures import ThreadPoolExecutor

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageOps

from build_three_kingdoms_art import SOURCE, TARGET, sea_of

HERE = os.path.dirname(os.path.abspath(__file__))
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
W, H, U = 3200, 2000, 20  # U: pixels in one unit of the board (160 x 100)
INK = "#4b3a22"
rnd = random.Random(184)


# ---- The board ----

ROUTE = open(os.path.join(HERE, "..", "Games", "ThreeKingdoms", "TkRoute.cs"), encoding="utf-8").read()


def pairs(text):
    return [(float(a), float(b)) for a, b in re.findall(r"\((-?[\d.]+), (-?[\d.]+)\)", text)]


POINTS = pairs(ROUTE[ROUTE.index("Points ="):ROUTE.index("];", ROUTE.index("Points ="))])
RIVERS = [(pairs(p), float(w), y == "true") for p, w, y in re.findall(r"new\(Through\(\[(.*?)\]\), ([\d.]+), (true|false)\)", ROUTE, re.S)]
LAKES = [tuple(map(float, m)) for m in re.findall(r"new TkLake\(([\d.]+), ([\d.]+), ([\d.]+), ([\d.]+)\)", ROUTE)]
SHORTCUTS = [(2, 8), (17, 20), (24, 31)]


def curve(points, closed=False, steps=24):
    """The same soft curve through the points as TkRoute draws, as many short steps."""
    n, out = len(points), []
    for i in range(n if closed else n - 1):
        a, b, c, e = ((points[(i + k) % n] for k in (-1, 0, 1, 2)) if closed else (points[min(max(i + k, 0), n - 1)] for k in (-1, 0, 1, 2)))
        p, q = (b[0] + (c[0] - a[0]) / 6, b[1] + (c[1] - a[1]) / 6), (c[0] - (e[0] - b[0]) / 6, c[1] - (e[1] - b[1]) / 6)
        for s in range(steps):
            t = s / steps
            out.append(tuple((1 - t) ** 3 * b[k] + 3 * (1 - t) ** 2 * t * p[k] + 3 * (1 - t) * t * t * q[k] + t ** 3 * c[k] for k in (0, 1)))
    return out if closed else out + [points[-1]]


ROAD = curve(POINTS, True)
WATER = [(curve(p), w, yellow) for p, w, yellow in RIVERS]
SHORT = [(POINTS[a][0] + (POINTS[b][0] - POINTS[a][0]) * t / 30, POINTS[a][1] + (POINTS[b][1] - POINTS[a][1]) * t / 30) for a, b in SHORTCUTS for t in range(31)]


def distances(points):
    """How far every half unit of the board is from the nearest of these points."""
    gx, gy = np.meshgrid(np.arange(321) / 2, np.arange(201) / 2)
    best = np.full(gx.shape, 1e9)
    for x, y in points:
        best = np.minimum(best, (gx - x) ** 2 + (gy - y) ** 2)
    return np.sqrt(best).tolist()


FROM_ROAD, FROM_SHORT, FROM_CITY, FROM_WATER = distances(ROAD[::3]), distances(SHORT[::2]), distances(POINTS), [distances(p[::4]) for p, _, _ in WATER]


def near(x, y, grid):
    return grid[min(200, max(0, int(y * 2 + .5)))][min(320, max(0, int(x * 2 + .5)))]


def free(x, y, r, tiles=5.0):
    """Nothing of the board within r of this point: no city (and its name), road, river, lake or edge."""
    if not (r + 1 < x < 158 - r and r + 9 < y < 98 - r):
        return False
    # Cities stand a little above their point, their names a little below it.
    if any(abs(x - a) < tiles + r * .8 and -tiles - r * .6 < y - b < tiles * .9 + r * .6 for a, b in POINTS):
        return False
    return near(x, y, FROM_ROAD) > r * .8 + 1.2 and near(x, y, FROM_SHORT) > r * .8 + 1 and all(near(x, y, g) > r * .95 + w * .55 for g, (_, w, _) in zip(FROM_WATER, WATER)) \
        and all(((x - a) / (c + r)) ** 2 + ((y - b) / (d + r)) ** 2 > 1 for a, b, c, d in LAKES)


# ---- Drawing in ink: small things as SVG, in board units ----

def f(v):
    return ("%.3f" % v).rstrip("0").rstrip(".")


def wobble(points, amount):
    return [(x + rnd.uniform(-amount, amount), y + rnd.uniform(-amount, amount)) for x, y in points]


def path(points, close=False):
    return "M" + "L".join(f(x) + " " + f(y) for x, y in points) + ("Z" if close else "")


def ink(d, fill="none", stroke=INK, width=.09, extra=""):
    return '<path d="%s" fill="%s" stroke="%s" stroke-width="%s" stroke-linecap="round" stroke-linejoin="round" %s/>' % (d, fill, stroke, f(width), extra)


def ribbon(points, width):
    """The two banks of a river that starts as a brook, never quite even."""
    left, right, a, b, n = [], [], rnd.uniform(0, 9), rnd.uniform(0, 9), len(points)
    for i, (x, y) in enumerate(points):
        p, q = points[max(0, i - 1)], points[min(n - 1, i + 1)]
        dx, dy = q[0] - p[0], q[1] - p[1]
        d = math.hypot(dx, dy) or 1
        w = width / 2 * min(1, .14 + i / n * 4) * (1 + max(0, i / n - .95) * 7)
        l, r = w * (1 + .13 * math.sin(i * .11 + a) + .05 * math.sin(i * .29 + b)), w * (1 + .13 * math.sin(i * .09 + b) + .05 * math.sin(i * .23 + a))
        left.append((x - dy / d * l, y + dx / d * l))
        right.append((x + dy / d * r, y - dx / d * r))
    return left, right


def between(left, right, share):
    return [(a[0] + (b[0] - a[0]) * share, a[1] + (b[1] - a[1]) * share) for a, b in zip(left, right)]


def rivers():
    out = ['<g filter="url(#soft)">']
    shapes = [(ribbon(p, w), w, yellow) for p, w, yellow in WATER]
    # Damp green banks
    for (l, r), w, yellow in shapes:
        out.append(ink(path(between(l, r, .5)[:-20]), stroke="#a9ab6e", width=w * 1.9, extra='opacity=".45"'))
    for x, y, rx, ry in LAKES:
        out.append('<ellipse cx="%s" cy="%s" rx="%s" ry="%s" fill="#a9ab6e" opacity=".6"/>' % (x, y, rx * 1.35, ry * 1.4))
    out.append("</g>")
    lakes = []
    for x, y, rx, ry in LAKES:
        a = rnd.uniform(0, 6)
        lakes.append([(x + rx * math.cos(t) * k, y + ry * math.sin(t) * k) for t, k in ((i / 72 * math.tau, 1 + .1 * math.sin(i / 72 * math.tau * 3 + a) + .06 * math.sin(i / 72 * math.tau * 7 - a)) for i in range(72))])
    # All the banks first, then the side rivers, the lakes and the great rivers, so that they run into each other.
    for (l, r), w, yellow in shapes:
        end = l[-1][0] - 3.4 if l[-1][0] > 130 else 999  # no bank in the sea
        out += [ink(path([q for q in bank if q[0] < end]), stroke="#5e4118" if yellow else "#3f5a5e", width=.27) for bank in (l, r)]
    out += [ink(path(k, True), stroke="#3f5a5e", width=.27) for k in lakes]
    side = [n for n, (_, w, _) in enumerate(shapes) if w < 2]
    for n in side + [-1] + [n for n in range(len(shapes)) if n not in side]:
        if n < 0:
            out += [ink(path(k, True), "url(#lake)", "none") for k in lakes]
            continue
        (l, r), w, yellow = shapes[n]
        deep, mid, light = ("#a06c2c", "#b98240", "#cd9f5e") if yellow else ("#56808a", "#6f989f", "#9dbdbb")
        out.append('<g %s>' % ('mask="url(#mouth%d)"' % round(l[-1][0]) if l[-1][0] > 130 else ""))
        out.append(ink(path(l + r[::-1], True), deep, "none"))
        out.append(ink(path(between(l, r, .16) + between(l, r, .84)[::-1], True), mid, "none", extra='filter="url(#wet)"'))
        out.append(ink(path(between(l, r, .36) + between(l, r, .62)[::-1], True), light, "none", extra='filter="url(#wet)" opacity=".7"'))
        # Fine lines along the stream
        for lane in range(int(w * 7)):
            s = rnd.uniform(.08, .92)
            line, i = between(l, r, s), rnd.randint(4, 14)
            while i < len(line) - 14:
                k = rnd.randint(5, 16)
                out.append(ink(path(line[i:i + k]), stroke=rnd.choice(["#75481a", "#f6dfae"] if yellow else ["#34585f", "#e9f3ea"]), width=rnd.uniform(.035, .08), extra='opacity="%s"' % f(rnd.uniform(.35, .7))))
                i += k + rnd.randint(7, 26)
        # Sandbanks with a few reeds, where the river is wide
        if w > 2:
            for i in range(60, len(l) - 60, rnd.randint(70, 90)):
                x, y = between(l, r, rnd.choice([.3, .7]))[i]
                if near(x, y, FROM_CITY) > 5 and near(x, y, FROM_ROAD) > 2:
                    (p, q), (u, v) = l[i - 3], l[i + 3]
                    out.append('<g transform="rotate(%s %s %s)"><ellipse cx="%s" cy="%s" rx=".95" ry=".22" fill="#d9c48f" stroke="#6b5a34" stroke-width=".05"/></g>' % (f(math.degrees(math.atan2(v - q, u - p))), f(x), f(y), f(x), f(y)))
        out.append("</g>")
    for (x, y, rx, ry), k in zip(LAKES, lakes):
        for _ in range(26):
            t, q = rnd.uniform(0, math.tau), math.sqrt(rnd.random()) * .82
            a, b, s = x + rx * q * math.cos(t), y + ry * q * math.sin(t), rnd.uniform(.3, .7)
            out.append(ink("M%s %sq%s %s %s 0" % (f(a - s), f(b), f(s), f(-.28), f(s * 2)), stroke=rnd.choice(["#2f5f6e", "#eef7f0"]), width=.07, extra='opacity=".6"'))
    return out


def hut(x, y, s, flip):
    k = -1 if flip else 1
    roof = rnd.choice(["#6d6a62", "#7b7468", "#b08a4c", "#a57f43"])
    p = lambda pts: path([(x + a * s * k, y + b * s) for a, b in pts], True)
    return ink(p([(-.8, 0), (-.8, -.75), (.75, -.75), (.75, 0)]), "#efe0bb", width=.055) + ink(p([(-.15, 0), (-.15, -.5), (.2, -.5), (.2, 0)]), "#5d4427", "none") \
        + ink(p([(-1.15, -.62), (-.7, -1.35), (.65, -1.35), (1.1, -.62), (.6, -.72), (-.65, -.72)]), roof, width=.065) \
        + ink("M%s %sL%s %sM%s %sL%s %s" % tuple(f(v) for v in (x - .3 * s * k, y - 1.3 * s, x - .4 * s * k, y - .75 * s, x + .25 * s * k, y - 1.3 * s, x + .32 * s * k, y - .75 * s)), width=.035)


def tree(x, y, s):
    """A round leafy tree in two or three tones."""
    g = rnd.choice([("#5f8a5c", "#86a96f"), ("#4f7f63", "#7da57b"), ("#7f8f4a", "#a5ae69")])
    out = ink("M%s %sq.05 %s 0 %s" % (f(x), f(y), f(-.4 * s), f(-.8 * s)), width=.11)
    for a, b, r, c in ((-.42, -.95, .46, 0), (.42, -.95, .46, 0), (0, -1.35, .55, 0), (-.12, -1.42, .34, 1), (.32, -1.02, .25, 1)):
        out += '<circle cx="%s" cy="%s" r="%s" fill="%s" stroke="%s" stroke-width="%s"/>' % (f(x + a * s), f(y + b * s), f(r * s), g[c], INK if not c else "none", ".045")
    return out


def willow(x, y, s):
    out = ink("M%s %sq%s %s %s %s" % (f(x), f(y), f(.12 * s), f(-.7 * s), f(-.05 * s), f(-1.3 * s)), width=.13)
    for i in range(11):
        a = (i - 5) / 5
        out += ink("M%s %sq%s %s %s %s" % (f(x - .05 * s), f(y - 1.35 * s + abs(a) * .1), f(a * .75 * s), f(-.35 * s), f(a * s), f((.95 - abs(a) * .25) * s)), stroke=rnd.choice(["#6f9a5e", "#8caf69", "#557f55"]), width=.1)
    return out


def bamboo(x, y, s):
    out = ""
    for i in range(6):
        a, h, lean = x + (i - 2.5) * .28 * s, rnd.uniform(1.6, 2.5) * s, rnd.uniform(-.25, .25)
        out += ink("M%s %sq%s %s %s %s" % (f(a), f(y + rnd.uniform(-.1, .1)), f(0), f(-h * .6), f(lean), f(-h)), stroke="#5d8a55", width=.09)
        for k in range(5):
            t = .5 + k * .12
            for side in (-1, 1):
                out += ink("M%s %sl%s %s" % (f(a + lean * t * t), f(y - h * t), f(side * rnd.uniform(.25, .42) * s), f(rnd.uniform(.05, .22) * s)), stroke=rnd.choice(["#4c7f50", "#77a065"]), width=.1)
    return out


def reeds(x, y):
    return "".join(ink("M%s %sq%s -.5 %s %s" % (f(x + rnd.uniform(-.7, .7)), f(y + rnd.uniform(-.12, .12)), f(rnd.uniform(-.1, .1)), f(rnd.uniform(-.25, .25)), f(-rnd.uniform(.6, 1.1))), stroke=rnd.choice(["#7d8a45", "#5f7d4a", "#b08a4c"]), width=.065) for _ in range(12))


def field(x, y, s, paddy):
    """A patchwork of small fields: green and flooded in the south, golden with furrows in the north."""
    out, cols, rows = "", rnd.randint(3, 4), 3
    grid = [[(x + (c / cols - .5) * 4.6 * s + (r / rows - .5) * -1.1 * s + rnd.uniform(-.12, .12), y + (r / rows - .5) * 2.3 * s + math.sin(c * 1.3 + x) * .16 * s + rnd.uniform(-.05, .05)) for c in range(cols + 1)] for r in range(rows + 1)]
    for r in range(rows):
        for c in range(cols):
            if rnd.random() < .1:
                continue
            q = [grid[r][c], grid[r][c + 1], grid[r + 1][c + 1], grid[r + 1][c]]
            fill = rnd.choice(["#9dbb7b", "#b5c98a", "#a9c6b6", "#8fb384"] if paddy else ["#e0c06c", "#d3b260", "#c5bd77", "#e8cf8a"])
            out += ink(path(q, True), fill, "#7a6a3c", .06, 'opacity=".85"')
            for k in range(1, 5):
                a = [q[0][i] + (q[3][i] - q[0][i]) * k / 5 for i in (0, 1)]
                b = [q[1][i] + (q[2][i] - q[1][i]) * k / 5 for i in (0, 1)]
                out += ink(path([a, b]), stroke="#5f7f4d" if paddy else "#a07c34", width=.045, extra='stroke-dasharray="%s" opacity=".8"' % (".09 .14" if paddy else "none"))
    return out


def tents(x, y, s, colour):
    out = ""
    for a, b in ((-1.7, -.5), (1.5, -.6), (0, 0), (-1.0, .7), (1.2, .7)):
        p = lambda pts: path([(x + (a + u) * s, y + (b + v) * s) for u, v in pts], True)
        out += ink(p([(-.75, 0), (0, -1), (.75, 0)]), "#efdfb6", width=.06) + ink(p([(-.17, 0), (0, -.62), (.17, 0)]), "#5d4427", "none")
    out += ink("M%s %sv%s" % (f(x + .8 * s), f(y - .3 * s), f(-1.9 * s)), width=.08)
    return out + ink("M%s %sl%s .22l%s .3l%s .16z" % (f(x + .8 * s), f(y - 2.2 * s), f(1.1 * s), f(-.35 * s), f(-.75 * s)), colour, width=.045)


def yurt(x, y, s):
    return ink("M%s %sv%sq%s %s %s 0v%sz" % (f(x - .9 * s), f(y), f(-.55 * s), f(.9 * s), f(-1.1 * s), f(1.8 * s), f(.55 * s)), "#f1e6c9", width=.06) + ink("M%s %sq%s .22 %s 0" % (f(x - .9 * s), f(y - .5 * s), f(.9 * s), f(1.8 * s)), stroke="#a8452f", width=.09) \
        + ink("M%s %sv%sh%sv%sz" % (f(x - .18 * s), f(y), f(-.45 * s), f(.36 * s), f(.45 * s)), "#8a4a2f", "none")


def horse(x, y, s, flip):
    c = rnd.choice(["#7a4a2a", "#9a6a3c", "#e6d6b4", "#4e3a2a"])
    body = ("M-.62 -.55Q-.5 -.75 -.2 -.68Q.15 -.62 .38 -.74Q.62 -1.1 .7 -1.2L.82 -1.22L.8 -1.1Q1.02 -.95 1.06 -.82L.96 -.76L.78 -.86Q.68 -.62 .56 -.46L.55 0H.45L.38 -.36Q.05 -.3 -.3 -.38"
            "L-.38 0H-.48L-.52 -.34Q-.7 -.4 -.76 -.05Q-.84 -.4 -.62 -.55Z")
    return '<g transform="translate(%s %s) scale(%s %s)">%s</g>' % (f(x), f(y), f(-s if flip else s), f(s), ink(body, c, width=.05))


def stones(x, y):
    out = ""
    for _ in range(rnd.randint(2, 4)):
        a, b, r = x + rnd.uniform(-.9, .9), y + rnd.uniform(-.25, .25), rnd.uniform(.18, .42)
        out += ink("M%s %sq%s %s %s %sq%s %s %s %sz" % tuple(f(v) for v in (a - r, b, r * .3, -r * 1.3, r, -r * 1.1, r * .9, r * .1, r, r * 1.1)), "#b9ab86", width=.05)
    return out


def details(land):
    """land(x, y) is False on the sea and where the painting already has a mountain."""
    items = []

    def scatter(count, r, where, draw, tries=4000):
        placed = 0
        for _ in range(tries):
            if placed == count:
                break
            x, y = rnd.uniform(2, 140), rnd.uniform(9, 96)
            if y > 15 and where(x, y) and free(x, y, r) and land(x, y, r) and all(math.hypot(x - a, (y - b) * 1.3) > r + q for a, b, q, _ in items):
                items.append((x, y, r, draw(x, y)))
                placed += 1
        return placed

    south, north, west = (lambda x, y: y > 58), (lambda x, y: y < 58), (lambda x, y: x < 60)
    count = [
        scatter(4, 2.3, lambda x, y: y > 36, lambda x, y: tents(x, y, .85, rnd.choice(["#a8321f", "#2f5488", "#2f7a4b"]))),
        scatter(15, 1.9, south, lambda x, y: field(x, y, rnd.uniform(.8, 1), True)),
        scatter(18, 1.9, north, lambda x, y: field(x, y, rnd.uniform(.8, 1), False)),
        scatter(14, 1.8, lambda x, y: True, lambda x, y: "".join(hut(x + a, y + b, rnd.uniform(.62, .8), rnd.random() < .5) for a, b in ((-1.3, -.5), (.5, -.9), (1.6, 0), (-.2, .35))) + tree(x - 2, y + .5, .7) + tree(x + 2.6, y - .4, .65)),
        scatter(5, 1.6, lambda x, y: y < 32, lambda x, y: "".join(horse(x + a, y + b, .8, rnd.random() < .4) for a, b in ((-1.4, 0), (.3, -.7), (1.2, .4)))),
        scatter(7, 1.2, lambda x, y: y > 64, lambda x, y: bamboo(x, y + .8, .85)),
        scatter(60, .9, lambda x, y: True, lambda x, y: "".join(tree(x + a, y + b, rnd.uniform(.55, .85)) for a, b in ((-.7, -.1), (.1, -.35), (.7, .2))[:rnd.randint(1, 3)])),
        scatter(26, .7, lambda x, y: True, stones),
    ]
    # Willows and reeds along the water
    for p, w, yellow in WATER:
        for i in range(10, len(p) - 14, 7):
            side = rnd.choice([-1, 1])
            x, y = p[i][0] + rnd.uniform(-.4, .4), p[i][1] + side * (w * .5 + rnd.uniform(.3, .8))
            if near(x, y, FROM_CITY) > 5.5 and near(x, y, FROM_ROAD) > 1.9 and all(near(x, y, g) > v * .55 for g, (_, v, _) in zip(FROM_WATER, WATER)) and land(x, y, .4):
                items.append((x, y, .5, reeds(x, y) if rnd.random() < .6 or side < 0 and w < 2 else willow(x, y + .3, .85)))
    # Tents of the steppe beyond the Great Wall
    for x, y in ((31, 4.6), (34.2, 5.6), (57, 4.4), (60.3, 5.4), (82, 5.2), (106, 5)):
        items.append((x, y, 0, yurt(x, y, .85)))
    for x, y in ((37.5, 4.2), (39.3, 5.2), (54, 5.8), (78, 6.4), (86.5, 4.6), (88.4, 5.7), (109.4, 6)):
        items.append((x, y, 0, horse(x, y, .8, rnd.random() < .5)))
    print("camps, paddies, fields, villages, herds, bamboo, trees, stones:", count)
    return [d for _, _, _, d in sorted(items, key=lambda i: i[1])]


DEFS = """<defs><filter id="soft" x="-20%" y="-20%" width="140%" height="140%"><feGaussianBlur stdDeviation=".7"/></filter>
<filter id="wet" x="-20%" y="-20%" width="140%" height="140%"><feGaussianBlur stdDeviation=".16"/></filter>
<radialGradient id="lake"><stop offset="0" stop-color="#a3c1bc"/><stop offset=".7" stop-color="#7ba1a5"/><stop offset="1" stop-color="#5a838c"/></radialGradient>
<linearGradient id="fade" x1="0" x2="1"><stop offset="0" stop-color="#fff"/><stop offset="1" stop-color="#000"/></linearGradient>
""" + "".join('<mask id="mouth%d" maskUnits="userSpaceOnUse" x="0" y="0" width="160" height="100"><rect width="%d" height="100" fill="#fff"/><rect x="%d" width="4" height="100" fill="url(#fade)"/></mask>'
              % (round(p[-1][0]), round(p[-1][0]) - 4, round(p[-1][0]) - 4) for p, _, _ in WATER) + "</defs>"


def render(svg, width, height, view):
    """A see-through picture of an SVG drawing, taken with Edge."""
    folder = tempfile.mkdtemp()
    try:
        page, shot = os.path.join(folder, "page.html"), os.path.join(folder, "shot.png")
        with open(page, "w", encoding="utf-8") as out:
            out.write('<!DOCTYPE html><meta charset="utf-8"><style>html,body{margin:0;background:transparent;overflow:hidden}svg{display:block}</style>'
                      '<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="%s">%s</svg>' % (width, height, view, svg))
        subprocess.run([EDGE, "--headless=new", "--hide-scrollbars", "--disable-gpu", "--default-background-color=00000000", "--force-device-scale-factor=1",
                        "--user-data-dir=" + os.path.join(folder, "profile"), "--window-size=%d,%d" % (width, height), "--screenshot=" + shot,
                        "file:///" + page.replace("\\", "/")], check=True, timeout=100, stderr=subprocess.DEVNULL)
        return Image.open(shot).convert("RGBA").crop((0, 0, width, height))
    finally:
        shutil.rmtree(folder, ignore_errors=True)


# ---- The land ----

def open_sea(small):
    """The sea without the mouth of the painted Yangtze, which runs into it."""
    sea = sea_of(small)
    sea.paste((255, 255, 255, 0), (560, 290, 694, 326))
    return sea


def without_rivers(small):
    """Silk where the painting has its own narrow rivers, which would show beside the new ones."""
    a = np.asarray(small, dtype=np.float32)
    red, blue = a[..., 0], a[..., 2]
    near_course = []
    for (p, _, _), reach in zip(WATER[:2], (20, 17)):
        band = Image.new("L", small.size, 0)
        ImageDraw.Draw(band).line([(x * 10, y * 10) for x, y in p], fill=255, width=reach * 2)
        near_course.append(np.asarray(band) > 0)
    x = np.arange(1600)[None, :].repeat(1000, 0)
    y = np.arange(1000)[:, None].repeat(1600, 1)
    old = (near_course[0] | ((x > 1180) & (x < 1320) & (y > 262) & (y < 336))) & (red - blue > 100) & (red > 150) & (x > 250)
    old |= (near_course[1] | ((x > 1120) & (x < 1412) & (y > 585) & (y < 652))) & (blue - red > -22) & (x > 330) & (x < 1408)
    old &= np.asarray(open_sea(small).split()[3].resize(small.size).filter(ImageFilter.MaxFilter(15))) < 40
    hole = Image.fromarray((old * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(15))
    keep = 1 - np.asarray(hole, dtype=np.float32) / 255
    blur = lambda v: np.asarray(Image.fromarray(np.clip(v, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(14)), dtype=np.float32)
    fill = np.stack([blur(a[..., c] * keep) for c in range(3)], -1) / np.maximum(blur(keep * 255) / 255, .04)[..., None]
    soft = np.asarray(hole.filter(ImageFilter.GaussianBlur(1.5)), dtype=np.float32)[..., None] / 255
    return Image.fromarray(np.clip(a * (1 - soft) + fill * soft, 0, 255).astype(np.uint8))


def painting():
    small = ImageOps.fit(Image.open(os.path.join(SOURCE, "map.png")).convert("RGB"), (1600, 1000), Image.LANCZOS)
    small = without_rivers(small)
    big = small.resize((W, H), Image.LANCZOS)
    big = big.filter(ImageFilter.UnsharpMask(radius=2.4, percent=120, threshold=2)).filter(ImageFilter.UnsharpMask(radius=1, percent=60, threshold=2))
    return small, big


# Hills and pines that stand by themselves in the painting (its own pixels), to use again elsewhere.
HILLS = [(975, 178, 1112, 236), (995, 300, 1080, 342), (1165, 372, 1260, 412), (840, 556, 955, 602), (1185, 660, 1325, 712), (628, 645, 760, 700), (570, 924, 720, 968), (1172, 486, 1340, 572)]


def add_hills(big, land, count):
    """The colour of a hill against the silk around it, laid over the silk somewhere else."""
    a, placed = np.asarray(big, dtype=np.float32), []
    out = a.copy()
    for _ in range(6000):
        if len(placed) == count:
            break
        x0, y0, x1, y1 = rnd.choice(HILLS)
        scale = rnd.uniform(.55, .85)
        w, h = int((x1 - x0) * 2 * scale), int((y1 - y0) * 2 * scale)
        x, y, r = rnd.uniform(8, 135), rnd.uniform(12, 95), w / U / 2
        if not free(x, y, r * .75) or not land(x, y, r * .8) or any(math.hypot(x - p, (y - q) * 1.6) < r + s + 1 for p, q, s in placed):
            continue
        piece = big.crop((x0 * 2, y0 * 2, x1 * 2, y1 * 2)).resize((w, h), Image.LANCZOS)
        if rnd.random() < .5:
            piece = piece.transpose(Image.FLIP_LEFT_RIGHT)
        piece = np.asarray(piece, dtype=np.float32)
        silk = np.percentile(piece.reshape(-1, 3), 85, axis=0)
        edge = Image.new("L", (w, h), 0)
        ImageDraw.Draw(edge).ellipse((w * .05, h * .06, w * .95, h * .97), fill=255)
        edge = np.asarray(edge.filter(ImageFilter.GaussianBlur(h * .11)), dtype=np.float32)[..., None] / 255
        left, top = int(x * U - w / 2), int(y * U - h / 2)
        part = out[top:top + h, left:left + w]
        if part.shape != piece.shape:
            continue
        part *= 1 + (np.clip(piece / silk, 0, 1.12) - 1) * edge
        placed.append((x, y, r))
    print("hills:", len(placed))
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8)), placed


def grain(big):
    """The weave of the silk, so that nothing looks enlarged."""
    r = np.random.RandomState(184)
    fine = r.normal(0, 1, (H, W))
    warp = np.repeat(r.normal(0, 1, (1, W)), H, 0) + np.repeat(r.normal(0, 1, (H, 1)), W, 1)
    cloth = np.asarray(Image.fromarray(np.clip(fine * 40 + 128, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(.8)), dtype=np.float32) - 128
    a = np.asarray(big, dtype=np.float32) * (1 + cloth[..., None] * .0012 + warp[..., None] * .003)
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))


def make_map():
    small, big = painting()
    sea = open_sea(small)
    # Where the painting is busy (mountains, trees, the Wall) or wet, nothing is added.
    a = np.asarray(small.convert("L"), dtype=np.float32)
    lines = np.abs(a - np.asarray(small.convert("L").filter(ImageFilter.GaussianBlur(3)), dtype=np.float32))
    busy = np.asarray(Image.fromarray(np.clip(lines * 12, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(5)).resize((320, 200)), dtype=np.float32)
    wet = np.asarray(sea.split()[3].filter(ImageFilter.MaxFilter(9)).resize((320, 200)), dtype=np.float32)
    blocked = (busy > 46) | (wet > 30)

    def land(x, y, r):
        x0, x1, y0, y1 = int((x - r) * 2), int((x + r) * 2) + 1, int((y - r * .7) * 2), int((y + r * .7) * 2) + 1
        part = blocked[max(0, y0):y1, max(0, x0):x1]
        return part.size > 0 and part.mean() < .1

    big, hills = add_hills(big, land, 26)
    clear = lambda x, y, r: land(x, y, r) and all(math.hypot(x - a, (y - b) * 1.5) > r + s for a, b, s in hills)
    drawn = render(DEFS + "".join(rivers()) + "".join(details(clear)), W, H, "0 0 160 100")
    # Only a little see-through, so that the silk shows in the colours.
    washed = ImageChops.multiply(Image.alpha_composite(big.convert("RGBA"), drawn).convert("RGB"), Image.new("RGB", (W, H), (255, 253, 248)))
    big = Image.blend(Image.alpha_composite(big.convert("RGBA"), drawn).convert("RGB"), washed, .6)
    big = grain(big)
    big.save(os.path.join(TARGET, "map.webp"), quality=76, method=6)
    big.resize((2000, 1250), Image.LANCZOS).save(os.path.join(TARGET, "map-phone.webp"), quality=74, method=6)
    sea.save(os.path.join(TARGET, "map-sea.webp"), quality=60, method=6)


# ---- The clouds ----

def noise(r, w, h, size, rough=.55, octaves=6):
    """Soft noise between 0 and 1, from large shapes down to fine ones."""
    total, weight, out = 0, 1, np.zeros((h, w), dtype=np.float32)
    for _ in range(octaves):
        n = Image.fromarray((r.rand(max(2, int(h / size) + 2), max(2, int(w / size / 1.5) + 2)) * 255).astype(np.uint8))
        out += weight * np.asarray(n.resize((w, h), Image.BICUBIC), dtype=np.float32) / 255
        total, weight, size = total + weight, weight * rough, max(2, size / 2)
    return out / total


def cloud(seed, w=1000, h=440):
    """A bank of cloud: full heads lit from above, a cool shadow beneath, and mist that thins out along both ends."""
    r = np.random.RandomState(seed)
    x, y = np.meshgrid(np.linspace(-1, 1, w), np.linspace(-1, 1, h))
    shape = np.zeros((h, w), dtype=np.float32)
    for _ in range(11):  # the heads
        cx = r.uniform(-.55, .55)
        size = (.16 + .2 * (1 - abs(cx) / .6)) * r.uniform(.8, 1.2)
        cy = .3 - size * 1.1 * r.uniform(.5, 1.25)
        shape = np.maximum(shape, 1 - np.sqrt(((x - cx) / size) ** 2 + ((y - cy) / (size * 1.75)) ** 2) * .8)
    for _ in range(9):  # long low mist
        cx, cy = r.uniform(-.55, .55), r.uniform(.2, .48)
        shape = np.maximum(shape, .62 - np.sqrt(((x - cx) / r.uniform(.35, .5)) ** 2 + ((y - cy) / r.uniform(.12, .22)) ** 2) * .62)
    lumps, wisps = noise(r, w, h, 120), noise(r, w, h, 260, .5, 4)
    d = shape + (lumps - .5) * 1.15 + (wisps - .5) * .35
    flat = np.clip((.62 - y) / .3, 0, 1)
    edge = np.clip(np.minimum((x + 1) / .18, (1 - x) / .18), 0, 1) * np.clip((y + 1) / .12, 0, 1)
    alpha = np.clip((d - .2) / .42, 0, 1)
    alpha = alpha * alpha * (3 - 2 * alpha) * flat * edge
    # Light from the upper left, by how the thickness rises and falls
    thick = np.asarray(Image.fromarray((np.clip(d, 0, 1.2) / 1.2 * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(7)), dtype=np.float32) / 255
    slope = (np.roll(thick, -9, 0) - np.roll(thick, 9, 0)) * 1.5 + (np.roll(thick, -9, 1) - np.roll(thick, 9, 1)) * .6
    light = np.clip(.74 + slope * 1.9 - np.clip(y - .05, 0, 1) * .55, 0, 1)[..., None]
    colour = np.array([168, 186, 188]) * (1 - light) + np.array([255, 251, 240]) * light
    # A breath of ink around the heads, as a painter would
    rim = np.exp(-((alpha - .5) / .16) ** 2)[..., None] * np.clip((.25 - y) / .3, 0, 1)[..., None] * .22
    colour = colour * (1 - rim) + np.array([120, 136, 134]) * rim
    out = np.dstack([colour, alpha * 243])
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA")


def make_clouds():
    for n, seed in enumerate((5, 21, 40), 1):
        cloud(seed).save(os.path.join(TARGET, "cloud-%d.webp" % n), quality=78, method=6)


if __name__ == "__main__":
    with ThreadPoolExecutor() as pool:
        for job in [pool.submit(make_map), pool.submit(make_clouds)]:
            job.result()
    for name in ("map", "map-phone", "map-sea", "cloud-1", "cloud-2", "cloud-3"):
        print(name, os.path.getsize(os.path.join(TARGET, name + ".webp")) // 1024, "KB")
