"""작업장 머지 프로토타입 물품 아이콘 18종 (임시 · 자체 제작).
공업 아이콘(ICON_Item_Plank 등)처럼 굵은 갈색 테두리 + 단색 면 + 하이라이트.

    python Tools/MergeWorkshop/make_art.py

Assets/Art/MergeWorkshop/Merge_W1.png ~ Merge_T6.png 를 쓰고, 없으면 스프라이트 .meta도 만든다
(guid만 있는 meta는 큐브맵으로 들어오므로 Paving_PlazaCenter.png.meta를 본떠 만든다).
"""
import math
import os
import re
import sys
import uuid

from PIL import Image, ImageDraw, ImageFilter, ImageChops

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Art", "MergeWorkshop")
META_TEMPLATE = os.path.join(ROOT, "Assets", "Art", "Industry", "Paving_PlazaCenter.png.meta")

INK = (74, 44, 29, 255)
SS = 4
W = H = 256
LINE = 7

WOOD = "#e3ad6c"
WOOD_DARK = "#b97a3e"
WOOD_LIGHT = "#f3d29c"
STONE = "#c4bdb2"
STONE_DARK = "#9a9286"
STONE_LIGHT = "#e2ddd4"
METAL = "#b8c4cf"
METAL_DARK = "#8796a4"
METAL_LIGHT = "#dde5ec"


def hexc(h, a=255):
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)


def P(v):
    return v * SS


def pts(points):
    return [(P(x), P(y)) for x, y in points]


def box(b):
    return [P(v) for v in b]


def new():
    return Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))


def mask_of(fn):
    m = Image.new("L", (W * SS, H * SS), 0)
    fn(ImageDraw.Draw(m))
    return m


def outlined(mask, fill, width=LINE):
    grown = mask.filter(ImageFilter.MaxFilter(P(width) * 2 + 1)) if width > 0 else mask
    out = Image.new("RGBA", mask.size, (0, 0, 0, 0))
    out.paste(Image.new("RGBA", mask.size, INK), (0, 0), grown)
    out.paste(Image.new("RGBA", mask.size, hexc(fill)), (0, 0), mask)
    return out


class Icon:
    """부품을 하나씩 테두리 그려 겹쳐 올림"""

    def __init__(self):
        self.img = new()

    def part(self, mask, fill, details=None, shine=None):
        layer = outlined(mask, fill)
        if details:
            d = ImageDraw.Draw(layer)
            details(d)
            # 테두리 밖으로 나간 무늬는 지움
            grown = mask.filter(ImageFilter.MaxFilter(P(LINE) * 2 + 1))
            layer.putalpha(ImageChops.multiply(layer.getchannel("A"), grown))
            # 테두리는 다시 그 위에
            ring = ImageChops.subtract(grown, mask)
            layer.paste(Image.new("RGBA", mask.size, INK), (0, 0), ring)
        if shine:
            hl = Image.new("RGBA", mask.size, (0, 0, 0, 0))
            ImageDraw.Draw(hl).ellipse(box(shine), fill=(255, 255, 255, 120))
            hl = hl.filter(ImageFilter.GaussianBlur(P(5)))
            hl.putalpha(ImageChops.multiply(hl.getchannel("A"), mask))
            layer.alpha_composite(hl)
        self.img.alpha_composite(layer)
        return self

    def rect(self, b, fill, r=10, **kw):
        return self.part(mask_of(lambda d: d.rounded_rectangle(box(b), radius=P(r), fill=255)), fill, **kw)

    def poly(self, points, fill, **kw):
        return self.part(mask_of(lambda d: d.polygon(pts(points), fill=255)), fill, **kw)

    def ellipse(self, b, fill, **kw):
        return self.part(mask_of(lambda d: d.ellipse(box(b), fill=255)), fill, **kw)

    def rotated(self, angle, fn):
        """fn(Icon)으로 그린 것을 돌려서 올림"""
        sub = Icon()
        fn(sub)
        self.img.alpha_composite(sub.img.rotate(angle, resample=Image.BICUBIC, center=(P(128), P(128))))
        return self

    def done(self):
        return self.img.resize((W, H), Image.LANCZOS)


