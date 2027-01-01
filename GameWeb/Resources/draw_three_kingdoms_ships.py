# -*- coding: utf-8 -*-
"""Paints the ships of Three Kingdoms Tycoon, all facing right: python -W ignore -X utf8 Resources/draw_three_kingdoms_ships.py

ship-tower   the tower ship (louchuan): three decks, each behind a battlement with openings for crossbows and spears,
             hides at the sides against fire, flags at the mast and a tiled pavilion for the commander
ship-attack  the covered attack ship (mengchong) of the Red Cliffs: low, closed in and covered with hides, with many oars
ship-cargo   a cargo boat with a cabin of bent matting, bales and jars

The attack ship has no oars in its picture: they are drawn over it (drawBoat in Scripts/gameweb.ts, and TkHorse.razor), so that
they row. Its ports are at 88 + 32 i, 240 and its water line is at 300 in a picture of 480 x 340.
"""
import math
import os
import random
from concurrent.futures import ThreadPoolExecutor

from build_three_kingdoms_map import shoot

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "wwwroot", "img", "three-kingdoms")
INK = "#2c1d10"
rnd = random.Random(208)


def f(v):
    return ("%.1f" % v).rstrip("0").rstrip(".")


def poly(points, fill, width=3, extra=""):
    return '<path d="M%sZ" fill="%s" stroke="%s" stroke-width="%s" %s/>' % (" L".join(f(x) + " " + f(y) for x, y in points), fill, INK, width, extra)


def line(d, stroke=INK, width=2, extra=""):
    return '<path d="%s" fill="none" stroke="%s" stroke-width="%s" %s/>' % (d, stroke, width, extra)


def curve(top, x0, x1, step=6):
    n = max(2, int(abs(x1 - x0) / step))
    return [(x0 + (x1 - x0) * i / n, top(x0 + (x1 - x0) * i / n)) for i in range(n + 1)]


def along(points):
    return "M" + " L".join(f(x) + " " + f(y) for x, y in points)


def battlement(x0, x1, foot, height, color, teeth, openings=True, rim="#c08a3e"):
    """A wall of planks with teeth on top, and a slit for a crossbow below each tooth."""
    wide = (x1 - x0) / (teeth * 2 - 1)
    top = []
    for i in range(teeth * 2 - 1):
        a, up = x0 + i * wide, 0 if i % 2 else 12
        top += [(a, foot(a) - height - up), (a + wide, foot(a + wide) - height - up)]
    out = poly(top + curve(foot, x1, x0), color)
    for k in (.36, .7):
        out += line(along([(x, y - height * k) for x, y in curve(foot, x0, x1)]), width=1.2, extra='opacity=".55"')
    out += line(along([(x, y - height - 1) for x, y in curve(foot, x0, x1)]), rim, 4)
    if openings:
        for i in range(0, teeth * 2 - 1, 2):
            a = x0 + (i + .5) * wide
            out += '<rect x="%s" y="%s" width="%s" height="%s" rx="1.500" fill="#1d120a" stroke="#c08a3e" stroke-width="1.600"/>' % (f(a - wide * .22), f(foot(a) - height * .74), f(wide * .44), f(height * .42))
    return out


def hides(x0, x1, foot, height, each):
    """Hides hung side by side, tied with cord."""
    out, n = "", max(1, round((x1 - x0) / each))
    w = (x1 - x0) / n
    for i in range(n):
        a = x0 + i * w
        y = foot(a + w / 2)
        h = height * rnd.uniform(.92, 1.06)
        color = rnd.choice(["#8d5f3a", "#7c5231", "#9b6c44", "#6e4a2f"])
        out += '<path d="M%s %s L%s %s Q%s %s %s %s Q%s %s %s %s Q%s %s %s %sZ" fill="%s" stroke="%s" stroke-width="2"/>' % (
            f(a + 1), f(y - h), f(a + w - 1), f(y - h), f(a + w - 4), f(y - h * .5), f(a + w), f(y - 3), f(a + w / 2), f(y + 6), f(a), f(y - 2), f(a + 4), f(y - h * .5), f(a + 1), f(y - h), color, INK)
        out += '<path d="M%s %s q%s 5 %s 1 M%s %s q%s 4 %s 0" fill="none" stroke="#d8ae7c" stroke-width="1.300" opacity=".55"/>' % (f(a + w * .25), f(y - h * .62), f(w * .2), f(w * .45), f(a + w * .3), f(y - h * .34), f(w * .2), f(w * .4))
        out += '<circle cx="%s" cy="%s" r="2" fill="#e2c48c"/>' % (f(a + 1), f(y - h + 2))
    return out


