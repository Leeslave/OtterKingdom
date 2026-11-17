"""Draw the title screen (시작화면) into Assets/Art/Title as three layers on one 1080x1920 canvas.

    python Tools/TitleArt/build.py              # write Title_Background / Title_Otters / Title_Logo
    python Tools/TitleArt/build.py --preview p.png   # also the three layers flattened, with "Touch To Start"

Everything comes from the game's own art, like the story cuts (Tools/StoryCuts):
sky/clouds/islands from FishingRework, ground = Plaza_WorldMap.jpg seen in perspective,
castle/buildings/props from Settlement and Plaza, otters = the plaza rigs drawn by StoryCuts/rig.py.
The logo is the game font (Cafe24 Ssurround) with the rig outline colour (#320a00).
TitleSceneSetup stacks the layers; "Touch To Start" sits 24% up from the bottom, so that band stays clear.
"""
import argparse
import math
import os
import pathlib
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

HERE = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "StoryCuts"))
import rig  # noqa: E402  (StoryCuts/rig.py: QuarterRigView pose as a still picture)

ROOT = rig.ROOT
ART = ROOT / "Assets/Art"
OUT = ART / "Title"
FONT = ROOT / "Assets/Fonts/Cafe24Ssurround-v2.0.otf"

W, H = 1080, 1920
OUTLINE = (50, 10, 0, 255)
CREAM = (255, 247, 226, 255)
TOUCH_Y = H * (1 - .24)          # TitleSceneSetup.TouchTextCenterFromBottom

HORIZON = 760                    # sea meets sky
HILL_TOP = 830                   # ground edge at the centre (sides dip lower)
HILL_SIDE = 945

_images = {}


def img(path):
    if path not in _images:
        base = ROOT / "Assets" if path.startswith("Resources/") else ART
        _images[path] = Image.open(base / path).convert("RGBA")
    return _images[path]


def fit(image, height=None, width=None):
    k = height / image.height if height else width / image.width
    return image.resize((max(1, round(image.width * k)), max(1, round(image.height * k))), Image.LANCZOS)


def put(canvas, image, x, y, anchor=(.5, 1.0), alpha=1.0, angle=0.0, flip=False):
    if flip:
        image = image.transpose(Image.FLIP_LEFT_RIGHT)
    if angle:
        image = image.rotate(angle, resample=Image.BICUBIC, expand=True)
    if alpha < 1:
        image = image.copy()
        image.putalpha(image.getchannel("A").point(lambda a: int(a * alpha)))
    canvas.alpha_composite(image, (round(x - image.width * anchor[0]), round(y - image.height * anchor[1])))


def shadow(canvas, x, y, width, alpha=.5):
    a = img("Settlement/FX_Shadow.png").getchannel("A").resize((round(width), round(width * .3)), Image.LANCZOS)
    s = Image.new("RGBA", a.size, (70, 45, 20, 0))
    s.putalpha(a.point(lambda v: int(v * alpha * .6)))
    put(canvas, s, x, y, (.5, .5))


def prop(canvas, path, x, y, height, flip=False, shade=0.0, **kw):
    image = fit(img(path), height)
    if shade:
        shadow(canvas, x, y - image.height * .02, image.width * shade)
    put(canvas, image, x, y, flip=flip, **kw)


def vgradient(size, stops):
    """Vertical gradient image; stops = [(t 0..1, (r, g, b[, a]))]."""
    w, h = size
    col = Image.new("RGBA", (1, h))
    px = col.load()
    stops = [(t, c if len(c) == 4 else c + (255,)) for t, c in stops]
    for y in range(h):
        t = y / max(1, h - 1)
        for (t0, c0), (t1, c1) in zip(stops, stops[1:]):
            if t0 <= t <= t1:
                k = (t - t0) / max(1e-6, t1 - t0)
                px[0, y] = tuple(round(a + (b - a) * k) for a, b in zip(c0, c1))
                break
    return col.resize((w, h))


def hill_y(x):
    u = (x - W / 2) / (W / 2)
    return HILL_TOP + (HILL_SIDE - HILL_TOP) * (u * u) ** .8