def grain(d, x0, x1, ys, color=WOOD_DARK):
    for y in ys:
        d.line([(P(x0), P(y)), (P(x1), P(y))], fill=hexc(color), width=P(3))


# ---------------------------------------------------------------- 목재 계열

def w1():
    # 통나무
    i = Icon()
    i.rect((52, 92, 222, 172), "#c98a4b", r=36,
           details=lambda d: grain(d, 96, 200, (114, 132, 150), "#9c6430"),
           shine=(90, 96, 200, 120))
    i.ellipse((30, 90, 96, 174), WOOD_LIGHT,
              details=lambda d: [d.ellipse(box((44 + k * 8, 106 + k * 8, 82 - k * 8, 158 - k * 8)), outline=hexc("#c99355"), width=P(3)) for k in range(3)])
    return i.done()


def plank(i, y, x0=28, x1=228, h=40):
    i.rect((x0, y, x1, y + h), WOOD, r=8,
           details=lambda d: (grain(d, x0 + 22, x1 - 40, (y + 14, y + 26)),
                              d.rectangle(box((x1 - 22, y, x1, y + h)), fill=hexc(WOOD_LIGHT))),
           shine=(x0 + 10, y + 2, x1 - 60, y + 16))


def w2():
    i = Icon()
    plank(i, 98, 20, 236, 60)
    return i.done()


def w3():
    # 조립 목재: 판재 둘 위에 가로대를 대고 못을 박음
    i = Icon()
    plank(i, 78, 24, 214)
    plank(i, 138, 42, 232)
    i.rect((112, 58, 144, 200), WOOD_DARK, r=6, shine=(114, 62, 138, 110))
    for y in (96, 156):
        i.ellipse((120, y - 8, 136, y + 8), METAL)
    return i.done()


def w4():
    # 기본 가구: 의자
    i = Icon()
    i.rect((70, 34, 186, 98), WOOD, r=12,
           details=lambda d: grain(d, 88, 168, (56, 74)), shine=(80, 38, 170, 58))
    for x in (78, 160):
        i.rect((x, 90, x + 18, 130), WOOD_DARK, r=4)
    for x in (72, 166):
        i.rect((x, 140, x + 20, 222), WOOD_DARK, r=5)
    i.rect((56, 118, 200, 150), WOOD_LIGHT, r=10, shine=(66, 120, 180, 134))
    return i.done()


def w5():
    # 가구 세트: 탁자 + 의자
    i = Icon()
    for x in (40, 140):
        i.rect((x, 112, x + 20, 214), WOOD_DARK, r=5)
    i.rect((24, 88, 176, 120), WOOD, r=10,
           details=lambda d: grain(d, 44, 156, (104,)), shine=(34, 90, 150, 104))
    i.rect((176, 96, 228, 150), WOOD, r=8)
    for x in (172, 212):
        i.rect((x, 168, x + 16, 222), WOOD_DARK, r=4)
    i.rect((160, 148, 236, 174), WOOD_LIGHT, r=8)
    return i.done()


def w6():
    # 목조 건축 키트: 나무 집 + 지붕
    i = Icon()
    i.rect((58, 112, 198, 220), WOOD,
           r=8, details=lambda d: grain(d, 58, 198, (138, 164, 190)), shine=(66, 116, 150, 134))
    i.rect((108, 160, 148, 220), WOOD_DARK, r=6)
    i.poly([(32, 124), (128, 38), (224, 124)], "#c76f3c", shine=(80, 70, 150, 100))
    i.rect((150, 54, 176, 100), "#c76f3c", r=4)
    return i.done()


# ---------------------------------------------------------------- 석재 계열

def s1():
    i = Icon()
    i.poly([(48, 170), (62, 112), (104, 78), (162, 82), (204, 116), (214, 176), (172, 204), (90, 206)], STONE,
           details=lambda d: d.line(pts([(110, 120), (126, 146), (118, 170)]), fill=hexc(STONE_DARK), width=P(4)),
           shine=(76, 90, 160, 130))
    return i.done()