def roof(x0, x1, y, height, color="#4f6468"):
    """A tiled roof whose corners turn up."""
    m, r = (x0 + x1) / 2, (x1 - x0) * .2
    out = '<path d="M%s %s Q%s %s %s %s L%s %s Q%s %s %s %s Q%s %s %s %sZ" fill="%s" stroke="%s" stroke-width="3"/>' % (
        f(x0 - 12), f(y - 9), f(x0 + 22), f(y - height * .35), f(m - r), f(y - height), f(m + r), f(y - height), f(x1 - 22), f(y - height * .35), f(x1 + 12), f(y - 9), f(m), f(y + 9), f(x0 - 12), f(y - 9), color, INK)
    for i in range(1, 12):
        t = i / 12
        out += line("M%s %s Q%s %s %s %s" % (f(m - r + 2 * r * t), f(y - height + 2), f(m + (t - .5) * (x1 - x0) * .62), f(y - height * .42), f(x0 + (x1 - x0) * t), f(y - 2)), "#24343a", 1.6, 'opacity=".7"')
    out += line("M%s %s H%s" % (f(m - r - 5), f(y - height), f(m + r + 5)), "#39494d", 7) + line("M%s %s q-3 -9 4 -12 M%s %s q3 -9 -4 -12" % (f(m - r - 5), f(y - height), f(m + r + 5), f(y - height)), "#c9a04e", 4)
    return out


def sail(x, top, foot, back, front, battens):
    """A sail of woven matting, stiffened with bamboo; the edge curves in between the battens."""
    at = [top + (foot - top) * i / battens for i in range(battens + 1)]
    belly = lambda t: math.sin(math.pi * t) * 8
    a = [(x - back * (.72 + .28 * i / battens) - belly(i / battens), y + back * .1) for i, y in enumerate(at)]
    b = [(x + front * (.74 + .26 * i / battens) + belly(i / battens), y - front * .07) for i, y in enumerate(at)]
    d = "M%s %s L%s %s" % (f(a[0][0]), f(a[0][1]), f(b[0][0]), f(b[0][1]))
    for (p, q), (u, v) in zip(b, b[1:]):
        d += " Q%s %s %s %s" % (f((p + u) / 2 - 7), f((q + v) / 2), f(u), f(v))
    d += " L%s %s" % (f(a[-1][0]), f(a[-1][1]))
    for (p, q), (u, v) in zip(a[::-1], a[-2::-1]):
        d += " Q%s %s %s %s" % (f((p + u) / 2 + 7), f((q + v) / 2), f(u), f(v))
    out = '<path d="%sZ" fill="url(#mat)" stroke="%s" stroke-width="3"/>' % (d, INK)
    for i in range(battens):
        for k in (.25, .5, .75):
            p, q = [a[i][j] + (a[i + 1][j] - a[i][j]) * k for j in (0, 1)], [b[i][j] + (b[i + 1][j] - b[i][j]) * k for j in (0, 1)]
            out += line("M%s %s L%s %s" % (f(p[0] + 9), f(p[1]), f(q[0] - 9), f(q[1])), "#a67c3f", 1.2, 'opacity=".55" stroke-dasharray="9 4"')
    for p, q in zip(a, b):
        out += line("M%s %s L%s %s" % (f(p[0] - 3), f(p[1]), f(q[0] + 3), f(q[1])), "#6b4520", 4)
    return out


