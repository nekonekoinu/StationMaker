# Draws the picture of printed things: brands, posters, and what lies on shelves (see Core/Prints.cs for the places).
# Usage: python -X utf8 prints.py out.raw out.png
# out.raw: 2048 x 4096, planes one after the other: colour (3 bytes a pixel), light (3), smooth (1), slope along x and down y (2, signed, 1 = 1/80)
# All names are made up; they were looked up on 26 December 2026 so that none is that of a known brand.
import sys, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

W, H, S = 2048, 4096, 3
F = "C:/Windows/Fonts/"
color = Image.new("RGB", (W, H), (60, 60, 60)); light = Image.new("RGB", (W, H), 0); smooth = np.full((H, W), 90, np.uint8); high = np.zeros((H, W), np.float32)


def rgb(h): return (h >> 16 & 255, h >> 8 & 255, h & 255)
def mix(a, b, t): return tuple(int(round(p + (q - p) * t)) for p, q in zip(a, b))
def font(name, size, var=None):
    f = ImageFont.truetype(F + name, int(size))
    if var: f.set_variation_by_name(var)
    return f


class Cell:
    """A part of the picture, drawn three times as large. All measures are in pixels of the picture."""
    def __init__(s, w, h, ground):
        s.w, s.h = w, h; s.im = Image.new("RGB", (w * S, h * S), rgb(ground) if isinstance(ground, int) else ground); s.d = ImageDraw.Draw(s.im); s.glow = None
    def p(s, pts): return [(x * S, y * S) for x, y in pts]
    def poly(s, pts, c): s.d.polygon(s.p(pts), fill=c)
    def rect(s, x0, y0, x1, y1, c, r=0): s.d.rounded_rectangle((x0 * S, y0 * S, x1 * S - 1, y1 * S - 1), r * S, fill=c)
    def disc(s, x, y, r, c, ry=None): ry = ry or r; s.d.ellipse(((x - r) * S, (y - ry) * S, (x + r) * S, (y + ry) * S), fill=c)
    def ring(s, x, y, r, w, c, ry=None): ry = ry or r; s.d.ellipse(((x - r) * S, (y - ry) * S, (x + r) * S, (y + ry) * S), outline=c, width=max(1, int(w * S)))
    def line(s, pts, w, c): s.d.line(s.p(pts), fill=c, width=max(1, int(w * S)), joint="curve"); [s.disc(x, y, w / 2, c) for x, y in (pts[0], pts[-1])]
    def arc(s, x, y, r, a, b, w, c, ry=None): ry = ry or r; s.d.arc(((x - r) * S, (y - ry) * S, (x + r) * S, (y + ry) * S), a, b, fill=c, width=max(1, int(w * S)))
    def pie(s, x, y, r, a, b, c): s.d.pieslice(((x - r) * S, (y - r) * S, (x + r) * S, (y + r) * S), a, b, fill=c)
    def width(s, t, f, track=0): return sum(f.getlength(c) for c in t) / S + track * (len(t) - 1) if track else f.getlength(t) / S
    def text(s, x, y, t, name, size, c, track=0, var=None, most=None):
        """In the middle of x, standing on y."""
        f = font(name, size * S, var); w = s.width(t, f, track)
        if most and w > most: size *= most / w; track *= most / w; f = font(name, size * S, var); w = s.width(t, f, track)
        if not track: s.d.text((x * S, y * S), t, font=f, fill=c, anchor="ms"); return w
        at = x - w / 2
        for ch in t: s.d.text((at * S, y * S), ch, font=f, fill=c, anchor="ls"); at += f.getlength(ch) / S + track
        return w
    def fade(s, top, low, box=None):
        x0, y0, x1, y1 = [int(v * S) for v in (box or (0, 0, s.w, s.h))]; n = y1 - y0; t = np.linspace(0, 1, n)[:, None, None]
        a = np.array(top, float) * (1 - t) + np.array(low, float) * t; s.im.paste(Image.fromarray(np.broadcast_to(a, (n, x1 - x0, 3)).astype(np.uint8)), (x0, y0))
    def spot(s, x, y, r, c, a=1.0, ry=None):
        """A soft patch of light."""
        yy, xx = np.mgrid[0:s.h * S, 0:s.w * S]; k = np.exp(-(((xx / S - x) / r) ** 2 + ((yy / S - y) / (ry or r)) ** 2))[..., None] * a
        s.im.paste(Image.fromarray((np.asarray(s.im, float) * (1 - k) + np.array(c, float) * k).astype(np.uint8)))
    def shade(s, draw, blur, a):
        """A soft shadow: draw(d) fills it in white on black."""
        m = Image.new("L", s.im.size, 0); draw(ImageDraw.Draw(m)); m = m.filter(ImageFilter.GaussianBlur(blur * S)).point(lambda v: int(v * a)); s.im.paste(Image.new("RGB", s.im.size, (8, 8, 10)), (0, 0), m)
    def turned(s, x, y, w, h, ang, c, r=0):
        """An upright box turned about its middle."""
        a = math.radians(ang); q = []
        for u, v in ((-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)): q.append((x + u * math.cos(a) - v * math.sin(a), y + u * math.sin(a) + v * math.cos(a)))
        s.poly(q, c)
    def put(s, x, y, glow=0.0, gloss=110):
        im = s.im.resize((s.w, s.h), Image.LANCZOS); color.paste(im, (x, y)); smooth[y:y + s.h, x:x + s.w] = gloss
        if glow: light.paste(im.point(lambda v: int(v * glow)), (x, y))