# --- background ----------------------------------------------------------------------------------
def perspective_coeffs(dst, src):
    """PIL PERSPECTIVE coefficients mapping output quad `dst` to input quad `src`."""
    rows = []
    for (x, y), (u, v) in zip(dst, src):
        rows.append([x, y, 1, 0, 0, 0, -u * x, -u * y, u])
        rows.append([0, 0, 0, x, y, 1, -v * x, -v * y, v])
    # 8x8 solve (Gauss-Jordan)
    n = 8
    m = [r[:] for r in rows]
    for i in range(n):
        p = max(range(i, n), key=lambda r: abs(m[r][i]))
        m[i], m[p] = m[p], m[i]
        for r in range(n):
            if r != i:
                f = m[r][i] / m[i][i]
                m[r] = [a - f * b for a, b in zip(m[r], m[i])]
    return [m[i][8] / m[i][i] for i in range(n)]


def ground():
    """The plaza world map tipped back: far rows squeezed toward the hill top."""
    world = Image.open(ART / "Plaza/Plaza_WorldMap.jpg").convert("RGB")
    cx, cy = 1880, 1700                        # just south of the plaza clearing
    top, bottom = HILL_TOP - 40, H
    src = [(cx - 1500, cy - 1250), (cx + 1500, cy - 1250), (cx + 520, cy + 520), (cx - 520, cy + 520)]
    dst = [(0, top), (W, top), (W, bottom), (0, bottom)]
    layer = world.transform((W, H), Image.PERSPECTIVE, perspective_coeffs(dst, src), Image.BICUBIC)
    layer = layer.convert("RGBA")
    # haze toward the far edge so the hill sits back against the sky
    haze = vgradient((W, H), [(0, (214, 236, 236, 0)), (top / H, (214, 236, 236, 150)),
                              ((top + 260) / H, (214, 236, 236, 0)), (1, (214, 236, 236, 0))])
    layer.alpha_composite(haze)
    mask = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(mask)
    pts = [(x, hill_y(x)) for x in range(0, W + 1, 6)]
    d.polygon(pts + [(W, H), (0, H)], fill=255)
    layer.putalpha(mask)
    return layer, pts


def sky(canvas):
    canvas.alpha_composite(vgradient((W, HORIZON + 40), [(0, (104, 178, 238)), (.55, (156, 210, 244)),
                                                          (1, (246, 236, 214))]), (0, 0))
    # sun glow and soft beams behind the castle
    glow = fit(img("Settlement/FX_GlowSoft.png"), 900)
    tint = Image.new("RGBA", glow.size, (255, 240, 196, 0))
    tint.putalpha(glow.getchannel("A").point(lambda a: int(a * .75)))
    put(canvas, tint, W / 2, 620, (.5, .5))
    beams = fit(img("Settlement/FX_Sunbeams.png"), 1100)
    put(canvas, beams, W / 2 + 40, 140, (.5, .5), alpha=.35, angle=180)

    cloud = img("FishingRework/World/CLOUD.png")
    for x, y, w, a in ((90, 560, 360, .95), (1000, 520, 420, .95), (300, 700, 300, .85), (820, 690, 330, .85),
                       (980, 330, 250, .55), (60, 280, 220, .5)):
        c = fit(cloud, width=w)
        put(canvas, c, x, y, (.5, .5), alpha=a)


def sea(canvas):
    water = vgradient((W, 220), [(0, (104, 206, 222)), (1, (64, 168, 204))])
    canvas.alpha_composite(water, (0, HORIZON))
    island = img("FishingRework/World/ISLAND.png")
    put(canvas, fit(island, width=760), 120, HORIZON + 6, (.5, 1), alpha=.9)
    put(canvas, fit(island, width=620), 990, HORIZON + 6, (.5, 1), alpha=.8, flip=True)
    d = ImageDraw.Draw(canvas)
    r = random.Random(7)
    for _ in range(26):   # little sparkles on the water
        x = r.uniform(0, W)
        y = r.uniform(HORIZON + 14, HORIZON + 170)
        L = r.uniform(14, 34)
        d.line((x - L / 2, y, x + L / 2, y), fill=(236, 252, 252, 200), width=3)


