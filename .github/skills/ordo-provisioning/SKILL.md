---
name: ordo-provisioning
description: Zakládání a podpora zákaznických instancí OrdoHuberti (řídicí vrstva, objednávky a licence, import honitby, vstup podpory). Použít při práci na admin aplikaci provozovatele nebo při zakládání či správě instancí zákazníků.
---

# OrdoHuberti: zakládání instancí a podpora zákazníků

Provozovatel (vývojář) prodává aplikaci myslivecským spolkům. Pro každého zákazníka založí z admin aplikace instanci s výchozím nastavením. Tento skill popisuje cílový model a pravidla. Je to návrh: dokud to není v kódu, ověř stav v repozitáři a nic nepředpokládej.

## Architektura

- **Řídicí vrstva** (admin aplikace provozovatele, vlastní DB): zákazníci, objednávky/licence, instance, stav, verze, auditní log. Oddělená od datové vrstvy, vlastní přihlášení s MFA, dostupná jen provozovateli.
- **Datová vrstva** (instance zákazníka): dnešní aplikace OrdoHuberti (Web + MAUI), tenanty = honitby.
- Model: `Zákazník → Instance → Honitby`. Teď 1:1, model ale nesmí omezovat na jednu honitbu.
- Všechna data zákazníků leží v Azure u provozovatele. Dnes je SQLite a jedna DB s tenanty (`Tenant`). Registr instancí navrhnout tak, aby šla DB pro zákazníka později oddělit (výběr připojení podle instance při každém požadavku).
- Honitba „MS Karvánek DEV“ je vývojová a není obchodní položka. Demo a vývoj nesmí sdílet data se zákaznickými instancemi.

## Role (tři úrovně)

| Úroveň | Kdo | Poznámka |
|---|---|---|
| Platforma | provozovatel | Jen v admin aplikaci. V instancích se neobjevuje v uživatelích ani členech. |
| Správce instance | pověřená osoba zákazníka (i IT mimo myslivost) | Technický účet, nemusí být členem spolku. Dnešní příznak `Member.IsAdmin` to nepokrývá; vyžaduje účet bez `MemberId` (claims transformace `MemberClaimsTransformation` s tím musí počítat). |
| Funkce v honitbě | hospodář, předseda, pokladník, člen, host, honec, adept | Dnešní `MemberRole` a politiky v `Security.cs`. |

## Založení instance (tlačítko „Založit instanci OrdoHuberti“)

1. Vstup: obchodní údaje zákazníka, kontaktní osoba, správce instance, seznam honiteb (kódy z evidence), licence (platnost, stav).
2. Vytvořit instanci a tenanty ze šablony výchozího nastavení (číselníky, seznam zvěře, doby lovu; seed v `DbTenantContext`). Operace musí být opakovatelná a nesmí vytvořit duplicitu při opakování.
3. Naimportovat honitbu (viz „Import honitby“ níže). Při selhání nabídnout ruční zadání polohy/hranice přes GPS v mobilní aplikaci a přenos do instance.
4. Založit účet správce instance (e-mail s nastavením hesla, `/nastavit-heslo`).
5. Nastavit stav instance „zkušební“, zapsat do auditního logu.

## Import honitby (ověřeno průzkumem)

Myslivecký portál (`portal.nasemapy.cz/app/mysliveckyportal/honitby/view/`, HSLayers/ExtJS) má stálou adresu stránky, ale data tahá dotazy na pozadí. Nic z toho není oficiální API, může se změnit.

