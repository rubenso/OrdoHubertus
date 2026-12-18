"""Vygeneruje statické georeferencované snímky honiteb (jen vlastní honitba, bez sousedů a enkláv jako obora).

Zdroje: hranice honiteb (NLI/ÚHÚL WMS, SVG), letecký snímek a hranice katastrů (ČÚZK WMS).
Výstup do OrdoHuberti.Web/wwwroot/maps/<kód ÚHÚL>.json, -plain.png a -aerial.webp.
Použití: python tools/generate-ground-images.py   (potřebuje Pillow)
"""
import io
import json
import math
import os
import re
import urllib.request

from PIL import Image, ImageDraw

HONITBY = [
    # kód ÚHÚL, název, bod uvnitř honitby (lat, lon)
    ("3110110052", "Třebějice, Závsí, Lžín, Dírná", 49.2445, 14.8198),
    ("3110110062", "Komárov", 49.2540, 14.5936),
    ("3110110049", "Zaluží - Vlastiboř", 49.2636, 14.6339),
]
NLI = "https://geoportal.nli.gov.cz/wms_mysl/service.svc/get"
CUZK_KN = "https://services.cuzk.cz/wms/wms.asp"
CUZK_ORTO = "https://ags.cuzk.cz/arcgis1/services/ORTOFOTO/MapServer/WMSServer"
OUT = os.path.join(os.path.dirname(__file__), "..", "OrdoHuberti", "OrdoHuberti.Web", "wwwroot", "maps")
R = 6378137.0
LONG_SIDE = 3600


def get(url):
    with urllib.request.urlopen(url, timeout=120) as r:
        return r.read()


def to_merc(lon, lat):
    return R * math.radians(lon), R * math.log(math.tan(math.pi / 4 + math.radians(lat) / 2))


def from_merc(x, y):
    return math.degrees(x / R), math.degrees(2 * math.atan(math.exp(y / R)) - math.pi / 2)


def parse_path(d):
    toks = re.findall(r"[MmLlZz]|-?\d*\.?\d+", d)
    pts, cmd, i, cx, cy = [], None, 0, 0.0, 0.0
    while i < len(toks):
        t = toks[i]
        if t in "MmLlZz":
            cmd = t
            i += 1
            if t in "Zz":
                break
            continue
        x, y = float(toks[i]), float(toks[i + 1])
        i += 2
        if cmd == "M":
            cx, cy, cmd = x, y, "L"
        elif cmd == "m":
            cx, cy, cmd = cx + x, cy + y, "l"
        elif cmd == "L":
            cx, cy = x, y
        else:
            cx, cy = cx + x, cy + y
        pts.append((cx, cy))
    return pts


def inside(pt, poly):
    x, y = pt
    c = False
    for i in range(len(poly)):
        a, b = poly[i], poly[i - 1]
        if (a[1] > y) != (b[1] > y) and x < (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1]) + a[0]:
            c = not c
    return c


def area(poly):
    return abs(sum(poly[i - 1][0] * poly[i][1] - poly[i][0] * poly[i - 1][1] for i in range(len(poly)))) / 2


def on_boundary(ring, poly, tol=1.5e-5):
    """Obrys enklávy (obory) NLI vede po hranici honitby - všechny jeho body leží na obrysu."""
    def dist(p, a, b):
        dx, dy = b[0] - a[0], b[1] - a[1]
        l = dx * dx + dy * dy
        t = 0 if l == 0 else max(0, min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / l))
        return math.hypot(p[0] - a[0] - t * dx, p[1] - a[1] - t * dy)
    return all(min(dist(p, poly[i - 1], poly[i]) for i in range(len(poly))) < tol for p in ring)


def rings_around(lat, lon, half):
    """Uzavřené obrysy honiteb v okolí bodu jako seznamy (lon, lat); obrysy dotýkající se okraje výřezu se zahodí."""
    W, H = 3000, 2000
    x0, y0, x1, y1 = lon - half * 1.5, lat - half, lon + half * 1.5, lat + half
    url = (f"{NLI}?SERVICE=WMS&VERSION=1.1.1&REQUEST=GetMap&LAYERS=Honitby_hranice&STYLES=&SRS=EPSG:4326"
           f"&BBOX={x0},{y0},{x1},{y1}&WIDTH={W}&HEIGHT={H}&FORMAT=image/svg%2Bxml")
    svg = get(url).decode("utf-8", "replace")
    out = []
    for _, d in re.findall(r'<path[^>]*?id="([^"]+)"[^>]*?d="([^"]+)"', svg):
        p = parse_path(d)
        if len(p) < 4 or any(q[0] < 1 or q[0] > W - 1 or q[1] < 1 or q[1] > H - 1 for q in p):
            continue
        out.append([(x0 + x / W * (x1 - x0), y1 - y / H * (y1 - y0)) for x, y in p])
    return out