# ------------------------------------------------------------------ sixteen brands, 512 x 256
def curve(c, pts, w, col, n=24):
    """Through three points, bent."""
    a, b, d = pts; c.line([((1 - t) ** 2 * a[0] + 2 * t * (1 - t) * b[0] + t * t * d[0], (1 - t) ** 2 * a[1] + 2 * t * (1 - t) * b[1] + t * t * d[1]) for t in [i / n for i in range(n + 1)]], w, col)
def leaf(c, x, y, l, fat, ang, col):
    a = math.radians(ang); q = []
    for i in range(33): t = i / 16; u, v = (t, math.sin(math.pi * t) * fat) if t <= 1 else (2 - t, -math.sin(math.pi * (2 - t)) * fat); q.append((x + l * (u * math.cos(a) - v * math.sin(a)), y + l * (u * math.sin(a) + v * math.cos(a))))
    c.poly(q, col)

def osvane():
    c = Cell(512, 256, 0x121214); c.text(256, 152, "OSVANE", "pala.ttf", 74, rgb(0xF1ECE2), 15); return c
def feldway():
    c = Cell(512, 256, 0xA8201F); c.text(256, 156, "FELDWAY", "bahnschrift.ttf", 92, rgb(0xFFF7EE), 2, "Bold Condensed"); c.rect(126, 178, 386, 183, rgb(0xFFF7EE)); return c
def verisse():
    c = Cell(512, 256, 0xC9A29A); c.text(256, 152, "Verisse", "constani.ttf", 104, rgb(0x3A1D22)); c.text(256, 194, "PARFUMS  ·  MAQUILLAGE", "corbel.ttf", 17, rgb(0x5B3438), 4); return c
def perlow():
    c = Cell(512, 256, 0x173B2F); g, i = rgb(0x173B2F), rgb(0xF0E6D0); x, y = 104, 128; c.disc(x, y, 62, i); c.disc(x, y, 56, g); c.disc(x, y, 52, i)
    c.poly([(x - 30, y - 6), (x + 22, y - 6), (x + 17, y + 26), (x - 25, y + 26)], g); c.pie(x - 4, y + 18, 23, 0, 180, g); c.ring(x + 24, y + 7, 12, 5, g); c.rect(x - 36, y + 34, x + 30, y + 38, g)
    for k in (-16, -4, 8): curve(c, [(x + k, y - 13), (x + k + 9, y - 22), (x + k + 1, y - 34)], 3.4, g)
    c.text(336, 134, "PERLOW", "georgiab.ttf", 60, i, 4, most=274); c.text(336, 172, "COFFEE ROASTERS", "corbelb.ttf", 23, rgb(0xC9A66B), 4); return c
