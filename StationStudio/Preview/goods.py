# The lower part of the picture prints.py draws: what stands on shelves and hangs on rails, in rows that repeat sideways, and screens. Run by prints.py.
Q = 2       # drawn twice as large


class Row:
    """A strip 2048 wide that goes on where it ends. Colours 0..255, z in millimetres towards who looks at it."""
    def __init__(s, y, h, ground, z=-60.0): s.y, s.h = y, h; s.c = np.empty((h * Q, W * Q, 3), np.float32); s.c[:] = ground; s.z = np.full((h * Q, W * Q), z, np.float32)
    def at(s, x0, x1, y0, y1): return slice(int(round(y0 * Q)), int(round(y1 * Q))), slice(int(round(x0 * Q)), int(round(x1 * Q)))
    def box(s, x0, x1, y0, y1, col, z=None, round_=0.0, dark=0.0):
        """round_: how far its middle stands out, mm; dark: how much darker its two edges are."""
        r = s.at(x0, x1, y0, y1); n = s.c[r].shape[1]
        if n < 1 or s.c[r].shape[0] < 1: return
        t = (np.arange(n) + 0.5) / n * 2 - 1; k = 1 - dark * np.abs(t) ** 2.2; s.c[r] = np.array(col, np.float32) * k[None, :, None]
        if z is not None: s.z[r] = z + round_ * np.sqrt(np.clip(1 - t * t, 0, 1))[None, :]
    def tint(s, x0, x1, y0, y1, f): s.c[s.at(x0, x1, y0, y1)] *= f
    def put(s, gloss, scale):
        """scale: pixels of the picture a metre."""
        a = s.c.reshape(s.h, Q, W, Q, 3).mean((1, 3)); color.paste(Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)), (0, s.y)); smooth[s.y:s.y + s.h] = gloss
        high[s.y:s.y + s.h] = s.z.reshape(s.h, Q, W, Q).mean((1, 3)) / 1000 * scale


def spread(rnd, low, most, total=W):
    """Widths that fill the strip exactly."""
    w = []
    while sum(w) < total: w.append(rnd.uniform(low, most))
    k = total / sum(w); x = 0; r = []
    for v in w: r.append((x, x + v * k)); x += v * k
    return r


# ------------------------------------------------------------------ books: 400 pixels a metre, 0.32 m high
def books(y, seed, tones):
    rnd = random.Random(seed); r = Row(y, 128, (20, 17, 15)); group, left = None, 0
    for x0, x1 in spread(rnd, 6, 17):
        if left <= 0: group = (rnd.choice(tones), rnd.uniform(74, 108), rnd.random() < 0.35); left = rnd.randint(1, 7)
        left -= 1; col, tall, same = group
        if not same: col = rnd.choice(tones); tall = min(116, tall + rnd.uniform(-9, 9))
        col = mix(col, (128, 120, 110), rnd.uniform(0, 0.25)); top = 128 - tall; r.box(x0, x1 - 0.6, top, 128, col, -rnd.uniform(0, 14), 2.5, 0.42); lum = sum(col) / 3; ink = mix(col, (250, 244, 226) if lum < 120 else (34, 28, 26), 0.8); w = x1 - x0
        for u in rnd.sample((0.07, 0.10, 0.88, 0.93), 2): r.box(x0 + 0.5, x1 - 1, top + tall * u, top + tall * u + 1.5, ink)
        if w > 8: m = (x0 + x1) / 2; a = top + tall * rnd.uniform(0.18, 0.26); b = top + tall * rnd.uniform(0.55, 0.78); [r.box(m - w * 0.17, m + w * 0.17, q, q + 2.2, ink) for q in np.arange(a, b, 4.1) if rnd.random() < 0.86]
        if rnd.random() < 0.3: r.box(x0 + 0.6, x1 - 1.2, top + tall * 0.80, top + tall * 0.86, mix(ink, col, 0.35))
        r.tint(x0, x1 - 0.6, top, top + 1.5, 1.35)
    r.tint(0, W, 0, 26, 0.72); r.put(95, 400)