def find_honitba(lat, lon):
    for half in (0.04, 0.07, 0.1):
        rings = rings_around(lat, lon, half)
        outer = [r for r in rings if inside((lon, lat), r)]
        if outer:
            outer = min(outer, key=area)
            holes = [r for r in rings if r is not outer and area(r) < area(outer) * 0.5
                     and (inside(r[0], outer) or on_boundary(r, outer))]
            return outer, holes
    raise RuntimeError("Honitba nenalezena")


def generate(code, name, lat, lon):
    outer, holes = find_honitba(lat, lon)
    print(f"{name}: obrys {len(outer)} bodů, výřezů (obor/enkláv) {len(holes)}")
    mo = [to_merc(*p) for p in outer]
    minx, maxx = min(p[0] for p in mo), max(p[0] for p in mo)
    miny, maxy = min(p[1] for p in mo), max(p[1] for p in mo)
    pad = 0.04 * max(maxx - minx, maxy - miny)
    minx, maxx, miny, maxy = minx - pad, maxx + pad, miny - pad, maxy + pad
    scale = LONG_SIDE / max(maxx - minx, maxy - miny)
    w, h = round((maxx - minx) * scale), round((maxy - miny) * scale)

    def px(ring):
        return [((x - minx) / (maxx - minx) * w, (maxy - y) / (maxy - miny) * h) for x, y in (to_merc(*p) for p in ring)]

    mask = Image.new("L", (w, h), 0)
    md = ImageDraw.Draw(mask)
    md.polygon(px(outer), fill=255)

    bbox = f"{minx},{miny},{maxx},{maxy}"
    aerial = Image.open(io.BytesIO(get(
        f"{CUZK_ORTO}?SERVICE=WMS&VERSION=1.1.1&REQUEST=GetMap&LAYERS=0&STYLES=&SRS=EPSG:3857&BBOX={bbox}"
        f"&WIDTH={w}&HEIGHT={h}&FORMAT=image/jpeg"))).convert("RGB")
    ku = Image.open(io.BytesIO(get(
        f"{CUZK_KN}?SERVICE=WMS&VERSION=1.1.1&REQUEST=GetMap&LAYERS=prehledka_kat_uz&STYLES=&SRS=EPSG:3857&BBOX={bbox}"
        f"&WIDTH={w}&HEIGHT={h}&FORMAT=image/png&TRANSPARENT=TRUE"))).convert("RGBA")

    def outline(img):
        d = ImageDraw.Draw(img)
        for hole in holes:
            d.polygon(px(hole), fill=(255, 255, 255, 255))
        for ring in [outer] + holes:
            pts = px(ring)
            d.line(pts + [pts[0]], fill=(214, 40, 40, 255), width=5, joint="curve")

    plain = Image.new("RGBA", (w, h), (255, 255, 255, 255))
    plain.alpha_composite(ku)
    plain.putalpha(mask)
    outline(plain)
    aer = aerial.convert("RGBA")
    aer.alpha_composite(ku)
    aer.putalpha(mask)
    outline(aer)

    os.makedirs(OUT, exist_ok=True)
    plain.save(os.path.join(OUT, f"{code}-plain.png"), optimize=True)
    aer.save(os.path.join(OUT, f"{code}-aerial.webp"), quality=80)
    (s, west), (n, east) = (from_merc(minx, miny)[::-1], from_merc(maxx, maxy)[::-1])
    with open(os.path.join(OUT, f"{code}.json"), "w", encoding="utf-8") as f:
        json.dump({"name": name, "bounds": [[s, west], [n, east]], "plain": f"{code}-plain.png", "aerial": f"{code}-aerial.webp"}, f, ensure_ascii=False)
    print(f"  {w}x{h}px, bounds {s:.5f},{west:.5f} .. {n:.5f},{east:.5f}")


if __name__ == "__main__":
    for h in HONITBY:
        generate(*h)
