# GTNSimulator – pokyny pre agentov

GTNSimulator – posiela INISSu správy rozhrania GTN o pohybe vlakov podľa grafikonu (protokol v `iniss-tools-docs/docs/iniss/protokoly/gtn.mdx`). Repozitár je súčasťou pracovného priečinka `INISSTools` (nie je git repozitár, každý podpriečinok má vlastné repo); vedľa musia byť naklonované `ExControls`, `ToolsCore` a `GVDEditor` (projekt ho odkazuje). Komunikácia, texty UI aj komentáre v kóde (bez diakritiky) sú slovenské.

Pravidlá desktopových programov (WinForms, texty v `Resources`, ručné `*.Designer.cs`, príkazy `CommandSet`, téma, dialógy, ikony SVG) a logovania (Serilog) sú v `../ToolsCore/AGENTS.md` – platia aj tu.

## Štruktúra a zásady

- Projekty: `GTNSimulator` (`FMain` rozdelený na partial podľa oblastí – `Run`, `Gvd`, `Stations`, `Scenario`, `GtnLog`, `Manual`, `Log`, `Agent`; `Net/GtnClient` – spojenie s INISSom, `Simulation/SimulationEngine` – plán a tik simulácie, `Monitor/GtnLogTail` – odpovede INISSu z `GTN.LOG`), `GTNSimulatorTests`, `GTNSimulator.DocScreenshots`.
- INISS2: otvorený priečinok stanice (`Data\<grafikon>\<stanica>`) spozná `Data/Iniss2GvdReader` a naplní rovnaký `GvdData` (z priečinka inštalácie, servera, `Data` alebo grafikonu ponúkne stanice v `FChooseStation`); každé zastavenie varianty je `Train` s dňami platnej varianty a platnosťou posunutou na deň v stanici. Rozdiely ide cez `GvdData.Iniss2` (`IsIniss2`, `TrackOn` – koľaj podľa dňa, `ArrivalNumber`/`DepartureNumber`) a `TrainRun.Iniss2`: `GtnMessageBuilder` pridá pravidelný čas (vjazdová cesta podľa príchodu), `RunEvents` vynechá dôvod meškania, 0805 a 0806 nie sú v ponukách. Port a denný log berie zo servera. Viac staníc jedného grafikonu načíta `Iniss2GvdReader.ReadMany` do `GvdStations` (INISS 3.39 má vždy jednu); zastavenia tej istej jazdy vlaku spozná `Iniss2Source.Journey` (`TrainJourney` = vlak, varianta, deň jazdy) a ich poradie `StopIndex`. `DayPlanner` nad viacerými stanicami reťazí jazdy (`TrainRun.Station`, `StationDay`, `Previous`/`Next`): deň D = vlaky, ktoré v D idú niektorou stanicou, vo všetkých staniciach trasy aj cez polnoc; každá jazda má vlastný generátor zo seedu a jazdy, meškanie na trati `DelayModel.NextLineDelay`. Jedna stanica sa plánuje presne po starom (rovnaké poradie náhody – staré scenáre). `SimulationEngine.Edit` prenesie zmenu meškania do ďalších staníc (`PlanEditing.Propagate`), príchod pred odchodom z predchádzajúcej stanice je `PlanEditError.BeforePrevious`; súbehy a výluka koľaje platia len v rámci stanice. V okne `FChooseStation` sa stanice zaškrtávajú (zastávky predvolene nie), výber sa pamätá pre každý grafikon v `Config.Stations` (`XML/StationSelections`) a príkaz `Stations` ho zmení. Pri viacerých staniciach má tabuľka stĺpec a filter stanice (`FMain.Stations.cs`); diagram, koľaje, výluka a ručná správa patria aktuálnej stanici `_station` (stanica filtra, bez filtra stanica vybraného vlaku). Scenár (`DayScenario`) jednej stanice má starý formát (`station`, `excludedTracks`), viac staníc zoznam `stations` s vylúčenými koľajami a zmeny (`RunChange`) so `station` a `planned`; `Apply` meškanie do ďalších staníc neprenáša (každá stanica má vlastnú zmenu). Stanice bez dialógu vyberá `Data/StationSelector` (`--station`, stanice scenára – otvorenie scenára načíta jeho stanice z otvoreného grafikonu, výber sa nepamätá). Snímky viacerých staníc robí `DocScreenshots` nad fiktívnym serverom `Iniss2Demo` (vedľa `--work`, predvolene `C:\INISS2`). Správanie servera je v `iniss-tools-docs/docs/iniss2/protokoly/gtn.mdx`.
- Hlavné okno má ukotviteľné panely ExControls `ExDockManager` (`FMain.Docking.cs`, spoločné časti `ToolsCore.Tools.AppDock`): návrh okna má plán a záznam v `splitMain` a ručnú správu `pManual` pod ním, za behu ide `splitPlan` (tabuľka plánu s koľajovým diagramom – diagram nie je panel, prepína ho `Config.View.TrackDiagram`) do `Document`, `rtbLog` do panela `Log` a `pManual` do panela `ManualMessage` pod ním (predvolene skrytý) a `splitMain` sa zahodí. Kľúče panelov sú v uloženom rozložení (`ConfigBase.DockLayout`, ukladá sa spolu s nastaveniami pri `FormClosed`) – nemeniť; panely sa pridávajú pred `ApplyThemeAndFonts`, rozloženie sa obnoví až po ňom. Prvky v paneloch sú vo vnorenom `ContainerControl` – fokus zisťovať cez `FocusedControl()`, nie `ActiveControl` okna. Testy okna (`DockingFormTests`) okno len zahodia – zatvorenie by zapísalo config.xml.
- Server MCP pre agentov (`Mcp/`, spoločné časti `ToolsCore.Mcp`): `GtnMcpServer` v procese (`Program.cs`), nastavenia `XML/GtnMcpSettings` (port 5492, kľúč `gtn_`, zápis predvolene vypnutý) a stránka **Agenti (MCP)** v `FAppSettings`. Nástroje sú statické metódy tried `[McpServerToolType]` (`StatusTools`, `PlanTools`, `MessageTools`, `RunTools`, `EditTools`); `ReadOnly = false` sa registrujú len pri povolenom zápise. Stav simulátora čítajú a menia cez `SimulatorAccess` (vlákno okna) a rozhranie `ISimulatorHost`, ktoré explicitne implementuje `FMain.Agent.cs` – agent nikdy neotvára dialóg ani neukladá config.xml (rýchlosť len pre beh cez `UseSpeed`, výber staníc sa nepamätá), zaneprázdnené okno (modálny dialóg, úprava bunky) odmietne kódom `simulator.busy`. Odoslané správy a odpovede z `GTN.LOG` zbiera `Monitor/MessageJournal` (5000 záznamov, `wait_for_messages`). Chyby nástrojov sú `McpException("kod: popis")` anglicky. Testy `GTNSimulatorTests/Mcp` idú cez falošný `TestSimulatorHost`; schéma nástrojov je v `mcp-tools.json` – po zmene nástroja `GTNSIMULATOR_UPDATE_MCP=1 dotnet test GTNSimulatorTests --filter Nastroje_ZodpovedajuSnimke`.
- DPI PerMonitorV2 (na rozdiel od ostatných programov) – rozmery z návrhu sa neškálujú samy, treba `Control.Scale` podľa `DeviceDpi`.
- Záznam v hlavnom okne (`AppendLog`) je len pre obsluhu; do logu programu sa zapisujú pripojenia a chyby s výnimkou (`SimulationEngine` má udalosť `Log` – tam `Serilog.Log`). Každá správa protokolu nanajvýš Debug.

