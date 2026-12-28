# OrdoHuberti: ekosystém a databáze (UML)

Diagramy jsou v Mermaidu (vykreslí se na GitHubu i ve Visual Studiu). Odvozeno z `AppDbContext`, `Identity.cs`, `ControlModels.cs`. Vztahy entit jsou odvozené z názvů a použití, ne z úplné kontroly cizích klíčů.

## 1) Komponenty a nasazení

```mermaid
flowchart LR
  subgraph Klienti
	MAUI[MAUI mobil<br/>offline, LocalSyncStore, SQLite]
	Browser[Prohlížeč člena / hospodáře]
	WPF[WPF ControlApp<br/>lokální, provozovatel]
  end

  subgraph Azure["Azure rg-ordohubertus (Sweden Central)"]
	Prod["Web ordohubertus-5980<br/>Blazor Server + Sync API<br/>https://ordohubertus-5980.azurewebsites.net"]
	Demo["Web ordohubertus-demo<br/>Demo__Enabled, /api/demo-admin<br/>https://ordohubertus-demo-cqfebyfnc3hjdfcp.swedencentral-01.azurewebsites.net"]
	Promo["App Service ordohubertus-promo<br/>Node, omezeno na IP<br/>https://ordohubertus-promo.azurewebsites.net"]
	SWA["Static Web App ordohuberti-promo<br/>(původní, zamčená GitHub loginem)<br/>https://orange-smoke-08b820510.8.azurestaticapps.net"]
  end

  subgraph Lokalne["Lokální operátor"]
	Control["OrdoHuberti.Control<br/>Control API /api/v1 + DB"]
  end

  GH[GitHub rubenso/OrdoHubertus<br/>workflow main + demo]
  ISDS[(Datová schránka ISDS)]
  MSG[(Telegram bot / SMTP e-mail)]

  MAUI -- "REST sync" --> Prod
  Browser --> Prod
  Browser --> Demo
  Browser --> Promo
  WPF --> Control
  Control -- "HTTPS + admin klíč" --> Demo
  GH -- "deploy" --> Prod
  GH -- "deploy" --> Demo
  Prod --> ISDS
  Prod --> MSG
  Demo --> MSG

  click Prod "https://ordohubertus-5980.azurewebsites.net" _blank
  click Demo "https://ordohubertus-demo-cqfebyfnc3hjdfcp.swedencentral-01.azurewebsites.net" _blank
  click Promo "https://ordohubertus-promo.azurewebsites.net" _blank
  click SWA "https://orange-smoke-08b820510.8.azurestaticapps.net" _blank
```

Odkazy (v prohlížeči jdou uzly diagramu proklikat; na GitHubu použij tento seznam):

- [Produkce](https://ordohubertus-5980.azurewebsites.net)
- [Demo](https://ordohubertus-demo-cqfebyfnc3hjdfcp.swedencentral-01.azurewebsites.net)
- [Promo](https://ordohubertus-promo.azurewebsites.net) (jen z povolené IP)
- [Původní Static Web App](https://orange-smoke-08b820510.8.azurestaticapps.net) (zamčená GitHub loginem)

## 2) Projekty řešení

```mermaid
classDiagram
  class Shared { Layout, Razor komponenty, modely }
  class Data { AppDbContext, DbTenantContext, SyncServer, LocalSyncStore, TestDataSeeder, HonitbaCopier }
  class Web { Blazor Server, Identity, Demo, Diana, ChatService }
  class Maui { mobilní aplikace }
  class Control { ControlDbContext, Control API }
  class ControlApp { WPF klient }
  class Promo { statický web }
  class PromoHost { server.js }
  Web --> Shared
  Web --> Data
  Maui --> Shared
  Maui --> Data
  ControlApp --> Control : HTTP
  PromoHost --> Promo : hostuje
```

## 3) Databáze

```mermaid
flowchart TB
  subgraph AuthDb["Auth databáze (Web)"]
	AppUser["AppUser (Identity)<br/>Email, TenantId, MemberId"]
	DemoSignup["DemoSignup<br/>TenantId, UserId, ExpiresAt"]
  end
  subgraph Directory["Společný adresář"]
	Tenant
  end
  subgraph TenantDb["Databáze spolku (SQLite, jedna na tenant)"]
	TenantData["tabulky z TenantEntity"]
  end
  subgraph ControlDb["Control databáze"]
	Customer --> Order --> Instance --> InstanceHonitba
	Catalog["HonitbaCatalogEntry<br/>HonitbaCatalogBoundary"]
	Audit
  end
  AppUser -- "TenantId (jedna honitba na účet)" --> Tenant
  DemoSignup --> AppUser
  Tenant --> TenantData
  Catalog -. "kopie hranice při ProvisionTenant" .-> TenantData
```

## 4) Datový model honitby

```mermaid
erDiagram
  Tenant ||--o{ HuntingGround : ma
  Tenant ||--o{ Member : ma
  HuntingGround ||--o{ PointOfInterest : obsahuje
  HuntingGround ||--o{ Lec : obsahuje
  HuntingGround ||--o{ MeetingPlace : obsahuje
  Member ||--o{ HarvestRecord : zapisuje
  Member ||--o{ BrigadeEntry : odpracoval
  Member ||--o{ GuestPermit : vystavil
  Member ||--o{ MemberLocation : sdili
  Member ||--o{ LocationTrackPoint : trasa
  Member ||--o| MemberPreference : kanaly
  Member ||--o{ MessageLog : prijemce
  HarvestRecord ||--o{ HarvestPhoto : fotky
  HarvestRecord }o--o| GameTag : plomba
  HuntEvent ||--o{ HuntSession : prubeh
  HuntEvent ||--o{ Lec : lece
  PointOfInterest ||--o{ PointReservation : rezervace
  HuntPlan ||--o{ HuntPlanLine : radky
  Member ||--o{ LedgerEntry : pokladna
  HuntingGround ||--o{ FeedingRecord : krmeni
  HuntingGround ||--o{ DamageClaim : skody
  HuntingGround ||--o{ GameCount : scitani
  HuntingGround ||--o{ FoundGameRecord : uhynula
  HuntingGround ||--o{ VisitorEntry : kniha_navstev
  Tenant ||--o{ Announcement : nastenka
  Tenant ||--o{ DocumentLink : dokumenty
  Tenant ||--o{ LookupLabel : ciselniky
  Tenant ||--o{ ChatMessage : chat
  Tenant ||--o| IsdsAccount : datova_schranka
  IsdsAccount ||--o{ IsdsSentMessage : odeslane
  Tenant ||--o{ SyncStateEntry : synchronizace
```
