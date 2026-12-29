---
name: konkurence-srovnani
description: Srovnání OrdoHuberti s iHonitba, eMyslivost a Hunterra podle nezávislého srovnání myslivecke-aplikace.cz (36 funkcí). Obsahuje matici funkcí, co mají všichni, co má jen jedna aplikace, co nám chybí a doporučené pořadí doplnění. Použít při plánování funkcí, určování priorit, úpravě srovnávací stránky na propagačním webu a při odpovědích zákazníkům „co umíte oproti konkurenci“.
---

# OrdoHuberti vs. iHonitba, eMyslivost a Hunterra

Doplňuje skill `ihonitba-srovnani` (hloubkový rozbor iHonitby po jednotlivých stránkách). Tento skill srovnává **všechny tři** konkurenty a hlavně hledá funkce, které **má jedna aplikace a ostatní ne**, abychom neměli žádnou mezeru.

## Zdroj a jeho omezení

- Zdroj: `https://www.myslivecke-aplikace.cz/` (Nuxt, data jsou v HTML tabulky; aktualizace stránky 15. 9. 2026, ceny k 24. 12. 2026). Je to **srovnání třetí strany podle veřejných informací**, ne ověřený audit. Autor hodnotí iHonitbu nejvýš, proto jeho bodové hodnocení (1–10) **nepřebírat** a nepoužívat v našich materiálech.
- Stránka si sama odporuje: v tabulce má eMyslivost MYSL 1, 2, 3, 4, 6, 7, 8, v odpovědi na FAQ jen MYSL 4, 6, 7 a 8. V materiálech tedy tvrdit jen „podle veřejných informací“.
- Ceny konkurence (veřejné ceníky): iHonitba 30 dní zdarma, BASIC 2 399 Kč/rok (do 50 plomb), PROFI 3 599 Kč/rok; eMyslivost první rok zdarma, pak 2 000 Kč (do 40 ks spárkaté) nebo 4 000 Kč/rok; Hunterra správa honitby Free (10 položek plánu, 5 povolenek, 50 plomb) a Premium 2 495 Kč/rok (běžně 4 990). Před použitím vždy ověřit u poskytovatelů.
- Stav OrdoHuberti ověřit vždy v kódu (`OrdoHuberti.Shared\Layout\NavMenu.razor`, `@page` stránky, `Models\Domain.cs`). Matice níže je **stav k 26. 12. 2026** a stárne.
- Texty, grafiku a vzhled konkurence nekopírovat. Přebírá se jen seznam funkcí jako fakt.

## Matice funkcí

Značení: **A** má, **–** nemá, **Č** částečně. Poslední sloupec je OrdoHuberti (OH) s poznámkou, co přesně chybí.

