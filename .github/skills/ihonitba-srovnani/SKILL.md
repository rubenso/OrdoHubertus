---
name: ihonitba-srovnani
description: Srovnání OrdoHuberti s konkurenční aplikací iHonitba (app.ihonitba.cz, ihonitba.cz): co iHonitba umí a nám chybí, co máme navíc, doporučené pořadí doplnění. Použít při plánování dalších funkcí, při rozhodování o prioritách a při přípravě podkladů pro zákazníky.
---

# OrdoHuberti vs. iHonitba: co nám chybí

Srovnání se všemi třemi konkurenty (iHonitba, eMyslivost, Hunterra) a aktuální stav je ve skillu `konkurence-srovnani`; tento soubor je hloubkový rozbor jen iHonitby.

iHonitba (`https://ihonitba.cz`, vlastní aplikace `https://app.ihonitba.cz`) je web + iOS + Android pro správu honitby. Cílí hlavně na vyplňování formulářů MYSL, evidenci úlovků a plomb. Je to nejbližší srovnatelný produkt.

## Zdroje a jejich omezení

- **Veřejné stránky** `https://ihonitba.cz/<funkce>` popisují každou funkci (seznam v tabulce níže). Z nich vychází toto srovnání. Stránky jsou psané marketingově a nic nevypovídají o hloubce funkce, pole formulářů ani o tom, jak se chovají okrajové případy.
- **Aplikace** `https://app.ihonitba.cz/...` je za přihlášením. Odkaz `https://app.ihonitba.cz/chases/<id>/tags/` je stránka **Plomby** konkrétní honitby (`chases` = honitby, `tags` = plomby) a anonymně se přesměruje na `/login`. Bez přihlášení se do ní nedá nahlédnout. Pro hloubkové srovnání musí uživatel dodat snímky obrazovek nebo zkušební účet; nesmí se zadávat ani ukládat cizí přihlašovací údaje.
- Stav OrdoHuberti ověřit vždy v kódu (`OrdoHuberti.Shared\Layout\NavMenu.razor`, stránky `@page` v `OrdoHuberti.Web\Components` a `OrdoHuberti.Shared\Pages`, modely v `OrdoHuberti.Shared\Models\Domain.cs`). Tato tabulka je stav k 24. 12. 2026 a stárne.

## Srovnání funkcí

Stav: **Máme** (obdobná funkce existuje), **Částečně** (základ je, chybí podstatná část), **Chybí**.