def village(canvas):
    """Castle on the hill with the town around it, back to front (painter's order by base y)."""
    items = [
        # path, x, base y, height, flip, shadow
        ("Plaza/Props/Prop_Tree.png", 210, 905, 250, False, 0),
        ("Plaza/Props/Prop_Tree.png", 880, 905, 240, True, 0),
        ("Settlement/Prop_Castle.png", 540, 905, 440, False, .9),
        ("Settlement/Prop_TownHall.png", 205, 1005, 250, False, .9),
        ("Settlement/Building_Shop.png", 880, 1010, 235, True, .9),
        ("Settlement/Prop_AppleTree_0.png", 42, 1060, 300, False, 0),
        ("Settlement/Prop_AppleTree_1.png", 1050, 1065, 290, True, 0),
        ("Plaza/Props/Prop_House_Blue.png", 372, 955, 120, False, .9),
        ("Plaza/Props/Prop_House_Red.png", 712, 958, 116, True, .9),
        ("Plaza/Props/Prop_Bush.png", 300, 1035, 80, False, 0),
        ("Plaza/Props/Prop_Bush.png", 790, 1040, 78, True, 0),
        ("Plaza/Props/Prop_Fence_Rising.png", 110, 1150, 120, False, 0),
        ("Plaza/Props/Prop_Fence_Rising.png", 975, 1150, 120, True, 0),
    ]
    for path, x, y, h, flip, sh in sorted(items, key=lambda i: i[2]):
        prop(canvas, path, x, y, h, flip=flip, shade=sh)


def foreground(canvas):
    for path, x, y, h, flip in (
        ("Plaza/Props/Prop_Rock.png", 60, 1950, 260, False),
        ("Plaza/Props/Prop_Bush.png", 190, 1960, 250, False),
        ("Settlement/Prop_FlowerPot.png", 330, 1900, 130, False),
        ("Plaza/Props/Prop_Bush.png", 900, 1965, 260, True),
        ("Plaza/Props/Prop_Rock.png", 1050, 1940, 230, True),
        ("Gacha/Shell_Common.png", 760, 1880, 90, False),
        ("Plaza/Props/Prop_Lamp.png", 70, 1640, 270, False),
        ("Plaza/Props/Prop_Lamp.png", 1010, 1640, 270, True),
        ("Plaza/Props/Prop_Stump.png", 880, 1760, 110, True),
        ("Plaza/Props/Prop_Bush.png", 20, 1760, 170, False),
        ("Plaza/Props/Prop_Bush.png", 1075, 1765, 160, True),
    ):
        prop(canvas, path, x, y, h, flip=flip)


def fx(canvas, seed=11):
    r = random.Random(seed)
    for path, n, size, box in (("Settlement/FX_Petal_0.png", 7, 34, (0, 900, W, 1700)),
                               ("Settlement/FX_Petal_1.png", 6, 30, (0, 900, W, 1700)),
                               ("Settlement/FX_Butterfly_0.png", 2, 52, (80, 1000, 1000, 1350)),
                               ("Settlement/FX_Twinkle.png", 9, 40, (60, 980, 1020, 1400))):
        base = fit(img(path), size)
        for _ in range(n):
            x, y = r.uniform(box[0], box[2]), r.uniform(box[1], box[3])
            if abs(y - TOUCH_Y) < 80 and 200 < x < 880:
                continue   # keep the Touch To Start band clean
            put(canvas, base, x, y, (.5, .5), alpha=.9, angle=r.uniform(-180, 180))


def vignette(canvas, strength=.32, color=(60, 30, 10)):
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).ellipse((-W * .35, -H * .12, W * 1.35, H * 1.12), fill=255)
    mask = mask.filter(ImageFilter.GaussianBlur(170))
    dark = Image.new("RGBA", (W, H), color + (255,))
    return Image.composite(dark, canvas, mask.point(lambda v: int((255 - v) * strength)))


def background():
    canvas = Image.new("RGBA", (W, H))
    sky(canvas)
    sea(canvas)
    land, edge = ground()
    canvas.alpha_composite(land)
    d = ImageDraw.Draw(canvas)
    d.line(edge, fill=(96, 120, 52, 255), width=5, joint="curve")   # soft grass rim against the sea
    village(canvas)
    foreground(canvas)
    fx(canvas)
    return vignette(canvas)


# --- otters --------------------------------------------------------------------------------------
WAVE = -2.5


