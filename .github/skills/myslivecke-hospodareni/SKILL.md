---
name: myslivecke-hospodareni
description: Reviduj a rozšiřuj českou mysliveckou aplikaci OrdoHuberti (.NET, Blazor, EF Core), zejména navigaci Hospodaření → Zvěř, výběr a klasifikaci zvěře, správu honitby, úživnost, bonitaci, sčítání, KOP, plán chovu a lovu, doby lovu, evidenci, výkazy a legislativní terminologii. Použít při každé práci na modulu Zvěř, Plány, Sčítání, Doby lovu nebo Měsíční hlášení.
---

# Myslivecké hospodaření (ČR) v aplikaci OrdoHuberti

## 0. Pravidla, aby se nic nerozbilo (platí vždy)

- **Nejdřív audit, potom změna.** Pročti tento soubor, `.github\skills\ihonitba-srovnani\SKILL.md`, `docs\databaze.md` a `docs\stav-projektu.md` (větev `Documentation`) a kód popsaný v části 10. Nic nevytvářej duplicitně (moduly, tabulky, endpointy, číselníky).
- **Rozdílový postup:** současný stav → cílový stav → zdůvodnění. Změny po malých celcích, po každém celku `dotnet build OrdoHuberti.Web --nologo -v q` a ověření v prohlížeči na kopii lokální DB.
- **Zachovat:** routy (u přesunuté stránky nechat původní routu jako přesměrování), identifikátory, názvy sloupců a tabulek, historická data a mobilní synchronizaci (`SyncServer`, `LocalSyncStore`; nová pole musí být zkopírována na všech místech jako u `HarvestRecord`).
- **Migrace jen aditivní** (nový sloupec nebo tabulka, nullable nebo s výchozí hodnotou). Přejmenování, mazání sloupců a přepočet historie jen po výslovném schválení uživatele. Migrace: `dotnet ef migrations add <Název> --project OrdoHuberti.Data --startup-project OrdoHuberti.Web --context AppDbContext --no-build`.
- **Nasazovat až po souhlasu** („nasaď to“, „ano“, „go“); Control (`OrdoHuberti.Control`) se nenasazuje.
- Rozliš legislativní povinnost, správní rozhodnutí pro konkrétní honitbu, mysliveckou praxi a produktové doporučení. Změny legislativy verzuj podle účinnosti. **Nehádej chybějící údaje**; chybějící údaj není nula.
- Parametry, které se mění s legislativou (termíny, lhůty, prahy), patří do číselníku `PlanParameter` (Administrace → Číselníky), ne do kódu.

## 1. Postup při práci na existující aplikaci

1. Zmapuj, co je hotové, co je chybně pojmenované a co chybí.
2. Navrhni rozdílové změny a uveď, co se nemění.
3. Zachovej funkční části. Před destruktivní migrací nebo nevratnou změnou požádej o schválení.
4. Respektuj architekturu (Shared = modely, služby, sdílené stránky; Data = EF Core, synchronizace; Web = moduly jen pro web). Nepřepisuj nesouvisející části.
5. Ověř výsledek: build, běh na kopii DB, kontrola obrazovek (desktop i úzká obrazovka).

## 2. Legislativní zdroje

Výchozí stav uvádí zadavatel k 24. 12. 2026; **nezávisle ověřeno nebylo**. Při každém dalším použití ověř znění účinné k řešenému datu, včetně místních rozhodnutí a výjimek. Návrh zákona nevydávej za účinný předpis.