| Funkce | iH | eM | Hu | OH | Poznámka k OH |
|---|---|---|---|---|---|
| Evidence úlovků | A | A | A | **A** | Lovecký deník `/ulovky`, mobil i web |
| Nahlášení úlovku se schválením | A | – | – | **A** | `/nahlaseni` (web i mobil): host, honec a adept úlovek nahlásí (`HarvestReport`, stav Čeká/Schváleno/Zamítnuto), hospodář schválí (vznikne záznam v deníku na jméno nahlašovatele) nebo zamítne s důvodem; počet čekajících na Přehledu; synchronizace `ChangeSet.Reports` (hospodář vidí vše, ostatní jen své) |
| Deník prohlížitele | A | – | A | **A** | Pole prohlížitele u úlovku |
| Tisk štítků k trofejím | A | – | – | **–** | Č: tisk z úlovku (`HarvestPrints`, web, Lovecký deník → tisk); chybí úřední vzor a PDF |
| Lístek o původu zvěře | A | – | – | **–** | Č: tisk z úlovku (`HarvestPrints`, web); chybí úřední vzor a PDF |
| Správa plomb | A | A | A | **A** | `/plomby`, rozsah, přidělení členu; mobil: přehled `/plomby-mobil` (jen čtení, filtr Moje/Skladem/Přidělené/Použité) a výběr plomby při zápisu úlovku (plomby se do zařízení stahují synchronizací, `ChangeSet.GameTags`) |
| Formulář „Seznam využitých plomb“ | A | – | – | **A** | `/plomby/vyuzite` |
| Generování povolenky | A | A | A | **A** | Tisk z `/povolenky` (`PermitPrints`, web) |
| Tisk povolenky (formát karty) | A | A | A | **A** | Karta 85,6 × 54 mm a podmínky, tisk z prohlížeče |
| Formuláře MYSL | vše | 1–4, 6–8 | 1–5, 7, 8 | **Č** | Vyplněné Mysl 1, 2, 3 a 8; u 4–7 jen titulní strana |
| Peněžní deník | A | A | – | **A** | Pokladna `/pokladna`; chybí export XLSX a přednabízení záznamů |
| Deník brigád | A | – | – | **A** | `/brigady`, hodiny členů |
| Sčítání zvěře | A | – | A | **A** | Stavy zvěře `/stavy-zvere`; propis do Mysl 7 ověřit |
| Veterinární zpráva (žádanka) | A | – | A | **–** | Č: tisk žádanky z úlovku (`HarvestPrints`, web); bez odeslání a bez úředního vzoru |
| Evidence loveckých psů | A | A | – | **–** | Odloženo uživatelem na později |
| Plán lovu a statistika | A | A | A | **A** | `/hospodareni/plany`, plnění plánu; chybí samostatné statistiky po třídách |
| Správa členů a oprávnění | A | A | A | **A** | Pevné role; chybí nastavitelná oprávnění po funkcích |
| Správa nadcházejících událostí | A | – | – | **A** | `/akce`; chybí export do kalendáře (ICS) a e-mailové oznámení |
| Organizace společných lovů | A | – | A | **Č** | Leče s editorem, akce, sdílení polohy; chybí průvodce honem, bezpečnostní protokol a veřejná stránka honu |
| Optimalizace pro mobil | A | A | A | **A** | Web i MAUI aplikace |
| Offline režim | – | A | A | **A** | Mobilní aplikace se synchronizací (`LocalSyncStore`) |
| Mapové podklady | A | A | A | **A** | Hranice, body zájmu, leče, letecký snímek; chybí lovecké úseky |
| Rezervace kazatelen a posedů | A | A | A | **Č** | `/rezervace` (web): den + část dne, kolize stejného místa; chybí kontrola okruhu 300 m a mobil |
| Fotodokumentace úlovků | A | A | A | **A** | Mobil: tlačítko „Vyfotit úlovek“ rovnou s GPS; web: přiložení souboru; max. 10 fotek po 6 MB; mobil vidí jen fotky pořízené na tomto zařízení (fotky z webu se do mobilu nestahují) |
| GPS lokace úlovků | A | A | A | **A** | Souřadnice u úlovku |
| Správa více honiteb | A | A | A | **A** | Výběr honitby, administrace honiteb |
| Sdílení polohy lovců | – | – | A | **A** | Barvy, trasy, radar, automatické vypnutí; v tomto jsme s Hunterrou |
| Mapa padlých ran | A | – | – | **–** | Jen iHonitba |
| Integrace GPS obojků (Garmin, Dogtrace) | – | – | A | **–** | Jen Hunterra; závisí na evidenci psů |
| Livechat | A | – | – | **A** | `ChatService` |
| Datová schránka | A | – | – | **A** | Administrace → Datová schránka (`/administrace/datova-schranka`): přístup k ISDS (heslo zašifrované), test přihlášení, odeslání zprávy s přílohami včetně vyplněných Mysl 1–8, seznam přijatých (jen výpis, nestahuje se) a odeslaných. Ověřeno jen na simulované odpovědi, ne na živé schránce |
| Dokumenty honitby | A | – | – | **A** | `/dokumenty` |
| Přenos dat z jiné aplikace | A | – | – | **Č** | Máme import z eMyslivosti (Administrace → Migrace dat → eMyslivost, XLSX: členové, poplatkoví lovci, plomby, úlovky, peněžní deník, s kontrolou před importem). Chybí Hunterra |
| Nastavení upozornění | A | A | A | **Č** | Upozornění na Přehledu; chybí push a e-mail s nastavením. Člen si v Administrace → Můj profil (`/administrace/muj-profil`) nastaví preferovaný kanál a souhlas (e-mail, Telegram, SMS, WhatsApp, Signal, Messenger). Hospodář a předseda posílají v Administrace → Zprávy členům (`/administrace/zpravy-clenum`) jednu zprávu více členům podle jejich kanálu: e-mail a Telegram odešle aplikace sama (bot po spárování přes `t.me/bot?start=kód`, vyžaduje `Telegram__BotToken`), WhatsApp/SMS/Signal/Messenger jsou připravené odkazy na jedno klepnutí (Signal a Messenger přes kopii textu); je historie (`MessageLog`) |
| Profil člena | – | – | – | **A** | Administrace → Můj profil: vlastní jméno, tituly, telefon, komunikační preference; správce vidí záložku Kontakty členů. Připraveno na další osobní volby (barvy, profilový obrázek, šablona dopisu) |
| Podpora dronů (DJI, ortofoto) | – | – | A | **–** | Jen Hunterra |
| Kniha návštěv honitby | – | – | A | **Č** | `/kniha-navstev` (web), zápis ručně; chybí automatická evidence |
| Vícejazyčná podpora | A | – | A | **–** | Máme jen češtinu |

