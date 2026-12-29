# Zadání: katalog všech honiteb ČR v aplikaci OrdoHuberti.Control

Samostatné zadání (původní zadání + doplněk o RUIAN). Soubor leží v projektu Control, který je jen lokální a nikdy se necommituje.

## 0. Kontext a pravidla

- Repozitář: `C:\Users\tomas\source\repos\OrdoHuberti` (git root). Řešení: `OrdoHuberti\OrdoHuberti.slnx`. .NET 10.
- Projekty ve složce `OrdoHuberti\OrdoHuberti\`:
  - `OrdoHuberti.Control` – lokální aplikace provozovatele (Blazor Server). **Nikdy se nenasazuje a necommituje.** Je v gitu untracked.
  - `OrdoHuberti.Data` – EF Core, `DbTenantContext.cs` (`ProvisionRequest`, `ProvisionTenant`, `EnsureCleanHonitba`).
  - `OrdoHuberti.Shared` – modely, např. `Models\Domain.cs` (`HuntingGround`, cca ř. 42–68: Region, District, Municipality, MapLatitude, MapLongitude, MapZoom, BoundaryGeoJson, držitel/uživatel…).
  - `OrdoHuberti.Web` – Blazor web (Azure), `wwwroot\ground-map.js` kreslí mapu; `wwwroot\maps\` obsahuje 3 statické snímky pro konkrétní honitby.
- **Necommituj** `OrdoHuberti.slnx` ani `OrdoHuberti.Control\`. Změny v Data/Shared nejsou potřeba (viz 6).
- Cílová DB importu: `OrdoHuberti.Control\App_Data\control.db` (SQLite; cesta `ControlPaths.ControlDatabase` v `Services\ProvisioningService.cs`, kořen lze přepsat konfigurací `DataDirectory`). Instance zákazníků: `instances\<slug>\ordohuberti.db`.
- Import je **jen lokální**, nic se nenahrává do Azure.

## 1. Co už existuje v Control

- `Data\ControlModels.cs`: `ControlDbContext` s `Customers`, `Orders`, `Instances`, `InstanceHonitby` (třída `InstanceHonitba`: Name, UhulCode, AreaHa, Latitude, Longitude, TenantId) a `Audit`.
- `Program.cs` (ř. ~53): `EnsureCreatedAsync()` a pod tím smyčka přidávající chybějící TEXT sloupce přes `pragma_table_info` + `ALTER TABLE ... ADD COLUMN`. `EnsureCreated` **nepřidá** nové tabulky ani sloupce do existující DB, nové tabulky proto vytvoř ručně `CREATE TABLE IF NOT EXISTS` a nové sloupce stejným vzorem jako stávající smyčka. Před úpravou schématu udělej zálohu `control.db`.
- `Services\HonitbaLookup.cs`: starý dotaz na NLI WMS GetFeatureInfo (bodový, vrací jen kód/název/výměru, bez geometrie). Odstraň závislost na něm u nového importu; můžeš ho nahradit hledáním v katalogu.
- `Services\ProvisioningService.cs`: `ProvisionAsync` spouští `DatabaseSeeder.Initialize` a pak `DatabaseSeeder.ProvisionTenant(factory, ProvisionRequest)`.
- `ProvisionRequest(TenantName, Ico, GroundName, UhulCode, AreaHa, Latitude, Longitude, HospodarName, HospodarEmail, HospodarPhone, HospodarHunts=true, HospodarTitleBefore, HospodarTitleAfter)` nemá hranici, kraj, okres ani zoom. `ProvisionTenant` vytvoří `HuntingGround` jen s Name/UhulCode/AreaHa/lat/lon a `MapZoom=13`.
- UI: `Components\Pages\NewOrder.razor`, `InstanceDetail.razor`, `Home.razor`.

## 2. Cíl

Předpřipravený katalog všech honiteb ČR (~6228) v Control DB. Operátor honitbu v katalogu vyhledá a **aktivuje**: vznikne instance (kopie výchozí DB), do které se předají údaje o honitbě (kód, název, výměra, držitel/uživatel, střed GPS, zoom, hranice, kraj, okres, obec).

## 3. Fáze 1 – import z NLI WFS (základní data a geometrie)

Zdroj (ověřeno): `https://gp.nli.gov.cz/wfs_uhul/service.svc/get`, vrstva `gmgml:mysl_honi`, WFS 2.0.0, celkem 6228 honiteb. Starý WMS `geoportal.nli.gov.cz/wms_mysl` **nepoužívej** (nemá geometrii).