def otters():
    canvas = Image.new("RGBA", (W, H))
    cast = [
        # rig, x, feet y, height, pose
        ("QuarterRigV14", 322, 1262, 262, dict(head="smile")),
        ("FisherRigV1", 762, 1260, 262, dict(head="smile", flip=True)),
        ("MinerRigV1", 138, 1368, 290, dict()),
        ("BaseballRigV1", 948, 1368, 285, dict(flip=True)),
        ("HeroRigV1", 540, 1378, 360, dict(head="smile", nearArm=WAVE, armOverHead=True)),
    ]
    for name, x, y, h, pose in sorted(cast, key=lambda c: c[2]):
        scale = h / 330
        picture, feet = rig.render(name, max(scale, .3), pose)
        shadow(canvas, x + (-8 if pose.get("flip") else 8) * scale, y - 4 * scale, 160 * scale, .55)
        canvas.alpha_composite(picture, (round(x - feet[0]), round(y - feet[1])))
    return canvas


# --- logo ----------------------------------------------------------------------------------------
def text_mask(text, font, size, stroke=0):
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).text((size[0] / 2, size[1] / 2), text, font=font, fill=255, anchor="mm",
                           stroke_width=stroke, stroke_fill=255)
    return m


def solid(size, color, mask):
    layer = Image.new("RGBA", size, color)
    layer.putalpha(ImageChops.multiply(layer.getchannel("A"), mask))
    return layer


def word(text, size_px, top, bottom):
    """One logo word: gloss gradient fill, cream inner line, thick brown outline, drop shadow."""
    font = ImageFont.truetype(str(FONT), size_px)
    box = ImageDraw.Draw(Image.new("L", (1, 1))).textbbox((0, 0), text, font=font, anchor="lt")
    pad = 60
    size = (box[2] - box[0] + pad * 2, box[3] - box[1] + pad * 2)
    fill_m = text_mask(text, font, size)
    inner_m = text_mask(text, font, size, round(size_px * .055))
    outer_m = text_mask(text, font, size, round(size_px * .13))
    im = Image.new("RGBA", size)
    sh = ImageChops.offset(outer_m, 0, round(size_px * .07)).filter(ImageFilter.GaussianBlur(3))
    im.alpha_composite(solid(size, (50, 10, 0, 150), sh))
    im.alpha_composite(solid(size, OUTLINE, outer_m))
    im.alpha_composite(solid(size, CREAM, inner_m))
    fill = vgradient(size, [(0, top), (.42, top), (.62, bottom), (1, bottom)])
    fill.putalpha(fill_m)
    im.alpha_composite(fill)
    # glossy band on the upper half of each letter
    gloss = Image.new("L", size, 0)
    gbox = fill_m.getbbox()
    ImageDraw.Draw(gloss).rectangle((0, 0, size[0], gbox[1] + (gbox[3] - gbox[1]) * .36), fill=55)
    gloss = ImageChops.multiply(gloss, fill_m.filter(ImageFilter.MinFilter(9)))
    im.alpha_composite(solid(size, (255, 255, 255, 255), gloss))
    return im.crop(im.getbbox())


# Crown in the look of the game's gold items (ICON_Trophy, RELIC_crown_piece): thick brown outline,
# flat base with a darker lower-right side, a light rim on the upper-left, glossy dots, gems with a glint.
GOLD = ((255, 204, 70), (230, 150, 40), (255, 240, 168))          # base, shade, light
GOLD_BAND = ((250, 182, 52), (212, 126, 30), (255, 226, 140))
TEAL_GEM = ((80, 200, 196), (36, 140, 150), (190, 246, 236))
CORAL_GEM = ((240, 110, 96), (190, 66, 64), (255, 196, 180))
ITEM_OUTLINE = (84, 44, 18, 255)        # item icons use a warmer, lighter brown than the rig line


def _shape_mask(size, prims, grow=0):
    """prims: ('poly', [(x, y)...]) or ('ellipse', cx, cy, rx, ry); grow = outward offset in px."""
    m = Image.new("L", size, 0)
    d = ImageDraw.Draw(m)
    for p in prims:
        if p[0] == "poly":
            pts = p[1]
            d.polygon(pts, fill=255)
            if grow:
                d.line(pts + [pts[0]], fill=255, width=grow * 2, joint="curve")
                for x, y in pts:
                    d.ellipse((x - grow, y - grow, x + grow, y + grow), fill=255)
        else:
            _, cx, cy, rx, ry = p
            d.ellipse((cx - rx - grow, cy - ry - grow, cx + rx + grow, cy + ry + grow), fill=255)
    return m