def flag(x, y, length, color, height=22):
    """A pennant with two tongues, blown forward."""
    return '<path d="M{0} {1} q{2} -9 {3} 0 t{3} -3 l-{4} {5} l{4} {6} q-{2} 6 -{3} 0 t-{3} 1Z" fill="{7}" stroke="{8}" stroke-width="2"/>'.format(
        f(x), f(y), f(length * .25), f(length * .5), f(length * .22), f(height * .45), f(height * .45), color, INK)


def soldier(x, y, spear=True, lean=6):
    out = ""
    if spear:
        out += line("M%s %s L%s %s" % (f(x + 7), f(y + 16), f(x + 7 + lean), f(y - 38)), "#5a3316", 2.6)
        out += '<path d="M%s %s l-3.500 -6 l4 -12 l3.500 12Z" fill="#dfe5e6" stroke="%s" stroke-width="1.200"/>' % (f(x + 7 + lean), f(y - 36), INK)
    out += '<path d="M%s %s q9 -7 18 0 v16 h-18Z" fill="#5d6a72" stroke="%s" stroke-width="1.800"/>' % (f(x - 9), f(y + 4), INK)
    out += '<circle cx="%s" cy="%s" r="6" fill="#e3b384" stroke="%s" stroke-width="1.500"/>' % (f(x + 1), f(y - 2), INK)
    out += '<path d="M%s %s q-1 -11 7 -11 q8 0 7 10 q-7 -3 -14 1Z" fill="#7b8790" stroke="%s" stroke-width="1.500"/>' % (f(x - 6), f(y - 2), INK)
    return out + '<path d="M%s %s q-8 -6 -11 2 q7 -2 11 0Z" fill="#c23b22" stroke="%s" stroke-width=".8"/>' % (f(x), f(y - 12), INK)


def hull(top, x0, x1, water, stern, bow, planks, color="url(#wood)"):
    """Planked sides under the line of the deck. The stern is cut off square, the bow reaches out over the water."""
    deck = curve(top, x0, x1)
    d = along(deck) + " Q%s %s %s %s H%s Q%s %s %s %sZ" % (f(x1 - bow * .45), f(water - 26), f(x1 - bow), f(water), f(x0 + stern), f(x0 + stern * .35), f(water - 16), f(x0), f(top(x0)))
    out = '<path d="%s" fill="%s" stroke="%s" stroke-width="3.500"/>' % (d, color, INK)
    for i in range(1, planks + 1):
        t = i / (planks + 1)
        row = [(x0 + stern * t * .8 + (x1 - bow * t * .86 - x0 - stern * t * .8) * k / 30, 0) for k in range(31)]
        out += line(along([(x, top(x) * (1 - t) + water * t) for x, _ in row]), "#3a2412", 1.8, 'opacity=".75"')
        for x, _ in row[2:-2:3]:
            out += '<circle cx="%s" cy="%s" r="1.300" fill="#2a1a0c" opacity=".7"/>' % (f(x + i * 7 % 13), f(top(x) * (1 - t) + water * t - 5))
    return out


def rudder(x, y, water):
    """The steering oar at the stern."""
    return line("M%s %s L%s %s" % (f(x + 26), f(y - 26), f(x - 14), f(water - 22)), "#5a3316", 6) + poly([(x - 6, water - 44), (x - 26, water - 8), (x - 20, water + 5), (x + 4, water + 1), (x + 8, water - 36)], "#7a4d28", 2.5)


def foam(x0, x1, water):
    """The water laps at the hull."""
    out = '<path d="M%s %s Q%s %s %s %s Q%s %s %s %sZ" fill="#2f5660" opacity=".4"/>' % (f(x0 - 16), f(water), f((x0 + x1) / 2), f(water - 9), f(x1 + 20), f(water - 2), f((x0 + x1) / 2), f(water + 17), f(x0 - 16), f(water))
    x = x0 - 12
    while x < x1 + 14:
        w = rnd.uniform(16, 38)
        out += line("M%s %s q%s %s %s 0" % (f(x), f(water + rnd.uniform(-3, 4)), f(w / 2), f(rnd.uniform(-7, -4)), f(w)), "#f6f4e4", rnd.uniform(2, 3.6), 'opacity=".9"')
        x += w * .8
    return out + line("M%s %s q16 -4 24 -18 M%s %s q20 -2 32 -12" % (f(x1 - 4), f(water), f(x1 + 2), f(water + 5)), "#f6f4e4", 3.4)