def arvel():
    c = Cell(512, 256, 0x1B2A4A); i = rgb(0xF3E7CC); c.text(256, 140, "Arvel", "Gabriola.ttf", 150, i); c.text(256, 200, "BOULANGERIE · PÂTISSERIE", "constan.ttf", 21, rgb(0xD9B370), 4)
    for s in (-1, 1): c.line([(256 + s * 196, 193), (256 + s * 226, 193)], 2, rgb(0xD9B370))
    return c
def pagewell():
    c = Cell(512, 256, 0x24465C); i, a = rgb(0xF4F0E4), rgb(0xE0A33A); x, y = 104, 126
    for s in (-1, 1): c.poly([(x, y - 30), (x + s * 26, y - 42), (x + s * 54, y - 36), (x + s * 54, y + 30), (x + s * 26, y + 24), (x, y + 38)], i if s < 0 else a)
    c.line([(x, y - 30), (x, y + 38)], 4, rgb(0x24465C)); c.text(330, 138, "Pagewell", "georgia.ttf", 66, i); c.text(330, 176, "BOOKS & PAPER", "corbel.ttf", 22, a, 6); return c
def sonvale():
    c = Cell(512, 256, 0x1C2026); i = rgb(0xEDF1F3); a = rgb(0x39B6C8)
    for k, h in enumerate((18, 40, 66, 30, 52, 22)): c.rect(66 + k * 15, 128 - h / 2, 74 + k * 15, 128 + h / 2, a, 4)
    c.text(332, 148, "sonvale", "LatoWeb-Light.ttf", 78, i, 2); return c
def korvio():
    c = Cell(512, 256, 0xD5521C); i = rgb(0xFFFFFF); c.poly([(48, 176), (100, 78), (136, 78), (84, 176)], i); c.poly([(100, 176), (126, 128), (162, 128), (136, 176)], rgb(0x1A1A1C)); c.text(330, 158, "KORVIO", "LatoWeb-BoldItalic.ttf", 80, i, 0, most=270); return c
def tarnfell():
    c = Cell(512, 256, 0x23302E); i, a = rgb(0xEBE7DA), rgb(0xD08A3A); x = 256
    c.poly([(x - 84, 116), (x - 26, 44), (x + 2, 78), (x + 22, 56), (x + 78, 116)], i); c.poly([(x - 26, 44), (x - 44, 67), (x - 30, 74), (x - 20, 66), (x - 8, 74), (x - 4, 71)], a); c.rect(x - 92, 122, x + 86, 126, i); c.text(256, 188, "TARNFELL", "bahnschrift.ttf", 60, i, 9, "SemiBold"); return c
def lindholt():
    c = Cell(512, 256, 0xBDB2A0); i = rgb(0x26221E); c.text(256, 146, "lindholt", "corbel.ttf", 92, i, 1); c.text(256, 184, "home", "corbeli.ttf", 28, rgb(0x7B3F2A), 6); return c
def irisen():
    c = Cell(512, 256, 0x2B5F66); i = rgb(0xF2F4EE); y = 88
    for s in (-1, 1): c.ring(256 + s * 38, y, 29, 6, i); c.line([(256 + s * 66, y - 6), (256 + s * 82, y - 14)], 5, i)
    c.arc(256, y - 2, 11, 200, 340, 5, i); c.text(256, 186, "irisen", "Candara.ttf", 76, i, 3); return c