Souhrn: z 36 funkcí máme celé **21**, částečně **8**, chybí **7** (od 26. 12. 2026: tisk úlovku, povolenka, rezervace a kniha návštěv jsou jen na webu).

## Co máme navíc (žádná ze tří aplikací to v srovnání neuvádí)

Editor leče s přepočtem rozlohy a zastoupením pozemků (pole, les, voda, ostatní); asistentka Diana (pravidlová, bez externí AI), která umí zapsat zvěř do honitby i libovolnou hodnotu plánu, otevřít formuláře s předvyplněním ve většině modulů, odpovídat nad daty (doby lovu, plomby, krmení, úhyn, škody, pokladna, rezervace, stavy zvěře, platnost průkazů) a potvrdit účast na akci, vše podle role a s rozlišením web × mobil; počasí s fází měsíce; „Co smím dnes lovit“ s počasím; honitba z katalogu (hranice, kraj, okres, držitel); normovaná a nenormovaná zvěř s plánem chovu a lovu a doby lovu; krmení a solení; uhynulá zvěř; škody zvěří; nástěnka; číselníky po honitbách; oddělená databáze a záloha pro každý spolek; zakládání zákaznických instancí (`OrdoHuberti.Control`).

## Funkce, které má jedna aplikace a ostatní ne (hlídat jako první)

| Jen | Funkce | Proč je důležitá |
|---|---|---|
| iHonitba | Štítky k trofejím, lístek o původu, mapa padlých ran, datová schránka, přenos dat z jiné aplikace, všechny formuláře MYSL | Jádro jejich prodeje (formuláře a úřední komunikace) |
| Hunterra | GPS obojky, drony DJI, kniha návštěv, MYSL 5 | Nástroje pro společné lovy a hosty |
| eMyslivost | Nic jedinečného; je to „základ + offline + psi + peněžní deník“ | Jejich výhodou je cena (první rok zdarma) |

## Doporučené pořadí doplnění

Mezery rozdělené podle toho, kolik konkurentů funkci má (čím víc, tím spíš ji zákazník čeká):

1. ~~Fotografie úlovků~~ hotovo (ukládají se v databázi honitby, ne v Azure Blob). Zbývá stahování fotek z webu do mobilu a fotka na tištěném lístku/štítku.
2. **Rezervace kazatelen a posedů** (všichni tři), včetně kontroly kolize v okruhu 300 m (podle iHonitby). Navazuje na Body zájmu.
3. **Upozornění**: e-mail a push v MAUI, nastavení po typech. Dnes máme jen upozornění na Přehledu.
4. **Lístek o původu zvěře** a **tisk povolenky v kartovém formátu**, **generování povolenky** (PDF z dat).
5. **Štítky k trofejím** a **veterinární žádanka** (PDF z úlovku).
6. **Zbylé tiskopisy MYSL 4–7** (iHonitba všechny, Hunterra 4, 5, 7) a **export XLSX** (pokladna, úlovky, plomby).
7. ~~Přenos dat z eMyslivosti~~ hotovo (`/administrace/migrace-dat/emyslivost`, ověřeno na kopii DB v čisté honitbě; zařízení a psi se neimportují). Zbývá **import z Hunterry** (úlovky a plomby z XLSX).
8. **Lovecké úseky** a **mapa padlých ran**.
9. **Evidence loveckých psů** (odloženo uživatelem), poté **GPS obojky** (Garmin, Dogtrace).
10. **Organizátor společných lovů** (průvodce, bezpečnostní protokol, veřejná stránka) a **kniha návštěv**.
11. **Vícejazyčnost**, **drony** až nakonec (datová schránka je hotová).

## Pravidla pro práci s tímto skillem

- Před přidáním funkce ověř v kódu, zda už neexistuje, a po dokončení uprav příslušný řádek matice **i** srovnávací stránku `OrdoHuberti.Promo\srovnani.html` (obě musí říkat totéž).
- Do veřejných materiálů dávej jen to, co v aplikaci skutečně je. „Částečně“ pojmenuj konkrétně; plány a nehotové věci uváděj jako plány.
- Ceny a funkce konkurence uváděj s vyhrazením „podle veřejných informací k datu“ a odkazem na jejich ceníky; nehodnoť je bodově.
- Přihlašovací údaje k cizím aplikacím nezadávej ani neukládej.
- Prioritu potvrzuje uživatel. Nic se nenasazuje bez jeho souhlasu („nasaď“, „ano“, „go“).
