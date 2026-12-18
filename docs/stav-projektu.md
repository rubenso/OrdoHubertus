# Stav projektu

Poslední nasazený stav: commit `d532dc1` na `main`, nasazeno na Azure (`https://ordohubertus-5980.azurewebsites.net`).

## Hotovo

- Členové, akce, úlovky, body zájmu, honitba a mapa, export CSV, menu a přehled (MudBlazor).
- Počasí v honitbě a sdílení polohy na mapě (jen web, obnova každou minutu).
- Více honiteb (jen web): nad menu je přepínač honiteb, vidí ho jen hospodář, předseda a administrátor. Každá honitba má vlastní data. Zatím jsou dvě pevné, Třebějice a Komárov; přidávání z aplikace přijde později. Zvolená honitba se pamatuje v cookie `oh_honitba`. V cizí honitbě se uživateli automaticky založí vlastní člen (stejný e-mail a role).
- Údaje honitby (kód ÚHÚL, kód SVS, výměra, kraj, okres, ORP, poznámka) a výchozí poloha mapy se doplní při startu honitbám bez kódu ÚHÚL: Komárov (604 ha) a Třebějice (1301 ha, „Třebějice, Závsí, Lžín, Dírná“) z údajů Mysliveckého portálu. Hranice honitby (GeoJSON) zatím nejsou; Třebějice mají v hranici prázdné místo po oboře Rokle, která do honitby nepatří.
- Mapa honitby (web, obě honitby): vrstvy jako na Mysliveckém portálu se berou přímo z WMS – hranice katastrálních území (ČÚZK, vrstva `prehledka_kat_uz`) a hranice honiteb (ÚHÚL/NLI, `Honitby_hranice`, červeně). Podklad se přepíná: „Mapa s hranicemi“ (bílá plocha, výchozí), „Letecký snímek“ (ČÚZK ortofoto) a OpenStreetMap. Pohyb mapy je omezen na výsek kolem uloženého středu honitby (min. přiblížení 11). Střed Komárova je opraven na střed celé honitby (49,2540; 14,5936; zoom 14), pokud nebyl změněn ručně.
- Statické snímky honiteb (web): volby „Statický snímek – mapa“ a „– letecký“ (jen pokud existují soubory `wwwroot/maps/<kód ÚHÚL>.json`, `-plain.png`, `-aerial.webp`). Snímek je georeferencovaný (EPSG:3857, hranice v JSON), jen vlastní honitba bez sousedů; obora/enkláva je bílá s červeným obrysem. Body, úlovky i polohy se kreslí nad ním podle GPS. Zapnutí se animovaně přiblíží na honitbu. Snímky generuje `tools/generate-ground-images.py` (NLI + ČÚZK WMS, potřebuje Pillow), hranice z SVG jsou přibližné. Online GeoJSON hranice z DB může mít výřezy (další obrysy Polygonu, např. obora); u Třebějic se obora přidá jako výřez při startu, pokud hranice ještě výřez nemá.