- **Atributy honitby (spolehlivé, oficiální):** WMS ÚHÚL/NLI `https://geoportal.nli.gov.cz/wms_mysl/service.svc/get`, vrstva `Honitby_hranice`, `GetFeatureInfo` s `INFO_FORMAT=application/json`. Vrací pro bod `Označení` (kód, např. `CZ3110110052`), `Název`, `Výměra (ha)`. Podporuje EPSG:5514, 3857, 4326 a 32633; verze 1.3.0 u 4326 má pořadí BBOX lat,lon a nezná `CRS:84`. Bod uvnitř často vrací víc honiteb (sousední, obory), proto se vybírá podle kódu/názvu nebo nabídne uživateli.
- **Vyhledání bodu podle názvu (neoficiální):** `GET https://portal.nasemapy.cz/glog/Glog/entry.php?class=Tools.MultiSearchObjects&project=MysliveckyPortal.HonitbyView&searchParams={types:['Search3']}&searchText=<text>&searchLayers=honitby` vrací JSON s `name`, `objectId` a bodem `x`,`y` v S-JTSK (EPSG:5514). Hledá jen předpony jiného pole než zobrazeného názvu (patrně uživatel honitby, např. „MS L“), podle kódu ani názvu honitby nenajde. Pro import proto nespoléhat.
- **Hranice (polygon):** portál ani WMS ji jako vektor nevydávají (WFS zakázán, `GetMap` jen rastr). Polygon se musí získat jinak (ruční kresba, případně oficiální data ÚHÚL ke stažení) a ověřit licenční podmínky. Ověřeno: WMS NLI nemá WFS, `geoportal.uhul.cz` neposkytuje REST adresář ani stažitelná data honiteb a otevřená data se nenašla. Do doby nalezení zdroje je hranice ruční krok (nakreslení v mapě aplikace, jako u stávajících honiteb).
- **Doporučený postup:** kód honitby od zákazníka → poloha (GPS/bod zadaný provozovatelem nebo hledání) → `GetFeatureInfo` → vybrat záznam s odpovídajícím kódem → uložit kód ÚHÚL, název, výměru, střed (převod S-JTSK → WGS84) a zoom. Hranici doplnit samostatným krokem.

## Vstup podpory (provozovatel do instance)

- **Žádný trvalý hash ani společné heslo.** Trvalý odkaz je zadní vrátka.
- Po přihlášení provozovatele (MFA) vygenerovat **jednorázový podepsaný token** s platností maximálně 15 minut, otevřít instanci v nové záložce.
- Relace „podpora“: výrazný pruh, bez záznamu v členech a uživatelích instance, oprávnění správce instance.
- Každý vstup a akce do **auditního logu** (kdo, kdy, instance, důvod).
- Zobrazení osobních dat zákazníka jen na výslovné zadání a v rozsahu nutném pro podporu. Provozovatel je zpracovatel osobních údajů, potřebná je zpracovatelská smlouva (GDPR).

## Datový model řídicí vrstvy (začít zde, až potom tlačítko)

`Zákazník` (obchodní údaje, kontakt), `Objednávka/Licence` (platnost, stav, počet honiteb), `Instance` (zákazník, stav: zkušební/aktivní/pozastavená, verze, připojení), `InstanceHonitba` (kód honitby, tenant), `Audit` (čas, aktér, akce, instance).

## Další témata

Zálohy po instancích, export a smazání dat při ukončení licence, konec licence a pozastavení, aktualizace verzí napříč instancemi.

## Postup práce

1. Nejdřív datový model a oddělená admin aplikace, pak založení instance, import honitby a nakonec vstup podpory.
2. Pracuje se lokálně a na demo datech. Zákaznická data a nasazení až na konec.
3. Před nasazením vždy počkat na výslovný pokyn uživatele („nasaď to“).

## Stav implementace