- Zákon č. 449/2001 Sb., o myslivosti: § 2 (pojmy a druhy), § 3 (chov a stavy), § 35–38 (hospodář, plán, evidence), § 39–41 (zvláštní povolení). https://www.zakonyprolidi.cz/cs/2001-449
- Vyhláška č. 491/2002 Sb.: § 1–9 a přílohy: bonitace, minimální a normované stavy, KOP, poměr pohlaví a věkové složení. https://www.zakonyprolidi.cz/cs/2002-491
- Vyhláška č. 553/2004 Sb.: § 1–4 a přílohy 1–8: obsah plánu, termíny, věkové třídy, tiskopisy. https://www.zakonyprolidi.cz/cs/2004-553
- Vyhláška č. 245/2002 Sb. včetně novel: doby lovu a podmínky. https://www.zakonyprolidi.cz/cs/2002-245
- Vyhláška č. 244/2002 Sb.: prováděcí ustanovení včetně loveckých psů. https://www.zakonyprolidi.cz/cs/2002-244
- Oficiální znění a aktuality: https://e-sbirka.gov.cz/ a https://mze.gov.cz/public/portal/mze/lesy/myslivost
- Novela dob lovu 64/2025 Sb.: https://mze.gov.cz/public/portal/mze/lesy/myslivost/novela-vyhlasky-o-dobach-lovu
- Pro druhy mimo běžný režim ověř i předpisy ochrany přírody, invazní druhy a konkrétní oprávnění. Tradiční názvosloví je jen pomocný popis, nikoli povolení k lovu.
- Pokud nelze právní stav ověřit, označ parametry jako **neověřené** a blokuj finální legislativní výstup; pracovní návrh umožni.

## 3. Navigace – cílový návrh

Cílová struktura podle činností hospodáře:

```
Myslivecké hospodaření
  Honitba a úživnost
  Sčítání zvěře
  Zvěř
	Spárkatá zvěř
	Drobná zvěř
	Ostatní zvěř a predátoři
	Nelovená zvěř a druhy vyžadující zvláštní režim
  Doby lovu
  Plán chovu a lovu
  Péče o zvěř
  Evidence lovu a úhynů
  Výkazy a statistiky
```

- Odstraň nadbytečné menu „Výběr zvěře“, „Normovaná“, „Nenormovaná“ a opakovanou hierarchii „Zvěř obhospodařovaná lovem“, **pokud duplicitu potvrdí audit**. Zachovej dostupnost funkcí, routy nebo přesměrování.
- „Zvěř v honitbě“ je jedna správa druhů: skupiny Spárkatá | Drobná | Ostatní/predátoři, zvláštní sekce nebo filtr pro nelovené druhy. Zaškrtávací výběr, vyhledávání a zobrazení všech vybraných druhů.
- U druhu zobraz název, evidovaný výskyt, zda jsou pro honitbu stanoveny stavy, režim lovu a relevantní detail chovu. **Odděl výběr do evidence od oprávnění k lovu.**
- „Doby lovu“ zůstávají samostatným časovým přehledem pro datum, druh, pohlaví/věk a rozhodnutí. Nevytvářej přes ně správu populace.
- Evidenci společných lovů a naháněk (Akce spolku, typy Lov a Naháňka) neduplikuj.

### Čtyři nezávislé dimenze klasifikace

1. **Myslivecká skupina pro UI:** spárkatá, drobná, ostatní. Predátor je jen pomocný štítek (srnec, jelen, daněk, muflon, prase divoké / zajíc, bažant, králík, kachna / liška, kuna, jezevec, straka). Výčet je ilustrativní, číselník ověř proti § 2.
2. **Právní status druhu:** zvěř dle § 2 písm. c) (běžně nelovitelná), zvěř dle písm. d) (lze obhospodařovat lovem za splnění podmínek), jiný volně žijící živočich. Zvláštní ochrana nebo povolení je vlastní příznak. Nesměšuj zvěř s invazními druhy, které nejsou zákonnou zvěří.
3. **Vztah k normování v konkrétní honitbě:** má stanovený minimální/normovaný stav; nemá stanovené stavy; neznámo. Není vlastností globálního druhu ani právním statusem lovitelnosti. Chybějící údaj není nula.
4. **Plánovací skupina** dle § 1 odst. 5 a § 2 vyhl. 553/2004: spárkatá, drobná, ostatní, vzácné/ohrožené dle účelu výkazu. Např. králík divoký nebo divoká kachna (mimo voliérový chov) mají jiné zařazení do plánu než zajíc a bažant. Formulář neodvozuj z UI skupiny.

