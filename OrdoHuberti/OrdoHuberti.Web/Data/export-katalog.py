"""Vyexportuje katalog honiteb z databáze Controlu do katalog-honitby.db, který používá demo.

Spuštění: python export-katalog.py <cesta k control.db> [<cílový katalog-honitby.db>]
Bez osobních údajů (držitel, uživatel): v demu jsou jen veřejné údaje o honitbě a její hranice.
"""
import os
import sqlite3
import sys

src = sys.argv[1]
dst = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "katalog-honitby.db")

if os.path.exists(dst):
    os.remove(dst)

out = sqlite3.connect(dst)
out.executescript("""
CREATE TABLE Honitba (
    UhulCode TEXT NOT NULL PRIMARY KEY,
    Name TEXT NOT NULL,
    AreaHa REAL NOT NULL,
    Region TEXT NOT NULL,
    District TEXT NOT NULL,
    Municipality TEXT NOT NULL,
    Latitude REAL NOT NULL,
    Longitude REAL NOT NULL,
    Zoom INTEGER NOT NULL
) WITHOUT ROWID;
CREATE TABLE Hranice (
    UhulCode TEXT NOT NULL PRIMARY KEY,
    GeoJson TEXT NOT NULL
) WITHOUT ROWID;
""")
out.execute("ATTACH DATABASE ? AS ctl", (src,))
out.execute("""
INSERT INTO Honitba
SELECT UhulCode, Name, AreaHa, COALESCE(Region, ''), COALESCE(District, ''), COALESCE(Municipality, ''),
       Latitude, Longitude, SuggestedZoom
FROM ctl.HonitbaCatalog
""")
out.execute("""
INSERT INTO Hranice
SELECT e.UhulCode, b.GeoJson
FROM ctl.HonitbaCatalogBoundary b JOIN ctl.HonitbaCatalog e ON e.Id = b.EntryId
WHERE b.GeoJson <> ''
""")
out.commit()
out.execute("DETACH DATABASE ctl")
out.execute("VACUUM")
print(out.execute("SELECT COUNT(*) FROM Honitba").fetchone()[0], "honiteb,",
      out.execute("SELECT COUNT(*) FROM Hranice").fetchone()[0], "hranic,",
      round(os.path.getsize(dst) / 1048576, 1), "MB")
out.close()
