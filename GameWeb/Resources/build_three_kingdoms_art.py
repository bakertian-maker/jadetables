"""Prepares the 富甲三国 pictures for the site.

Put the pictures (.png, .jpg or .webp) in Art/ThreeKingdoms under the names given in
Three_Kingdoms_Image_Prompts.md, then run this from anywhere:

    python GameWeb/Resources/build_three_kingdoms_art.py

It writes a web-sized .webp of each one (and a small one, and for places a cut-out "-m" one that stands on the map) to
GameWeb/wwwroot/img/three-kingdoms, and lists the names that are missing or not recognised. Needs Pillow.
"""
import io
import os
import re
import sys

from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter, ImageOps

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
SOURCE = os.path.join(ROOT, "Art", "ThreeKingdoms")
TARGET = os.path.join(ROOT, "GameWeb", "wwwroot", "img", "three-kingdoms")
PROMPTS = os.path.join(ROOT, "Three_Kingdoms_Image_Prompts.md")


def sea_of(picture):
    """The sea on the map (everything blue that joins the right-hand edge), as a see-through mask for the moving waves."""
    small = ImageOps.fit(picture, (800, 500), Image.LANCZOS)
    r, g, b = small.split()
    # Silk is far more red than blue; the sea is a soft teal with about as much of both.
    blue = ImageChops.subtract(b, r, 1, 128).filter(ImageFilter.GaussianBlur(1)).point(lambda v: 255 if v > 104 else 0)
    blue = blue.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.MinFilter(5)).filter(ImageFilter.MaxFilter(3))
    # Only what can be reached from the edge, and not up the Yangtze: blue mountains stay dry.
    blue.paste(0, (0, 0, 460, 500))
    for y in range(10, 500, 10):
        if blue.getpixel((798, y)) == 255:
            ImageDraw.floodfill(blue, (798, y), 128)
    mask = blue.point(lambda v: 255 if v == 128 else 0).filter(ImageFilter.GaussianBlur(1.5))
    out = Image.new("RGBA", small.size, (255, 255, 255, 0))
    out.putalpha(mask)
    return out


# Pictures of places, which stand on the map without a frame.
PLACES = ("city-", "pass-", "corner-", "works-", "space-")
# Sky that the outline of the picture closes off (between towers, under branches), as points in it.
MORE_SKY = {
    "city-ye": [(.33, .5), (.33, .42), (.64, .5), (.64, .42)],
    "city-kuaiji": [(x / 50.0, y / 50.0) for x in range(24, 50, 2) for y in range(2, 18, 2)],
    "event-back": [(x / 80.0, y / 80.0) for x in range(80) for y in range(80)],
}
# Walls as pale as the sky behind them, which stay.
KEEP = {"city-xiapi": [(.39, .2), (.61, .2), (.59, .46), (.61, .6), (.36, .6), (.4, .46)]}


