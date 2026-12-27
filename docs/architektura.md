# Architektura OrdoHuberti: co běží lokálně a co na webu

```mermaid
flowchart LR
	subgraph LOK["💻 Lokálně (počítač provozovatele) – necommituje se, nenasazuje"]
		direction TB
		WPF["OrdoHuberti.ControlApp<br/>WPF klient (okno)<br/>nastavení: %AppData%, klíč DPAPI"]
		CTRL["OrdoHuberti.Control<br/>Blazor Server + REST API /api/v1<br/>http://localhost:60338"]
		CDB[("control.db (SQLite)<br/>zákazníci, objednávky, licence,<br/>instance, katalog 6206 honiteb, audit")]
		INST[("instances\\&lt;slug&gt;\\ordohuberti.db<br/>lokální kopie instancí / zkoušky")]
		BAK[["Zálohy Controlu (ZIP, denně)<br/>OneDrive\\OrdoHuberti-Control-zalohy"]]
		WPF -- "HTTP + Bearer klíč" --> CTRL
		CTRL --> CDB
		CTRL --> INST
		CTRL -- "VACUUM INTO → ZIP" --> BAK
	end

	subgraph AZ["☁️ Azure (GitHub Actions při push do main)"]
		direction TB
		WEB["OrdoHuberti.Web<br/>Blazor Server – administrace + sync API<br/>ordohubertus-5980.azurewebsites.net<br/>(Azure App Service)"]
		WDB[("/home/data<br/>ordohuberti.db (spolky = tenanti)<br/>identity.db, backups\\")]
		WEB --> WDB
	end

	subgraph DEMOZ["🧪 Demo (samostatný App Service, Demo__Enabled=true)"]
		direction TB
		DEMOWEB["OrdoHuberti.Web v režimu demo<br/>/demo = registrace zájemce<br/>katalog 6206 honiteb s hranicemi (Data/katalog-honitby.db)"]
		DEMODB[("vlastní /home/data<br/>ukázkové honitby (DEMO), identity.db")]
		DEMOWEB --> DEMODB
	end

	subgraph STAT["🌐 Statický web"]
		PROMO["OrdoHuberti.Promo<br/>HTML/CSS – propagace, srovnání s konkurencí<br/>(staticwebapp.config.json)"]
	end

	subgraph MOB["📱 Telefon člena / hospodáře"]
		MAUI["OrdoHuberti (MAUI Blazor Hybrid)<br/>Android / iOS / Windows"]
		MDB[("ordohuberti.db<br/>kopie dat jen svého spolku")]
		MAUI --> MDB
	end

	subgraph EXT["Externí služby"]
		UHUL["ÚHÚL / NLI WMS<br/>kód, název, výměra honitby"]
		TG["Telegram Bot API"]
		ISDS["Datová schránka (ISDS)"]
		MSG["WhatsApp / Signal / Messenger<br/>jen odkaz (odešle uživatel)"]
	end

	MAUI <== "offline, synchronizace po přihlášení" ==> WEB
	Browser(["Prohlížeč: hospodář, správce, člen"]) --> WEB
	Visitor(["Zájemce"]) --> PROMO
	PROMO -- "Vyzkoušet zdarma" --> DEMOWEB

	CTRL -- "doplnění honitby podle souřadnic" --> UHUL
	CTRL -. "založení instance / kopie honitby<br/>(zatím ruční přenos, bez nasazení Controlu)" .-> WEB
	WEB --> TG
	WEB --> ISDS
	WEB -.-> MSG
```

## Přehled

| Část | Kde běží | Data | Nasazení |
|---|---|---|---|
| **Web** `OrdoHuberti.Web` | Azure App Service `ordohubertus-5980` | SQLite v `/home/data` (`ordohuberti.db`, `identity.db`, `backups`) | Automaticky workflow `main_ordohubertus-5980.yml` při push do `main` |
| **Mobil** `OrdoHuberti` (MAUI) | zařízení uživatele | lokální `ordohuberti.db` (jen kopie dat svého spolku) | instalace aplikace; synchronizace s Webem |
| **Control** `OrdoHuberti.Control` | jen lokálně u provozovatele | `App_Data\control.db`, `instances\<slug>\ordohuberti.db` | nenasazuje se, necommituje se |
| **ControlApp** (WPF) | jen lokálně | `%AppData%\OrdoHuberti.ControlApp\settings.json` (klíč DPAPI) | nenasazuje se; mluví jen s API Controlu |
| **Promo** `OrdoHuberti.Promo` | statický web | žádná | mimo workflow Webu (nasazení řešit zvlášť) |
| **Demo** (`OrdoHuberti.Web` s `Demo__Enabled=true`) | druhý Azure App Service (např. `ordohubertus-demo`) | vlastní `DataDirectory`: `ordohuberti.db` s ukázkovými honitbami, `identity.db` s účty a `DemoSignups` | stejný kód jako Web; potřebuje vlastní nasazení/workflow |

## Poznámky

- Katalog honiteb (6206) a evidence zákazníků/licencí je **jen lokálně** v `control.db`. Chrání ji pouze záloha Controlu (ZIP) a ta běží, jen když Control běží.
- Control zatím nenasazuje instance do Azure automaticky; zakládá je lokálně (`DatabasePath`), proto stav „Probíhá aktivace“ = objednáno, instance ještě nezaložena.
- Telegram, Datová schránka a odkazy na komunikátory jsou funkce webové aplikace; WhatsApp/Signal se neposílají automaticky, jen se otevře odkaz.