def tower():
    w = 520
    deck = lambda x: 404 - ((x - 290) / 290) ** 2 * 20 - max(0, (x - 470) / 130) ** 2 * 22
    flat = lambda y: (lambda x: y)
    out = [rudder(66, 400, w)]
    # Mast and sail stand behind the towers
    out += [line("M404 400 L410 34", "#5a3316", 9), line("M402 400 L408 34", "#a9743d", 2.5)]
    out += [line("M410 52 L150 388 M410 52 L596 352", "#6b4b2a", 1.8), sail(409, 66, 318, 96, 84, 7), flag(410, 24, 92, "#c23b22", 26)]
    out += [hull(deck, 34, 606, w, 62, 108, 4)]
    # Green bow with a watchful eye and gold clouds
    out.append('<path d="M548 %s L606 %s Q560 %s 512 516 Q530 460 548 %sZ" fill="#466b58" stroke="%s" stroke-width="2.500"/>' % (f(deck(548)), f(deck(606)), f(w - 30), f(deck(548)), INK))
    out.append(line("M536 470 C548 452 566 458 562 470 C558 479 547 475 550 468 M530 488 C540 478 552 482 549 490 M560 446 C570 440 580 444 577 452", "#dcb35c", 3.6))
    out.append('<circle cx="566" cy="420" r="11" fill="#f0dfb0" stroke="%s" stroke-width="3"/><circle cx="570" cy="420" r="5" fill="%s"/>' % (INK, INK))
    out += [line("M542 %s L508 514" % f(deck(542)), "#dcb35c", 4), line(along(curve(deck, 34, 606)), "#c08a3e", 5)]
    # Ports and oars
    for i in range(11):
        x = 112 + i * 36
        y = deck(x) + 42
        out.append('<rect x="%s" y="%s" width="13" height="10" rx="2" fill="#1d120a"/>' % (f(x - 6), f(y - 5)))
        out.append(line("M%s %s L%s %s" % (f(x), f(y), f(x - 32), f(w - 8)), INK, 6) + line("M%s %s L%s %s" % (f(x), f(y), f(x - 32), f(w - 8)), "#b98a50", 3.4))
        out.append('<path d="M%s %s l-16 27 q3 7 10 3 l13 -26Z" fill="#a87a45" stroke="%s" stroke-width="1.800"/>' % (f(x - 28), f(w - 18), INK))
    # First deck: battlement, and the men behind it
    for x in (72, 98, 506, 534, 562):
        out.append(soldier(x, deck(x) - 50))
    out.append(battlement(44, 592, deck, 34, "url(#plank)", 15))
    # Second deck, hung with hides
    d1 = flat(352)
    out.append(poly([(122, 352), (128, 296), (474, 296), (480, 352)], "#5f3d20"))
    out.append(hides(126, 476, d1, 46, 30))
    for x in (150, 176, 430, 454):
        out.append(soldier(x, 280))
    out.append(line("M112 300 H488", INK, 10) + line("M112 300 H488", "#b57f3d", 5))
    out.append(battlement(118, 482, flat(300), 26, "url(#plank)", 11))
    # Third deck
    out.append(poly([(196, 274), (200, 226), (404, 226), (408, 274)], "#7a4f2a"))
    for i in range(6):
        out.append('<rect x="%d" y="236" width="20" height="28" rx="2" fill="#24160b" stroke="#c08a3e" stroke-width="2"/>' % (210 + i * 33))
        out.append(line("M%d 236 v28 M%d 250 h20" % (220 + i * 33, 210 + i * 33), "#c08a3e", 1.4))
    out.append(line("M184 228 H420", INK, 9) + line("M184 228 H420", "#b57f3d", 4.5))
    out.append(soldier(206, 206) + soldier(396, 206))
    out.append(battlement(188, 416, flat(228), 20, "url(#plank)", 8, False))
    # The commander's pavilion with a drum
    for x in (238, 272, 330, 364):
        out.append(line("M%d 210 V158" % x, INK, 8) + line("M%d 210 V158" % x, "#a63a26", 5))
    out.append('<ellipse cx="301" cy="188" rx="17" ry="18" fill="#b0452c" stroke="%s" stroke-width="3"/><ellipse cx="301" cy="188" rx="11" ry="12" fill="#ecd6a8" stroke="#dcb35c" stroke-width="2"/>' % INK)
    out.append(line("M228 160 H374", "#dcb35c", 5) + roof(222, 380, 162, 46))
    # Flags at the stern and on the decks
    for x, y, n, c in ((62, 372, 96, "#b98a2e"), (136, 274, 96, "#c23b22"), (204, 208, 84, "#b98a2e"), (584, 340, 76, "#c23b22")):
        out.append(line("M%d %d V%d" % (x, y, y - n), INK, 5) + line("M%d %d V%d" % (x, y, y - n), "#a9743d", 2.5) + flag(x, y - n, 52, c))
    return 660, 570, out + [foam(92, 510, w)]


