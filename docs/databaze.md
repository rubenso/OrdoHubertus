# Databázové schéma

Aplikace používá SQLite (EF Core, migrace se aplikují při startu). Všechny tabulky spolku dědí ze společného základu `TenantEntity`, takže je lze později zapojit do synchronizace s mobilem stejným způsobem jako stávající tabulky.

## Společné sloupce (každá tabulka spolku)

| Sloupec | Význam |
|---|---|
| `Id` (GUID) | Primární klíč |
| `TenantId` | Spolek, kterému záznam patří (FK na `Tenants`, kaskádové mazání) |
| `UpdatedAt` | Čas poslední změny (UTC), nastavuje se automaticky |
| `IsDeleted` | Smazáno příznakem (globální filtr dotazů) |
| `IsDirty` (stínový) | Změněno na zařízení a ještě neodesláno |

## Honitby (Tenants)

Jeden řádek `Tenants` je jedna honitba (Třebějice, Komárov) a má vlastní data. Aktivní honitbu na webu určuje claim `TenantId` přihlášeného uživatele. Hospodář, předseda a administrátor ji mohou přepnout (cookie `oh_honitba`); v cizí honitbě se jim založí vlastní `Member` se stejným e-mailem. Výchozí honitba je nejdříve založený tenant. Mobilní klient přepínač nemá a zůstává v domovské honitbě.

## Stávající tabulky

`Tenants`, `Grounds` (honitba), `Members`, `Events` + `EventAttendances`, `PlanItems` (odlovový plán), `Records` (úlovky), `Points` (body zájmu).

## Nové moduly (webová aplikace)

| Tabulka | Modul v menu | Hlavní sloupce | Vazby |
|---|---|---|---|
| `Announcements` | Spolek → Nástěnka | Title, Body, PublishedOn, ExpiresOn, Pinned | AuthorMemberId → Members |
| `Documents` | Spolek → Dokumenty | Title, Category, Url, ValidTo, Note | |
| `Brigades` | Spolek → Brigády | Date, Hours, Description | MemberId → Members, EventId → Events |
| `Ledger` | Spolek → Pokladna | Date, Kind (příjem/výdaj), Category, Amount, DocumentNumber, Description | MemberId → Members |
| `GuestPermits` | Spolek → Povolenky hostů | GuestName, GuestContact, ValidFrom, ValidTo, Scope, Fee, Paid | IssuedByMemberId → Members |
| `Feedings` | Honitba → Krmení a solení | Date, Feed, QuantityKg, Note | PointId → Points, MemberId → Members |
| `GameCounts` | Honitba → Stavy zvěře | Year, Type (jarní/podzimní/sčítání), GameId (→ GameSeasons), Count, Method | |
| `FoundGame` | Honitba → Uhynulá zvěř | Date, GameId (→ GameSeasons), Cause, Latitude, Longitude, ReportedToVet | MemberId → Members |
| `Damages` | Honitba → Škody zvěří | Date, OwnerName, CadastralArea, ParcelNumber, Crop, SpeciesName (druh zvěře z Doby lovu, text), AreaHa, Amount, Status, Latitude, Longitude | |
| `GameSeasons` | Administrace → Zákon o myslivosti → Doby lovu; Zvěř obhospodařovaná lovem | Category (skupina dle zákona), SpeciesName (zvěř), AgeSexCategory (kategorie pohlaví/věku), ShortName (Alternativní název kategorie, volitelný, ve výběrech má přednost před AgeSexCategory), FromDay, FromMonth, ToDay, ToMonth (vše null = bez doby lovu), Note, IsNormovana, IsNenormovana (zařazení zaškrtnutím, platí pro všechny kategorie dané zvěře); LawName, CategoryText a DisplayName se počítají, neukládají se | Výchozí katalog má tři skupiny: Spárkatá zvěř (jediná dělená na samec I./II./III. věková třída, samice, zvěř do 2 let), Drobná zvěř (srstnatá i pernatá) a Zvěř myslivosti škodící; ty mají jeden řádek „všechny“, pokud mají obě pohlaví stejnou dobu lovu (bažanti zůstávají dělení). Katalog doplní server každému spolku bez dob lovu. Klient ho dostává přes sync jen pro čtení. Zvěř ve výběrech je jen ta zařazená jako normovaná nebo nenormovaná |
| `LookupLabels` | Administrace → Číselníky | Kind (název výčtu, např. `EventType`), Code (hodnota výčtu, pevná), Label (zobrazený název, editovatelný) | unikátní (TenantId, Kind, Code); výchozí názvy doplní server, chybějící řádky se dopíší při startu |
| `MemberLocations` | Sdílení polohy (přihlášený člen na mapě honitby) | MemberId (PK), Latitude, Longitude, Accuracy, UpdatedAt | MemberId → Members, jeden řádek na člena, drží se jen poslední poloha |