- Hotovo lokálně: projekt `OrdoHuberti.Control` (Blazor Server, přihlášení heslem `Control:OperatorPassword`, řídicí DB `control.db`): zákazník, objednávka/licence, instance, honitby instance, audit; formulář objednávky s doplněním kódu a výměry z ÚHÚL podle souřadnic; tlačítko „Založit instanci OrdoHuberti“ (`ProvisioningService`, `DatabaseSeeder.ProvisionTenant` v `OrdoHuberti.Data`), opakovatelné.
- Osoby mají samostatně „Titul před“ a „Titul za“ (Control: zákazník, hospodář, správce; aplikace: `Member.TitleBefore/TitleAfter`, zobrazení `Member.DisplayName` = „Ing. Jan Novák, Ph.D.“, `FullName` zůstává jméno bez titulů). Do instance se titul hospodáře předává přes `ProvisionRequest`.
- Licence a obchod: `Order` nese platnost, cenu (`PriceCzk`), číslo faktury a datum úhrady (sloupce se doplňují v `CatalogSchema.UpgradeAsync` se zálohou `control.db`). Stav licence se nikde neukládá, počítá ho `LicenseInfo.Evaluate` ze stavu instance a konce platnosti (Nezaložená, Zkušební, Platná, Brzy končí do 30 dní, Vypršela, Pozastavená). Stránka `/licence` je přehled, v detailu instance se licence upravuje, prodlužuje o 12 měsíců a mění se stav instance; vše se zapisuje do auditu.
- Kopie honitby do jiné instance (`/honitba/kopie`, `ProvisioningService.CopyHonitbaAsync`, `HonitbaCopier` v `OrdoHuberti.Data`): cíl je nová nebo existující instance (kromě zaregistrovaných `EXISTUJICI-*`). Přenese se profil honitby (doplní jen to, co v cíli chybí), nastavení druhů zvěře a dob lovu, názvy číselníků a lhůty plánování; volitelně a po výslovném potvrzení i data bez vazby na osobu (akce, leče, místa srazu, dokumenty, oznámení bez autora, sčítání, plány). Nikdy se nekopírují členové, úlovky, pokladna, polohy, zprávy a škody (jména vlastníků pozemků). Zdroj se jen čte; honitba stejného názvu v cíli se nepřepíše bez výslovného povolení; kopie je zapsána v auditu.
- REST API Controlu (`/api/v1`, `Api\ControlApi.cs`, DTO v `Api\ControlApiContracts.cs`, logika v `Services\BusinessService.cs`, sdílená s webovým UI): autorizace klíčem v hlavičce `Authorization: Bearer` (konfigurace `Control:ApiKey` nebo vygenerovaný soubor `api-key.txt` v datové složce; cookie přihlášení se nepoužívá). Endpointy: `status`, `instances`, `instances/{id}` (+ `provision`, `license`, `license/extend`, `status`), `catalog?q=`, `honitby?filter=all|active|pending|inactive&q=`, `orders`, `honitba/copy`, `backup`, `audit`. Chyby domény vrací 400 s `{ "error": "…" }`, neočekávané 500 bez stack trace. Klíč nikdy neposílat po síti přes http mimo localhost.
- WPF klient `OrdoHuberti.ControlApp` (net10.0-windows, bez NuGet balíčků): volá jen toto API, DTO sdílí odkazem na `ControlApiContracts.cs`. Nastavení v `%AppData%\OrdoHuberti.ControlApp\settings.json`, klíč šifrovaný DPAPI. Okno: seznam instancí, detail s úpravou licence, prodloužením, změnou stavu, založením instance, kopií honitby, nová objednávka s hledáním v katalogu, audit. Záložka Honitby: celý katalog (6206) s filtrem a hledáním; stav honitby = Neaktivní (v žádné instanci), Probíhá aktivace (v instanci, která ještě není založená, `DatabasePath == null`), Aktivní (v založené instanci; shoda přes `CatalogEntryId` nebo kód ÚHÚL). „Aktivovat vybranou…“ (i dvojklik) u neaktivní honitby otevře okno nové objednávky/licence s předvybranou honitbou, u ostatních „Otevřít instanci“. Offline režim a synchronizace nejsou.
- Záloha Controlu (`Services\BackupService.cs`, stránka `/zalohy`, API `GET/POST /api/v1/backup`, tlačítko ve WPF): konzistentní snapshot `control.db` (`VACUUM INTO`) do ZIP, automaticky po startu a pak denně (`BackupScheduler`), ponechá se posledních `Control:BackupKeep` (30). Cíl `Control:BackupDirectory`, jinak `%OneDrive%\OrdoHuberti-Control-zalohy`, jinak `App_Data\backups`. Databáze instancí (osobní údaje členů) jen při `Control:BackupIncludeInstances=true`. `api-key.txt` se nezálohuje. Záloha není šifrovaná.
- Demo (`OrdoHuberti.Web\Services\Demo.cs`, stránka `Components\Pages\Demo.razor` na `/demo`): samostatná instance Webu s `Demo__Enabled=true` a vlastním `DataDirectory`. V demo režimu se nezakládá výchozí honitba ani administrátor. Zájemce vybere honitbu z `Data\katalog-honitby.db` (SQLite, export celého katalogu Controlu: 6206 honiteb včetně hranic, bez držitelů a uživatelů; vzniká `Data\export-katalog.py <control.db>`), zadá spolek, hospodáře a e-mail; vznikne tenant „Spolek (DEMO)“ (`ProvisionTenant` + `TestDataSeeder`), účet a záznam `DemoSignup` v `identity.db`. Stejnou honitbu může mít v demu kdokoli, ale jeden e-mail = jedno demo. Je-li nastaven SMTP, přijde odkaz na heslo, jinak se heslo zobrazí na obrazovce. `DemoCleanupWorker` (interval `Demo__CheckIntervalSeconds`): upomínky 7 a 1 den před koncem, po `ActiveDays` (30) zamčení účtu, po dalších `GraceDays` (14) smazání tenanta (všechny tabulky s `TenantId`), účtu i záznamu. Limity: `MaxActive` (300), `MaxPerIpPerDay` (5), skryté pole proti robotům. V demu je vypnutá správa honiteb, stažení a vytváření záloh přes web (sdílená DB). Ostrou instanci při koupi zakládá Control jako obvykle. Hranice vybrané honitby se zkopírují do dema. Při změně katalogu v Controlu export znovu vygenerovat a demo znovu nasadit. Testovací body (POI, úlovky, nálezy, škody, leče) generuje `TestDataSeeder` vždy uvnitř hranice honitby. Správa dem z Controlu: demo vystavuje `/api/demo-admin/signups` (seznam, `POST .../{id}/extend?days=`, `DELETE .../{id}`) chráněné klíčem `Demo__AdminKey` (min. 24 znaků, jinak 404); Control ho zprostředkuje jako `/api/v1/demos` (konfigurace Controlu `Demo__Url`, `Demo__AdminKey`, v `launchSettings.json`) a WPF ControlApp má záložku „Dema“ (prodloužit o 30 dní, smazat, převést na instanci). Ve formuláři lze zvolit prázdnou honitbu bez ukázkových dat (`EmptyStart`, `TestDataSeeder` se nevolá). Převod dema na ostrou instanci: demo vystavuje `GET /api/demo-admin/signups/{id}/export` (SQLite kopie přes `VACUUM INTO`, z níž se smažou data všech ostatních tenantů, včetně osiřelých podřízených řádků), Control `POST /api/v1/demos/{id}/convert` (`DemoConversionService`) ji uloží do `instances\<slug>\ordohuberti.db`, odstraní „(DEMO)“ z názvu, zaregistruje instanci (`RegisterExistingAsync`), nastaví číslo objednávky `DEMO-<slug>` a stav Zkušební. Demo se nemaže (smaže se ručně); účty správce instance se nepřenáší. Převod udělat před `DemoCleanupWorker` (30 + 14 dní). Ověřeno lokálně na dvou demech (s daty i prázdném).
- Zbývá: jednorázový token pro vstup podpory s auditem, účet správce instance bez členství (identity), hranice honitby, migrace řídicí DB (zatím `EnsureCreated`), nasazení řídicí aplikace (workflow publikuje jen Web).

## Hotovo, když

- Instanci jde založit jedním kliknutím a opakování nevytvoří duplicitu.
- Správce instance funguje bez záznamu v členech.
- Každý vstup podpory je v auditním logu a token po vypršení nejde použít.
- Demo a zákaznická data se nemíchají.