Dotaz:
```
SERVICE=WFS&VERSION=2.0.0&REQUEST=GetFeature&TYPENAMES=gmgml:mysl_honi&COUNT=500&STARTINDEX=<n>&SRSNAME=EPSG:4326&OUTPUTFORMAT=application/geo%2Bjson&SORTBY=HONITBA
```
- Stránka po 500 má ~7 MB a trvá 11–21 s; celkem ~75 MB.
- `SRSNAME=urn:ogc:def:crs:EPSG::4326` vrací 400. Používej přesně `EPSG:4326`.
- Stránka za koncem dat vrací neplatný JSON (`1.79e+308`). Stránkuj podle `numberMatched` a neodhaduj konec.
- Geometrie je Polygon/MultiPolygon v pořadí lon/lat.
- Stažené stránky ukládej do `App_Data\import\uhul-honitby\page-<n>.geojson`, aby šlo import opakovat bez stahování. Složku lze po importu smazat.

Mapování vlastností:

| WFS | Katalog |
|---|---|
| `HONITBA` (např. CZ1100110001) | `UhulCode` (bez prefixu `CZ`, jako dosud `ToUhulCode`) |
| `NAZEVHONITBY` | `Name` |
| `VYMERA_SA` | `AreaHa` |
| `DRUH_MAJITELE`, `DRUH_UZIVATELE` | typ majitele/uživatele |
| `DRZITELHONITBY` (jméno + adresa v jednom řetězci) | `HolderRaw` |
| `UZIVATELHONITBY` (totéž) | `UserRaw` |
| `UZIVATEL_IC` | `UserIco` |
| `UZIVATEL_JMENO`, `UZIVATEL_PRIJMENI` | jméno uživatele |
| `UZIVATEL_EMAIL`, `UZIVATEL_TEL` | **neimportovat hromadně** (osobní údaje, GDPR) |
| `BARVA_T`, `ZNACKA_T`, `DRUH_T` | ignoruj (styl mapy) |

Některé texty mají špatné kódování (např. „Honební spolecenstva“); neopravuj, jen ukládej jak přišly.

Licence: Capabilities služby nemají Fees ani AccessConstraints. Před komerčním použitím ověř podmínky NLI/ÚHÚL. V UI označ zdroj „NLI/ÚHÚL“ a hranice jako informativní.

## 4. Geometrie a GPS

- Souřadnice ukládej v EPSG:4326 (GeoJSON lon,lat; pole `Latitude`, `Longitude`). Nepřevádějte do jiného CRS.
- Pro každou honitbu ulož: **střed** (vnitřní bod polygonu, tj. bod ležící uvnitř plochy, ne prosté těžiště), **bbox** (minLon, minLat, maxLon, maxLat) a navržený **zoom** (`SuggestedZoom`, odvozený z bbox).
- **Polygon** ulož v samostatné tabulce `HonitbaCatalogBoundary` (jeden řádek na honitbu, `GeoJson` text), aby seznam zůstal rychlý. Zjednoduš ho (Douglas-Peucker, tolerance ~3–5 m) a zaokrouhli na 6 desetinných míst. Volitelně ulož gzip BLOB.
- **Neukládej** dlaždice, snímky ani kopie podkladových map. Aplikace si podklad (ČÚZK ortofoto/KN, WMS NLI `Honitby_hranice`) načítá živě. Statické snímky ve `Web\wwwroot\maps` jsou jen pro tři konkrétní honitby a katalog je nepotřebuje.
- U každého záznamu ulož `SourceDate` (datum stažení), zdroj a verzi.
- Odhad velikosti: metadata ~5–8 MB, hranice ~15–30 MB jako text (4–8 MB jako gzip), indexy ~1–2 MB. Celkem 10–40 MB.

## 5. Fáze 2 – kraj, okres, obec z ČÚZK RUIAN

NLI WFS nevrací kraj, okres ani obec. Myslivecký portál (`portal.nasemapy.cz`) jako zdroj nepoužívej: je to jen prohlížeč a jeho veřejná WMS nabízí jen kreslicí vrstvu hranic honiteb.

