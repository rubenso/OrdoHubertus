# Stav projektu

Poslední nasazený stav: commit `d532dc1` na `main`, nasazeno na Azure (`https://ordohubertus-5980.azurewebsites.net`).

## Hotovo

- Členové, akce, úlovky, body zájmu, honitba a mapa, export CSV, menu a přehled (MudBlazor).
- Počasí v honitbě a sdílení polohy na mapě (jen web, obnova každou minutu).
- Administrace:
  - Doby lovu: 49 dob lovu podle zákona, sloupec „Název 2“ je editovatelný.
  - Zvěř normovaná a nenormovaná: zařazení se nastavuje zaškrtnutím na řádku Doby lovu. Seznamy jsou jen pro čtení.
  - Číselníky: úprava názvů položek rozbalovacích seznamů (kódy jsou pevné).
- Akce: „Myslivecký ples“ a „Poslední leč“.
- Řazení vzestupně a sestupně ve všech tabulkách.
- Další moduly webu: Nástěnka, Dokumenty, Brigády, Pokladna, Povolenky, Krmení, Stavy zvěře, Uhynulá zvěř, Škody.

## Rozpracované a k ověření

- **Menu:** odsazení vnořených položek bylo ověřeno jen měřením souřadnic, ne vizuálně.
- **Migrace `ReplaceManagedGamesWithLookups`:** titulky a poznámky starých ManagedGames se ztratí, přenesou se jen příznaky normovaná a nenormovaná. Po nasazení ověřit v produkční databázi.
- **Produkce:** po nasazení jsem ověřil jen přesměrování na přihlášení. Přihlášení a jednotlivé stránky nejsou ověřené.
- **MAUI klient:** nové číselníky a příznaky normovaná/nenormovaná jsou jen ve webu. Synchronizace do klienta není ověřená.
- **Sdílení polohy:** funguje jen při otevřené stránce a zapnuté obrazovce telefonu.

## Další kroky

- Přijde další konkurenční aplikace jako vzor pro doplňky a funkce.
- Až přijde nový seznam dob lovu, doplnit nebo upravit hodnoty „Název 2“.

## Klíčová rozhodnutí

- Webová administrace je hlavní místo pro hospodáře. Mobilní klient čte data přes sync API.
- Enumy se ukládají jako čísla, přidání nové hodnoty je tedy bezpečné.
- Číselníky: kódy jsou pevné, lze měnit jen názvy. Členové a Zvěř jsou vynechaní.
- Štítky se přepisují jen v procesu webu, klient používá výchozí názvy.
- Normovaná a nenormovaná zvěř je statický seznam, který se mění jednou ročně.

Schéma databáze a zapojení do architektury: [databaze.md](databaze.md).