„Škodná/škodící zvěř“ je tradiční nebo provozní termín, ne zákonný taxon ani oprávnění k lovu. Preferuj „Ostatní zvěř a predátoři“; štítek „působí škody“ je lokální pozorování/riziko. I spárkatá zvěř může působit škody; prase divoké nepřesouvej do jiné skupiny kvůli škodám. Chráněné predátory nikdy automaticky nezařazuj mezi lovitelné.

## 4. Slovník a opravy názvů

| Český pojem | Význam / identifikátor (pokud projekt nemá vlastní) |
|---|---|
| Honitba | `HuntingGround`, nikoli pouze lovecký revír |
| Honební pozemek | `HuntingLandParcel` |
| Uživatel honitby | `HuntingGroundUser`; odpovídá za hospodaření |
| Držitel honitby | `HuntingGroundHolder`; nezaměňovat s uživatelem |
| Myslivecký hospodář | `GameManager`; nezaměňovat s mysliveckou stráží |
| Druh zvěře | `GameSpecies` |
| Sčítání zvěře | `GameCensus` |
| Jarní kmenový stav (JKS) | `SpringPopulation`; výsledný evidovaný stav, odliš od jednotlivého pozorování |
| Minimální stav zvěře (MKS) | `MinimumPopulation`; biologická reprodukce |
| Normovaný stav zvěře (NKS) | `NormativePopulation`; horní přípustná hranice jarního stavu |
| Koeficient očekávané produkce (KOP) | `ExpectedProductionCoefficient`; ne „koeficient rozmnožování“ |
| Jakostní třída honitby (I–IV) | `HabitatQualityClass`; neplést s věkovou třídou zvěře |
| Úživnost honitby | `HabitatCarryingCapacity`; ne automatický počet kusů bez podkladů |
| Plán chovu a lovu | `GameManagementPlan` |
| Věková třída | `AgeClass`; klasifikace podle druhu, zejména dospělých samců |
| Odlov, úhyn, plnění plánu | `ActualHarvest`, `Mortality`, `PlanFulfillment`; evidovat odděleně |

**Existující DB a API neměň slepě:** použij mapování (viz část 10), bezpečnou migraci a kompatibilitu. V českém UI používej správné názvy a diakritiku.

## 5. Honitba, úživnost, bonitace

- Eviduj rozhodnutí o uznání honitby a jeho platné změny, výměru, lesní celek, polní část, druhy, jakostní třídy, MKS/NKS, poměr pohlaví, věkové složení, KOP a oblast chovu.
- Rozliš vlastní odhad kapacity a oficiální stavy z rozhodnutí. Jakostní třídu posuzuj podle druhu a metodiky příloh 491/2002; nezjednodušuj na jedinou bonitu celé honitby.
- Model normování: skutečná využívaná výměra a správný základ dle druhu: spárkatá zpravidla 1000 ha lesního celku (zvláštní režim srnce), zajíc a bažant 100 ha využívané plochy a bioindikační skupina A–D.
- U srnce stanov NKS lesní a polní části samostatně, součet je NKS celku (§ 2 odst. 2). Lesní celek není libovolný součet zalesněných parcel; respektuj definici souvisejících pozemků a minimální výměry.
- U spárkaté zvěře v otevřené honitbě kontroluj společnou zátěž dle § 2 odst. 1 písm. c): jelen a oba druhy siky = 1 jednotka/kus; daněk, muflon, jelenec = 0,5; srnec a kamzík = 0,25. Prase divoké je z tohoto souhrnu vyňato. Obora má zvláštní pravidla.
- Zohledni škody, stav ekosystému, kontrolní a srovnávací plochy, vodu, potravu, kryt, rušení a spolupráci s vlastníky pozemků. Odhad úživnosti není úředně platné rozhodnutí.

## 6. Sčítání a roční plán