def frescadia():
    c = Cell(512, 256, 0x2C6B34); i, a = rgb(0xFBFBF0), rgb(0xF2C230); x, y = 98, 128; c.disc(x, y, 46, a); c.disc(x, y, 39, rgb(0xFBE9A0))
    for k in range(8): c.pie(x, y, 34, k * 45 + 4, k * 45 + 41, a)
    c.disc(x, y, 4, rgb(0xFBE9A0)); leaf(c, x + 6, y - 44, 44, 0.24, -28, rgb(0x9CCB5A)); c.text(330, 142, "Frescadia", "trebucbd.ttf", 60, i, 0, most=320); c.text(330, 178, "FOOD MARKET", "trebuc.ttf", 23, rgb(0xCFE3B4), 6); return c
def curavelle():
    c = Cell(512, 256, 0x8FB8AC); i = rgb(0x173A3C); x, y = 256, 74
    for k in range(4): leaf(c, x, y, 38, 0.36, k * 90 + 45, i if k % 2 else rgb(0xF7F5EC))
    c.text(256, 164, "curavelle", "LatoWeb-Regular.ttf", 68, i, 1); c.text(256, 200, "BEAUTY  +  CARE", "LatoWeb-Semibold.ttf", 20, rgb(0xF7F5EC), 6); return c
def tumbolo():
    c = Cell(512, 256, 0xD9A21E); t = "tumbolo"; f = font("LatoWeb-Bold.ttf", 104 * S); at = 256 - sum(f.getlength(k) for k in t) / S / 2
    for k, (ch, col) in enumerate(zip(t, (0xFFFFFF, 0x1F5FA8, 0xFFFFFF, 0xC5352B, 0xFFFFFF, 0x1F5FA8, 0xC5352B))): c.d.text((at * S, (164 + (-7 if k % 2 else 5)) * S), ch, font=f, fill=rgb(col), anchor="ls"); at += f.getlength(ch) / S
    return c
def nevaro():
    c = Cell(512, 256, 0xC98593); i = rgb(0xFFF6EA); x = 104
    for dx, dy, col in ((-17, 0, 0xFFF6EA), (17, 0, 0x9FD0C4), (0, -26, 0x7A2E3D)): c.disc(x + dx, 100 + dy, 24, rgb(col))
    c.poly([(x - 36, 114), (x + 36, 114), (x, 196)], rgb(0xE3B777)); c.line([(x - 18, 120), (x + 10, 172)], 2, rgb(0xB98A4C)); c.line([(x + 18, 120), (x - 10, 172)], 2, rgb(0xB98A4C))
    c.text(326, 146, "Nevaro", "segoescb.ttf", 72, i); c.text(326, 188, "GELATO ARTIGIANALE", "corbelb.ttf", 19, rgb(0x5E2431), 4); return c
def orvanne():
    c = Cell(512, 256, 0x3A1420); g = rgb(0xCFAE6E); c.ring(256, 72, 27, 3, g); c.line([(256, 72), (256, 54)], 3, g); c.line([(256, 72), (268, 79)], 3, g); c.text(256, 168, "ORVANNE", "palab.ttf", 62, g, 10); c.text(256, 200, "HORLOGERS", "pala.ttf", 18, g, 8); return c