def attack():
    w = 300
    deck = lambda x: 226 - ((x - 220) / 220) ** 2 * 12 - max(0, (x - 350) / 90) ** 2 * 16
    out = [rudder(48, 222, w), line("M232 200 L236 26", "#5a3316", 8), line("M236 40 L92 212 M236 40 L420 200", "#6b4b2a", 1.8)]
    out += [sail(235, 50, 158, 68, 62, 5), flag(236, 16, 74, "#c23b22"), hull(deck, 28, 440, w, 48, 80, 3)]
    out.append('<path d="M398 %s L440 %s Q408 %s 372 297 Q386 250 398 %sZ" fill="#8e3322" stroke="%s" stroke-width="2.500"/>' % (f(deck(398)), f(deck(440)), f(w - 24), f(deck(398)), INK))
    out.append('<circle cx="402" cy="238" r="8" fill="#f0dfb0" stroke="%s" stroke-width="2.500"/><circle cx="405" cy="238" r="3.500" fill="%s"/>' % (INK, INK))
    # Its closed deck: a back of hides over the rowers, with slits on all sides
    house = lambda x: 216 - max(0, (x - 330) / 60) ** 2 * 5
    out.append('<path d="M62 214 L84 160 Q220 140 352 160 L388 210Z" fill="#5f3d20" stroke="%s" stroke-width="3"/>' % INK)
    out.append(hides(86, 352, flat_top(190), 34, 30) + hides(72, 376, house, 32, 34))
    for i in range(7):
        x = 104 + i * 40
        out.append('<rect x="%d" y="182" width="17" height="11" rx="2" fill="#150c06" stroke="#dcb35c" stroke-width="2"/>' % x)
    out.append(line("M60 216 Q220 228 392 209", "#c08a3e", 5))
    for i in range(9):
        x = 88 + i * 32
        out.append('<rect x="%s" y="%s" width="12" height="9" rx="2" fill="#150c06"/>' % (f(x - 6), f(deck(x) + 18)))
    out.append(soldier(60, 196) + soldier(404, 190, lean=14))
    return 480, 340, out + [foam(72, 364, w)]


def flat_top(y):
    return lambda x: y


