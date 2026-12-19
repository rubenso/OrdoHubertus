# Stav projektu

Poslední nasazený stav: commit `95e9f3c` na `main`, nasazeno na Azure (`https://ordohubertus-5980.azurewebsites.net`).

## Hotovo

- Členové, akce, úlovky, body zájmu, honitba a mapa, export CSV, menu a přehled (MudBlazor).
- Počasí v honitbě a sdílení polohy na mapě (jen web, obnova každou minutu).
- Více honiteb (jen web): nad menu je přepínač honiteb, vidí ho jen hospodář, předseda a administrátor. Každá honitba má vlastní data. Zatím jsou tři pevné: MS Karvánek (dřív Třebějice), MS Naděje Komárov (dřív Komárov) a MS Hájek Vlastiboř (úřední název „Zaluží - Vlastiboř“, ÚHÚL 3110110049, SVS CZ 31D06329, 1393 ha). Při startu se staré názvy přejmenují; úřední název honitby (Ground) zůstává. Přidávání z aplikace přijde později. Zvolená honitba se pamatuje v cookie `oh_honitba`. V cizí honitbě se uživateli automaticky založí vlastní člen (stejný e-mail a role).
- Údaje honitby (kód ÚHÚL, kód SVS, výměra, kraj, okres, ORP, poznámka) a výchozí poloha mapy se doplní při startu honitbám bez kódu ÚHÚL: Komárov (604 ha), Třebějice (1301 ha, „Třebějice, Závsí, Lžín, Dírná“) a Vlastiboř (1393 ha) z údajů Mysliveckého portálu. Mapa Vlastiboře byla původně vygenerovaná pro sousední honitbu Hlavatce; opraveno (bod ověřen přes WMS GetFeatureInfo, střed mapy v DB se při startu přepíše, pokud zůstal původní). Duplicitní honitby stejného názvu se při startu odstraní (zůstane nejstarší). Hranice honitby (GeoJSON) zatím nejsou; Třebějice mají v hranici prázdné místo po oboře Rokle, která do honitby nepatří.
- Mapa honitby (web, obě honitby): vrstvy jako na Mysliveckém portálu se berou přímo z WMS – hranice katastrálních území (ČÚZK, vrstva `prehledka_kat_uz`) a hranice honiteb (ÚHÚL/NLI, `Honitby_hranice`, červeně). Podklad se přepíná: „Mapa s hranicemi“ (bílá plocha, výchozí), „Letecký snímek“ (ČÚZK ortofoto) a OpenStreetMap. Pohyb mapy je omezen na výsek kolem uloženého středu honitby (min. přiblížení 11). Střed Komárova je opraven na střed celé honitby (49,2540; 14,5936; zoom 14), pokud nebyl změněn ručně.
- Statické snímky honiteb (web): volby „Statický snímek – mapa“ a „– letecký“ (jen pokud existují soubory `wwwroot/maps/<kód ÚHÚL>.json`, `-plain.png`, `-aerial.webp`). Snímek je georeferencovaný (EPSG:3857, hranice v JSON), jen vlastní honitba bez sousedů; obora/enkláva je bílá s červeným obrysem. Body, úlovky i polohy se kreslí nad ním podle GPS. Zapnutí se animovaně přiblíží na honitbu. Snímky generuje `tools/generate-ground-images.py` (NLI + ČÚZK WMS, potřebuje Pillow), hranice z SVG jsou přibližné. Online GeoJSON hranice z DB může mít výřezy (další obrysy Polygonu, např. obora); u Třebějic se obora přidá jako výřez při startu, pokud hranice ještě výřez nemá.