def _erode(mask, r):
    return mask.filter(ImageFilter.GaussianBlur(r)).point(lambda v: 255 if v > 200 else 0)


def _piece(canvas, prims, colors, lw, rim):
    """One outlined, two-tone shaded part laid over what is already drawn."""
    size = canvas.size
    base, shade, light = colors
    canvas.alpha_composite(solid(size, ITEM_OUTLINE, _shape_mask(size, prims, lw)))
    body = _shape_mask(size, prims)
    canvas.alpha_composite(solid(size, base + (255,), body))
    box = body.getbbox()
    grad = vgradient((box[2] - box[0], box[3] - box[1]),
                     [(0, light + (140,)), (.45, base + (0,)), (1, shade + (150,))])
    layer = Image.new("RGBA", size)
    layer.paste(grad, box[:2])
    layer.putalpha(ImageChops.multiply(layer.getchannel("A"), body))
    canvas.alpha_composite(layer)
    dark = ImageChops.subtract(body, ImageChops.offset(body, -rim, -round(rim * 1.2)))
    canvas.alpha_composite(solid(size, shade + (255,), dark))
    inner = _erode(body, rim * .45)
    shine = ImageChops.subtract(inner, ImageChops.offset(inner, round(rim * .55), round(rim * .55)))
    canvas.alpha_composite(solid(size, light + (255,), shine))


def _gloss(canvas, cx, cy, rx, ry, alpha=230):
    d = ImageDraw.Draw(canvas)
    d.ellipse((cx - rx, cy - ry, cx + rx, cy + ry), fill=(255, 255, 255, alpha))


def crown(width):
    ss = 4                                    # draw large, then shrink for smooth edges
    cw = width * ss
    pad = round(cw * .12)
    size = (cw + pad * 2, round(cw * .95) + pad * 2)
    im = Image.new("RGBA", size)
    lw = round(cw * .034)
    rim = round(cw * .045)

    def P(u, v):
        return (pad + u * cw, pad + v * cw)

    # spikes (behind the band)
    spikes = [P(.11, .78), P(.03, .30), P(.29, .52), P(.5, .15), P(.71, .52), P(.97, .30), P(.89, .78)]
    _piece(im, [("poly", spikes)], GOLD, lw, rim)
    # a small coral gem on the centre spike
    gx, gy = P(.5, .44)
    _piece(im, [("ellipse", gx, gy, cw * .045, cw * .052)], CORAL_GEM, round(lw * .7), round(rim * .45))
    _gloss(im, gx - cw * .014, gy - cw * .02, cw * .012, cw * .014)

    # front band, smiling a little toward the middle
    top = [P(u, .62 + .05 * (1 - (2 * u - 1) ** 2)) for u in [i / 20 for i in range(21)]]
    bottom = [P(u, .84 + .05 * (1 - (2 * u - 1) ** 2)) for u in [1 - i / 20 for i in range(21)]]
    band = [(pad + (x - pad) * .92 + cw * .04, y) for x, y in top + bottom]   # a touch narrower than the spikes
    _piece(im, [("poly", band)], GOLD_BAND, lw, round(rim * .8))

    # balls on the tips
    for u, v in ((.03, .30), (.5, .15), (.97, .30)):
        r = cw * (.085 if u == .5 else .075)
        bx, by = P(u, v)
        by -= r * .55
        _piece(im, [("ellipse", bx, by, r, r)], GOLD, round(lw * .85), round(r * .45))
        _gloss(im, bx - r * .35, by - r * .38, r * .26, r * .2)

    # gems on the band
    cx, cy = P(.5, .785)
    _piece(im, [("ellipse", cx, cy, cw * .075, cw * .085)], TEAL_GEM, round(lw * .8), round(rim * .6))
    _gloss(im, cx - cw * .025, cy - cw * .035, cw * .02, cw * .026)
    for u in (.24, .76):
        x, y = P(u, .755 + .05 * (1 - (2 * u - 1) ** 2) * .9 - .03)
        _piece(im, [("ellipse", x, y, cw * .045, cw * .045)], CORAL_GEM, round(lw * .7), round(rim * .45))
        _gloss(im, x - cw * .014, y - cw * .016, cw * .013, cw * .012)

    im = im.crop(im.getbbox())
    return im.resize((round(im.width / ss), round(im.height / ss)), Image.LANCZOS)