- Hospodářský rok standardně 1. 4.–31. 3.; u selete, lončáka prasete divokého a krocana divokého běží plánovací období 25. 4.–24. 4. (§ 2 odst. 3 vyhl. 553/2004). V aplikaci to řídí parametry `HuntYearStart`, `HuntYearEnd`, `HuntYearSpecialStart`, `HuntYearSpecialEnd`.
- Každoroční sčítání: termín určuje OSSM; výsledek písemně do 5 dnů po sčítání. Eviduj námitku držitele (do týdne) a případné nové konečné sčítání.
- Pozorování: datum, druh, počet, pohlaví, věk/kategorie, lokalita, pozorovatel a metoda; GPS a fotopasti volitelně. Zamez duplicitnímu započtení. Rozliš jednotlivá pozorování, pracovní součet a potvrzený výsledek.
- Do 25. 4. plán spárkaté zvěře, péče o zvěř a počtu loveckých psů. Do 25. 7. plán drobné a ostatní zvěře a společných lovů dle vyhlášky (v aplikaci `Wave1`, `Wave2`).
- Plán se předkládá držiteli k vyjádření; 15 dnů bez vyjádření znamená souhlas. Při sporu určuje plán OSSM na návrh. Odsouhlasený plán zasílá uživatel OSSM. Odliš zákonné termíny vypracování od termínů doručení a místních požadavků.
- Měsíční hlášení do 5. dne následujícího měsíce po lovu, pokud není dohodnuto jinak (§ 36 odst. 4).
- U druhů spárkaté zvěře bez stanovených stavů kontroluj podmínky § 36 odst. 5 (vyjádření OSSM, věkový/pohlavní rozsah, doba lovu); „nenormováno“ samo není povolením. Eviduj zvláštní rozhodnutí a změny plánu.
- Stavy plánu: návrh, předloženo držiteli, souhlas/dohoda/rozhodnutí, zasláno OSSM, změněno (v aplikaci `PlanStatus` Draft, SentToHolder, Agreed, Submitted; stav „změněno“ chybí). Hlášení neposílej ani závazný plán neměň automaticky bez výslovného souhlasu.

## 7. KOP a populační model

Referenční rozsahy z § 4 odst. 2 vyhl. 491/2002 (na dospělou samici):

| Druh | KOP |
|---|---|
| Srnec obecný – les | 0,8–1,2 |
| Srnec obecný – pole | 0,5–1,0 |
| Jelen evropský | 0,7–0,8 |
| Daněk skvrnitý | 0,8–0,9 |
| Muflon | 0,8–0,9 |
| Prase divoké | 3,2–4,5 |
| Sika japonský / Dybowského | 0,8–0,9 |
| Jelenec běloocasý | 0,6–0,7 |
| Kamzík horský | 0,2–0,3 |

KOP pro zajíce a bažanta (§ 8 odst. 2) se násobí celkovým stavem druhu:

| Jakostní třída | Zajíc | Bažant |
|---|---|---|
| I | 0,6–1,0 | 0,8–1,5 |
| II | 0,5–0,8 | 0,5–1,2 |
| III | 0,3–0,6 | 0,3–0,6 |
| IV | 0,2–0,4 | 0,2–0,4 |

Tabulky přepsal zadavatel; před použitím v kódu je ověř proti platnému znění.