def s2():
    # 다듬은 돌: 위가 평평한 육각 돌
    i = Icon()
    i.poly([(40, 126), (84, 86), (172, 86), (216, 126), (196, 196), (60, 196)], STONE_DARK)
    i.poly([(40, 126), (84, 86), (172, 86), (216, 126), (172, 150), (84, 150)], STONE_LIGHT, shine=(70, 90, 170, 130))
    return i.done()


def cube(i, x, y, s):
    """왼쪽 위 기준 크기 s 블록 (윗면 · 앞면 · 옆면)"""
    t = s * 0.36
    i.poly([(x, y + t), (x + s, y + t), (x + s, y + s + t), (x, y + s + t)], STONE)
    i.poly([(x + s, y + t), (x + s + t, y), (x + s + t, y + s), (x + s, y + s + t)], STONE_DARK)
    i.poly([(x, y + t), (x + t, y), (x + s + t, y), (x + s, y + t)], STONE_LIGHT, shine=(x + 6, y, x + s, y + t))


def s3():
    i = Icon()
    cube(i, 56, 64, 112)
    return i.done()


def s4():
    i = Icon()
    cube(i, 30, 120, 74)
    cube(i, 122, 120, 74)
    cube(i, 76, 46, 74)
    return i.done()


def s5():
    # 건축 석재 꾸러미: 나무 받침 + 블록 + 끈
    i = Icon()
    i.rect((24, 196, 232, 222), WOOD_DARK, r=6)
    for k in range(3):
        cube(i, 32 + k * 62, 140, 54)
    for k in range(2):
        cube(i, 62 + k * 62, 86, 54)
    i.rect((116, 70, 132, 200), "#e5c07b", r=4)
    return i.done()


def s6():
    # 석조 건축 키트: 돌탑 + 아치 문
    i = Icon()
    i.rect((58, 70, 198, 222), STONE, r=6,
           details=lambda d: [d.line(pts([(58, y), (198, y)]), fill=hexc(STONE_DARK), width=P(3)) for y in (108, 146, 184)],
           shine=(66, 74, 150, 104))
    for x in (50, 102, 154):
        i.rect((x, 40, x + 52, 80), STONE_LIGHT, r=4)
    i.part(mask_of(lambda d: (d.rectangle(box((104, 160, 152, 222)), fill=255), d.ellipse(box((104, 136, 152, 184)), fill=255))), "#6b5a4c")
    return i.done()


# ---------------------------------------------------------------- 공구 계열

def t1():
    i = Icon()
    i.poly([(40, 150), (84, 92), (138, 118), (116, 182), (62, 190)], METAL, shine=(60, 100, 120, 140))
    i.poly([(128, 104), (190, 70), (220, 130), (172, 172), (140, 150)], METAL_LIGHT, shine=(150, 76, 200, 120))
    i.poly([(150, 172), (196, 168), (204, 206), (160, 214)], METAL_DARK)
    return i.done()


def t2():
    # 금속 부품: 육각 너트
    i = Icon()
    hexagon = [(128 + 92 * math.cos(math.radians(a)), 128 + 92 * math.sin(math.radians(a))) for a in range(0, 360, 60)]
    i.poly(hexagon, METAL, shine=(60, 50, 150, 110))
    i.ellipse((88, 88, 168, 168), METAL_DARK)
    i.ellipse((104, 104, 152, 152), "#5c6873")
    return i.done()


def wrench(i, cx=128, top=40, length=190, color=METAL):
    head = mask_of(lambda d: d.ellipse(box((cx - 44, top, cx + 44, top + 88)), fill=255))
    slot = mask_of(lambda d: d.rectangle(box((cx - 16, top - 4, cx + 16, top + 40)), fill=255))
    handle = mask_of(lambda d: d.rounded_rectangle(box((cx - 16, top + 60, cx + 16, top + length)), radius=P(14), fill=255))
    m = ImageChops.subtract(ImageChops.lighter(head, handle), slot)
    i.part(m, color, shine=(cx - 30, top + 8, cx + 10, top + 120))