| iHonitba | Co iHonitba nabízí | OrdoHuberti | Co konkrétně chybí |
|---|---|---|---|
| Plomby (`/plomby`, `/plomby-seznam`) | Naskladnění plomb zadáním počtu a čísel, přiřazení členům, aktuální stavy, filtr, export PDF/XLSX, tisk seznamu využitých plomb, odkaz plomba → úlovek | **Částečně** (`/plomby`, `/plomby/vyuzite`; jen web) | Máme: číselník plomb (`GameTag`), hromadné naskladnění rozsahem nebo seznamem, přidělení členu, stav (skladem, přidělená, použitá), vazba plomba → úlovek (`HarvestRecord.TagNumber`, kontrola duplicity), seznam využitých plomb s tiskem a CSV. Chybí: filtr podle stavu, export PDF/XLSX, odkaz z plomby přímo na úlovek. Mobil: přehled plomb `/plomby-mobil` (jen čtení) a výběr plomby u úlovku; naskladnění a přidělení zůstává ve webu. |
| Úlovky (`/ulovky`) | Filtr (implicitně aktuální myslivecký rok), export PDF/XLSX, protokol z veteriny, cena za kg zvěřiny, body CIC, medaile, fotografie, místo úlovku, informace prohlížitele, **lístek o původu zvěře** na dva kliknutí | **Částečně** (Lovecký deník, `/ulovky`) | Máme datum, zvěř, člena, hmotnost, místo, GPS, poznámku, číslo plomby, body CIC, medaili, cenu za kg, číslo veterinárního protokolu a prohlížitele (pole jsou i v mobilní synchronizaci). Chybí: fotografie, lístek o původu, výchozí filtr na myslivecký rok, export do PDF/XLSX (máme CSV). |
| Trofeje (`/trofeje`) | Přehled trofejové zvěře, body CIC, medaile, fotografie, tisk štítků na trofej | **Chybí** | Evidence trofejí a tisk štítků. Závisí na rozšíření úlovku. |
| Mapa úlovků (`/mapa-ulovku`) | Mapa všech úlovků, detail, filtry | **Částečně** | Úlovek má souřadnice a mapa honitby existuje (`/honitba/mapa`). Ověřit, zda mapa úlovky zobrazuje a filtruje. |
| Mapa padlých ran (`/mapa-padlych-ran`) | Zaznamenání každé padlé rány, oznámení správci | **Chybí** | Záznam rány (čas, místo, lovec), oznámení hospodáři. |
| Členové (`/clenove`) | Správa členů, upozornění na konec platnosti loveckého lístku, filtry, export PDF/XLSX, **pozvánka e-mailem** a registrace člena | **Máme** | Doplnit: export PDF/XLSX, pozvánka člena e-mailem do honitby. Platnost lístku a zbrojního průkazu v modelu je (`HuntingTicketValidTo`, `FirearmLicenseValidTo`). |
| Oprávnění členů (`/opravneni`) | Správce nastavuje jednotlivá oprávnění členů, „vlastní záznamy“ vs. „všechny záznamy“ | **Částečně** | Máme pevné role (`MemberRole`, politiky v `Security.cs`). Chybí nastavitelná oprávnění po funkcích a rozlišení „jen vlastní/všechny“. |
| Povolenky (`/povolenky`) | Evidence povolenek, automatická kontrola platnosti, tisk ve formátu platební karty | **Máme** (Povolenky hostů) | Ověřit tisk a kontrolu platnosti. |
| Deník brigád (`/denik-brigad`) | Evidence brigád a účastníků, přehled hodin, tisk | **Máme** (`/brigady`) | Ověřit tisk přehledu odpracovaných hodin. |
| Lovečtí psi (`/lovecti-psi`) | Evidence psů, fotky průkazu, propis do MYSL, export PDF/XLSX | **Chybí** | Celá evidence psů (včetně fotek průkazu). |
| Zařízení honitby (`/zarizeni-honitby`) | Seznam zařízení, stav a údržba, fotka, mapa, propis do MYSL | **Částečně** (Body zájmu, `/honitba`) | Máme typ (posed, krmelec, solisko, políčko), polohu a poznámku. Chybí fotka, stav a údržba, propis do formulářů MYSL. |
| Rezervace zařízení (`/rezervace-zarizeni`) | Rezervace zařízení na datum a čas, přehled, upozornění na kolegu do 300 m | **Chybí** | Rezervace a kontrola kolize v okruhu 300 m. |
| Lovecké úseky (`/lovecke-useky`) | Kreslení úseků do mapy, barva, správci úseku, rezervace úseku | **Chybí** | Polygony úseků v mapě, přiřazení členů. Souvisí s tím, že hranici honitby zatím nemáme jako vektor (viz skill `ordo-provisioning`). |
| Plány lovu (`/plany-lovu`) | Plán z minimálních a normovaných stavů a jarního sčítání, výpočet přírůstku a odlovu, uložení rozpracovaného plánu, plnění plánu ve statistikách | **Máme** (`/hospodareni/plany`) | Porovnat hloubku výpočtu (přírůstek, převody samců mezi věkovými třídami, odhad stavu příštího jara). |
| Sčítání zvěře (`/scitani-zvere`) | Záznamy o sčítání v mysliveckém roce, propis do MYSL 7, 1-01, 1, 2, 3 | **Máme** (Stavy zvěře, `/stavy-zvere`) | Propis do tiskopisů. |
| Pokročilé údaje (`/pokrocile-udaje`) | Minimální a normované stavy, údaje pro MYSL 1-01, 1, 2, 6 | **Máme** (Zvěř normovaná, nenormovaná, doby lovu, číselníky) | Ověřit, které údaje MYSL 6 vyžaduje. |
| Formuláře MYSL (`/formulare`) | „Nejdůležitější část aplikace“: **předvyplněné formuláře na dvě kliknutí** z dat v aplikaci, záloha formulářů po mysliveckých rocích | **Částečně** (Tiskopisy, `/hospodareni/tiskopisy`) | Nabízíme ke stažení prázdné vyplnitelné tiskopisy Mysl 1 až 8. Chybí **automatické předvyplnění z dat aplikace** a archiv vyplněných formulářů po letech. Je to hlavní prodejní argument iHonitby, proto vysoká priorita. |
| Veterinární správa (`/veterinarni-sprava`) | Předvyplnění žádanek na vyšetření pro veterinární správu | **Chybí** | Předvyplněná žádanka z úlovku. |
| Datová schránka (`/datova-schranka`) | Propojení datové schránky honitby, příjem a odeslání zpráv, odeslání formulářů MYSL na ORP | **Hotovo (omezeně)** | `/administrace/datova-schranka`: odeslání zprávy a vyplněných Mysl 1–8, výpis přijatých a odeslaných zpráv, test přihlášení. Chybí vyhledání příjemce (zadává se ID schránky) a stahování přijatých zpráv (záměrně, stažení má právní účinek doručení). Živě neověřeno. |
| Statistiky (`/statistiky`) | Úlovky podle věkových tříd, plnění plánu lovu, tisk | **Částečně** | Plnění plánu máme (`PlanProgress`, Přehled). Chybí samostatná stránka statistik po věkových třídách a tisk. |
| Události (`/udalosti`) | Plánování, e-mailové oznámení, přidání do osobního kalendáře, zpětné doplnění informací po události, propis do MYSL 5 | **Máme** (Akce, `/akce`) | Doplnit: přidání do kalendáře (ICS), e-mailové oznámení, doplnění údajů po skončení akce. |
| Organizátor společných lovů (`/organizator-spolecnych-lovu`) | Krokový průvodce honem: typ lovu, časová osa, vedoucí, lovená zvěř, **plán leče zakreslený v mapě** (hranice, směr tlaku, pozice střelců, značky), bezpečnostní protokol, **veřejná URL se všemi informacemi** | **Částečně** (Leče, `/honitba/lece`, akce typu Hon a Naháňka) | Máme leče a akce. Chybí průvodce, bezpečnostní protokol a sdílená webová stránka honu pro účastníky. |
| Livechat (`/livechat`) | Chat jako WhatsApp, odkazy na úlovky, brigády, události, zařízení, členy, fotky a poloha | **Máme** (`ChatService`) | Ověřit sdílení fotek, polohy a odkazů na záznamy. |
| Nastavení upozornění (`/nastaveni-upozorneni`) | Mobilní push a e-mailová upozornění po typech událostí, nastavení podle oprávnění, hromadné nastavení správcem | **Chybí** | Máme jen upozornění na Přehledu (platnost dokladů apod.). Chybí push (MAUI) a e-mailové upozornění s nastavením po typech. Základ je hotový: Administrace → Můj profil ukládá preferovaný kanál a souhlas člena (entita `MemberPreference`, nesynchronizuje se), včetně Telegramu; Administrace → Zprávy členům (`BulkMessageService`) posílá hromadnou zprávu podle kanálu (e-mail a Telegram automaticky, ostatní jako odkaz). |
| Peněžní deník (`/penezni-denik`) | Příjmy a výdaje, **přednabízené záznamy** (přidat/ignorovat), export XLSX | **Máme** (Pokladna, `/pokladna`) | Chybí přednabízení záznamů (např. členské příspěvky, povolenky) a export XLSX. |
| Dokumenty (`/dokumenty`) | Hromadné nahrávání, přejmenování, hledání, přístup podle oprávnění | **Máme** (`/dokumenty`) | Ověřit hromadné nahrávání a přístup podle oprávnění. |
| Migrace dat (`/migrace-dat`) | Import z **EMyslivosti** (členové, plomby, úlovky, zařízení) a z **Hunterry** (úlovky a plomby z XLSX) s kontrolou před importem | **Částečně** | Import z eMyslivosti hotov (`/administrace/migrace-dat/emyslivost`); chybí Hunterra. |
| Mobilní aplikace | Web, iOS, Android | **Částečně** | Máme web a MAUI Blazor Hybrid. Android build po poslední změně sdíleného kódu neověřen, iOS neřešeno. |