Zdroj (ověřeno, veřejné, bez klíče): `https://ags.cuzk.cz/arcgis/rest/services/RUIAN/Prohlizeci_sluzba_nad_daty_RUIAN/MapServer`

Vrstvy: `12` Obec, `14` ObecSRozsirenouPusobnosti (ORP), `15` Okres, `17` VyssiUzemneSamospravnyCelek (kraj).

Dotaz:
```
GET {base}/{vrstva}/query?f=json&geometry={lon},{lat}&geometryType=esriGeometryPoint&inSR=4326&spatialRel=esriSpatialRelIntersects&outFields=*&returnGeometry=false
```
Z `features[0].attributes` ulož `kod` a `nazev`. Ověřený příklad, střed Třebějic (14.8198, 49.2445): obec Třebějice (563153), ORP Soběslav (469), okres Tábor (3308), Jihočeský kraj (35). Druhý bod (14.5936, 49.2540): obec Komárov (599280), stejné ORP, okres a kraj. Odezva ~150 ms.

Postup:
- Pro každou honitbu vezmi vnitřní bod a zavolej vrstvy 12, 14, 15, 17. Volej sekvenčně nebo s paralelitou nejvýš 3, s retry a cache výsledků. ~25 tisíc dotazů, počítej s desítkami minut.
- Honitba přesahující více obcí/okresů: ulož hlavní zařazení podle vnitřního bodu. Volitelně průnik polygonu s okresy do pole `DistrictsAll`. V UI označ „podle polohy středu honitby“, nejde o právní zařazení.
- Pole katalogu: `RegionCode`, `Region`, `DistrictCode`, `District`, `OrpCode`, `Orp`, `MunicipalityCode`, `Municipality`, `AdminSource` = „ČÚZK RUIAN“, `AdminResolvedAt`.
- Neúspěšný nebo prázdný dotaz neblokuje import: ulož záznam bez zařazení, stav „nedoplněno“ a nabídni opakování. Nevymýšlej hodnoty z kódu honitby.
- RUIAN je otevřený (CC BY 4.0), v UI uveď zdroj „ČÚZK RUIAN“.

## 6. Aktivace honitby

- Z katalogu předej do instance: Name, UhulCode, AreaHa, Latitude/Longitude (střed), MapZoom, BoundaryGeoJson, Region, District, Municipality, držitel/uživatel (bez e-mailu a telefonu).
- Rozšiř `ProvisionRequest` a `ProvisionTenant` (`OrdoHuberti.Data\DbTenantContext.cs`) o **volitelné** nové parametry (výchozí null), aby stávající volání fungovala beze změny. `HuntingGround` už pole Region/District/Municipality/BoundaryGeoJson/MapZoom má, **neměň databázi aplikace**. ORP a kódy zůstanou jen v Control.
- Instance vzniká kopií výchozí (template) DB plus zápisem honitby; do `InstanceHonitba` doplň `CatalogEntryId`.
- Aktivace musí být idempotentní: stejnou honitbu nelze aktivovat dvakrát bez varování.
- Při dalším importu se řádky katalogu přepisují (podle `UhulCode`), nikoli duplikují. Po velkém reimportu proveď `VACUUM`.

## 7. UI v Control

- Stránka Katalog honiteb: vyhledávání podle kódu a názvu, filtr kraj/okres, stav zařazení („nedoplněno“), tlačítko Aktivovat, náhled polohy.
- `NewOrder.razor`: výběr honitby z katalogu místo ručního zadání.
- Tlačítko pro import (fáze 1) a pro doplnění zařazení (fáze 2) s průběhem a možností opakovat neúspěšné.

## 8. Ověření (hotovo, až když platí všechno)

1. Ověř živý dotaz na RUIAN pro Třebějice (14.8198, 49.2445): Tábor / Jihočeský kraj.
2. Ukázkové honitby: kódy 3110110052, 3110110062, 3110110049 mají výměru 1301, 604 a 1393 ha.
3. Plný import = 6228 záznamů (podle `numberMatched`), opakovaný import nezdvojí řádky.
4. Aktivace vytvoří instanci, jejíž `HuntingGround` má správný střed, zoom, hranici, kraj, okres a obec.
5. Schéma se upgraduje na existující `control.db` bez ztráty dat (záloha před úpravou).
6. Solution se sestaví a existující testy projdou.
7. `git status` ukáže jen očekávané změny; Control a `.slnx` se necommitují.