books(2560, 5, [(122, 38, 34), (32, 54, 86), (226, 214, 188), (46, 76, 60), (198, 150, 62), (62, 58, 60), (206, 198, 184), (150, 84, 48), (94, 118, 132), (236, 232, 222), (30, 32, 38)])
books(2688, 9, [(236, 232, 224), (222, 216, 204), (52, 92, 122), (204, 92, 58), (40, 42, 46), (146, 164, 150), (228, 190, 96), (122, 60, 74), (240, 238, 232), (90, 126, 120)])

# ------------------------------------------------------------------ covers that face forward: 400 pixels a metre
def covers(y, seed):
    rnd = random.Random(seed); r = Row(y, 128, (26, 23, 21)); n = 22; w = W / n; pal = [(200, 62, 48), (34, 74, 112), (240, 236, 226), (226, 176, 60), (44, 96, 84), (30, 30, 34), (214, 150, 130), (112, 152, 168), (90, 48, 66), (232, 222, 200)]
    im = Image.new("RGB", (W * Q, 128 * Q), 0); d = ImageDraw.Draw(im); mask = np.zeros((128 * Q, W * Q), bool)
    for k in range(n):
        x0, x1 = k * w + 4, (k + 1) * w - 4; a, b, e = rnd.sample(pal, 3); y0 = rnd.choice((8, 8, 14)); X, Y, U, V = x0 * Q, y0 * Q, x1 * Q, 126 * Q; d.rectangle((X, Y, U, V), fill=a); h = V - Y; q = U - X; kind = rnd.randrange(6)
        if kind == 0: d.ellipse((X + q * 0.16, Y + h * 0.34, X + q * 0.84, Y + h * 0.34 + q * 0.68), fill=b)
        elif kind == 1: d.rectangle((X, Y + h * 0.36, U, V), fill=b); d.polygon([(X, V), (X + q * 0.45, Y + h * 0.5), (X + q * 0.75, Y + h * 0.72), (U, Y + h * 0.56), (U, V)], fill=e)
        elif kind == 2: [d.rectangle((X, Y + h * (0.3 + 0.14 * j), U, Y + h * (0.37 + 0.14 * j)), fill=b if j % 2 else e) for j in range(5)]
        elif kind == 3: d.rectangle((X + q * 0.14, Y + h * 0.32, X + q * 0.86, Y + h * 0.84), fill=b); d.ellipse((X + q * 0.3, Y + h * 0.42, X + q * 0.7, Y + h * 0.42 + q * 0.4), fill=e)
        elif kind == 4: d.polygon([(X, V), (U, Y + h * 0.3), (U, V)], fill=b); d.ellipse((X + q * 0.12, Y + h * 0.3, X + q * 0.42, Y + h * 0.3 + q * 0.3), fill=e)
        else: [d.ellipse((X + q * (0.1 + 0.28 * (j % 3)), Y + h * (0.34 + 0.2 * (j // 3)), X + q * (0.32 + 0.28 * (j % 3)), Y + h * (0.34 + 0.2 * (j // 3)) + q * 0.22), fill=b if j % 2 else e) for j in range(9)]
        ink = (250, 246, 236) if sum(a) < 380 else (30, 28, 30); f = font(rnd.choice(("impact.ttf", "georgiab.ttf", "LatoWeb-Bold.ttf", "constani.ttf")), 30); t = rnd.choice(("FORM", "Atlas", "GARDEN", "north", "TABLE", "Lines", "SOUND", "Harbor", "MOTIF", "slow")); m = f.getlength(t); f = f.font_variant(size=max(8, int(30 * min(1.5, q * 0.84 / m)))); d.text(((X + U) / 2, Y + h * 0.20), t, font=f, fill=ink, anchor="ms")
        [d.rectangle((X + q * 0.1, V - h * (0.10 + 0.045 * j), X + q * rnd.uniform(0.4, 0.8), V - h * (0.085 + 0.045 * j)), fill=ink) for j in range(2)]; mask[int(Y):int(V), int(X):int(U)] = True
    r.c[mask] = np.asarray(im, np.float32)[mask]; r.z[mask] = 0; r.put(150, 400)
covers(2816, 21)

# ------------------------------------------------------------------ clothes on a rail, seen from the side: 256 pixels a metre; the upper edge is the shoulder
def clothes(y, seed, sleeve, tones):
    rnd = random.Random(seed); g = np.random.default_rng(seed); r = Row(y, 256, (16, 15, 16), -40.0); left = 0
    for x0, x1 in spread(rnd, 7.5, 13.5):
        if left <= 0: base = rnd.choice(tones); left = rnd.randint(3, 9); stripe = rnd.random() < 0.14; long_ = sleeve * rnd.uniform(0.86, 1.1); pale = mix(base, (240, 236, 228), 0.5)
        left -= 1; col = mix(base, (120, 116, 112), rnd.uniform(0, 0.16)); w = x1 - x0; r.box(x0, x1, 0, 256, mix(col, (10, 10, 12), 0.30), -22 - rnd.uniform(0, 8), 7, 0.55); o = rnd.uniform(-0.7, 0.7); end = 256 * long_
        a, b = x0 + w * 0.10 + o, x1 - w * 0.10 + o; r.box(max(0, a), min(W, b), 3, end, col, -5 - rnd.uniform(0, 9), 12, 0.42)
        if stripe: [r.box(max(0, a), min(W, b), q, q + 3.4, pale, None, 0, 0.42) for q in np.arange(14, end - 4, 9)]
        r.box(max(0, a), min(W, b), end - 5, end - 3.6, mix(col, (10, 10, 12), 0.45)); r.box(max(0, a), min(W, b), end, end + 3, (12, 11, 12))
    # folds: slow up and down, quick from side to side
    n = np.asarray(Image.fromarray(g.normal(0, 1, (10, 420)).astype(np.float32)).resize((W * Q, 256 * Q), Image.BICUBIC)); r.c *= (1 + 0.10 * n)[..., None]; r.z += 3.5 * n
    t = np.linspace(0, 1, 256 * Q)[:, None, None]; r.c *= 1.10 - 0.42 * t ** 1.4; r.put(38, 256)
clothes(2944, 31, 0.80, [(232, 226, 214), (36, 44, 62), (196, 184, 164), (64, 62, 64), (150, 60, 50), (222, 216, 206), (96, 112, 98), (120, 142, 164), (188, 142, 84), (28, 28, 30)])
clothes(3200, 47, 0.62, [(186, 156, 118), (30, 32, 38), (110, 104, 100), (222, 212, 194), (58, 74, 66), (120, 52, 46), (64, 78, 104), (160, 150, 138), (44, 40, 40)])

# ------------------------------------------------------------------ the same from the front, on a hanger: eight, 256 x 256, a metre high. Shape: see Prints.Front
def front(k):
    base, kind = [((228, 222, 210), "shirt"), ((38, 48, 70), "jacket"), ((184, 152, 112), "coat"), ((150, 58, 48), "knit"), ((92, 108, 94), "shirt"), ((214, 208, 198), "knit"), ((44, 44, 48), "coat"), ((126, 148, 170), "dress")][k]
    c = Cell(256, 256, base); dk = mix(base, (10, 10, 12), 0.45); lt = mix(base, (255, 250, 240), 0.28); m = 128; g = np.random.default_rng(k + 60)
    for s in (-1, 1): c.line([(m + s * 45, 58), (m + s * 51, 110), (m + s * 52, 200)], 2.4, dk); c.line([(m + s * 57, 26), (m + s * 47, 60)], 1.4, dk)
    if kind == "shirt":
        c.poly([(m - 20, 6), (m, 34), (m - 26, 40), (m - 32, 14)], lt); c.poly([(m + 20, 6), (m, 34), (m + 26, 40), (m + 32, 14)], lt); c.poly([(m - 18, 4), (m + 18, 4), (m, 32)], dk); c.line([(m - 5, 36), (m - 5, 256)], 1.4, dk); c.line([(m + 5, 36), (m + 5, 256)], 1.4, dk); [c.disc(m, 48 + j * 24, 1.9, dk) for j in range(8)]; c.rect(m + 14, 70, m + 38, 98, lt, 2); c.line([(m + 14, 74), (m + 38, 74)], 1.2, dk)
    elif kind in ("jacket", "coat"):
        c.poly([(m - 18, 4), (m + 18, 4), (m + 2, 88), (m - 2, 88)], (236, 232, 224)); c.poly([(m - 3, 24), (m + 3, 24), (m + 4, 88), (m - 4, 88)], (112, 40, 42) if kind == "jacket" else (196, 190, 180))
        for s in (-1, 1): c.poly([(m + s * 18, 2), (m + s * 34, 30), (m + s * 25, 40), (m + s * 30, 48), (m + s * 1, 96), (m + s * 8, 50)], lt); c.line([(m + s * 30, 48), (m + s * 1, 96)], 1.6, dk); c.line([(m + s * 18, 150), (m + s * 42, 146)], 3, dk)
        c.line([(m, 94), (m, 256)], 2.2, dk); [c.disc(m + 7, 106 + j * 24, 2.8, dk) for j in range(2 if kind == "jacket" else 5)]
        if kind == "coat": c.line([(m - 48, 128), (m + 48, 128)], 7, mix(base, (10, 10, 12), 0.25))
    elif kind == "knit": c.disc(m, 4, 24, dk, 17); c.disc(m, 2, 19, mix(base, (10, 10, 12), 0.7), 12); [c.line([(m - 44, 70 + j * 30), (m + 44, 70 + j * 30)], 7, lt if j % 2 else mix(lt, (240, 230, 210), 0.5)) for j in range(3)]; [c.line([(m - 48 + j * 6, 186), (m - 48 + j * 6, 256)], 1.2, dk) for j in range(17)]
    else: c.poly([(m - 17, 2), (m + 17, 2), (m, 40)], mix(base, (10, 10, 12), 0.7)); c.line([(m - 44, 112), (m + 44, 112)], 6, mix(base, (30, 34, 50), 0.6)); [curve(c, [(m + j * 9, 118), (m + j * 12, 180), (m + j * 13, 256)], 1.8, dk) for j in range(-4, 5)]
    n = np.asarray(Image.fromarray(g.normal(0, 1, (7, 26)).astype(np.float32)).resize(c.im.size, Image.BICUBIC)); t = np.linspace(0, 1, 256 * S)[:, None]; c.im = Image.fromarray(np.clip(np.asarray(c.im, np.float32) * ((1 + 0.07 * n) * (1.05 - 0.22 * t))[..., None], 0, 255).astype(np.uint8))
    c.put(k * 256, 3456, 0, 38); high[3456:3712, k * 256:k * 256 + 256] = np.asarray(Image.fromarray(n.astype(np.float32)).resize((256, 256))) * 0.9
for k in range(8): front(k)

# ------------------------------------------------------------------ folded clothes: eight, 128 x 128; the upper 96 lines from above, the rest their edges
def folded(k):
    base = [(226, 220, 208), (40, 50, 72), (190, 160, 120), (146, 58, 50), (98, 114, 102), (58, 56, 58), (206, 198, 186), (118, 140, 160)][k]; c = Cell(128, 128, base); dk = mix(base, (10, 10, 12), 0.42); lt = mix(base, (255, 250, 240), 0.25)
    c.rect(4, 3, 124, 93, mix(base, (255, 250, 240), 0.06), 7); c.poly([(44, 3), (84, 3), (64, 27)], dk); c.poly([(38, 3), (50, 3), (64, 27), (52, 34)], lt); c.poly([(90, 3), (78, 3), (64, 27), (76, 34)], lt); c.line([(64, 30), (64, 93)], 1.3, dk); [c.disc(64, 42 + j * 15, 1.6, dk) for j in range(4)]; c.line([(22, 10), (20, 90)], 1.2, dk); c.line([(106, 10), (108, 90)], 1.2, dk)
    c.rect(0, 96, 128, 128, mix(base, (10, 10, 12), 0.12))
    for j in range(4): c.rect(1, 97 + j * 8, 127, 103.4 + j * 8, mix(base, (255, 250, 240), 0.10 if j % 2 else 0.0), 2.6); c.rect(0, 103.4 + j * 8, 128, 105 + j * 8, dk)
    c.put(k * 128, 3712, 0, 40)
for k in range(8): folded(k)

# ------------------------------------------------------------------ screens: four, 256 x 128
def screen(k):
    c = Cell(256, 128, [0xE8ECEE, 0x1D232B, 0x2A2D33, 0xEDEBE6][k]); rnd = random.Random(k + 80); a = [(44, 110, 150), (70, 190, 170), (232, 150, 60), (190, 80, 70)][k]
    c.rect(0, 0, 256, 9, mix(a, (20, 24, 30), 0.5)); [c.disc(7 + j * 8, 4.5, 2, (230, 230, 230)) for j in range(3)]
    if k == 0: [c.rect(4 + q * 31, 14 + j * 9, 4 + q * 31 + (28 if q == 0 else rnd.uniform(10, 26)), 19 + j * 9, a if j == 0 else (120, 130, 138) if q else (70, 80, 90)) for j in range(12) for q in range(8)]
    elif k == 1: [c.rect(10 + j * 11, 116 - rnd.uniform(12, 52), 18 + j * 11, 116, mix(a, (30, 60, 80), rnd.random() * 0.6)) for j in range(11)]; c.line([(140 + j * 10, 46 + 14 * math.sin(j * 0.9) - j * 2) for j in range(11)], 2.6, (236, 176, 70)); [c.pie(196, 92, 24, s, e, q) for s, e, q in ((-90, 60, a), (60, 180, (236, 176, 70)), (180, 270, (90, 110, 130)))]; [c.rect(10 + j * 40, 18, 44 + j * 40, 34, (44, 54, 66), 2) for j in range(3)]
    elif k == 2: c.rect(0, 9, 34, 128, (56, 60, 68)); c.rect(214, 9, 256, 128, (56, 60, 68)); c.rect(52, 24, 196, 114, (240, 236, 226)); c.poly([(64, 104), (100, 46), (128, 84), (150, 62), (184, 104)], a); c.disc(158, 44, 9, (90, 130, 160)); [c.rect(220, 18 + j * 12, 220 + rnd.uniform(14, 30), 22 + j * 12, (150, 154, 160)) for j in range(8)]
    else: c.rect(0, 9, 70, 128, (222, 216, 206)); [c.rect(6, 16 + j * 12, 6 + rnd.uniform(26, 58), 21 + j * 12, a if j == 1 else (150, 142, 132)) for j in range(9)]; [c.rect(82, 20 + j * 8, 82 + rnd.uniform(90, 160), 23 + j * 8, (120, 116, 112)) for j in range(12)]
    c.put(1024 + k * 256, 3712, 0.9, 190)
for k in range(4): screen(k)

# ------------------------------------------------------------------ goods on shelves: 400 pixels a metre, 0.32 m high
def goods(y, seed, food):
    rnd = random.Random(seed); r = Row(y, 128, (34, 30, 27)); x = 0.0; plan = []
    while x < W - 30:
        kind = rnd.choice(("jar", "pack", "tin", "crate", "bottle", "loaf") if food else ("bottle", "box", "jar", "tube", "box", "bottle")); n = rnd.randint(3, 7); w = {"bottle": 19, "box": 27, "jar": 25, "tube": 14, "pack": 34, "tin": 24, "crate": 86, "loaf": 58}[kind] * rnd.uniform(0.85, 1.15); n = 1 if kind == "crate" else 2 if kind == "loaf" else n
        plan.append((kind, n, w)); x += n * (w + 2) + 9
    k = W / x; x = 0.0; pal = [(236, 232, 222), (200, 72, 52), (44, 92, 82), (230, 178, 70), (54, 78, 116), (214, 156, 140), (30, 30, 34), (128, 166, 150), (150, 100, 66), (244, 242, 236)]
    for kind, n, w in plan:
        a, b = rnd.sample(pal, 2); tall = {"bottle": 92, "box": 70, "jar": 56, "tube": 66, "pack": 82, "tin": 52, "crate": 58, "loaf": 34}[kind] * rnd.uniform(0.88, 1.14); w *= k; ink = (30, 28, 28) if sum(b) > 420 else (246, 242, 232)
        for j in range(n):
            x0, x1 = x + 1 * k, x + w; m = (x0 + x1) / 2; top = 128 - tall; z = -rnd.uniform(0, 6)
            if kind == "bottle": r.box(m - w * 0.16, m + w * 0.16, top, top + tall * 0.16, b, z, 3, 0.5); r.box(m - w * 0.22, m + w * 0.22, top + tall * 0.13, top + tall * 0.28, a, z, 4, 0.5); r.box(x0, x1, top + tall * 0.26, 128, a, z, 9, 0.62); r.box(x0, x1, top + tall * 0.46, top + tall * 0.80, b, z, 9, 0.50); r.box(m - w * 0.26, m + w * 0.26, top + tall * 0.55, top + tall * 0.60, ink)
            elif kind in ("jar", "tin"): r.box(x0, x1, top + tall * 0.10, 128, a if kind == "jar" else b, z, 10, 0.6); r.box(x0 + w * 0.04, x1 - w * 0.04, top, top + tall * 0.18, b if kind == "jar" else (190, 192, 194), z, 10, 0.55); r.box(x0, x1, top + tall * 0.36, top + tall * 0.84, mix(b, (250, 246, 236), 0.6) if kind == "jar" else a, z, 10, 0.5); r.box(m - w * 0.28, m + w * 0.28, top + tall * 0.50, top + tall * 0.58, ink if kind == "tin" else (40, 36, 34)); r.box(m - w * 0.2, m + w * 0.2, top + tall * 0.66, top + tall * 0.70, (90, 84, 80))
            elif kind == "tube": r.box(x0, x1, top, 116, a, z, 5, 0.4); r.box(m - w * 0.36, m + w * 0.36, 114, 128, b, z, 5, 0.5); r.box(m - w * 0.12, m + w * 0.12, top + tall * 0.2, top + tall * 0.6, ink)
            elif kind == "crate":
                r.box(x0, x1, 100, 128, (150, 112, 70), 0, 0, 0.05); [r.box(x0, x1, q, q + 1.6, (70, 48, 30), -6) for q in (100, 109, 118)]; q = rnd.choice(((214, 60, 40), (238, 150, 36), (120, 160, 56), (236, 200, 60)))
                for row in range(3):
                    for u in range(8): cx = x0 + (u + 0.5 + 0.25 * (row % 2)) * (x1 - x0) / 8.4; ry = 98 - row * 8; [r.box(cx - 5.4 * math.sqrt(max(0, 1 - (dy / 5.4) ** 2)), cx + 5.4 * math.sqrt(max(0, 1 - (dy / 5.4) ** 2)), ry + dy, ry + dy + 1, mix(q, (255, 250, 230), max(0, -dy) * 0.05), -4 - row * 4, 5, 0.45) for dy in range(-5, 6)]
            elif kind == "loaf": [r.box(x0 + dx, x1 - dx, 128 - tall + q, 128 - tall + q + 2, mix((206, 142, 76), (132, 78, 36), q / tall), z, 8, 0.4) for q in np.arange(0, tall, 2) for dx in [w * 0.5 * (1 - math.sqrt(max(0, 1 - (1 - min(1, q / tall * 1.6)) ** 2)))]]; [r.box(m + q * w * 0.24 - 2, m + q * w * 0.24 + 2, 128 - tall * 0.86, 128 - tall * 0.4, (236, 196, 140)) for q in (-1, 0, 1)]
            else: r.box(x0, x1, top, 128, a, z, 1 if kind == "box" else 5, 0.12 if kind == "box" else 0.35); r.box(x0, x1, top + tall * 0.52, 128 - tall * 0.12, b, z, 1 if kind == "box" else 5, 0.12); r.box(x0 + w * 0.14, x1 - w * 0.2, top + tall * 0.16, top + tall * 0.26, (30, 28, 28) if sum(a) > 420 else (246, 242, 232)); r.box(x0 + w * 0.14, x0 + w * 0.6, top + tall * 0.34, top + tall * 0.38, mix(a, (128, 124, 120), 0.7))
            x += w + 2 * k
        x += 9 * k
    r.tint(0, W, 0, 24, 0.75); r.put(135, 400)
goods(3840, 14, False); goods(3968, 25, True)


# ------------------------------------------------------------------ out
c = np.asarray(color); sx = np.zeros((H, W), np.float32); sy = np.zeros((H, W), np.float32)
sx[:, :] = (np.roll(high, -1, 1) - np.roll(high, 1, 1)) / 2; sy[1:-1] = (high[2:] - high[:-2]) / 2
for y in list(range(0, 2560, 256)) + [2560, 2688, 2816, 2944, 3200, 3456, 3712, 3840, 3968]: sy[max(0, y - 1):y + 1] = 0
slope = np.clip(np.stack([-sx, -sy], -1) * 80, -100, 100).astype(np.int8)
with open(sys.argv[1], "wb") as f: f.write(c.tobytes()); f.write(np.asarray(light).tobytes()); f.write(smooth.tobytes()); f.write(slope.tobytes())
color.save(sys.argv[2])
