# Historie zadání

Přehled zadání, která uživatel v průběhu projektu poslal, v pořadí, v jakém přišla. Jde o rekonstrukci z přehledu konverzace, ne o doslovný přepis celého chatu. Hesla ani přístupové údaje sem nepatří a nejsou zde uvedena.

## Zadání

1. Mobilní aplikace pro myslivce, nejdřív návrh pro organizaci. Nejdřív pro jednoho hospodáře, pak obecně.
2. Mobilní aplikace i web pro administraci, pro hospodáře. Od toho se odvíjí celé zadání.
3. Potvrzení návrhu a zahájení implementace.
4. Kroky 1 až 4 podle plánu a nasazení na server.
5. Omezení na webovou aplikaci. Funkce pro hospodáře a podklady pro mobilní aplikace. Vše musí být i z webu.
6. Doplnění funkcí, které v mobilní aplikaci šlo dělat a v webu ne: zápis úlovku kliknutím na mapu nebo zadáním GPS. Oprava menu, které se nerozbalovalo. Inspirace existujícím systémem iHonitba (menu a dashboard).
7. Doplnění zbylých položek menu a návrh databáze (schéma a zapojení do architektury). Na dashboardu počasí v místě honitby.
8. Knihovna šablon MudBlazor pro ostatní části aplikace, menu zůstává vlastní.
9. Sdílení polohy členů na mapě honitby z telefonu v prohlížeči, obnova každou minutu, položka „Sdílet polohu“. Administrace s Doby lovu podle zákona o myslivosti a Zvěř obhospodařovaná lovem (Normovaná, Nenormovaná), CRUD.
10. Doby lovu z přiloženého CSV (`doby_lovu_zvere_import_v2.csv`) se sloupcem „Název 2“ (editovatelný) a „Název dle zákona“.
11. Všechny texty v češtině.
12. Nasazení na Git-Azure.
13. Menší odsazení podpoložek menu. Číselníky s názvy dropdownů (kromě Členů a Zvěře). Asc/desc řazení ve všech tabulkách. Akce „Myslivecký ples“ a „Poslední leč“. Ikona a mazání se u Normovaná/Nenormovaná neaplikují.
14. Nasazení na server, potvrzeno uživatelem.
15. Uložení historie chatu a příloh (tento soubor a složka `docs/prilohy`).

## Přílohy

- `doby_lovu_zvere_import_v2.csv`: seznam dob lovu a zvěře podle zákona (49 řádků). Zdroj pro seed v `GameSeasonCatalog.cs`.