def ribbon(text, width, height=104):
    font = ImageFont.truetype(str(FONT), 50)
    tail = 70
    im = Image.new("RGBA", (width + 2 * tail + 20, height + 60))
    d = ImageDraw.Draw(im)
    x0, y0 = tail + 10, 14
    x1, y1 = x0 + width, y0 + height
    red, dark_red = (226, 92, 74, 255), (168, 58, 50, 255)
    lw = 8
    for side in (-1, 1):   # folded tails behind the band
        bx = x0 if side < 0 else x1
        ex = bx + side * (tail + 4)
        tail_pts = [(bx - side * 30, y0 + 28), (ex, y0 + 28), (ex - side * 34, (y0 + y1) / 2 + 28 / 2 + 6),
                    (ex, y1 + 28), (bx - side * 30, y1 + 28)]
        d.polygon(tail_pts, fill=dark_red, outline=OUTLINE, width=lw)
    d.rounded_rectangle((x0, y0, x1, y1), 22, fill=red, outline=OUTLINE, width=lw)
    d.line((x0 + 24, y0 + 18, x1 - 24, y0 + 18), fill=(244, 140, 118, 255), width=6)
    d.text(((x0 + x1) / 2, (y0 + y1) / 2 + 2), text, font=font, fill=CREAM, anchor="mm",
           stroke_width=5, stroke_fill=(120, 30, 20, 255))
    return im


def logo():
    canvas = Image.new("RGBA", (W, H))
    left = word("해달", 230, (255, 214, 92), (244, 140, 34))
    right = word("왕국", 230, (120, 206, 246), (44, 116, 206))
    gap = -10
    total = left.width + gap + right.width
    x0 = (W - total) / 2
    y = 330
    band = ribbon("OTTER  KINGDOM", 520)
    put(canvas, band, W / 2, y + 165, (.5, .5))
    put(canvas, left, x0, y, (0, .5), angle=3)
    put(canvas, right, x0 + left.width + gap, y + 6, (0, .5), angle=-3)
    put(canvas, crown(150), x0 + left.width + gap + right.width * .3, y - 132, (.5, .5), angle=-12)
    sparkle = fit(img("Settlement/FX_Twinkle.png"), 64)
    for sx, sy, k in ((x0 + 10, y - 110, 1.0), (x0 + total - 6, y + 70, .8), (x0 + total + 10, y - 120, .6)):
        put(canvas, fit(sparkle, 64 * k), sx, sy, (.5, .5))
    return canvas


# --- output --------------------------------------------------------------------------------------
def save(image, path, rgb=False):
    path = pathlib.Path(path)
    staging = path.with_name(path.name + ".tmp")
    (image.convert("RGB") if rgb else image).save(staging, format="PNG", optimize=True)
    os.replace(staging, path)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--preview", help="also write a flattened preview here")
    ap.add_argument("--out", default=str(OUT), help="folder for the three layers")
    args = ap.parse_args()

    out = pathlib.Path(args.out)
    bg, ot, lg = background(), otters(), logo()
    save(bg, out / "Title_Background.png", rgb=True)
    save(ot, out / "Title_Otters.png")
    save(lg, out / "Title_Logo.png")
    print("wrote", out)

    if args.preview:
        flat = bg.copy()
        flat.alpha_composite(ot)
        flat.alpha_composite(lg)
        font = ImageFont.truetype(str(FONT), 76)
        ImageDraw.Draw(flat).text((W / 2, TOUCH_Y), "Touch To Start", font=font, fill=CREAM, anchor="mm",
                                  stroke_width=8, stroke_fill=(74, 42, 18, 255))
        save(flat, args.preview, rgb=True)
        print("preview", args.preview)


if __name__ == "__main__":
    main()