def cargo():
    w = 290
    deck = lambda x: 232 - ((x - 190) / 190) ** 2 * 20 - max(0, (x - 300) / 80) ** 2 * 10
    out = [rudder(48, 220, w), line("M262 226 L266 30", "#5a3316", 7), line("M266 42 L60 206 M266 42 L376 202", "#6b4b2a", 1.8)]
    out += [sail(265, 50, 206, 74, 56, 6), flag(266, 20, 50, "#b98a2e", 16), hull(deck, 28, 380, w, 46, 72, 3)]
    out.append(line(along(curve(deck, 28, 380)), "#c08a3e", 5))
    # Cabin of bent bamboo and matting
    out.append('<path d="M76 228 Q76 166 124 164 H176 Q222 166 222 230Z" fill="url(#mat)" stroke="%s" stroke-width="3"/>' % INK)
    for i in range(1, 6):
        out.append(line("M%d 229 Q%d 172 %d 165" % (76 + i * 25, 78 + i * 25, 104 + i * 15), "#7a5424", 2.4))
    for y in (182, 198, 214):
        out.append(line("M%d %d H%d" % (86 - (y - 182) // 4, y, 212 + (y - 182) // 4), "#8f6a32", 1.3, 'stroke-dasharray="8 4" opacity=".8"'))
    # Jars, bales and the man at the rudder
    for x, r in ((236, 13), (256, 12)):
        out.append('<path d="M%s 232 q-7 -12 2 -23 h12 q9 11 2 23Z" fill="%s" stroke="%s" stroke-width="2"/><path d="M%s 209 h12" stroke="#d9c08c" stroke-width="5"/>' % (f(x - 6), "#9a5330", INK, f(x - 5)))
    for x, y in ((284, 212), (308, 210), (296, 196)):
        out.append('<rect x="%d" y="%d" width="25" height="17" rx="6" fill="#d9bd84" stroke="%s" stroke-width="2"/>' % (x, y, INK) + line("M%d %d v17 M%d %d v17" % (x + 8, y, x + 17, y), "#8a6430", 1.8))
    out.append('<path d="M46 220 q3 -24 13 -26 q11 2 13 27Z" fill="#48656c" stroke="%s" stroke-width="2"/><circle cx="60" cy="187" r="7" fill="#e3b384" stroke="%s" stroke-width="1.600"/><path d="M45 186 Q60 168 75 186Z" fill="#d6b46c" stroke="%s" stroke-width="2"/>' % (INK, INK, INK))
    return 410, 330, out + [foam(70, 312, w)]


DEFS = """<defs>
<linearGradient id="wood" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#9a6636"/><stop offset=".6" stop-color="#74481f"/><stop offset="1" stop-color="#4a3222"/></linearGradient>
<linearGradient id="plank" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#b07a42"/><stop offset="1" stop-color="#8a5a2c"/></linearGradient>
<linearGradient id="mat" x1="0" y1="0" x2="1" y2=".4"><stop offset="0" stop-color="#cda865"/><stop offset=".55" stop-color="#ead09a"/><stop offset="1" stop-color="#d4b071"/></linearGradient>
<filter id="hand" x="-5%" y="-5%" width="110%" height="110%"><feTurbulence type="fractalNoise" baseFrequency=".035" numOctaves="2" seed="4" result="n"/><feDisplacementMap in="SourceGraphic" in2="n" scale="4" xChannelSelector="R" yChannelSelector="G" result="d"/>
<feTurbulence type="fractalNoise" baseFrequency=".5" numOctaves="2" seed="9"/><feColorMatrix values="0 0 0 0 .2  0 0 0 0 .13  0 0 0 0 .05  .9 0 0 0 -.33"/><feComposite in2="d" operator="in" result="g"/><feMerge><feMergeNode in="d"/><feMergeNode in="g"/></feMerge></filter></defs>"""


def main():
    def paint(job):
        name, (w, h, parts) = job
        picture = shoot(DEFS + '<g transform="scale(%.6f)"><g filter="url(#hand)" stroke-linejoin="round" stroke-linecap="round">%s</g></g>' % (1 / 30, "".join(parts)), 0, 0, w, h)
        picture.save(os.path.join(OUT, name + ".webp"), quality=88, method=6)
        return name, picture.size

    with ThreadPoolExecutor(3) as pool:
        for done in pool.map(paint, [("ship-tower", tower()), ("ship-attack", attack()), ("ship-cargo", cargo())]):
            print(*done)


if __name__ == "__main__":
    main()