BRANDS = [osvane, feldway, verisse, perlow, arvel, pagewell, sonvale, korvio, tarnfell, lindholt, irisen, frescadia, curavelle, tumbolo, nevaro, orvanne]
for i, make in enumerate(BRANDS): make().put(i % 4 * 512, i // 4 * 256, 0.75)


# ------------------------------------------------------------------ eight posters, 512 x 768, without people
def coffee():
    c = Cell(512, 768, 0x1D4034); c.spot(300, 300, 330, (58, 104, 84)); rnd = random.Random(3); x, y = 256, 372
    for k in range(26):
        a = rnd.uniform(0, 6.283); r = rnd.uniform(212, 380); bx, by = x + r * math.cos(a), y + r * math.sin(a) * 0.95; t = rnd.uniform(0, 180); col = mix((62, 34, 22), (96, 58, 36), rnd.random())
        if by > 610 or by < 40: continue
        for f, q in ((1.0, col), (0.0, None)):
            if q: leaf(c, bx - 20 * math.cos(math.radians(t)), by - 20 * math.sin(math.radians(t)), 40, 0.33, t, q); curve(c, [(bx - 15 * math.cos(math.radians(t)), by - 15 * math.sin(math.radians(t))), (bx + 5, by + 4), (bx + 15 * math.cos(math.radians(t)), by + 15 * math.sin(math.radians(t)))], 2.4, (34, 18, 12))
    c.shade(lambda d: d.ellipse([v * S for v in (x - 186, y - 160, x + 206, y + 226)], fill=255), 14, 0.55)
    c.disc(x, y, 188, (236, 229, 214)); c.disc(x, y, 176, (247, 241, 229)); c.disc(x, y, 132, (222, 213, 196)); c.rect(x + 104, y - 21, x + 196, y + 21, (240, 233, 220), 18); c.rect(x + 126, y - 9, x + 178, y + 9, (214, 204, 186), 8)
    c.disc(x, y, 122, (250, 246, 237)); c.disc(x, y, 108, (104, 62, 36)); c.disc(x, y, 103, (150, 94, 54)); m = (243, 226, 198)
    for k in range(5): q = 86 - k * 16; c.poly([(x + q * math.sin(t) ** 3 * 0.95, y + 10 + k * 5 - q * (13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t)) / 17) for t in np.linspace(0, 6.283, 70)], m if k % 2 == 0 else (150, 94, 54))
    c.text(256, 676, "PERLOW", "georgiab.ttf", 62, (240, 230, 208), 7); c.text(256, 716, "Take your time.", "georgiai.ttf", 28, (201, 166, 107)); return c

def perfume():
    c = Cell(512, 768, 0xD9B3A8); c.fade((233, 205, 194), (160, 104, 104)); c.spot(256, 330, 190, (255, 240, 226), 0.85); c.fade((176, 118, 112), (120, 70, 76), (0, 556, 512, 768)); x = 256
    c.shade(lambda d: d.ellipse([v * S for v in (x - 150, 530, x + 170, 590)], fill=255), 12, 0.6)
    c.rect(x - 112, 296, x + 112, 562, (247, 226, 212), 24); c.rect(x - 98, 330, x + 98, 548, (214, 142, 116), 14)
    for k in range(98): t = k / 98; c.rect(x - 98 + k, 332, x - 97 + k, 546, mix((232, 170, 138), (198, 118, 98), t)); c.rect(x + k, 332, x + k + 1, 546, mix((198, 118, 98), (236, 178, 146), t))
    c.poly([(x - 92, 338), (x - 64, 338), (x - 78, 540), (x - 92, 540)], (250, 218, 196)); c.rect(x - 34, 262, x + 34, 300, (205, 172, 110)); c.rect(x - 34, 262, x - 22, 300, (238, 214, 160)); c.rect(x - 52, 172, x + 52, 264, (58, 28, 34), 10); c.rect(x - 42, 178, x - 28, 258, (112, 66, 74), 5)
    c.rect(x - 54, 400, x + 54, 480, (250, 240, 228)); c.text(x, 450, "Verisse", "constani.ttf", 30, (58, 29, 34)); c.text(256, 672, "Verisse", "constani.ttf", 88, (253, 240, 230)); c.text(256, 716, "L'HEURE ROSE", "corbel.ttf", 24, (240, 208, 194), 8); return c