## Príkazy

```bash
dotnet build GTNSimulator.slnx -nologo -v q
dotnet test GTNSimulator.slnx
"/c/Program Files/Inno Setup 7/ISCC.exe" GTNSimulatorInstaller.iss   # instalator do Output/; najprv Release build
```

Vydanie: značka `vX.Y` spustí `.github/workflows/release.yml` (spoločný postup v `ToolsCore/Installer/README.md`).

## Spoločné pravidlá

- `Directory.Build.props`: `TreatWarningsAsErrors`, `Nullable`, `ImplicitUsings`, `AnalysisLevel latest-recommended` – build bez jediného varovania; zámerne vypnuté pravidlá len tam (`NoWarn` s dôvodom), varovanie opraviť v kóde, výnimočné potlačenie priamo na nájdenom člene (`[SuppressMessage(..., Justification = ...)]`).
- Jeden typ najvyššej úrovne na súbor (vnorené typy môžu ostať), viac súvisiacich súborov do vlastného priečinka.
- Kultúra: UI `CultureInfo.CurrentCulture`, formáty, protokol a logy `InvariantCulture`.
- GUI nespúšťať cez Bash – overuje ho používateľ ručne; bez klikania harness (reflexia + `DrawToBitmap`).
- Testy MSTest, metódy `Oblast_CoOveruje`; do repa len testy s vlastnými dátami (korpusové overenie nad `D:\INISSroot` len na stroji používateľa).
- Skripty: generátory ukladať ako súbor (bash heredoc mení `\\` a `\n`); v `.ps1` žiadna diakritika.

## Commity (Conventional Commits)

Commitovať len na požiadanie. Správy podľa [Conventional Commits](https://www.conventionalcommits.org/): `<typ>(<oblasť>): <popis>`.

- Typ: `feat`, `fix`, `refactor`, `perf`, `docs`, `test`, `build` (projekty, balíky, inštalátor), `ci` (workflow), `style`, `chore`, `revert`.
- Oblasť nepovinná, malými písmenami (napr. `gtn`, `simulation`, `scenario`, `track-diagram`).
- Popis anglicky v rozkazovacom spôsobe, malým písmenom, bez bodky, najviac 72 znakov; názvy tried v backtickoch. Telo po prázdnom riadku vysvetľuje prečo; nekompatibilná zmena (formát scenára, config.xml, príkazový riadok) má `!` a pätičku `BREAKING CHANGE: …`.
- Príklad: ``fix(gtn): reconnect `GtnClient` after INISS restarts``.