- Typ honitby: Volná nebo Obora (Nastavení honitby). V oboře platí doba lovu „v oboře celoročně“ z poznámky u zvěře. Přehled (úvodní stránka) má blok „Co smíš dnes lovit v naší honitbě“ (datum lze změnit, výchozí dnes) podle typu honitby; bere jen zvěř zařazenou v Normovaná/Nenormovaná a jejich dobu lovu, kterou hospodář upravuje v těchto seznamech (tužka u řádku). Doba lovu se do seznamu zkopíruje při zaškrtnutí v Doby lovu. Bažantnice a oplocené vinice se zatím nezohledňují.
- Administrace:
  - Doby lovu: tři skupiny (Spárkatá, Drobná, Zvěř myslivosti škodící) se přepínají výběrem jedné kategorie nad tabulkou (nadpis ukazuje vybranou), výchozí je Spárkatá; jen ta se dělí na pohlaví a věkové třídy. Věkové třídy samce jsou na jednom řádku (např. „daněk, I., II., III. věková třída“). Hlavička sloupců Normovaná/Nenormovaná má zaškrtávací políčko „vybrat vše“ pro zobrazenou kategorii. Zaškrtnutí se zatím jen eviduje (počet nepřenesených změn) a do databáze se zapíše až tlačítkem „Přenést do honitby“ vpravo nad tabulkou (s indikátorem průběhu, „Zrušit změny“ je zahodí); už zařazená zvěř je zaškrtnutá. Přepínač kategorií je těsně nad tabulkou. Zaškrtnutí Normovaná/Nenormovaná platí pro celou zvěř; zvěř bez doby lovu jde jen mezi nenormovanou. Zvěř nemůže být současně v Normovaná i Nenormovaná: zaškrtnutí jednoho políčka druhé odškrtne (i u „vybrat vše“). Po přenosu zabliká v menu skupina „Zvěř obhospodařovaná lovem“ a položky Normovaná/Nenormovaná s malým číslem nově přenesených záznamů (cca 12 s, pak zmizí).
  - Zvěř normovaná a nenormovaná: seznamy s volitelným alternativním názvem kategorie (např. mládě), který má ve výběrech přednost.
  - Všechny výběry zvěře (úlovky, plán, stavy, úhyn, škody) nabízejí jen zvěř zařazenou v Doby lovu.
  - Číselníky: úprava názvů položek rozbalovacích seznamů (kódy jsou pevné).
- Akce: „Myslivecký ples“ a „Poslední leč“.
- Řazení vzestupně a sestupně ve všech tabulkách.
- Další moduly webu: Nástěnka, Dokumenty, Brigády, Pokladna, Povolenky, Krmení, Stavy zvěře, Uhynulá zvěř, Škody.

## Rozpracované a k ověření

- **Menu:** odsazení vnořených položek bylo ověřeno jen měřením souřadnic, ne vizuálně.
- **Migrace `ReplaceManagedGamesWithLookups`:** titulky a poznámky starých ManagedGames se ztratí, přenesou se jen příznaky normovaná a nenormovaná. Po nasazení ověřit v produkční databázi.
- **Produkce:** po nasazení jsem ověřil jen přesměrování na přihlášení. Přihlášení a jednotlivé stránky nejsou ověřené.
- **Migrace `GameFromSeasonList` a `RegroupGameSeasons`:** mažou úlovky, plán, stavy a úhyn zvěře (testovací data); katalog se založí znovu.
- **Věkové třídy:** názvy „I./II./III. věková třída“ jsou bez let, roky nebyly ověřeny. Hospodář je může přejmenovat alternativním názvem.
- **MAUI klient:** projekt se sestaví, seznam zvěře dostává přes sync jen pro čtení, ale synchronizace na zařízení není ověřená.
- **Sdílení polohy:** funguje jen při otevřené stránce a zapnuté obrazovce telefonu.

## Další kroky

- Přijde další konkurenční aplikace jako vzor pro doplňky a funkce.
- Až přijde nový seznam dob lovu, doplnit nebo upravit hodnoty „Název 2“.

## Klíčová rozhodnutí

- Webová administrace je hlavní místo pro hospodáře. Mobilní klient čte data přes sync API.
- Enumy se ukládají jako čísla, přidání nové hodnoty je tedy bezpečné.
- Číselníky: kódy jsou pevné, lze měnit jen názvy. Členové a Zvěř jsou vynechaní.
- Štítky se přepisují jen v procesu webu, klient používá výchozí názvy. Přepsané názvy se načítají jen pro výchozí honitbu (Třebějice), v Komárově platí výchozí.
- Normovaná a nenormovaná zvěř je statický seznam, který se mění jednou ročně.

Schéma databáze a zapojení do architektury: [databaze.md](databaze.md).
