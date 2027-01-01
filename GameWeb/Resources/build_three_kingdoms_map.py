# -*- coding: utf-8 -*-
"""Makes the big map of 富甲三国 from the painting in Art/ThreeKingdoms/map.png.

    python GameWeb/Resources/build_three_kingdoms_map.py            (everything)
    python GameWeb/Resources/build_three_kingdoms_map.py --roads    (only the roads; also --land, --clouds)

The painting is enlarged to three times its size and sharpened. Then come more hills and trees taken from the painting itself,
wide rivers and lakes (their courses are in Games/ThreeKingdoms/TkRoute.cs, where the moving water reads them too), and
fields, villages, camps, herds, reeds and mist, all kept clear of the road and the cities. Also draws the clouds,
and the roads: stone slabs on trodden earth, bridges, the plank road, the post road and the landings of the river road.
Writes map.webp, map-phone.webp (smaller), map-roads.webp, map-roads-phone.webp, map-sea.webp and cloud-1 to cloud-3.webp in wwwroot/img/three-kingdoms. Needs Pillow, numpy and Microsoft Edge.
"""
import base64
import io
import math
import os
import random
import re
import shutil
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageOps

from build_three_kingdoms_art import SOURCE, TARGET, sea_of

HERE = os.path.dirname(os.path.abspath(__file__))
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
W, H, U = 4800, 3000, 30  # U: pixels in one unit of the board (160 x 100)
TIMES = W // 1600  # how much larger than the painting
PHONE = (2800, 1750)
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


def sea_lane():
    with io.open(os.path.join(HERE, "..", "Games", "ThreeKingdoms", "TkRoute.cs"), encoding="utf-8") as source:
        text = source.read()
    text = text[text.index("SeaLane ="):]
    return [(float(a), float(b)) for a, b in re.findall(r"\(([\d.]+), ([\d.]+)\)", text[:text.index("];")])]


# The voyage from 会稽 to 北平: 24 points a stretch. The first two stretches and the last two are tracks to the harbours.
LANE = curve(sea_lane())
TRACKS = LANE[:49], LANE[-49:]
SHORT += [(x, y + k) for x, y in TRACKS[0] + TRACKS[1] for k in (-1.6, 0, 1.6)]  # room for villages beside them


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


def springs(points):
    """Whether a river rises in the land, and not in a lake."""
    return all(((points[0][0] - x) / rx) ** 2 + ((points[0][1] - y) / ry) ** 2 > 1.5 for x, y, rx, ry in LAKES)