def hammer(i, cx=128, top=40):
    i.rect((cx - 13, top + 40, cx + 13, top + 186), WOOD, r=10, shine=(cx - 10, top + 50, cx + 4, top + 150))
    i.rect((cx - 70, top, cx + 70, top + 52), METAL_DARK, r=10, shine=(cx - 60, top + 4, cx + 40, top + 22))


def t3():
    i = Icon()
    i.rotated(-35, lambda s: wrench(s))
    return i.done()


def t4():
    i = Icon()
    i.rotated(28, lambda s: hammer(s, top=36))
    return i.done()


def toolbox(i, color, dark, y0=104):
    outer = mask_of(lambda d: d.rounded_rectangle(box((92, y0 - 44, 164, y0 + 6)), radius=P(14), fill=255))
    hole = mask_of(lambda d: d.rounded_rectangle(box((108, y0 - 28, 148, y0 + 10)), radius=P(4), fill=255))
    i.part(ImageChops.subtract(outer, hole), dark)   # 손잡이
    i.rect((30, y0, 226, 216), color, r=12, shine=(40, y0 + 4, 180, y0 + 30))
    i.rect((30, y0, 226, y0 + 34), dark, r=10)
    i.rect((114, y0 + 22, 142, y0 + 52), "#f1c75b", r=5)


def t5():
    i = Icon()
    toolbox(i, "#d9604f", "#a8443a")
    return i.done()


def t6():
    # 전문 장비 세트: 공구함 + 망치 · 렌치 + 반짝
    i = Icon()
    i.rotated(-18, lambda s: wrench(s, cx=88, top=20, length=150))
    i.rotated(16, lambda s: hammer(s, cx=170, top=18))
    i.rect((30, 128, 226, 220), "#3f8fb0", r=12, shine=(40, 132, 180, 156))
    i.rect((30, 128, 226, 156), "#2d6c87", r=10)
    i.rect((114, 144, 142, 172), "#f1c75b", r=5)
    star = [(214 + 26 * math.cos(math.radians(a)) * (1 if k % 2 == 0 else 0.42),
             44 + 26 * math.sin(math.radians(a)) * (1 if k % 2 == 0 else 0.42)) for k, a in enumerate(range(-90, 270, 45))]
    i.poly(star, "#f7d55c")
    return i.done()


# ---------------------------------------------------------------- 저장

def write_meta(png_path):
    meta = png_path + ".meta"
    if os.path.exists(meta):
        return
    text = open(META_TEMPLATE, encoding="utf-8").read()
    text = re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, text, count=1)
    text = re.sub(r"spritePixelsToUnits: \d+", "spritePixelsToUnits: 256", text, count=1)
    text = re.sub(r"(\n  alignment: )\d+", r"\g<1>0", text, count=1)
    text = re.sub(r"spritePivot: \{[^}]*\}", "spritePivot: {x: 0.5, y: 0.5}", text, count=1)
    with open(meta, "w", encoding="utf-8", newline="\r\n") as f:
        f.write(text.replace("\r\n", "\n"))


def main():
    os.makedirs(OUT, exist_ok=True)
    items = {"W1": w1, "W2": w2, "W3": w3, "W4": w4, "W5": w5, "W6": w6,
             "S1": s1, "S2": s2, "S3": s3, "S4": s4, "S5": s5, "S6": s6,
             "T1": t1, "T2": t2, "T3": t3, "T4": t4, "T5": t5, "T6": t6}
    only = set(sys.argv[1:])   # 이름을 주면 그것만 다시 그림 (예: W2 T6)
    for name, fn in items.items():
        if only and name not in only:
            continue
        path = os.path.join(OUT, "Merge_" + name + ".png")
        fn().save(path)
        write_meta(path)
        print("wrote", os.path.relpath(path, ROOT))
    folder_meta = OUT + ".meta"
    if not os.path.exists(folder_meta):
        with open(folder_meta, "w", encoding="utf-8", newline="\r\n") as f:
            f.write("fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n" % uuid.uuid4().hex)


if __name__ == "__main__":
    main()
