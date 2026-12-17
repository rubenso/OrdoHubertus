# OrdoHuberti

Aplikace pro hospodáře myslivecké organizace: členové, honitba a mapa, plán, evidence a poplatky. Obsahuje webovou administraci a mobilní aplikaci s offline synchronizací.

Aktuální stav a rozpracované úkoly: [docs/stav-projektu.md](docs/stav-projektu.md).

## Struktura

| Projekt | Popis |
|---|---|
| `OrdoHuberti.Shared` | Modely, služby a sdílené stránky (Blazor) |
| `OrdoHuberti.Data` | EF Core, SQLite, synchronizace a zálohy |
| `OrdoHuberti.Web` | ASP.NET web, API a přihlášení (Identity) |
| `OrdoHuberti` | MAUI Blazor Hybrid (Android, iOS, Windows) |

## Funkce webu pro hospodáře

- **Členové, akce, úlovky, body zájmu**: přidání i úprava v dialogových oknech, mazání/rušení s potvrzením. Člen bez práv správy upravuje jen své úlovky.
- **GPS**: souřadnice lze zadat desetinně (`49.2363, 14.8054`) i ve stupních (`49°14'10.7"N 14°48'19.4"E`), tlačítkem „Moje poloha“ nebo kliknutím do mapy.
- **Mapa honitby** (`/honitba/mapa`): hranice, body zájmu a úlovky; „Zapsat úlovek na mapě“ a „Přidat bod na mapě“ otevřou dialog s předvyplněnou polohou.
- **Export CSV** (středník, UTF-8 s BOM, pro Excel): `/export/clenove.csv` (výbor) a `/export/ulovky.csv?rok=2026`.
- **Menu a přehled**: skupiny menu se rozbalují, přehled má karty rychlých akcí. Odkazy `?pridat=1` (např. `/ulovky?pridat=1`) rovnou otevřou dialog pro přidání.
- **Počasí v honitbě**: karta na přehledu s aktuálním počasím, pětidenní předpovědí, směrem větru, východem a západem slunce a fází měsíce pro střed honitby (GPS z mapy, jinak střed hranice). Zdroj Open-Meteo, bez API klíče, výsledek se drží 30 minut.
- **Sdílení polohy**: přepínač „Sdílet polohu“ v horní liště (jen web). Člen v prohlížeči na telefonu zapne sdílení a na mapě honitby (`/honitba/mapa`) se mu zobrazí zelená tečka, která se obnovuje každou minutu. Tečka zmizí 3 minuty po posledním příjmu polohy. Sdílení běží, dokud je stránka otevřená a obrazovka zapnutá.
- **Administrace** (jen web, pro správce a hospodáře, poslední položka menu): „Zákon o myslivosti → Doby lovu“ (kategorie a doby lovu podle zákona) a „Zvěř obhospodařovaná lovem“ (Normovaná / Nenormovaná), kde se druhy vybírají zaškrtnutím z dob lovu.
- **Další moduly (jen web)**: Nástěnka, Dokumenty, Brigády, Pokladna, Povolenky hostů, Krmení a solení, Stavy zvěře, Uhynulá zvěř, Škody zvěří. Schéma databáze a zapojení do architektury viz [docs/databaze.md](docs/databaze.md).

## Uživatelské rozhraní (MudBlazor)

Stránky, tabulky, dialogy a formuláře používají [MudBlazor](https://github.com/MudBlazor/MudBlazor); menu (`NavMenu`/`NavGroup`) zůstává vlastní. Konvence:

- Služby a motiv se registrují přes `AddOrdoUi()`, poskytovatele (`MudThemeProvider`, `MudDialogProvider`, `MudSnackbarProvider`) obsahuje `MainLayout`.
- Dialogy staví na komponentě `Modal` (vložený `MudDialog`, zavírá se i při odstranění ze stromu).
- Číselná pole (`MudNumericField`) vždy s `Culture="OrdoTheme.Czech"` – desetinná čárka.
- Opakující se pole: `DateField`, `DateTimeField`, `EnumSelect`, `MemberSelect`, `PartyTypeSelect`; karty `StatCard`, `QuickCard`.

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