def ribbon(points, width):
    """The two banks of a river that starts as a brook, never quite even."""
    left, right, a, b, n = [], [], rnd.uniform(0, 9), rnd.uniform(0, 9), len(points)
    first = .03 if springs(points) and near(points[0][0], points[0][1], FROM_CITY) > 2 else .14
    for i, (x, y) in enumerate(points):
        p, q = points[max(0, i - 1)], points[min(n - 1, i + 1)]
        dx, dy = q[0] - p[0], q[1] - p[1]
        d = math.hypot(dx, dy) or 1
        w = width / 2 * min(1, first + i / n * 4) * (1 + (max(0, i / n - .9) * 6 if points[-1][0] > 130 else max(0, i / n - .95) * 7))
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
    for n, ((l, r), w, yellow) in enumerate(shapes):
        out.append(ink(path(between(l, r, .5)), stroke="#a9ab6e", width=w * 1.9, extra='opacity=".45" mask="url(#bank%d)"' % n))
    for x, y, rx, ry in LAKES:
        out.append('<ellipse cx="%s" cy="%s" rx="%s" ry="%s" fill="#a9ab6e" opacity=".6"/>' % (x, y, rx * 1.35, ry * 1.4))
    out.append("</g>")
    lakes = []
    for x, y, rx, ry in LAKES:
        a = rnd.uniform(0, 6)
        lakes.append([(x + rx * math.cos(t) * k, y + ry * math.sin(t) * k) for t, k in ((i / 72 * math.tau, 1 + .1 * math.sin(i / 72 * math.tau * 3 + a) + .06 * math.sin(i / 72 * math.tau * 7 - a)) for i in range(72))])
    # All the banks first, then the side rivers, the lakes and the great rivers, so that they run into each other.
    for n, ((l, r), w, yellow) in enumerate(shapes):
        out += [ink(path(bank), stroke="#5e4118" if yellow else "#3f5a5e", width=.27, extra='mask="url(#bank%d)"' % n) for bank in (l, r)]
    out += [ink(path(k, True), stroke="#3f5a5e", width=.27) for k in lakes]
    side = [n for n, (_, w, _) in enumerate(shapes) if w < 2]
    for n in side + [-1] + [n for n in range(len(shapes)) if n not in side]:
        if n < 0:
            out += [ink(path(k, True), "url(#lake)", "none") for k in lakes]
            continue
        (l, r), w, yellow = shapes[n]
        deep, mid, light = ("#a06c2c", "#b98240", "#cd9f5e") if yellow else ("#56808a", "#6f989f", "#9dbdbb")
        out.append('<g mask="url(#course%d)">' % n)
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

    def scatter(count, r, where, draw, tries=6000):
        """Everything is drawn a fifth smaller than its own size, so the land looks wide."""
        placed, r = 0, r * .8
        for _ in range(tries):
            if placed == count:
                break
            x, y = rnd.uniform(2, 140), rnd.uniform(9, 96)
            if y > 15 and where(x, y) and free(x, y, r) and land(x, y, r) and all(math.hypot(x - a, (y - b) * 1.3) > r + q for a, b, q, _ in items):
                items.append((x, y, r, '<g transform="translate(%s %s) scale(.8)">%s</g>' % (f(x * .2), f(y * .2), draw(x, y))))
                placed += 1
        return placed

    south, north, west = (lambda x, y: y > 58), (lambda x, y: y < 58), (lambda x, y: x < 60)
    count = [
        scatter(7, 2.3, lambda x, y: y > 36, lambda x, y: tents(x, y, .85, rnd.choice(["#a8321f", "#2f5488", "#2f7a4b"]))),
        scatter(26, 1.9, south, lambda x, y: field(x, y, rnd.uniform(.8, 1), True)),
        scatter(30, 1.9, north, lambda x, y: field(x, y, rnd.uniform(.8, 1), False)),
        scatter(24, 1.8, lambda x, y: True, lambda x, y: "".join(hut(x + a, y + b, rnd.uniform(.62, .8), rnd.random() < .5) for a, b in ((-1.3, -.5), (.5, -.9), (1.6, 0), (-.2, .35))) + tree(x - 2, y + .5, .7) + tree(x + 2.6, y - .4, .65)),
        scatter(9, 1.6, lambda x, y: y < 32, lambda x, y: "".join(horse(x + a, y + b, .8, rnd.random() < .4) for a, b in ((-1.4, 0), (.3, -.7), (1.2, .4)))),
        scatter(13, 1.2, lambda x, y: y > 64, lambda x, y: bamboo(x, y + .8, .85)),
        scatter(120, .9, lambda x, y: True, lambda x, y: "".join(tree(x + a, y + b, rnd.uniform(.55, .85)) for a, b in ((-.7, -.1), (.1, -.35), (.7, .2))[:rnd.randint(1, 3)])),
        scatter(50, .7, lambda x, y: True, stones),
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
<filter id="shade" x="-60%" y="-60%" width="220%" height="220%"><feGaussianBlur stdDeviation=".22"/></filter>
<radialGradient id="lake"><stop offset="0" stop-color="#a3c1bc"/><stop offset=".7" stop-color="#7ba1a5"/><stop offset="1" stop-color="#5a838c"/></radialGradient>
</defs>"""


def mouth(points, sea):
    """Where a river reaches the sea, which way it runs there, the number of that point, and how far its water still shows."""
    wet = np.asarray(sea.split()[3].resize((1600, 1000)))
    n = next(i for i, (x, y) in enumerate(points) if wet[int(y * 10), int(x * 10)] > 127)
    (a, b), (c, d) = points[n - 6], points[n]
    far = math.hypot(c - a, d - b)
    return points[n], ((c - a) / far, (d - b) / far), n, 4.2


def plumes(sea):
    """Water of the river that hangs in the sea before its mouth."""
    out = '<g filter="url(#soft)">'
    for p, w, yellow in WATER:
        if p[-1][0] > 130:
            (x, y), (dx, dy), _, _ = mouth(p, sea)
            for far, size, strong in ((1.2, 1, .5), (2.6, 1.25, .35)):
                out += '<ellipse cx="%s" cy="%s" rx="%s" ry="%s" fill="%s" opacity="%s" transform="rotate(%s %s %s)"/>' % (
                    f(x + dx * far), f(y + dy * far), f(1.9 * size), f(w * .62 * size), "#c9a066" if yellow else "#86a9ae", strong, f(math.degrees(math.atan2(dy, dx))), f(x + dx * far), f(y + dy * far))
    return out + "</g>"


def river_masks(sea):
    """Each river comes out of the hills little by little, and its water fades with the depth of the sea it runs into, while the
    banks stop at the shore. For the banks the masks are called bank0, bank1 and so on, for the water course0, course1."""
    def shore(reach, start, end):
        """White on land, black out at sea."""
        wide = Image.new("L", (1000, 700), 0)
        wide.paste(sea.split()[3].resize((800, 500)), (100, 100))
        wide.paste(sea.split()[3].resize((800, 500)).crop((799, 0, 800, 500)).resize((100, 500)), (900, 100))
        deep = np.asarray(wide.filter(ImageFilter.GaussianBlur(reach * 5)).crop((100, 100, 900, 600)), dtype=np.float32) / 255
        t = np.clip((deep - start) / (end - start), 0, 1)
        data = io.BytesIO()
        Image.fromarray(((1 - t * t * (3 - 2 * t)) * 255).astype(np.uint8)).save(data, "PNG")
        return '<image width="160" height="100" preserveAspectRatio="none" href="data:image/png;base64,%s"/>' % base64.b64encode(data.getvalue()).decode()

    out = '<defs><g id="onland">%s</g><g id="tosea">%s</g>' % (shore(.35, .1, .5), shore(1, .5, .95))
    for n, (p, _, _) in enumerate(WATER):
        x, y = p[0]
        xs, ys = [q[0] for q in p], [q[1] for q in p]
        box = f(min(xs) - 6), f(min(ys) - 6), f(max(xs) - min(xs) + 12), f(max(ys) - min(ys) + 12)
        rise = ""
        if springs(p):
            # The river road begins at the quay of a town, which hides most of it.
            r = 2.5 if near(x, y, FROM_CITY) < 2 else 8
            out += '<radialGradient id="rise%d" gradientUnits="userSpaceOnUse" cx="%s" cy="%s" r="%s"><stop offset="0"/><stop offset=".15"/><stop offset=".5" stop-color="#888"/><stop offset="1" stop-color="#fff"/></radialGradient>' % (n, x, y, r)
            rise = '<circle cx="%s" cy="%s" r="%s" fill="url(#rise%d)"/>' % (x, y, r, n)
        fade = ""
        if p[-1][0] > 130:
            (a, b), (c, d), m, long = mouth(p, sea)
            out += '<linearGradient id="out%d" gradientUnits="userSpaceOnUse" x1="%s" y1="%s" x2="%s" y2="%s"><stop offset="0" stop-opacity="0"/><stop offset=".5" stop-opacity=".45"/><stop offset="1"/></linearGradient>' % (
                n, f(a - c * .6), f(b - d * .6), f(a + c * long), f(b + d * long))
            fade = '<rect x="120" width="40" height="100" fill="url(#out%d)"/>' % n
        for name, end in (("bank", "onland"), ("course", "tosea")):
            out += '<mask id="%s%d" maskUnits="userSpaceOnUse" x="%s" y="%s" width="%s" height="%s">%s%s%s</mask>' % (
                name, n, *box, '<use href="#%s"/>' % end if p[-1][0] > 130 else '<rect width="160" height="100" fill="#fff"/>', rise, fade if name == "course" else "")
    return out + "</defs>"


def shoot(svg, left, top, width, height):
    """A see-through picture of one part of a drawing, taken with Edge."""
    folder = tempfile.mkdtemp()
    try:
        page, shot = os.path.join(folder, "page.html"), os.path.join(folder, "shot.png")
        with open(page, "w", encoding="utf-8") as out:
            out.write('<!DOCTYPE html><meta charset="utf-8"><style>html,body{margin:0;background:transparent;overflow:hidden}svg{display:block}</style>'
                      '<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="%s %s %s %s">%s</svg>' % (width, height, left / U, top / U, width / U, height / U, svg))
        subprocess.run([EDGE, "--headless=new", "--hide-scrollbars", "--disable-gpu", "--default-background-color=00000000", "--force-device-scale-factor=1",
                        "--user-data-dir=" + os.path.join(folder, "profile"), "--window-size=%d,%d" % (width, height), "--screenshot=" + shot,
                        "file:///" + page.replace("\\", "/")], check=True, timeout=200, stderr=subprocess.DEVNULL)
        return Image.open(shot).convert("RGBA").crop((0, 0, width, height))
    finally:
        shutil.rmtree(folder, ignore_errors=True)


def render(svg):
    """The whole drawing (board units) at the size of the map, in six parts."""
    w, h = W // 3, H // 2
    spots = [(x * w, y * h) for y in range(2) for x in range(3)]
    out = Image.new("RGBA", (W, H))
    with ThreadPoolExecutor(4) as pool:
        for spot, part in zip(spots, pool.map(lambda at: shoot(svg, at[0], at[1], w, h), spots)):
            out.paste(part, spot)
    return out


def save(big, name, wide, phone):
    """The picture, and the smaller one for phones."""
    with ThreadPoolExecutor(2) as pool:
        for job in (pool.submit(big.save, os.path.join(TARGET, name + ".webp"), method=5, **wide),
                    pool.submit(lambda: big.resize(PHONE, Image.LANCZOS).save(os.path.join(TARGET, name + "-phone.webp"), method=5, **phone))):
            job.result()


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
    old = (near_course[0] | ((x > 1180) & (x < 1320) & (y > 262) & (y < 336))) & (red - blue > 100) & (red > 150) & (x > 205)
    old |= (near_course[1] | ((x > 1120) & (x < 1412) & (y > 585) & (y < 652))) & (blue - red > -22) & (x > 330) & (x < 1408)
    wet = np.asarray(open_sea(small).split()[3].resize(small.size).filter(ImageFilter.MaxFilter(9))) >= 40
    old &= ~wet
    hole = Image.fromarray((old * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(15))
    keep = (1 - np.asarray(hole, dtype=np.float32) / 255) * ~wet  # no colour of the sea on the land
    blur = lambda v: np.asarray(Image.fromarray(np.clip(v, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(14)), dtype=np.float32)
    fill = np.stack([blur(a[..., c] * keep) for c in range(3)], -1) / np.maximum(blur(keep * 255) / 255, .04)[..., None]
    soft = np.asarray(hole.filter(ImageFilter.GaussianBlur(1.5)), dtype=np.float32)[..., None] / 255 * ~wet[..., None]
    # What is left of its golden delta right at the shore, without touching the line of the coast
    gold = (x > 1180) & (x < 1350) & (y > 255) & (y < 345) & (red - blue > 75) & (red > 165)
    soft = np.maximum(soft, np.asarray(Image.fromarray((gold * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.GaussianBlur(.7)), dtype=np.float32)[..., None] / 255)
    return Image.fromarray(np.clip(a * (1 - soft) + fill * soft, 0, 255).astype(np.uint8))


def painting():
    small = ImageOps.fit(Image.open(os.path.join(SOURCE, "map.png")).convert("RGB"), (1600, 1000), Image.LANCZOS)
    small = without_rivers(small)
    big = small.resize((W, H), Image.LANCZOS)
    # Sharper, but never lighter or darker than what is around in the painting: that would put a pale rim on every stroke.
    light, dark = (small.filter(around(3)).resize((W, H), Image.BILINEAR) for around in (ImageFilter.MaxFilter, ImageFilter.MinFilter))
    for radius, percent in ((4, 190), (2, 130)):
        big = ImageChops.lighter(ImageChops.darker(big.filter(ImageFilter.UnsharpMask(radius=radius, percent=percent, threshold=1)), light), dark)
    return small, big


# Hills and pines that stand by themselves in the painting (its own pixels), to use again elsewhere.
HILLS = [(975, 178, 1112, 236), (995, 300, 1080, 342), (1165, 372, 1260, 412), (840, 556, 955, 602), (1185, 660, 1325, 712), (628, 645, 760, 700), (570, 924, 720, 968), (1172, 486, 1340, 572)]


# Hills to rise from, for the rivers whose springs lie in open land: where, which one and how large.
SPRING_HILLS = [(22.6, 22.2, 3, .62), (92.6, 48.6, 5, .5)]


def add_hills(big, land, count):
    """The colour of a hill against the silk around it, laid over the silk somewhere else."""
    a, placed = np.asarray(big, dtype=np.float32), []
    out = a.copy()
    for turn in range(6000):
        if len(placed) == count:
            break
        fixed = SPRING_HILLS[turn] if turn < len(SPRING_HILLS) else None
        x0, y0, x1, y1 = HILLS[fixed[2]] if fixed else rnd.choice(HILLS)
        scale = fixed[3] if fixed else rnd.uniform(.45, .78)
        w, h = int((x1 - x0) * TIMES * scale), int((y1 - y0) * TIMES * scale)
        x, y, r = (fixed[0], fixed[1], w / U / 2) if fixed else (rnd.uniform(8, 135), rnd.uniform(12, 95), w / U / 2)
        if not fixed and (not free(x, y, r * .75) or not land(x, y, r * .8) or any(math.hypot(x - p, (y - q) * 1.6) < r + s + 1 for p, q, s in placed)):
            continue
        piece = big.crop((x0 * TIMES, y0 * TIMES, x1 * TIMES, y1 * TIMES)).resize((w, h), Image.LANCZOS)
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

    big, hills = add_hills(big, land, 34)
    clear = lambda x, y, r: land(x, y, r) and all(math.hypot(x - a, (y - b) * 1.5) > r + s for a, b, s in hills)
    drawn = render(DEFS + river_masks(sea) + plumes(sea) + "".join(rivers()) + "".join(details(clear)))
    # Only a little see-through, so that the silk shows in the colours.
    washed = ImageChops.multiply(Image.alpha_composite(big.convert("RGBA"), drawn).convert("RGB"), Image.new("RGB", (W, H), (255, 253, 248)))
    big = Image.blend(Image.alpha_composite(big.convert("RGBA"), drawn).convert("RGB"), washed, .6)
    big = grain(big)
    save(big, "map", dict(quality=70), dict(quality=68))
    sea.save(os.path.join(TARGET, "map-sea.webp"), quality=60, method=6)


# ---- The roads ----

def resample(points, step):
    """Points at even distances along a line, each with the direction of the line there."""
    out, left = [], 0.0
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        d = math.hypot(x1 - x0, y1 - y0)
        if not d:
            continue
        at = left
        while at < d:
            out.append((x0 + (x1 - x0) * at / d, y0 + (y1 - y0) * at / d, (x1 - x0) / d, (y1 - y0) / d))
            at += step
        left = at - d
    return out


def beside(p, off, along=0.0):
    """A point next to the line: off to its right, along further on."""
    x, y, dx, dy = p
    return x - dy * off + dx * along, y + dx * off + dy * along


def crossings():
    """Where the main road crosses a river: the middle, the direction of the road and how long a bridge has to be."""
    found, road = [], ROAD + ROAD[:1]
    for water, w, _ in WATER:
        for a, b in zip(road, road[1:]):
            for c, d in zip(water[::3], water[3::3]):
                rx, ry, wx, wy = b[0] - a[0], b[1] - a[1], d[0] - c[0], d[1] - c[1]
                cross = rx * wy - ry * wx
                if not cross:
                    continue
                t, u = ((c[0] - a[0]) * wy - (c[1] - a[1]) * wx) / cross, ((c[0] - a[0]) * ry - (c[1] - a[1]) * rx) / cross
                if 0 <= t < 1 and 0 <= u < 1:
                    long = math.hypot(rx, ry)
                    slant = abs(cross) / long / math.hypot(wx, wy)
                    found.append((a[0] + rx * t, a[1] + ry * t, rx / long, ry / long, min(7, w / max(.4, slant) + 1.5)))
    return found


def verge(line, width, colour, opacity, blur=True):
    """Trodden earth with a ragged edge."""
    a, b = rnd.uniform(0, 9), rnd.uniform(0, 9)
    l = [beside(p, -width / 2 * (1 + .1 * math.sin(i * .5 + a) + rnd.uniform(-.1, .1))) for i, p in enumerate(line)]
    r = [beside(p, width / 2 * (1 + .1 * math.sin(i * .43 + b) + rnd.uniform(-.1, .1))) for i, p in enumerate(line)]
    return ink(path(l + r[::-1], True), colour, "none", extra='opacity="%s" %s' % (f(opacity), 'filter="url(#wet)"' if blur else ""))


def tuft(x, y):
    return "".join(ink("M%s %sl%s %s" % (f(x + rnd.uniform(-.14, .14)), f(y), f(rnd.uniform(-.14, .14)), f(-rnd.uniform(.16, .36))), stroke=rnd.choice(["#6f8a4a", "#8a9a52", "#5d7a48"]), width=.05) for _ in range(5))


def specks(line, width, count):
    """Pebbles and hollows in the earth."""
    out = ""
    for _ in range(count):
        x, y = beside(rnd.choice(line), rnd.uniform(-width / 2, width / 2))
        out += '<ellipse cx="%s" cy="%s" rx="%s" ry="%s" fill="%s" opacity="%s"/>' % (f(x), f(y), f(rnd.uniform(.03, .11)), f(rnd.uniform(.02, .06)), rnd.choice(["#6f4d28", "#d9bd88", "#8a6337"]), f(rnd.uniform(.4, .8)))
    return out


SLABS = ["#cdbb94", "#c2ad84", "#d7c7a2", "#b59f79", "#c6b591", "#aa9776", "#bcae92"]


def paved(line, step, width, lanes, bridges):
    """Worn stone slabs laid across the road in rows, no two alike, some of them gone."""
    out, gap = [], .035
    for i in range(0, len(line) - 1):
        p = line[i]
        if any(math.hypot(p[0] - x, p[1] - y) < n / 2 for x, y, _, _, n in bridges):
            continue
        # Joints never in line with those of the row before
        cuts = [-width / 2 + rnd.uniform(-.14, .05)] + [(-.5 + (k + (.28 if i % 2 else -.1)) / lanes) * width + rnd.uniform(-.05, .05) for k in range(1, lanes)] + [width / 2 + rnd.uniform(-.05, .14)]
        for k, (a, b) in enumerate(zip(cuts, cuts[1:])):
            outer = k in (0, lanes - 1)
            if rnd.random() < (.13 if outer else .035):
                continue
            z = lambda: rnd.uniform(-.03, .03)
            q = [beside(p, a + gap + z(), gap + z()), beside(p, b - gap + z(), gap + z()), beside(line[i + 1], b - gap + z(), -gap + z()), beside(line[i + 1], a + gap + z(), -gap + z())]
            out.append(ink(path(q, True), rnd.choice(SLABS), "#6a5233", .05))
            if rnd.random() < .16:  # a crack
                out.append(ink(path([((q[0][0] + q[1][0]) / 2, (q[0][1] + q[1][1]) / 2), ((q[2][0] + q[3][0]) / 2 + z() * 3, (q[2][1] + q[3][1]) / 2)]), stroke="#7c6340", width=.035))
    # The tracks of a thousand years of carts
    for side in (-.27, .27):
        out.append(ink(path([beside(p, side * width + .03 * math.sin(i * .7)) for i, p in enumerate(line)]), stroke="#6b4c29", width=.17, extra='opacity=".26" filter="url(#wet)"'))
    return "".join(out)


def planks(line, width, colours, size):
    """Boards laid across, of uneven length."""
    out = ""
    for p in line:
        a, b, t = -width / 2 - rnd.uniform(0, .13), width / 2 + rnd.uniform(0, .13), rnd.uniform(-.03, .03)
        out += ink(path([beside(p, a, -size / 2 + t), beside(p, b, -size / 2 - t), beside(p, b, size / 2 - t), beside(p, a, size / 2 + t)], True), rnd.choice(colours), "#402511", .05)
        out += ink(path([beside(p, a + .15, rnd.uniform(-.05, .05)), beside(p, b - .2, rnd.uniform(-.05, .05))]), stroke="#5d391b", width=.025, extra='opacity=".6"')
    return out


def rail(line, off, every, lift=.42):
    """A handrail on posts."""
    top = [(x, y - lift) for x, y in (beside(p, off) for p in line)]
    out = "".join(ink(path([beside(line[i], off), top[i]]), stroke="#4a2813", width=.13) for i in range(0, len(line), every))
    return out + ink(path(top), stroke="#4a2813", width=.15) + ink(path(top), stroke="#a9603a", width=.07)


WOOD = ["#a9743f", "#9a6636", "#b98550", "#8a5a30", "#a67847", "#c0925d"]


def bridge(x, y, dx, dy, long):
    line = [(x + dx * s, y + dy * s, dx, dy) for s in (i * .3 - long / 2 for i in range(int(long / .3) + 1))]
    ends = [beside(line[0], 0), beside(line[-1], 0)]
    upper, lower = (-1.02, 1.02) if dx >= 0 else (1.02, -1.02)
    return ink(path([(a, b + .5) for a, b in (beside(line[0], -1), beside(line[-1], -1), beside(line[-1], 1), beside(line[0], 1))], True), "#1f3036", "none", extra='opacity=".42" filter="url(#shade)"') + rail(line, upper, 3) \
        + ink(path(ends), stroke="#4a2813", width=2.25, extra='style="stroke-linecap:butt"') + planks(line, 1.95, WOOD, .27) + rail(line, lower, 3)


def short(n, bend, step):
    """A shortcut as a line that isn't quite straight: the riders still go straight from end to end, so it never strays far."""
    (x0, y0), (x1, y1) = (POINTS[k] for k in SHORTCUTS[n])
    d = math.hypot(x1 - x0, y1 - y0)
    p = [(x0 + (x1 - x0) * t - (y1 - y0) / d * bend(t), y0 + (y1 - y0) * t + (x1 - x0) / d * bend(t)) for t in (i / 200 for i in range(201))]
    return resample(p, step)


def plank_road():
    """陈仓栈道: boards on beams let into the cliff, over the drop, with a rail on the outside."""
    line = short(0, lambda t: .75 * math.sin(t * 15) * math.sin(t * math.pi), .34)
    out, down = [], -1  # the drop is on the left of somebody going down to Hanzhong, which is the right-hand side of the picture
    # The rock face below: dark at the boards, with the brush strokes of a cliff
    for w, o in ((3.6, .3), (2.4, .4)):
        out.append(ink(path([beside(p, down * 1.3) for p in line]), stroke="#4d5b46", width=w, extra='opacity="%s" filter="url(#soft)"' % o))
    for p in line[::1]:
        for _ in range(2):
            a = beside(p, down * rnd.uniform(.7, 2.2), rnd.uniform(-.2, .2))
            out.append(ink("M%s %sq%s %s %s %s" % (f(a[0]), f(a[1]), f(rnd.uniform(.05, .3)), f(rnd.uniform(.1, .4)), f(rnd.uniform(-.1, .35)), f(rnd.uniform(.5, 1.1))), stroke=rnd.choice(["#3d4636", "#5a6a50", "#8b9a78", "#2f372b"]), width=rnd.uniform(.05, .11), extra='opacity=".75"'))
    # Props from the rock up to the outer edge
    for p in line[2::4]:
        outer = beside(p, down * .78)
        foot = (outer[0] + .15, outer[1] + 1.35)
        wall = beside(p, down * 1.25, .35)
        out.append(ink(path([outer, foot]), stroke="#2e1a0c", width=.2) + ink(path([outer, foot]), stroke="#7d5029", width=.1))
        out.append(ink(path([beside(p, 0), (wall[0], wall[1] + .55)]), stroke="#2e1a0c", width=.17))
    out.append(ink(path([(beside(p, 0)[0] + .12, beside(p, 0)[1] + .3) for p in line]), stroke="#22180d", width=1.6, extra='opacity=".45" filter="url(#wet)"'))
    out.append(planks(line, 1.35, WOOD, .3))
    out.append(rail(line, down * .68, 4, .5))
    return "".join(out)


def post_road():
    """中原驿道: a broad earth track between rows of trees, with mounds that count the miles and an inn for the couriers' horses."""
    line = short(2, lambda t: .7 * math.sin(t * math.pi * 2), .3)
    out = [verge(line, 2.5, "#a58350", .5), verge(line, 1.75, "#b8925b", .95), verge(line, 1.05, "#d0ae76", .8), specks(line, 1.6, 200)]
    for side in (-.42, .42):  # ruts
        out.append(ink(path([beside(p, side + .05 * math.sin(i * .35 + side)) for i, p in enumerate(line)]), stroke="#795430", width=.15, extra='opacity=".75"'))
        out.append(ink(path([beside(p, side + .1 + .05 * math.sin(i * .35 + side)) for i, p in enumerate(line)]), stroke="#e5cb98", width=.06, extra='opacity=".8"'))
    for i in range(0, len(line), 2):
        out.append(tuft(*beside(line[i], rnd.choice([-1, 1]) * rnd.uniform(.9, 1.2))))
    things, n = [], len(line)
    for i in range(int(n * .24), int(n * .78), 7):
        for side in (-1, 1):
            x, y = beside(line[min(n - 1, i + (3 if side > 0 else 0))], side * 1.65)
            things.append((y, willow(x, y + .2, .68) if rnd.random() < .5 else tree(x, y + .2, .72)))
    x, y = beside(line[n // 2 + 2], -3.1)
    things.append((y, hut(x, y, .95, False) + ink("M%s %sv-2.1" % (f(x + 1.3), f(y)), width=.08) + ink("M%s %sh.75v.5h-.75z" % (f(x + 1.3), f(y - 2.1)), "#a8321f", width=.04)))
    for t in (.36, .66):
        x, y = beside(line[int(n * t)], 1.25)
        things.append((y + .1, ink("M%s %sq.05 -.62 .36 -.62t.36 .62z" % (f(x - .36), f(y)), "#a98a58", width=.06) + ink("M%s %sv-.5h.2v.5z" % (f(x - .1), f(y - .5)), "#d9cfb4", width=.045)))
    return "".join(out) + "".join(d for _, d in sorted(things))


def landing(x, y, side):
    """A jetty on the river road, with a lantern and a moored boat."""
    line = [(x + side * .28 * i, y, side, 0) for i in range(8)]
    out = "".join(ink("M%s %sv.75" % (f(p[0]), f(p[1] + .3)), stroke="#3a2110", width=.13) for p in line[::3])
    out += planks(line, .85, WOOD, .26) + ink("M%s %sv-1.7" % (f(line[-1][0]), f(y - .3)), width=.11)
    return out + '<ellipse cx="%s" cy="%s" rx=".26" ry=".32" fill="#c8432b" stroke="%s" stroke-width=".05"/>' % (f(line[-1][0]), f(y - 1.75), INK)


def voyage():
    """东海航路: a track to each harbour, a jetty with a shed and a flag, and a row of strokes that shows the way over the sea."""
    out = []
    for track in TRACKS:
        line = resample(track, .3)
        out += [verge(line, 2.3, "#a58350", .5), verge(line, 1.55, "#b8925b", .95), verge(line, .95, "#d0ae76", .8), specks(line, 1.4, 60)]
        for side in (-.36, .36):
            out.append(ink(path([beside(p, side + .05 * math.sin(i * .35 + side)) for i, p in enumerate(line)]), stroke="#795430", width=.13, extra='opacity=".7"'))
        for p in line[1::3]:
            out.append(tuft(*beside(p, rnd.choice([-1, 1]) * rnd.uniform(.8, 1.1))))
    sea = resample(LANE[48:-48], .2)[18:-16]
    for i in range(0, len(sea) - 6, 11):
        bit = path([p[:2] for p in sea[i:i + 6]])
        out.append(ink(bit, stroke="#2c4a50", width=.5, extra='opacity=".4"') + ink(bit, stroke="#f6ecc8", width=.3, extra='opacity=".92"'))
    for (x, y), flip in ((TRACKS[0][-1], False), (TRACKS[1][0], True)):
        out.append(landing(x - .2, y, 1))
        out.append(hut(x - 1.9, y - 1.5, 1, flip) + ink("M%s %sv-2.6" % (f(x - .4), f(y - .9)), width=.09) + ink("M%s %sh1.1l-.3 .3l.3 .3h-1.1z" % (f(x - .4), f(y - 3.5)), "#a8321f", width=.05))
    return "".join(out)


def make_roads():
    """Lies over the moving water, so it is a picture of its own."""
    global rnd
    rnd = random.Random(220)
    step, bridges = .47, crossings()
    line = resample(ROAD + ROAD[:1], step)
    out = [verge(line, 3.1, "#a8875a", .45), verge(line, 2.55, "#97703f", .9), verge(line, 2.2, "#ab8451", .9), specks(line, 2.5, 1500)]
    for i in range(0, len(line), 2):
        if not any(math.hypot(line[i][0] - x, line[i][1] - y) < n / 2 + .5 for x, y, _, _, n in bridges):
            out.append(tuft(*beside(line[i], rnd.choice([-1, 1]) * rnd.uniform(1.1, 1.45))))
    out.append(paved(line, step, 1.75, 4, bridges))
    drawn = [post_road(), "".join(out), plank_road(), landing(68.6, 75.3, 1), landing(83.4, 73.2, -1), voyage()] + [bridge(*b) for b in bridges]
    print("bridges:", len(bridges))
    big = render(DEFS + "".join(drawn))
    save(big, "map-roads", dict(quality=66, alpha_quality=60), dict(quality=62, alpha_quality=50))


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


def make_banner():
    """The strip for the home page (TkHomeBanner.razor): the Great Wall and the road below it. Needs the finished map."""
    land, roads = (Image.open(os.path.join(TARGET, name + ".webp")).convert("RGBA") for name in ("map", "map-roads"))
    strip = Image.alpha_composite(land, roads).convert("RGB").crop((700, 90, 4060, 594))
    strip.resize((1600, 240), Image.LANCZOS).save(os.path.join(TARGET, "banner.webp"), quality=74, method=6)


PARTS = {"--roads": make_roads, "--land": make_map, "--clouds": make_clouds}

if __name__ == "__main__":
    asked = [p for p in PARTS if p in sys.argv]
    if len(asked) == 1:
        PARTS[asked[0]]()
    else:  # each part in a process of its own, all at once
        runs = [subprocess.Popen([sys.executable, os.path.abspath(__file__), p]) for p in asked or PARTS]
        if any([run.wait() for run in runs]):
            sys.exit("Something went wrong.")
        make_banner()
        for name in ("map", "map-phone", "map-roads", "map-roads-phone", "map-sea", "cloud-1", "cloud-2", "cloud-3"):
            print(name, os.path.getsize(os.path.join(TARGET, name + ".webp")) // 1024, "KB")