- Použij KOP stanovený pro honitbu; interval není implicitní hodnota. Odchylku eviduj s odůvodněním a podkladem. Střed intervalu nepoužívej automaticky pro závazný plán.
- Srnec ve smíšené honitbě: `KOP = (KOP_les × NKS_les + KOP_pole × NKS_pole) / (NKS_les + NKS_pole)`, ne vážení hektary ani prostý průměr (§ 4 odst. 4). Nulový nebo neznámý jmenovatel = chybějící podklad.
- Poměr samci:samice standardně 1:1 u spárkaté, výjimka kamzík 1:2; zajíc 1:1, bažant 1:4. Odliš cílový od zjištěného poměru a zdokumentuj výjimky.
- Věkovou skladbu přebírej z § 4 odst. 5 vyhl. 491/2002 podle druhu a KOP. Věkové třídy dospělých samců pro plán dle § 4 odst. 2 vyhl. 553/2004: srnec I = 10 měsíců–2 roky, II = 3–4, III = 5+; jelen I = 1–4, II = 5–8, III = 9+; daněk I = 1–3, II = 4–6, III = 7+. Univerzální intervaly pro všechny druhy neaplikuj. Cílové podíly dospělých samců srnce 41/24/35 % platí pro dospělé samce, ne pro celou populaci.
- Chybějící řádky věkové skladby nedopočítávej interpolací jako legislativní hodnoty; upozorni na nutnost ověření.
- Modelový přírůstek = příslušný počet jedinců × KOP (decimal, zaokrouhlení transparentně až na kusy dle pravidel výstupu).
- Bilanční odhad = JKS + očekávaný přírůstek + vypuštění + čistá migrace − lov − další nepřekrývající se ztráty.
- Orientační potřebný odlov = `max(0, JKS + přírůstek + vypuštění + čistá migrace − další ztráty − cílový stav)`.
- Je to simulace, ne závazný plán. Cílový stav volí hospodář v mezích MKS/NKS podle prostředí, škod, struktury a rozhodnutí; výjimky dokumentuj zvlášť.
- Podle § 37 se při plnění plánu započítávají i kusy z nehonebních pozemků, při dohledávce a nalezené uhynulé. Úhyn nezaznamenávej jako běžný lov. Každý kus započti nejvýše jednou do populace i právního plnění plánu (oddělené metriky).

## 8. Výkazy, data a implementace

Vazba na přílohy vyhl. 553/2004: plán chovu a lovu spárkaté zvěře; drobné zvěře; plán lovu ostatních druhů; plán péče o zvěř; plán společných lovů (jen vyjmenované druhy dle § 2 odst. 2, ne každá naháňka); plán počtu loveckých psů; výsledky sčítání; měsíční plnění plánu. Prvních šest jsou části plánu dle povahy honitby, 7–8 jsou přílohy/podklady. Uchovávej také podklady ke škodám, kontrolním a srovnávacím plochám, záměrům uznání honitby a doporučením oblasti chovu. Pro tisk a export použij přímo platný vzor (tiskopisy Mysl 1–8 v `hospodareni/tiskopisy`), ne domyšlený formulář.

Preferuj rozšíření existujících ekvivalentů (nové entity jen když ekvivalent chybí):

- `GameSpecies` + časově platné právní/činnostní klasifikace a pravidla lovu.
- `HuntingGround` + `HuntingGroundSpecies` (výskyt, stavy, bonitace, KOP, zdroj rozhodnutí, platnost od/do).
- `CensusSession` + `CensusObservation` + `CensusResult`.
- `ManagementYear` + `ManagementPlan` + `PlanSpeciesLine` + `PlanRevision`.
- `HarvestRecord` + `MortalityRecord` + `PlanFulfillmentEntry`; deduplikace a vazba na událost/kus.
- `HabitatAssessment`, `DamageRecord`, `CareMeasure`, `LegalRuleVersion`.

V C# centralizuj čisté deterministické výpočty a legislativní validace v doménové službě (Shared, bez závislosti na UI); UI jen zobrazuje výsledky. `DateOnly` pro právní data, `decimal` pro koeficienty a hektary, `int` pro kusy. Ukládej zdroj a účinnost pravidla, původní vstup, výslednou verzi a audit změn. Offline synchronizace pozorování: stabilní ID a deduplikace. Historii nepřepočítávej podle nové vyhlášky.

## 9. Akceptační testy a výstup revize

V řešení zatím **není testovací projekt**. Pro výpočty (KOP, bilance, věkové třídy) ho založ až po souhlasu uživatele (skill `scaffold-dotnet-test-project`); do té doby ověřuj výpočty na kopii DB a v prohlížeči a výsledky uveď v závěru.