- Mapa honitby má tlačítko „Celá obrazovka“ (Fullscreen API, na zařízeních bez něj mapa roztáhne přes stránku). Statické snímky jsou i pro Vlastiboř (`3110110049`).
- Mapa honitby, úpravy pro úplné členy (jen web): výchozí podklad je statický snímek (volby statického snímku jsou první); na celou obrazovku se snímek přizpůsobí a vyplní celé pozadí. Nadpis ukazuje název honitby velkými písmeny. Body zájmu mají ikony podle typu (posed, krmelec, solnisko, políčko, ostatní). Zaškrtávátko „Ukazovat moji trasu“ nakreslí jen vlastní dnešní trasu (modře); ostatní sdílející členové jsou světle zelené ikony postav bez tras a po kliknutí nabídnou „Napsat zprávu“. Vedle mapy je log zpráv za dnešní den (pražský čas; odeslané i přijaté, zprávy všem), pole „Odeslat všem“ a pro hospodáře, předsedu a admina tlačítko „Příkaz“ (červená zpráva viditelná všem, navíc červený pruh nad mapou). Odesílatele určuje přihlášený uživatel na serveru; text se do mapy vkládá jako text. Aktualizace okamžitě (notifikace na serveru) a po 20 s dotazem. Honec, Adept a Host chat ani trasu nevidí.
- Přehled (úvodní stránka): nahoře vlevo počasí (aktuální stav, dalších 24 hodin od aktuální hodiny i přes půlnoc (kliknutím na hodinu se otevře okno s podrobnostmi), karta je zmenšená na cca 75 %; místní čas honitby z Open-Meteo, ne čas serveru), nahoře vpravo karta „Co smíš dnes lovit“ bez posouvání (menu zvěře ve dvou sloupcích). Pod tím rychlé akce, nejbližší akce a plnění plánu.
- Role a oprávnění: typ uživatele (účet) je oddělený od funkce v honitbě. Hospodář (role Hospodář nebo výčet Admin) je vždy administrátor; předseda je administrátor jen s příznakem `Members.IsAdmin`. Správce (licence, více honiteb) se zatím pozná přepínačem honiteb, pro role hospodář, předseda a admin; plná vazba účet ↔ honitby přijde později. Sekce „Hospodaření“ (dřív Administrace) je pro předsedu jen ke čtení, včetně Doby lovu, Číselníků a Normované/Nenormované zvěře; zapisuje jen hospodář (politika `Hospodar`). Předseda s příznakem Admin vidí Zálohu. Příznak Admin nastavuje v Členech jen administrátor; synchronizace ho z klienta nepřebírá. Role Honec a Adept (výčet `MemberRole.Beater`, `Candidate`, hodnoty 6 a 7) slouží jen k evidenci: nejsou v žádné politice, takže mají stejně omezený přístup jako Host. Věk (honec od 15 let, lovecký lístek od 16 let) zákon vyžaduje, ale aplikace ho nehlídá; zaregistrováním člena hospodář potvrzuje, že podmínku splňuje.
- Po vytvoření účtu členu s e-mailem se nabídne odeslání přístupu e-mailem (ano/ne). Funguje jen při nastaveném SMTP v aplikačním nastavení Azure: `Email__Host`, `Email__Port`, `Email__User`, `Email__Password`, `Email__From`, `Email__FromName`, `Email__EnableSsl`. Bez SMTP se jen zobrazí upozornění. E-mail obsahuje heslo čitelně a doporučuje jeho změnu po přihlášení. V seznamu členů je u člena s e-mailem tlačítko „Odeslat e-mail“ (obálka) s oknem pro předmět a zprávu; zobrazí se jen při nastaveném SMTP a jen vedení (hospodář, předseda, admin). Jméno odesílatele určuje `Email__FromName`.
- Telefon u členů má před číslem výběr mezinárodní předvolby (+421 SK, +48 PL, +43 AT, +49 DE, nakonec +420 CZ); ukládá se jako jeden text, číslo bez známé předvolby zůstane beze změny. Na mapě honitby je pod tlačítky při zjištěné poloze mimo honitbu červeně „Nejste v honitbě, ale X od ní“ (vzdálenost k hranici; výřez uvnitř polygonu, např. obora, se počítá jako mimo). Kreslení a odstranění hranice a pole GeoJSON v Nastavení honitby jsou zatím skryté; kolečko myši na mapě přibližuje plynule po čtvrt úrovních.
- Typ honitby: Volná nebo Obora (Nastavení honitby). V oboře platí doba lovu „v oboře celoročně“ z poznámky u zvěře. Přehled (úvodní stránka) má blok „Co smíš dnes lovit v naší honitbě“ (datum lze změnit, výchozí dnes) podle typu honitby; vidí ho každý přihlášený a bere zvěř zařazenou v Normovaná/Nenormovaná dané honitby; pokud honitba nic nezařadila, ukáže všechnu zvěř s dobou lovu z katalogu. Dobu lovu hospodář upravuje v seznamech Normovaná/Nenormovaná (tužka u řádku). Doba lovu se do seznamu zkopíruje při zaškrtnutí v Doby lovu. Bažantnice a oplocené vinice se zatím nezohledňují.
- Hospodaření (dřív Administrace):
  - Doby lovu: tři skupiny (Spárkatá, Drobná, Zvěř myslivosti škodící) se přepínají výběrem jedné kategorie nad tabulkou (nadpis ukazuje vybranou), výchozí je Spárkatá; jen ta se dělí na pohlaví a věkové třídy. Věkové třídy samce jsou na jednom řádku (např. „daněk, I., II., III. věková třída“). Hlavička sloupců Normovaná/Nenormovaná má zaškrtávací políčko „vybrat vše“ pro zobrazenou kategorii. Zaškrtnutí se zatím jen eviduje (počet nepřenesených změn) a do databáze se zapíše až tlačítkem „Přenést do honitby“ vpravo nad tabulkou (s indikátorem průběhu, „Zrušit změny“ je zahodí); už zařazená zvěř je zaškrtnutá. Přepínač kategorií je těsně nad tabulkou. Zaškrtnutí Normovaná/Nenormovaná platí pro celou zvěř; zvěř bez doby lovu jde jen mezi nenormovanou. Zvěř nemůže být současně v Normovaná i Nenormovaná: zaškrtnutí jednoho políčka druhé odškrtne (i u „vybrat vše“). Po přenosu zabliká v menu skupina „Zvěř obhospodařovaná lovem“ a položky Normovaná/Nenormovaná s malým číslem nově přenesených záznamů (cca 12 s, pak zmizí).
  - Ilustrační výběr: každé honitbě, která nemá zařazenou žádnou zvěř, se při startu zařadí do Normovaná prase divoké, srnec obecný a daněk skvrnitý a do Nenormovaná liška a veškerá zvěř myslivosti škodící (hospodář to může změnit; vyprázdnění všeho se při dalším startu znovu naplní).
  - Zvěř normovaná a nenormovaná: seznamy s volitelným alternativním názvem kategorie (např. mládě), který má ve výběrech přednost.
  - Všechny výběry zvěře (úlovky, plán, stavy, úhyn, škody) nabízejí jen zvěř zařazenou v Doby lovu.
  - Číselníky: úprava názvů položek rozbalovacích seznamů (kódy jsou pevné).