def watch():
    c = Cell(512, 768, 0x14202E); c.spot(330, 260, 300, (46, 70, 96)); x, y = 256, 350; st = (196, 200, 204)
    for s in (-1, 1): c.poly([(x - 92, y + s * 120), (x + 92, y + s * 120), (x + 78, y + s * 420), (x - 78, y + s * 420)], (52, 32, 24)); [c.line([(x + u, y + s * 160), (x + u * 0.86, y + s * 400)], 2.4, (120, 84, 58)) for u in (-80, 80)]
    c.fade((20, 32, 46), (12, 18, 28), (0, 560, 512, 768)); c.shade(lambda d: d.ellipse([v * S for v in (x - 170, y - 160, x + 186, y + 190)], fill=255), 12, 0.6)
    for r, col in ((172, (120, 124, 130)), (168, (226, 229, 232)), (158, (150, 154, 160)), (150, (236, 238, 240)), (143, (16, 26, 40)), (140, (24, 42, 66))): c.disc(x, y, r, col)
    c.rect(x + 168, y - 15, x + 190, y + 15, st, 4)
    for k in range(60):
        a = math.radians(k * 6); r0 = 112 if k % 5 == 0 else 126; c.line([(x + r0 * math.sin(a), y - r0 * math.cos(a)), (x + 133 * math.sin(a), y - 133 * math.cos(a))], 6 if k % 5 == 0 else 1.6, (238, 226, 196) if k % 5 == 0 else (150, 164, 180))
    c.disc(x, y + 62, 30, (18, 32, 50)); c.ring(x, y + 62, 30, 2, (150, 164, 180)); c.line([(x, y + 62), (x + 13, y + 45)], 2.4, (238, 226, 196)); c.text(x, y - 52, "ORVANNE", "palab.ttf", 20, (238, 226, 196), 3)
    for a, l, w in ((305, 74, 9), (52, 108, 6)): a = math.radians(a); c.line([(x - 16 * math.sin(a), y + 16 * math.cos(a)), (x + l * math.sin(a), y - l * math.cos(a))], w, (240, 236, 224))
    c.line([(x + 8, y + 24), (x - 32, y - 104)], 2.2, (214, 74, 52)); c.disc(x, y, 8, (214, 74, 52)); c.text(256, 668, "ORVANNE", "palab.ttf", 56, (207, 174, 110), 12); c.text(256, 710, "Every minute, yours.", "palai.ttf", 26, (176, 186, 198)); return c

def mountain():
    c = Cell(512, 768, 0); c.fade((38, 66, 92), (238, 164, 104), (0, 0, 512, 480)); c.spot(352, 300, 90, (255, 226, 170), 0.9); c.disc(352, 300, 40, (255, 240, 208)); rnd = random.Random(12)
    for l in range(5):
        base = 330 + l * 62; col = mix((150, 128, 132), (18, 32, 36), l / 4); ph = [rnd.uniform(0, 6.28) for _ in range(4)]; amp = 70 - l * 6; pts = [(0, 768)]
        for x in range(0, 513, 4): u = x / 512 * 6.283; y = base - amp * abs(math.sin(u * 0.75 + ph[0])) - amp * 0.45 * abs(math.sin(u * 1.9 + ph[1])) - amp * 0.13 * math.sin(u * 7 + ph[2]) - 3 * math.sin(u * 23 + ph[3]); pts.append((x, y))
        c.poly(pts + [(512, 768)], col)
    for k in range(46): x = rnd.uniform(-6, 518); h = rnd.uniform(26, 78); y = 640 + rnd.uniform(-20, 26); [c.poly([(x - (h * (0.12 + 0.09 * j)), y - h + h * 0.33 * (j + 1)), (x + (h * (0.12 + 0.09 * j)), y - h + h * 0.33 * (j + 1)), (x, y - h + h * 0.24 * j)], (10, 20, 22)) for j in range(3)]
    c.rect(0, 632, 512, 768, (10, 20, 22)); t = (232, 128, 48); c.poly([(118, 634), (162, 578), (206, 634)], t); c.poly([(162, 578), (206, 634), (184, 634)], (176, 88, 34)); c.spot(150, 628, 26, (255, 220, 150), 0.7)
    c.text(256, 700, "TARNFELL", "bahnschrift.ttf", 58, (235, 231, 218), 10, "SemiBold"); c.text(256, 738, "Go a little further.", "segoeuil.ttf", 26, (208, 160, 110)); return c