- Prase divoké zůstává ve spárkaté, i když nemá NKS nebo působí škodu.
- Stejný druh má v honitbě A normované stavy, v B nestanovené, v C neznámé; globální kategorie se nemění.
- Králík je v UI mezi drobnou zvěří, ale směruje do správného legislativního plánu. Chráněný predátor se nestane lovitelným jen štítkem „predátor“.
- Srnec: NKS les 60, pole 20, KOP 1,1 a 0,7 → společný KOP 1,0. Při nulovém/chybějícím NKS oznam chybějící podklad.
- Srnec: 30 dospělých samic × KOP 1,0 = 30; nikoli celkový JKS × KOP. Zajíc 100 ks × KOP 0,6 = 60.
- Věková hranice 10 měsíců srnce a přechody věkových tříd; procenta po zaokrouhlení nesmí změnit celkový počet.
- Nulové, záporné, neznámé a konfliktní hodnoty; MKS > NKS; duplicity sčítání a nalezeného kusu; přelom 31. 3./1. 4. a 24./25. 4.; účinnost změny pravidla v čase.
- Finální plán bez povinných podkladů nepovol; pracovní návrh s výstrahou ano. Doby lovu nezávisí jen na druhu, ale i na účinném pravidlu, kategorii a zvláštním režimu.
- Export, zachování historických dat, původních funkcí a navigace (desktop i mobil).

**Na konci revize vrať:** stručný seznam nesrovnalostí, skutečně upravené obrazovky/modely/testy, použitou legislativu a datum jejího znění, nevyřešené otázky a migrační rizika. Právní shodu neprohlašuj bez ověření.

## 10. Mapování na současnou aplikaci (stav k 24. 12. 2026)

### Navigace (`OrdoHuberti.Shared\Layout\NavMenu.razor`, jen web, skupina Hospodaření → Zvěř)

| Menu | Routa | Stránka | Stav |
|---|---|---|---|
| Zvěř v honitbě | `/hospodareni/zver` (`?tab=prehled`, `vyber`, `normovana`, `nenormovana`) | `ZverVHonitbePage` se záložkami `ZverPrehled` (druhy, klasifikace), `ZverKatalog` (Výběr), `ZverSeznam` (Normovaná, Nenormovaná) | hotovo; jediná položka menu, odznak přenesených záznamů je u ní |
| Doby lovu | `/administrace/doby-lovu` | `DobyLovuPage` | zachováno jako samostatný přehled |
| Výběr zvěře, Normovaná, Nenormovaná | `/hospodareni/zver-vyber`, `/administrace/zver-normovana`, `/administrace/zver-nenormovana` | `ZverVyberPage`, `ZverNormovanaPage`, `ZverNenormovanaPage` | jen přesměrování na záložky (odkazy Diany a záložky fungují); nemazat |
| Plán chovu a lovu | `/hospodareni/plany` | `PlanyPage` | zachovat |
| Měsíční hlášení | `/hospodareni/mesicni-hlaseni` | `MesicniHlaseniPage` | zachovat |
| Tiskopisy | `/hospodareni/tiskopisy` | `TiskopisyPage` | zachovat |
| Migrace dat → eMyslivost (Administrace) | `/administrace/migrace-dat/emyslivost` | `MigraceDatPage`, služba `EMyslivostImporter` (`Services\Import`) | průvodce importem XLSX (členové, poplatkoví lovci, plomby, úlovky, peněžní deník); deduplikace, záloha před importem, jen aditivní, bez přidělování role Admin |

Odznaky `Transfer.Normovana` a `Transfer.Nenormovana` ukazují počet přenesených záznamů. `ZverPaths` v `NavMenu.razor` musí obsahovat všechny routy skupiny (rozbalování menu). Skupina `GameGroups.Skodici` má uloženou hodnotu „Zvěř myslivosti škodící“ (nemění se, rozbilo by to synchronizaci a přenos dat); v UI se zobrazuje přes `GameGroups.Label()` jako „Ostatní zvěř a predátoři“.

