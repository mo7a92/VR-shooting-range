"""0.5.0 target faces: IPSC-style cardboard silhouette (RGBA, zones match Assets/Scripts/Targets/TargetScoring.cs) and a
white-painted steel plate with lead splashes. Deterministic (fixed seeds). Run: python Tools/AssetGen/gen_targets.py"""
import math
import os
import random

from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "Art", "Textures"))

# silhouette geometry in metres (face local, origin at the face centre) -- keep in sync with TargetScoring.cs
W_M, H_M = 0.46, 0.76
TORSO = (-0.23, -0.38, 0.23, 0.17)
CORNER = 0.07
NECK = (-0.045, 0.16, 0.045, 0.2)
HEAD_C, HEAD_R, HEAD_A_R = (0.0, 0.27), 0.09, 0.045
ZONE_A = (-0.075, -0.16, 0.075, 0.12)
ZONE_C = (-0.15, -0.28, 0.15, 0.15)


def font(size, bold=True):
    for name in (["DejaVuSans-Bold.ttf", "verdanab.ttf", "arialbd.ttf"] if bold else ["DejaVuSans.ttf", "verdana.ttf", "arial.ttf"]):
        for d in ("", "C:/Windows/Fonts/", "/usr/share/fonts/truetype/dejavu/"):
            try:
                return ImageFont.truetype(d + name, size)
            except OSError:
                pass
    return ImageFont.load_default()


def silhouette():
    W, H = 640, 1058  # ~1390 px / m
    s = W / W_M

    def px(x, y):
        return ((x + W_M / 2) * s, (H_M / 2 - y) * s)

    def rect(r):
        (x0, y1), (x1, y0) = px(r[0], r[1]), px(r[2], r[3])
        return [x0, y0, x1, y1]

    rnd = random.Random(7)
    mask = Image.new("L", (W, H), 0)
    md = ImageDraw.Draw(mask)
    md.rounded_rectangle(rect(TORSO), radius=CORNER * s, fill=255)
    md.rectangle(rect(NECK), fill=255)
    hx, hy = px(*HEAD_C)
    md.ellipse([hx - HEAD_R * s, hy - HEAD_R * s, hx + HEAD_R * s, hy + HEAD_R * s], fill=255)

    # corrugated cardboard: warm tan, vertical flute shading, fibre noise
    base = Image.new("RGB", (W, H), (196, 158, 110))
    px_ = base.load()
    for y in range(H):
        for x in range(W):
            flute = 6 * math.sin(x * 0.45)
            n = rnd.uniform(-7, 7)
            r, g, b = 196 + flute + n, 158 + flute * 0.9 + n, 110 + flute * 0.7 + n * 0.8
            px_[x, y] = (int(r), int(g), int(b))
    base = base.filter(ImageFilter.GaussianBlur(0.6))
    d = ImageDraw.Draw(base)
    line = (92, 70, 48)
    lw = 3
    d.rectangle(rect(ZONE_A), outline=line, width=lw)
    d.rounded_rectangle(rect(ZONE_C), radius=0.03 * s, outline=line, width=lw)
    d.ellipse([hx - HEAD_A_R * s, hy - HEAD_A_R * s, hx + HEAD_A_R * s, hy + HEAD_A_R * s], outline=line, width=lw)
    f = font(34)
    for label, (x, y) in (("A", (0.0, 0.0)), ("C", (0.115, -0.24)), ("D", (0.19, 0.08)), ("A", (0.0, 0.27)), ("C", (-0.115, -0.24)), ("D", (-0.19, 0.08))):
        cx, cy = px(x, y)
        d.text((cx, cy), label, fill=(110, 84, 58), font=f, anchor="mm")
    # small print and staple marks
    d.text(px(0.0, -0.34), "VR RANGE  -  IPSC STYLE", fill=(120, 92, 64), font=font(18, False), anchor="mm")
    for (x, y) in ((-0.2, -0.35), (0.2, -0.35), (-0.2, 0.13), (0.2, 0.13)):
        cx, cy = px(x, y)
        d.line([cx - 8, cy, cx + 8, cy], fill=(150, 150, 150), width=3)
    # darker, slightly worn edge
    edge = mask.filter(ImageFilter.FIND_EDGES).filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(2))
    dark = Image.new("RGB", (W, H), (120, 92, 62))
    base = Image.composite(dark, base, edge.point(lambda v: int(v * 0.5)))
    # soft alpha edge (anti-aliased), colour bled outward so mip levels do not halo
    alpha = mask.filter(ImageFilter.GaussianBlur(0.8))
    bled = base.copy()
    out = Image.merge("RGBA", (*bled.split(), alpha))
    out.save(os.path.join(TEX, "target_silhouette_albedo.png"))
    print("wrote target_silhouette_albedo.png", out.size)


def steel_plate():
    S = 1024
    rnd = random.Random(11)
    img = Image.new("RGB", (S, S), (226, 224, 218))
    p = img.load()
    for y in range(S):
        for x in range(S):
            n = rnd.uniform(-5, 5)
            p[x, y] = (int(226 + n), int(224 + n), int(218 + n))
    d = ImageDraw.Draw(img)
    c = S / 2
    # lead splashes: grey star bursts, denser near the centre (where shooters aim)
    for i in range(70):
        r = abs(rnd.gauss(0, 0.22)) * S * 0.5
        a = rnd.uniform(0, math.tau)
        x, y = c + math.cos(a) * r, c + math.sin(a) * r
        size = rnd.uniform(6, 20)
        g = rnd.randint(85, 130)
        d.ellipse([x - size * 0.45, y - size * 0.45, x + size * 0.45, y + size * 0.45], fill=(g, g, g + 4))
        for k in range(rnd.randint(5, 10)):
            b = rnd.uniform(0, math.tau)
            l = size * rnd.uniform(0.8, 2.6)
            d.line([x, y, x + math.cos(b) * l, y + math.sin(b) * l], fill=(g + 25, g + 25, g + 28), width=rnd.randint(1, 3))
    # rust-free bare-steel chips at the rim
    for i in range(40):
        a = rnd.uniform(0, math.tau)
        r = S * 0.5 * rnd.uniform(0.86, 0.98)
        x, y = c + math.cos(a) * r, c + math.sin(a) * r
        s = rnd.uniform(4, 12)
        d.ellipse([x - s, y - s * 0.6, x + s, y + s * 0.6], fill=(150, 152, 156))
    img = img.filter(ImageFilter.GaussianBlur(0.7))
    img.save(os.path.join(TEX, "target_plate_albedo.png"))
    print("wrote target_plate_albedo.png", img.size)


if __name__ == "__main__":
    silhouette()
    steel_plate()
