# OrdoHuberti

Aplikace pro hospodáře myslivecké organizace: členové, honitba a mapa, plán, evidence a poplatky. Obsahuje webovou administraci a mobilní aplikaci s offline synchronizací.

## Struktura

| Projekt | Popis |
|---|---|
| `OrdoHuberti.Shared` | Modely, služby a sdílené stránky (Blazor) |
| `OrdoHuberti.Data` | EF Core, SQLite, synchronizace a zálohy |
| `OrdoHuberti.Web` | ASP.NET web, API a přihlášení (Identity) |
| `OrdoHuberti` | MAUI Blazor Hybrid (Android, iOS, Windows) |

## Spuštění webu lokálně

```
dotnet run --project OrdoHuberti/OrdoHuberti.Web
```

V režimu Development se vytvoří demo data a účty (např. `admin@example.cz`, heslo `Heslo123!`). V produkci se založí jen správce z nastavení `Seed__AdminEmail` a `Seed__AdminPassword`.

## Nasazení na Azure

Push do větve `main` spustí workflow `.github/workflows/main_ordohubertus-5980.yml`, který sestaví jen webový projekt a nasadí ho do Azure App Service.

Nastavení aplikace v Azure:

- `DataDirectory=/home/data`
- `Sqlite__JournalMode=DELETE` (na síťovém disku App Service nefunguje WAL)
- `Seed__AdminEmail`, `Seed__AdminPassword` (alespoň 8 znaků, číslice a malé písmeno)

## iPhone

Web otevřete v Safari a zvolte Sdílet, Přidat na plochu. Aplikace má manifest a ikonu.