### Entity dnes (nepřejmenovávat; mapovat)

| Pojem skillu | Dnes v aplikaci | Poznámka |
|---|---|---|
| `GameSpecies` + doba lovu | `GameSeason` (`Modules.cs`): `Category`, `SpeciesName`, `AgeSexCategory`, `FromDay`…`ToMonth` | jeden řádek = druh + kategorie pohlaví/věku; není časově platné ani verzované |
| Zařazení do evidence/normování | `GameSeason.IsNormovana`, `IsNenormovana`, `HuntFromDay`… `HuntNote` | Normovaná = stavy stanoveny, Nenormovaná = nestanoveny, ani jedno = mimo evidenci (neurčeno); platí pro honitbu (tenant), ne globálně |
| Klasifikace druhu (hotovo) | `GameSeason.LegalStatus` (`GameLegalStatus`), `PlanGroup` (`PlanGroupKind`), `IsProtected`, `CausesDamage` | nepovinné sloupce (migrace `AddGameClassification`), nastavují se u druhu jako celku v záložce „Druhy v honitbě“, kopírují se v `LocalSyncStore`; výchozí hodnota = neurčeno, nic se neodvozuje automaticky |
| `HuntingGround` | `HuntingGround` (`Domain.cs`), `GroundType` Free/Enclosure | chybí MKS/NKS, KOP, jakostní třídy, rozhodnutí |
| Sčítání | `GameCount` (`Year`, `Type` Spring/Autumn/Census, `GameId`, `Count`) | jen součet, bez pozorování, pohlaví/věku, duplicity |
| Plán | `HuntPlan` (`YearFrom`, `Status`, `HolderSentOn`, `Opinion`, `SubmittedOn`, `CountSentOn`) + `HuntPlanLine` (`GameId`, `AgeClass`, `IsRelease`, řádky A–N) | odpovídá `ManagementPlan` + `PlanSpeciesLine`; chybí revize (`PlanRevision`) |
| Lhůty a prahy | `PlanParameter` + `PlanCalendar` + `PlanParameterCodes` (`Plans.cs`) | verzování podle účinnosti chybí |
| Odlov | `HarvestRecord` (+ plomba, CIC, medaile, cena, vet. protokol, prohlížitel, `AgeClass` věková třída samce, `Origin` původ drobné zvěře) | plnění plánu se počítá z `HarvestRecord` (`PlanProgress`) |
| Úhyn | `FoundGameRecord`, `FoundCause` | oddělený od lovu, drž tak |
| Škody | `DamageClaim`, `DamageStatus` | |
| Péče o zvěř | `FeedingRecord`, `FeedType`, `PointOfInterest` | |
| Skupiny a pojmy v UI | `Labels.cs` (`Cz()`, `Defaults()`), číselníky v Administrace → Číselníky (`LookupLabel`) | přejmenovatelné popisky jen přes `Labels.Defaults()` |

### Co ještě v aplikaci chybí (podle části 5–8; pořadí doporučení)