- Akce: „Myslivecký ples“ a „Poslední leč“.
- Řazení vzestupně a sestupně ve všech tabulkách.
- Další moduly webu: Nástěnka, Dokumenty, Brigády, Pokladna, Povolenky, Krmení, Stavy zvěře, Uhynulá zvěř, Škody.
- Menu (web): Hospodaření (vidí hospodář, předseda, admin) obsahuje jako první vnořenou skupinu Spolek (Nástěnka, Dokumenty, Brigády, Pokladna, Povolenky, Nastavení honitby), dále Zákon o myslivosti, Zvěř, Číselníky a jako poslední Záloha. V mobilní aplikaci zůstává Záloha samostatně. Odkaz Mapa honitby je v menu jen pro hospodáře, předsedu a admina; ostatní se na mapu dostanou z přehledu. Nástěnka je na přehledu jako běžící titulky (platná oznámení, připnutá první; po najetí myší se zastaví, klik otevře Nástěnku); jen web.
- Honec a Adept vidí Mapu honitby jen pro čtení (změna podkladu a zoom; bez bodů, úlovků a poloh členů). Host, Honec a Adept neplatí členský příspěvek (ve Členech je uvedeno neplatí, bez upozornění na dluh).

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
- Štítky se přepisují jen v procesu webu, klient používá výchozí názvy. Přepsané názvy se načítají jen pro výchozí honitbu (MS Karvánek), v ostatních honitbách platí výchozí.
- Normovaná a nenormovaná zvěř je statický seznam, který se mění jednou ročně.

Schéma databáze a zapojení do architektury: [databaze.md](databaze.md).
