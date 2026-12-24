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
- Zbývá: jednorázový token pro vstup podpory s auditem, účet správce instance bez členství (identity), hranice honitby, migrace řídicí DB (zatím `EnsureCreated`), nasazení řídicí aplikace (workflow publikuje jen Web).

## Hotovo, když

- Instanci jde založit jedním kliknutím a opakování nevytvoří duplicitu.
- Správce instance funguje bez záznamu v členech.
- Každý vstup podpory je v auditním logu a token po vypršení nejde použít.
- Demo a zákaznická data se nemíchají.
