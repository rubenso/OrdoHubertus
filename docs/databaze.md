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

## Stávající tabulky

`Tenants`, `Grounds` (honitba), `Members` (sloupec `IsAdmin` = příznak administrátora, migrace `AddMemberIsAdmin`; sloupec `Hunts` = člen loví, výchozí ano, migrace `AddMemberHunts`; sloupce `FirearmLicenseNumber`, `HuntingTicketNumber` = čísla zbrojního průkazu a loveckého lístku, nepovinné, migrace `AddMemberDocNumbers`), `Events` + `EventAttendances`, `PlanItems` (odlovový plán), `Records` (úlovky; sloupce `TagNumber`, `CicPoints`, `Medal`, `PricePerKg`, `VetProtocolNumber`, `Inspector`, migrace `AddGameTagsAndHarvestDetails`; `AgeClass` = věková třída samce 1–3, `Origin` = 1 divoká populace / 2 voliérový chov, obojí nepovinné, migrace `AddHarvestAgeClassOrigin`), `GameTags` (plomby: Number, Year, SpeciesName, MemberId → Members), `Points` (body zájmu).

## Nové moduly (webová aplikace)

| Tabulka | Modul v menu | Hlavní sloupce | Vazby |
|---|---|---|---|
| `Announcements` | Spolek → Nástěnka | Title, Body, PublishedOn, ExpiresOn, Pinned | AuthorMemberId → Members |
| `Documents` | Spolek → Dokumenty | Title, Category, Url, ValidTo, Note | |
| `Brigades` | Spolek → Brigády | Date, Hours, Description | MemberId → Members, EventId → Events |
| `Ledger` | Spolek → Pokladna | Date, Kind (příjem/výdaj), Category, Amount, DocumentNumber, Description | MemberId → Members |
| `GuestPermits` | Spolek → Povolenky hostů | GuestName, GuestContact, ValidFrom, ValidTo, Scope, Fee, Paid | IssuedByMemberId → Members |
| `Feedings` | Honitba → Krmení a solení | Date, Feed, QuantityKg, Note | PointId → Points, MemberId → Members |
| `GameCounts` | Honitba → Stavy zvěře | Year, Type (jarní/podzimní/sčítání), Species, Sex, Count, Method | |
| `FoundGame` | Honitba → Uhynulá zvěř | Date, Species, Sex, Cause, Latitude, Longitude, ReportedToVet | MemberId → Members |
| `Damages` | Honitba → Škody zvěří | Date, OwnerName, CadastralArea, ParcelNumber, Crop, Species, AreaHa, Amount, Status, Latitude, Longitude | |
| `GameSeasons` | Administrace → Zákon o myslivosti → Doby lovu; Zvěř obhospodařovaná lovem | Category (skupina dle zákona), SpeciesName (zvěř), AgeSexCategory (kategorie pohlaví/věku), ShortName (Název 2, editovatelný), FromDay, FromMonth, ToDay, ToMonth (vše null = bez doby lovu), Note, IsNormovana, IsNenormovana (zařazení zaškrtnutím u řádku), HuntFromDay, HuntFromMonth, HuntToDay, HuntToMonth, LegalStatus, PlanGroup (výčty, 0 = neurčeno), IsProtected, CausesDamage (příznaky druhu, migrace `AddGameClassification`), HuntNote (doba lovu v seznamu Normovaná/Nenormovaná: zkopíruje se z Doby lovu při zařazení, hospodář ji tam upravuje; při vyřazení z obou seznamů se smaže); LawName (Název dle zákona) se počítá z druhu a kategorie, neukládá se | Výchozí data (spárkatá zvěř má samce se všemi věkovými třídami na jednom řádku; migrace `AddHuntSeasonMergeAgeClasses` katalog a navázaná testovací data zvěře smazala a založila znovu) doplní server každému spolku bez dob lovu |
| `LookupLabels` | Administrace → Číselníky | Kind (název výčtu, např. `EventType`), Code (hodnota výčtu, pevná), Label (zobrazený název, editovatelný) | unikátní (TenantId, Kind, Code); výchozí názvy doplní server, chybějící řádky se dopíší při startu |
| `MemberLocations` | Sdílení polohy (přihlášený člen na mapě honitby) | MemberId (PK), Latitude, Longitude, Accuracy, UpdatedAt | MemberId → Members, jeden řádek na člena, drží se jen poslední poloha |
| `LocationTrackPoints` | Trasa člena při sdílení polohy (jen web, nesynchronizuje se) | Id, TenantId, MemberId, Latitude, Longitude, At | bod se přidá po posunu nad 15 m nebo po 5 minutách; body starší než 2 dny se mažou |
| `ChatMessages` | Zprávy při honu (jen web, nesynchronizuje se) | Id, TenantId, FromMemberId, ToMemberId (prázdné = všem), Text (max 300), IsCommand, SentAt | zprávy starší než 7 dní se mažou; příkaz smí poslat jen hospodář, předseda a admin |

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
	GameCounts { guid Id int Year int Type int Species int Count }
	FoundGame { guid Id date Date int Cause double Latitude double Longitude }
	Damages { guid Id string OwnerName string CadastralArea string ParcelNumber decimal Amount }
	GameSeasons { guid Id string Category string SpeciesName string AgeSexCategory string ShortName int FromDay int ToDay bool IsNormovana bool IsNenormovana }
	LookupLabels { guid Id string Kind int Code string Label }
	MemberLocations { guid MemberId double Latitude double Longitude datetime UpdatedAt }
```

## Zapojení do architektury

- **Entity**: `OrdoHuberti.Shared\Models\Modules.cs`, české popisky v `Labels.cs`. Názvy položek číselníků se čtou z `LookupLabels` a `Labels.SetOverrides` je přepíše při startu webu; `Labels.Cz()` vrací výchozí název, pokud přepis chybí. Členové (`MemberRole`) a zvěř (`Species`) nejsou v číselnících. Migrace `ReplaceManagedGamesWithLookups` zahodila tabulky `ManagedGames` a `ManagedGameSpecies`; výběr zvěře přenesla do příznaků `IsNormovana` a `IsNenormovana`, názvy a poznámky těchto skupin se ztratily.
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