def headphones():
    c = Cell(512, 768, 0xE0AE2C); c.spot(256, 330, 250, (248, 208, 96)); x, y = 256, 330; k = (28, 30, 34)
    c.shade(lambda d: d.ellipse([v * S for v in (x - 170, 520, x + 170, 560)], fill=255), 14, 0.35)
    c.arc(x, y, 172, 180, 360, 30, k, 196); c.arc(x, y + 2, 160, 186, 354, 9, (74, 78, 86), 182)
    for s in (-1, 1):
        c.rect(x + s * 157 - 12, y - 10, x + s * 157 + 12, y + 54, (150, 154, 160), 6); c.rect(x + s * 146 - 46, y + 28, x + s * 146 + 46, y + 196, k, 40); c.rect(x + s * 172 - 25, y + 42, x + s * 172 + 25, y + 182, (52, 56, 62), 25); c.rect(x + s * 112 - 20, y + 40, x + s * 112 + 20, y + 184, (92, 58, 40), 20); c.rect(x + s * 180 - 6, y + 66, x + s * 180 + 6, y + 158, (57, 182, 200), 6)
    for q in range(5): c.arc(x, y + 112, 210 + q * 24, 160, 200, 3, (190, 138, 20)); c.arc(x, y + 112, 210 + q * 24, -20, 20, 3, (190, 138, 20))
    c.text(256, 668, "sonvale", "LatoWeb-Light.ttf", 94, k, 3); c.text(256, 716, "HEAR THE ROOM", "LatoWeb-Semibold.ttf", 24, (110, 74, 8), 9); return c

def chair():
    c = Cell(512, 768, 0xC79274); c.fade((206, 158, 128), (190, 136, 108)); c.rect(0, 548, 512, 768, (150, 98, 74)); c.disc(150, 250, 96, (222, 180, 148)); wood, seat = (92, 54, 32), (38, 74, 74)
    c.shade(lambda d: d.ellipse([v * S for v in (110, 590, 430, 636)], fill=255), 12, 0.5)
    for a, b in (((170, 470), (146, 616)), ((352, 470), (384, 616)), ((206, 470), (200, 600)), ((322, 470), (330, 600))): c.line([a, b], 11, wood)
    c.poly([(154, 300), (174, 276), (330, 268), (354, 288), (366, 470), (160, 478)], seat); c.poly([(168, 312), (186, 294), (322, 286), (340, 302), (346, 432), (176, 438)], (54, 98, 96)); c.rect(150, 430, 378, 482, (46, 86, 85), 18); c.rect(158, 432, 370, 448, (70, 116, 112), 8)
    for s in (0, 1): c.line([(150 + s * 232, 396), (128 + s * 276, 398), (138 + s * 256, 470)], 12, wood)
    c.line([(440, 616), (440, 236), (404, 206)], 6, (40, 36, 34)); c.poly([(356, 240), (404, 180), (444, 226)], (40, 36, 34)); c.spot(378, 300, 60, (250, 214, 160), 0.45); c.rect(412, 610, 470, 618, (40, 36, 34), 3)
    c.text(256, 700, "lindholt", "corbel.ttf", 84, (250, 238, 222), 1); c.text(256, 738, "Home, slowly.", "corbeli.ttf", 28, (232, 190, 158)); return c