## Co máme navíc (iHonitba to ve veřejném popisu nemá)

Krmení a solení, uhynulá zvěř, škody zvěří, měsíční hlášení, nástěnka, doby lovu a číselníky s úpravami po honitbách, normované a nenormované stavy zvěře, AI pomocník Diana (plovoucí okno), počasí na Přehledu, import údajů honitby z ÚHÚL (kód, výměra), tituly u jmen členů, více honiteb a SaaS řídicí vrstva (`OrdoHuberti.Control`, viz skill `ordo-provisioning`) včetně zakládání zákaznických instancí. Obchodní model iHonitby je „jedna honitba = jeden tarif“, kde stačí, aby aplikaci používal hospodář; tomu odpovídá i náš případ, kdy člen nemusí mít účet.

## Doporučené pořadí doplnění

Pořadí vychází z toho, co iHonitba sama označuje za hlavní důvod existence (formuláře MYSL), a z návaznosti funkcí:

1. **Plomby** a rozšíření **úlovku** (číslo plomby, fotografie, CIC body a medaile, cena za kg, prohlížitel). Odblokuje trofeje, lístek o původu, veterinární žádanku a formuláře.
2. **Lístek o původu zvěře** (PDF z úlovku) a **předvyplnění tiskopisů MYSL** z dat aplikace (MYSL 1, 1-01, 2, 5, 6, 7), archiv po mysliveckých rocích.
3. **Export PDF/XLSX** (úlovky, plomby, členové, pokladna) místo samotného CSV a **statistiky** po věkových třídách s tiskem.
4. ~~Import z EMyslivosti~~ hotovo (`/administrace/migrace-dat/emyslivost`, kontrola dat před importem); zbývá **import z Hunterry**.
5. **Lovečtí psi**, **trofeje** a štítky, **veterinární žádanka**.
6. **Upozornění** (e-mail, push v MAUI) a pozvánky členů e-mailem; nastavitelná **oprávnění**.
7. **Lovecké úseky**, **rezervace zařízení** (kontrola 300 m), **mapa padlých ran**.
8. **Organizátor společných lovů** (průvodce, bezpečnostní protokol, veřejná stránka honu).
9. **Datová schránka** (ISDS): hotovo v základní podobě, zbývá vyhledání příjemců a živé ověření.

## Pravidla pro práci s tímto skillem

- Před přidáním funkce ověř v kódu, zda už neexistuje (tabulka může být zastaralá), a po dokončení uprav příslušný řádek tabulky.
- Nekopíruj texty, grafiku ani vzhled iHonitby. Přebírá se jen **seznam funkcí** jako inspirace; podobu a texty navrhuj vlastní. Formuláře MYSL jsou úřední tiskopisy (vyhláška č. 553/2004 Sb.), jejich obsah se přebírat smí.
- Přihlašovací údaje k cizí aplikaci nezadávej, neukládej ani nesdílej. Pro hlubší srovnání použij snímky obrazovek od uživatele.
- Prioritu a pořadí potvrzuje uživatel. Nic se nenasazuje bez jeho souhlasu (pravidlo projektu: nasazovat až na „nasaď to“, „ano“ nebo „go“).