Všechny cizí klíče na členy a body mají při smazání nastaveno `SET NULL`. Částky jsou v Kč (`decimal`), souřadnice ve WGS 84.

```mermaid
erDiagram
	Tenants ||--o{ Members : "má"
	Tenants ||--o{ Grounds : "má"
	Members ||--o{ Brigades : "odpracoval"
	Members ||--o{ Ledger : "doklad"
	Members ||--o{ Feedings : "zapsal"
	Members ||--o{ FoundGame : "nalezl"
	Members ||--o{ GuestPermits : "vystavil"
	Members ||--o{ Announcements : "autor"
	Members ||--|| MemberLocations : "sdílí polohu"
	Events ||--o{ Brigades : "brigáda na akci"
	Points ||--o{ Feedings : "krmeno na"
	Announcements { guid Id string Title date PublishedOn bool Pinned }
	Documents { guid Id string Title int Category string Url }
	Brigades { guid Id date Date decimal Hours }
	Ledger { guid Id date Date int Kind decimal Amount }
	GuestPermits { guid Id string GuestName date ValidFrom date ValidTo decimal Fee }
	Feedings { guid Id date Date int Feed decimal QuantityKg }
	GameCounts { guid Id int Year int Type guid GameId int Count }
	FoundGame { guid Id date Date int Cause double Latitude double Longitude }
	Damages { guid Id string OwnerName string CadastralArea string ParcelNumber decimal Amount }
	GameSeasons { guid Id string Category string SpeciesName string AgeSexCategory string ShortName int FromDay int ToDay bool IsNormovana bool IsNenormovana }
	LookupLabels { guid Id string Kind int Code string Label }
	MemberLocations { guid MemberId double Latitude double Longitude datetime UpdatedAt }
```

## Zapojení do architektury

- **Entity**: `OrdoHuberti.Shared\Models\Modules.cs`, české popisky v `Labels.cs`. Názvy položek číselníků se čtou z `LookupLabels` a `Labels.SetOverrides` je přepíše při startu webu; `Labels.Cz()` vrací výchozí název, pokud přepis chybí. Členové (`MemberRole`) a zvěř nejsou v číselnících. Úlovky, plán, stavy zvěře a úhyn odkazují na zvěř přes `GameId` (řádek `GameSeasons`, bez cizího klíče, protože řádky lze měkce mazat); názvy se překládají přes `GameLookup`. Enumy `Species` a `Sex` byly odstraněny migrací `GameFromSeasonList`, která smazala původní testovací data zvěře. Migrace `ReplaceManagedGamesWithLookups` zahodila tabulky `ManagedGames` a `ManagedGameSpecies`; výběr zvěře přenesla do příznaků `IsNormovana` a `IsNenormovana`, názvy a poznámky těchto skupin se ztratily.
- **Databáze**: `DbSet` a konfigurace (`ConfigureModules`) v `AppDbContext`, migrace `AddHospodarModules`.
- **Služba**: jedno obecné `ICrudService<T>` (`EfCrudService<T>`) pro všechny moduly, registrované jako otevřený generický typ v `AddOrdoHuberti`. Pracuje jen se záznamy aktivního spolku a maže příznakem.
- **Stránky**: `OrdoHuberti.Web\Components\Modules\Pages\*.razor` nad společnou komponentou `CrudPage<T>` (seznam, dialog přidání a úpravy, potvrzení smazání, kontrola oprávnění). Nový modul tedy stačí entita, `DbSet`, migrace a ~50 řádků stránky.
- **Oprávnění**: čtení většinou `FullMember`, zápis `Manage`; krmení a nálezy zapisuje každý člen, pokladna a povolenky jen výbor (`Staff`).
- **Menu**: skupiny *Spolek* a *Honitba* v `NavMenu.razor`; moduly jsou zatím jen ve webové aplikaci.

## Další kroky (zatím neudělané)

- Synchronizace nových tabulek s mobilní aplikací (rozšíření `SyncServer` a `LocalSyncStore`, mobilní stránky).
- Úložiště souborů pro dokumenty (dnes jen odkaz).
- Propojení brigád s polem `Members.BrigadeHours` a plateb s `Members.FeePaid`.
- Statistiky a tisk výkazů (např. roční výkaz o chovu a lovu).