1. Hotovo: příznaky druhu (právní status, plánovací skupina, ochrana, škody) a sloučení menu do „Zvěř v honitbě“ s přesměrováním. Zbývá předvyplnit právní status a plánovací skupinu z ověřeného číselníku § 2 (teď vše „Neurčeno“).
2. MKS/NKS, KOP, jakostní třída a zdroj rozhodnutí na druh v honitbě.
3. Doménová služba pro KOP, společný KOP srnce, bilanci a orientační odlov (čisté funkce, `decimal`).
4. Sčítání s pozorováními a potvrzeným výsledkem, termíny (5 dnů, námitka 1 týden).
5. Stav plánu „změněno“ a historie revizí.
6. Plánovací skupinu z tabulky „Druhy v honitbě“ zatím tiskopisy Mysl 1–8 nepoužívají; napájet je až po ověření.
7. Vyplňování tiskopisů: všech 8 PDF jsou AcroForm. `FilledForms` + `FilledPlanForms` + `PdfFormFiller` (PDFsharp 6.2.4, pole podle názvu nebo polohy). Mysl 8 (`/tiskopisy/vyplneny/8?rok=&mesic=`) se plní z úlovků včetně věkové třídy samců (`HarvestRecord.AgeClass`) a původu drobné zvěře (`HarvestRecord.Origin`, jen kde je zadán). Mysl 1–3 (`/tiskopisy/vyplneny/{1-3}?rok=`) se plní z `HuntPlan`/`HuntPlanLine` (titulní strana + tabulky; prázdné zůstávají JHT, poměr pohlaví, řádek H „očekávaný přírůstek“ v Mysl 2; do Mysl 1 se vejde jen jeden další druh spárkaté zvěře mimo jelena, daňka, muflona, srnce a prase, do Mysl 3 prvních 11 řádků). Mysl 4–7: jen titulní strana, obsah tabulek se doplňuje ručně. Vyplněný tiskopis je jen pracovní podklad; automaticky se nic neodesílá. Generování je ve službě `FilledForms.FilledFormService` (endpointy i přílohy), odeslání datovou schránkou řeší ručně uživatel v Administrace → Datová schránka (`IsdsService`, `IsdsClient`; heslo ISDS zašifrované přes Data Protection, entity `IsdsAccount`/`IsdsSentMessage` se nesynchronizují do mobilu). Pozice polí tabulek jsou odvozené z geometrie PDF (strojové názvy) – při výměně vzoru tiskopisu je nutné je znovu ověřit.
8. Administrace je viditelná každému přihlášenému: člen v ní má jen „Můj profil“ (`/administrace/muj-profil`, `MemberProfileService`, entita `MemberPreference`; mění jen jméno, tituly, telefon a komunikační preference, e-mail, roli a příspěvky ne). Hospodář a předseda vidí navíc Číselníky, Honitby (admin), Zálohu, Datovou schránku, Migraci dat a záložku „Kontakty členů“. Hospodář a předseda mají v Administraci také „Zprávy členům“ (`/administrace/zpravy-clenum`, `BulkMessageService`, log `MessageLog`): kanál člena = jeho preferovaný, jinak záložní (e-mail, Telegram, WhatsApp, Signal, Messenger, SMS), vždy jen povolený (`AllowX`). E-mail (`IWelcomeMailer`) a Telegram (`TelegramService`, bot z `Telegram__BotToken`, párování jednorázovým kódem v `MemberPreference.TelegramLinkCode`, `TelegramLinkWorker` polluje getUpdates, běží jen jedna instance) se odešlou přímo; odkazy WhatsApp/SMS/Signal/Messenger (`ContactLinks`) jen otevírají konverzaci (WhatsApp a SMS s textem, Signal a Messenger s kopií textu), vznikne záznam ke ručnímu odeslání.

### Rizika při změnách

- Sloučení menu nesmí změnit data ani routy; původní adresy nechat jako přesměrování (záložky uživatelů, odkazy v dokumentaci).
- `GameSeason.Id` používají `HarvestRecord.GameId`, `HarvestPlanItem.GameId`, `HuntPlanLine.GameId`, `GameCount.GameId`, `FoundGameRecord.GameId`; `DamageClaim` a `GameTag` používají název druhu (`SpeciesName`), ne id. Id nikdy nenahrazuj ani nemaž (jen soft delete `IsDeleted`).
- Přenos dat do čisté honitby (`DatabaseSeeder.CopyDevDataToClean`) páruje řádky podle skupiny, druhu a kategorie; změna těchto textů ho ovlivní.
- Mobilní synchronizace přenáší `GameSeason`, `HarvestRecord` a další; nové sloupce přidej do `SyncServer`/`LocalSyncStore`, jinak se na mobilu ztratí.
- Hodnoty z legislativy (KOP, věkové třídy, termíny) neukládej natvrdo; patří do číselníku s platností od/do a zdrojem.