def cut_out(picture, name, n=320):
    """A place without its sky and with soft edges, so that it looks painted on the map."""
    small = ImageOps.fit(picture, (n, n), Image.LANCZOS)
    soft = small.filter(ImageFilter.MedianFilter(3))
    px = soft.load()
    keep = Image.new("L", (n, n), 0)
    if name in KEEP:
        ImageDraw.Draw(keep).polygon([(x * n, y * n) for x, y in KEEP[name]], fill=255)
    keep = keep.load()
    plain = not name.startswith(PLACES)  # the two card backs: a thing on plain dark cloth
    cloth = px[4, 4]

    def light(c):
        return (c[0] * 3 + c[1] * 6 + c[2]) / 10.0

    def open_sky(x, y, before):
        p = px[x, y]
        if plain:
            return max(abs(p[i] - cloth[i]) for i in range(3)) < 26
        return y < n * .72 and not keep[x, y] and light(p) > 172 and max(abs(p[i] - before[i]) for i in range(3)) < 10

    starts = [(x, 0) for x in range(n)] + [(x, y) for y in range(n if plain else int(n * .3)) for x in (0, n - 1)]
    starts += [(int(x * n), int(y * n)) for x, y in MORE_SKY.get(name, [])]
    seen, todo = bytearray(n * n), [(x, y, px[x, y]) for x, y in starts]
    while todo:
        x, y, before = todo.pop()
        if not (0 <= x < n and 0 <= y < n) or seen[y * n + x] or not open_sky(x, y, before):
            continue
        seen[y * n + x] = 255
        p = px[x, y]
        todo += [(x + 1, y, p), (x - 1, y, p), (x, y + 1, p), (x, y - 1, p)]
    sky = Image.frombytes("L", (n, n), bytes(seen)).filter(ImageFilter.MaxFilter(3))
    if not plain:
        sky = sky.filter(ImageFilter.MinFilter(3))
    shape = sky.filter(ImageFilter.GaussianBlur(1)).point(lambda v: 255 - v)
    if not plain:
        edge = Image.new("L", (n, n), 0)
        ImageDraw.Draw(edge).rounded_rectangle((n * .07, n * .04, n * .93, n * .91), radius=n * .34, fill=255)
        shape = ImageChops.multiply(shape, edge.filter(ImageFilter.GaussianBlur(n * .04)))
        # A little of the colour of the silk, so that pale mist and water don't glow on the map.
        small = ImageChops.multiply(small, Image.new("RGB", small.size, (252, 244, 226)))
    # A little stronger than the land, so that the places stand out.
    small = ImageEnhance.Contrast(ImageEnhance.Color(small).enhance(1.2)).enhance(1.12)
    out = small.convert("RGBA")
    out.putalpha(shape)
    return out


def main():
    with io.open(PROMPTS, encoding="utf-8") as f:
        names = re.findall(r"^File name: `([\w-]+)`", f.read(), re.M)
    os.makedirs(SOURCE, exist_ok=True)
    os.makedirs(TARGET, exist_ok=True)
    unknown, done = [], 0
    for file in sorted(os.listdir(SOURCE)):
        name, ext = os.path.splitext(file)
        name = name.lower()
        if ext.lower() not in (".png", ".jpg", ".jpeg", ".webp"):
            continue
        if name not in names:
            unknown.append(file)
            continue
        picture = ImageOps.exif_transpose(Image.open(os.path.join(SOURCE, file))).convert("RGB")
        if name == "cover":
            ImageOps.fit(picture, (1600, 900), Image.LANCZOS).save(os.path.join(TARGET, name + ".webp"), quality=80, method=6)
        else:
            ImageOps.fit(picture, (1600, 1000) if name == "map" else (560, 560), Image.LANCZOS).save(os.path.join(TARGET, name + ".webp"), quality=80, method=6)
            if name == "map":
                sea_of(picture).save(os.path.join(TARGET, "map-sea.webp"), quality=60, method=6)
            else:
                # Portraits: the small one is a round token, so it is cut close to the face.
                w, h = picture.size
                s = min(w, h)
                box = (int(w / 2 - s * .32), int(s * .04), int(w / 2 + s * .32), int(s * .68)) if name.startswith("lord-") else None
                small = picture.crop(box) if box else picture
                ImageOps.fit(small, (160, 160), Image.LANCZOS).save(os.path.join(TARGET, name + "-s.webp"), quality=80, method=6)
                if name.startswith(PLACES) or name in ("card-back", "event-back"):
                    cut_out(picture, name).save(os.path.join(TARGET, name + "-m.webp"), quality=80, method=6)
        done += 1
    ready = {f[:-5] for f in os.listdir(TARGET) if f.endswith(".webp")}
    missing = [n for n in names if n not in ready]
    print("%d pictures prepared, %d of %d in place." % (done, len(names) - len(missing), len(names)))
    if missing:
        print("Still missing: " + ", ".join(missing))
    if unknown:
        print("Not recognised (check the file names): " + ", ".join(unknown))


if __name__ == "__main__":
    sys.exit(main())