def citrus():
    c = Cell(512, 768, 0x1F7A78); rnd = random.Random(8)
    def slice_(x, y, r, peel, flesh, pith, turn):
        c.shade(lambda d: d.ellipse([v * S for v in (x - r + 8, y - r + 12, x + r + 8, y + r + 12)], fill=255), 6, 0.35); c.disc(x, y, r, peel); c.disc(x, y, r * 0.92, pith)
        for k in range(10):
            a = math.radians(k * 36 + turn); b = math.radians(k * 36 + 31 + turn); m = (a + b) / 2; q = [(x + r * 0.08 * math.cos(m), y + r * 0.08 * math.sin(m))] + [(x + r * 0.84 * math.cos(a + (b - a) * j / 6), y + r * 0.84 * math.sin(a + (b - a) * j / 6)) for j in range(7)]; c.poly(q, flesh); c.line([(x + r * 0.25 * math.cos(m), y + r * 0.25 * math.sin(m)), (x + r * 0.72 * math.cos(m), y + r * 0.72 * math.sin(m))], 2, mix(flesh, pith, 0.4))
    O, L, G, P = ((226, 116, 20), (246, 152, 44), (255, 226, 178)), ((232, 186, 28), (250, 214, 74), (255, 246, 200)), ((86, 142, 40), (164, 206, 84), (232, 244, 196)), ((206, 88, 72), (232, 104, 96), (255, 220, 190))
    for x, y, r, k in ((122, 132, 112, O), (352, 88, 86, G), (446, 268, 104, L), (238, 318, 100, P), (62, 380, 88, L), (392, 470, 112, O), (170, 520, 92, G), (300, 176, 38, L), (500, 566, 60, P), (14, 566, 58, O)): slice_(x, y, r, *k, rnd.uniform(0, 36))
    for x, y, a in ((250, 214, -40), (330, 380, 20), (86, 268, 200), (282, 566, 70)): leaf(c, x, y, 72, 0.26, a, (62, 128, 60)); leaf(c, x, y, 66, 0.05, a, (120, 176, 90))
    c.rect(0, 610, 512, 768, (24, 92, 90)); c.text(256, 692, "Frescadia", "trebucbd.ttf", 72, (251, 251, 240)); c.text(256, 734, "PICKED THIS MORNING", "trebuc.ttf", 24, (242, 194, 48), 6); return c

def court():
    c = Cell(512, 768, 0xC4562A); l = (244, 238, 226); rnd = random.Random(2)
    a = np.asarray(c.im, float); g = np.random.default_rng(3).normal(0, 6, (a.shape[0] // 4, a.shape[1] // 4)); g = np.asarray(Image.fromarray(g.astype(np.float32)).resize((a.shape[1], a.shape[0]))); c.im.paste(Image.fromarray(np.clip(a + g[..., None], 0, 255).astype(np.uint8))); c.d = ImageDraw.Draw(c.im)
    c.poly([(0, 0), (512, 0), (512, 96), (0, 250)], (44, 92, 104)); c.poly([(0, 250), (512, 96), (512, 112), (0, 268)], l); c.poly([(150, 220), (170, 214), (420, 768), (396, 768)], l); c.poly([(262, 470), (512, 396), (512, 412), (268, 486)], l)
    bx, by, r = 214, 452, 74; c.shade(lambda d: d.ellipse([v * S for v in (bx + 30, by + 46, bx + 226, by + 122)], fill=255), 7, 0.6); c.disc(bx, by, r, (206, 214, 60)); c.spot(bx - 26, by - 30, 40, (240, 244, 140), 0.8); c.arc(bx - 92, by - 10, 92, -52, 44, 6, l); c.arc(bx + 98, by + 14, 96, 132, 222, 6, l)
    c.poly([(0, 646), (512, 600), (512, 768), (0, 768)], (26, 26, 28)); c.text(256, 722, "KORVIO", "LatoWeb-BoldItalic.ttf", 80, (255, 255, 255)); return c

for i, make in enumerate((coffee, perfume, watch, mountain, headphones, chair, citrus, court)): make().put(i % 4 * 512, 1024 + i // 4 * 768, 0.6)

exec(open(__file__.replace("prints.py", "goods.py"), encoding="utf-8").read())
