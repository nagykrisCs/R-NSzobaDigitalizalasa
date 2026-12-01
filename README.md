# ZEISS CALYPSO – Mérőszobai nyomonkövetés (MVP prototípus)

C#/.NET 10 alkalmazás a mérési folyamat öt időbélyegének (T1–T5) rögzítésére, a folyamatszakaszok
időtartamának számítására, valamint a ZEISS CALYPSO által exportált **START.txt / ZARAS.txt** fájlok
figyelésére és mérési ciklusokká párosítására. **Kizárólag fiktív adatokkal dolgozik, éles
Bosch-rendszerhez nem kapcsolódik.**

## Gyorsindítás: mérőszobatérkép (web) – NuGet nélkül

> **Vállalati gépen (proxy, HTTP 407):** NE a teljes `ZeissMeasurementTracking.sln`-t buildeld – annak
> restore-ja a NuGet-függő projektek (ConsoleApp, EF Core, Tests) miatt elbukik, és akkor a többi projekt
> sem fordul (`NETSDK1004: project.assets.json not found`). Helyette:
>
> * **Dupla kattintás a `run-web.cmd`-re** (a repó gyökerében) – offline restore, build, indítás, böngésző megnyitása; vagy
> * **Visual Studio:** nyisd meg a `ZeissMeasurementTracking.Web.slnf` fájlt (csak a NuGet-mentes projektek),
>   állítsd a `ZeissMeasurementTracking.Web`-et Startup Projectnek, és F5.

```bash
cd src/ZeissMeasurementTracking.Web
dotnet run
```

Böngészőben: **http://localhost:5080**. Alapból **DEMO módban** indul: fiktív START/ZARAS fájlokat ír
6 fiktív gép mappájába, így a teljes lánc valós időben látható. Éles használathoz a
`calypso-settings.json`-ban: `Web.Demo.Enabled = false`, a `Room.Machines` és a `Monitor.WatchDirectories`
a valós gépekre/mappákra, a `ReferenceCycleTimes` pedig a ciklusidő-adatbázis exportjára.

A webszerver egyben a START/ZARAS figyelő is (ne fusson mellette a Watcher ugyanazzal az adatfájllal).

## Gyorsindítás: CALYPSO figyelő NuGet nélkül (vállalati proxy mellett is)

```bash
cd src/ZeissMeasurementTracking.Watcher
dotnet run
```

A beállítások a `calypso-settings.json`-ban vannak (figyelt mappa, fájlnevek, formátum, archiválás).
Próba: hozd létre a `calypso-export` mappát, és írj bele egy `START.txt`, majd egy `ZARAS.txt` fájlt
(`DMC<TAB>HH:mm:ss<TAB>gépszám`). Eredmény: `dotnet run -- --list`. Egyszeri kör: `dotnet run -- --once`.

Ez a host **nem használ NuGet-csomagot** (lásd: *NuGet / proxy*), és JSON-fájlba ment (`data/measurements.json`).

## Futtatás (teljes alkalmazás, EF Core + SQLite – NuGet szükséges)

Előfeltétel: [.NET 10 SDK](https://dotnet.microsoft.com/download) (Visual Studio 2022 17.14+ / 2026 vagy Rider).

```bash
cd src/ZeissMeasurementTracking.ConsoleApp
dotnet run
```

CALYPSO figyelés SQLite-tal: **9**-es menüpont, vagy menü nélkül `dotnet run -- --watch`.
Eseménynapló: **10**-es menüpont.

> **Sémaváltozás:** ebben a verzióban új tábla (`MeasurementEvents`) és oszlop (`Issues`) került be, a
> `Priority` pedig nullable lett. Egy korábbi verzióval létrehozott `measurements.db`-t **törölni kell**
> (a program induláskor érthető hibaüzenettel jelzi). Csak fiktív adat volt benne.

Első lépésként válaszd a **8**-as menüpontot (fiktív tesztadatok), majd az **5**-öst (lista) és a **6**-ost
(veszteségidő-összesítés). Import kipróbálása: **7** → `samples/sample_import.csv` (szándékosan hibás sorokat is tartalmaz).

Tesztek futtatása (a repository gyökeréből):

```bash
dotnet test
```

Az adatbázis (`measurements.db`) a futtatási könyvtárban jön létre. Ha a séma változik, töröld a fájlt –
induláskor újra létrejön (lásd lent: *EnsureCreated vs. Migrations*).

---

## Onion architektúra

```text
            ┌───────────────────────────────────────────────┐
            │  ConsoleApp  (UI + Composition Root)          │
            │   ┌───────────────────────────────────────┐   │
            │   │  Infrastructure  (EF Core, SQLite,    │   │
            │   │                   CSV/TXT importerek) │   │
            │   │   ┌───────────────────────────────┐   │   │
            │   │   │  Application (use case-ek,    │   │   │
            │   │   │  interfészek, DTO-k)          │   │   │
            │   │   │   ┌───────────────────────┐   │   │   │
            │   │   │   │  Domain (Measurement, │   │   │   │
            │   │   │   │  szabályok, időtartam)│   │   │   │
            │   │   │   └───────────────────────┘   │   │   │
            │   │   └───────────────────────────────┘   │   │
            │   └───────────────────────────────────────┘   │
            └───────────────────────────────────────────────┘
               A függőségek MINDIG befelé mutatnak.
```

| Projekt | Felelősség | NuGet? |
|---|---|---|
| `Domain` | `Measurement`, `MeasurementEvent`, sorrend-validáció, időtartamok, **START/END párosítás** (`MeasurementEventMatcher`). | **nincs** |
| `Application` | Használati esetek (`MeasurementService`, `CalypsoEventIngestionService`), dátum-kikövetkeztetés (`EventDateResolver`), interfészek (`IMeasurementRepository`, `IMeasurementEventRepository`, `IUnitOfWork`, `IAppLogger`), DTO-k. | **nincs** |
| `Infrastructure` | EF Core + SQLite: DbContext, repository-k, CSV-importer. | EF Core |
| `Infrastructure.FileSystem` *(új)* | CALYPSO TXT parser, fájlfigyelő (`CalypsoFileMonitor`), JSON-fájl tároló, napló, beállítások. | **nincs** |
| `ConsoleApp` | Menü + `--watch` mód, SQLite-tal. Composition Root (DI). | DI, Configuration |
| `Watcher` | Minimális CALYPSO-figyelő host JSON-tárolóval. | **nincs** |
| `Web` *(új)* | Mérőszobatérkép: ASP.NET Core API + HTML/JS felület, beépített figyelővel és demo-szimulátorral. | **nincs** (ASP.NET Core a .NET része) |
| `Tests` | xUnit: domain, párosítás, parser, dátum, fájlfigyelő; a feldolgozási forgatókönyvek SQLite-tal ÉS JSON-tárolóval is lefutnak. | xUnit, EF Core |

**Miért jó ez nektek?**

* **SQL Server-csere:** a `UseSqlite` → `UseSqlServer` csere egyetlen sor az `Infrastructure/DependencyInjection.cs`-ben, plusz egy NuGet-csomag. A Domain és az Application nem változik.
* **CALYPSO TXT / Excel import:** új osztály az `Infrastructure/Import` alatt, amely megvalósítja az `IMeasurementImporter`-t (TXT esetén a `TextFileMeasurementImporterBase`-ből származik), plusz egy regisztrációs sor. A `MeasurementService` a kiterjesztés alapján automatikusan kiválasztja.
* **Webes mérőszobatérkép:** az ASP.NET Core projekt egy újabb külső réteg lesz a `ConsoleApp` mellett, ugyanazt az `IMeasurementService`-t hívja.

### Az onion modell szándékos eltérései az eredeti tervtől

| Eredeti terv | Új hely | Indok |
|---|---|---|
| `Models/Measurement.cs` | `Domain/Entities/Measurement.cs` | A modell nem csak adattároló, hanem a szabályok gazdája is (*rich domain model*). |
| `Services/MeasurementService.cs` | `Application/Services/` + a számítások a `Domain`-ben | Az időtartam-számítás és validáció az entitás felelőssége; a szolgáltatás csak koordinál. |
| `Data/MeasurementRepository.cs` | interfész: `Application/Abstractions`, megvalósítás: `Infrastructure/Persistence` | *Dependency Inversion*: a belső réteg definiálja, mire van szüksége, a külső réteg valósítja meg. |
| (nem volt) | `MeasurementConfiguration.cs` | A táblaleképezés (Fluent API) az Infrastructure-ben van, így a Domain-osztályon nincsenek EF-attribútumok. |

---

## Az OOP három alappillére a kódban

### 1. Egységbezárás (encapsulation)
* `Measurement`: minden setter `private`. Időbélyeget csak a `RecordTimestamp()` metódussal lehet beállítani, és az **mindig** ellenőrzi az időrendet. Így **nem létezhet érvénytelen állapotú mérés**.
* A paraméter nélküli konstruktor `private` (csak az EF Core használja), a nyilvános konstruktor validál.
* `Entity.Id` – `protected set`: csak az entitás és az EF Core írhatja.
* `MeasurementRepository` – `internal`: a konzol nem is látja, csak az interfészt.
* A felület nem az entitást, hanem csak olvasható `MeasurementDto`-t kap.

### 2. Öröklődés (inheritance)
* `Entity` (absztrakt) → `Measurement`: az Id és az egyenlőségvizsgálat közös.
* `DomainException` → `InvalidMeasurementDataException`, `InvalidTimestampOrderException`.
* `TextFileMeasurementImporterBase` (absztrakt) → `DelimitedTextMeasurementImporter` (*Template Method* minta). Egy későbbi `CalypsoTxtImporter` is innen származik majd.
* `MenuCommand` → `MeasurementCommandBase` → konkrét menüparancsok.

### 3. Polimorfizmus (polymorphism)
* A `MainMenu` csak `MenuCommand`-okat lát, és `command.ExecuteAsync()`-et hív – nincs `switch` a menüpontokra; futásidőben a konkrét parancs kódja fut.
* A `MeasurementService` `IEnumerable<IMeasurementImporter>`-t kap, és azt választja, amelyiknek a `CanImport()` igazat ad.
* Az importer ősosztálya a `ReadAsync`-ben az `abstract ParseLine()`-t hívja – a leszármazott változata fut.
* A `catch (DomainException)` az összes leszármazott kivételt elkapja.
* Tesztekben a `FixedTimeProvider` felülírja a `TimeProvider.GetUtcNow()`-t: a szolgáltatás észrevétlenül „megállított órát” kap.

---

## Fontosabb tervezési döntések

1. **A státusz számított, nincs tárolva.** A `Status` a legkésőbbi kitöltött időbélyegből adódik, így soha nem kerülhet ellentmondásba az időbélyegekkel.
2. **A hiányzó adat `null`, nem 0.** Ha egy szakasz valamelyik határa hiányzik, az időtartam `null`. Az összesítő minden szakaszt csak azokon a méréseken átlagol, ahol az mindkét végpontja ismert, így a hiányos rekordok nem torzítanak.
3. **A sorrend-ellenőrzés átlép a hiányzó értékeken.** Ha T4 hiányzik, a rendszer akkor is ellenőrzi, hogy T5 ≥ T3. Az egyenlő időpontok megengedettek.
4. **A „jövőbeli időpont” szabály az Application rétegben van**, mert az aktuális időtől függ. Az idő a `TimeProvider`-en keresztül injektálható, ezért tesztelhető. Tűréshatár: 5 perc.
5. **`UniqueId` (UID-0001):** nem külön oszlop, hanem az `Id` formázott alakja. Ha később külső rendszerből érkező saját azonosító kell, akkor külön oszlop lesz belőle.
6. **Részleges import:** a jó sorok mentésre kerülnek, a hibás sorok sorszámmal és okkal listázódnak. Az importer csak beolvas; a validációt ugyanaz a domainlogika végzi, mint kézi rögzítésnél.
7. **Scope menüpontonként:** minden művelet friss `DbContext`-et kap, ugyanúgy, mint egy webes kérés. Így a későbbi ASP.NET Core-ra váltáskor nem lesz meglepetés.
8. **EnsureCreated vs. Migrations:** a prototípus az `EnsureCreated()`-et használja, mert egyszerű. Sémaváltozáskor viszont törölni kell az adatbázisfájlt. Az SQL Server-re váltáskor (vagy amikor már megtartandó adat van) be kell vezetni az EF Core Migrations-t: `dotnet ef migrations add Initial`. A SQLite-ra generált migrációk SQL Serverhez nem használhatók, ezért ezeket érdemes csak a végleges adatbázismotorhoz elkészíteni.

---

## A tervvel kapcsolatos műszaki észrevételek (felülvizsgálat)

Az eredeti terv alapvetően rendben van, a következő pontokra érdemes figyelni:

1. **Időzóna és nyári időszámítás – ez a legfontosabb.** Az időpontok helyi gyári időként, időzóna nélkül tárolódnak (ahogy a CALYPSO-minta is tartalmazza őket). Október utolsó vasárnapján a 02:00–03:00 közötti óra kétszer fordul elő, ezért egy ezen átnyúló mérés időtartama hibás lehet, sőt a sorrend-validáció el is utasíthatja. A ritka esemény miatt az MVP-ben ez elfogadható. Az SQL Server-es verzióban viszont UTC-ben vagy `datetimeoffset`-ként érdemes tárolni, és tisztázni kell, hogy a CALYPSO milyen időt ír.
2. **Az időbélyeg forrása nincs tárolva.** *(Részben megoldva: a CALYPSO-eseményekhez a `MeasurementEvents` eseménynapló tárolja a forrást.)* Később fontos lesz tudni, hogy egy T4 a CALYPSO TXT-ből, az Excelből vagy kézi javításból származik-e (ez az adat megbízhatósága miatt számít). Javaslat a következő körre: `FinishedAtSource`-jellegű mezők, vagy inkább egy külön `MeasurementEvents` tábla (MeasurementId, Type, Timestamp, Source, RecordedAt). Ez a dokumentumban említett „külön mérési események” irány, és auditnaplót is ad.
3. **Duplikált import.** Ha ugyanazt a fájlt kétszer importáljátok, a mérések duplikálódnak. A valódi CALYPSO-integrációnál természetes kulcs kell (pl. DMC + gép + T3), és arra egyedi index.
4. **A MachineId most kötelező.** Ha a regisztrációkor (T1) még nem dől el, melyik gépen történik a mérés, akkor ennek a mezőnek nullable-nek kell lennie. A gép később az `AssignMachine()` metódussal rendelhető hozzá (ez a metódus már létezik).
5. **A prioritás jelentése.** Nem ismert, hogy az 1 vagy a 3 jelenti-e a legsürgősebbet. Ez a kódban egyelőre csak egy 1–3 közötti szám; ha tisztázódik, érdemes enummá alakítani.
6. **A T5 jelentése** (OK-gomb vagy fizikai kivétel) az adatmodellt nem érinti, de a T4–T5 szakasz értelmezését igen. Ha mindkettő fontos, akkor egy T6 eseményre lesz szükség, amit a fenti eseménytábla könnyen kezel.
7. **A statisztika most memóriában számolódik** (minden rekordot betölt). Ez prototípusnak elég, de nagy adatmennyiségnél SQL-oldali aggregálásra kell átállni.

---

## Projektstruktúra

```text
ZeissMeasurementTracking/
├── ZeissMeasurementTracking.sln
├── src/
│   ├── ZeissMeasurementTracking.Domain/                     (NuGet-mentes)
│   │   ├── Common/Entity.cs, DomainGuard.cs
│   │   ├── Entities/Measurement.cs, MeasurementEvent.cs
│   │   ├── Enums/TimestampType, MeasurementStatus, MeasurementEventType, EventMatchOutcome, MeasurementIssues
│   │   ├── Exceptions/DomainException.cs
│   │   ├── Services/MeasurementEventMatcher.cs              (START/END párosítás)
│   │   └── ValueObjects/ProcessSegment.cs, ProcessDurations.cs
│   ├── ZeissMeasurementTracking.Application/                (NuGet-mentes)
│   │   ├── Abstractions/IMeasurementRepository, IMeasurementEventRepository, IUnitOfWork, IAppLogger, IMeasurementImporter
│   │   ├── Common/TimestampFormat.cs, DurationFormat.cs, NotFoundException.cs
│   │   ├── Contracts/ (DTO-k, CalypsoContracts.cs)
│   │   ├── Options/CalypsoIngestionOptions.cs
│   │   └── Services/MeasurementService, SampleDataService, EventDateResolver, CalypsoEventIngestionService
│   ├── ZeissMeasurementTracking.Infrastructure/             (EF Core + SQLite)
│   │   ├── Persistence/MeasurementDbContext.cs, EfUnitOfWork.cs
│   │   ├── Persistence/Configurations/MeasurementConfiguration.cs, MeasurementEventConfiguration.cs
│   │   ├── Persistence/Repositories/MeasurementRepository.cs, MeasurementEventRepository.cs
│   │   ├── Import/ (CSV importer)
│   │   └── DependencyInjection.cs
│   ├── ZeissMeasurementTracking.Infrastructure.FileSystem/  (NuGet-mentes)
│   │   ├── Calypso/CalypsoEventFileParser.cs, CalypsoFileMonitor.cs, CalypsoMonitorOptions.cs, InboxFileName.cs
│   │   ├── Persistence/JsonFileDatabase.cs, JsonStoreSession.cs, JsonStoreDocument.cs
│   │   ├── Logging/ConsoleFileLogger.cs
│   │   └── Configuration/CalypsoSettings.cs
│   ├── ZeissMeasurementTracking.ConsoleApp/                 (menü + --watch, SQLite)
│   │   ├── Program.cs, Composition/ (DI-regisztráció, CalypsoMonitorRunner)
│   │   ├── appsettings.json, calypso-settings.json
│   │   ├── Menu/, UI/
│   │   └── samples/sample_import.csv
│   ├── ZeissMeasurementTracking.Watcher/                    (NuGet-mentes host, JSON-tároló)
│   │   ├── Program.cs
│   │   └── calypso-settings.json
│   └── ZeissMeasurementTracking.Web/                        (mérőszobatérkép, NuGet-mentes)
│       ├── Program.cs                                       (API + Composition Root)
│       ├── Hosting/ (WebSettings, CalypsoMonitorHostedService)
│       ├── Demo/DemoCalypsoSimulator.cs                     (fiktív START/ZARAS írása)
│       ├── wwwroot/ (index.html, app.css, app.js)
│       ├── demo-data/cycle-times.demo.csv                   (fiktív ciklusidő-export)
│       └── calypso-settings.json
└── tests/ZeissMeasurementTracking.Tests/                    (+ Calypso/ tesztek)
```

## Import fájlformátum (prototípus)

A pontosvesszővel tagolt CSV/TXT fájl fejlécsorral kezdődik. Az üres mező hiányzó időbélyeget jelent, a `#`-tel kezdődő sor megjegyzés.

```text
DmcId;MachineId;Priority;RegisteredAt;ArrivedAt;StartedAt;FinishedAt;ConfirmedAt
FAKE-IMP-0001;192161;2;2026.11.12 06:00:00;2026.11.12 06:20:00;2026.11.12 06:35:00;2026.11.12 06:51:10;2026.11.12 06:52:00
```

Az elfogadott dátumformátumok: `yyyy.MM.dd HH:mm:ss` (ez a CALYPSO-mintával egyező), `yyyy.MM.dd HH:mm`, `yyyy-MM-dd HH:mm:ss` és ISO.

## CALYPSO START/ZARAS feldolgozás

### Adatformátum (megerősített minta: ZARAS.txt)

```text
12345600000000000000z01012600000001<TAB>10:33:41<TAB>192161      (fiktív DMC)
DMC (szöveg)                             idő HH:mm:ss  gépszám (szöveg)
```

* **Közös parser** a két fájlhoz; az eseménytípust a **fájlnév** adja (START.txt → Start, ZARAS.txt → End).
* DMC és gépszám **szövegként** marad (vezető nullák, betűk megmaradnak). Idő: `TimeOnly`, explicit `HH:mm:ss`.
* Minden formai elem konfigurálható (`Monitor.Format`): elválasztó, időformátumok, mezősorrend, mezőszám, kódolás.
  A START.txt formátuma még nincs igazolva – ha eltér, csak a beállítást kell módosítani.
* Több sor is lehet egy fájlban; az üres sorok és a záró sortörés nem számítanak.

### Dátum (a fájl NEM tartalmaz dátumot)

A dátumot **nem** az aktuális napból vesszük. Az `EventDateResolver` a fájlbeli időt a referenciaidőhöz
(alapértelmezés: **a forrásfájl utolsó módosítási ideje**, ami újraindítás után is megmarad)
**legközelebb eső** előfordulásra illeszti (előző nap / aznap / következő nap). Így:

* éjfélen átnyúló mérés: START 23:55 (11.11) → ZARAS 00:07:30 (11.12) helyesen 12:30 perc;
* ha a választott időpont is több mint `MaxReferenceDeviation`-nel (15 perc) eltér a referenciától,
  az esemény és a mérés **DateUncertain** jelzést kap – a dátum ilyenkor nem tekinthető megerősítettnek.

### Párosítás (domain szabály: `MeasurementEventMatcher`)

Mindig **azonos DMC + azonos gépszám**, időrend szerint; minden ciklus saját `MeasurementId`-t kap (UID-0001…).

| Helyzet | Kezelés |
|---|---|
| START → ZARAS | ZARAS a legutóbbi, nála nem későbbi nyitott STARThoz; `ActualCycleTime = End − Start` |
| ZARAS START nélkül | pár nélküli mérés, `StartMissing` jelzés |
| START, majd később (sorrenden kívül) a korábbi ZARAS-hoz tartozó START | a meglévő pár nélküli ZARAS-hoz kapcsolódik, a jelzés megszűnik |
| START ZARAS nélkül, majd új START ugyanazon a gépen | a régi mérés `EndMissing` jelzést kap (valószínűleg elveszett ZARAS); megszűnik, ha mégis megérkezik |
| Ugyanaz a DMC többször mérve | külön ciklusok |
| Ismételt esemény (újraindítás, többszöri értesítés) | `Duplicate`, nem módosít semmit |
| Ugyanaz a sor később újra kiírva („megérintett” fájl) | `Duplicate` (nem csúszik át másnapra) |
| `MaxCycleDuration`-nél (12 óra) régebbi START | nem párosítható |
| Negatív ciklusidő / ellentmondás | sosem jön létre; az esemény `Rejected`, vagy `ConflictingEvents` jelzés |

Minden nyers esemény az eseménynaplóba (`MeasurementEvents` tábla) is bekerül, a párosítás eredményével
együtt – Power BI-hoz ez a teljes, auditálható forrás.

### Biztonságos fájlkezelés (`CalypsoFileMonitor`)

1. **Észlelés:** FileSystemWatcher **és** időszakos ellenőrzés (2 mp) – a watcher önmagában nem megbízható.
2. **Várakozás az írás végéig:** a méret és a módosítási idő stabil marad (`StabilityDelay`); félig kiírt,
   formailag hibás tartalomnál még `IncompleteContentGracePeriod`-ig várunk.
3. **Olvasás a CALYPSO zavarása nélkül** (`FileShare.ReadWrite | Delete` – nem zároljuk ki az írót), majd
   újraellenőrzés, hogy olvasás közben nem változott-e. Zárolt/eltűnt/elérhetetlen fájl → később újra.
4. **Rögzítés** a saját `calypso-work/inbox/` mappába, tartósan (flush + atomi átnevezés). A fájlnév
   tartalmazza a forrás módosítási idejét, a típust és a tartalom hash-ét → újraindítás után sem duplikál.
5. **Feldolgozás** időrendben → adatbázis.
6. **Csak sikeres mentés után:** `archive/ÉÉÉÉ-HH-NN/` (vagy törlés, ha `ArchiveProcessedFiles = false`).
   Hibás sorok → `errors/` + `.errors.log`. **Mentési hiba esetén a fájl az inboxban marad**, és újrapróbáljuk.
   Közben a rögzítés tovább fut, így adatbázis-kiesés alatt sem vesznek el az új események.

**A forrásfájl alapértelmezésben érintetlen marad** (`SourceFileHandling = KeepSource`). Áthelyezés/törlés
csak `SourceFileHandling = MoveSource` **és** `AllowSourceFileRemoval = true` esetén történik – akkor is
atomi áthelyezéssel (ami a mozgatás pillanatában a fájlban van, azt dolgozzuk fel; nincs „olvasás és
törlés közötti” adatvesztés). Ha a CALYPSO zárolja a fájlt, automatikusan másolásra vált.
**Bekapcsolás előtt ellenőrizni kell, hogy a CALYPSO elviseli-e, ha a fájl eltűnik.**

### Korlátok – őszintén

* A FileSystemWatcher **nem garantálja** minden változás észlelését. Ha a CALYPSO két írás között
  gyorsabban írja felül a fájlt, mint az ellenőrzési periódus (kb. 0,3–2 mp), a köztes esemény
  **elveszhet**. Ezt utólag a `StartMissing` / `EndMissing` jelzések mutatják. Teljes biztonságot csak
  egy hozzáfűzős (append-only) napló vagy egyedi fájlnevek adnának a CALYPSO oldalán – ezt érdemes
  megkérdezni (pl. lehet-e a fájlnévbe időbélyeget tenni).
* A dátum kikövetkeztetett. Ha a fájl módosítási ideje nem megbízható (pl. másolt fájl), a
  `ReferenceSource: DetectionTime` használható, de az csak futó alkalmazás mellett pontos.
* „Egy gép egyszerre egy alkatrészt mér” feltételezés az `EndMissing` jelzéshez – kikapcsolható
  (`FlagOpenMeasurementsOnNewStart`).

## Mérőszobatérkép (web)

| Mit mutat | Honnan |
|---|---|
| Melyik gépen mi mérődik | A gép legutóbbi eseménye: nyitott mérés (START van, ZARAS nincs) = foglalt |
| Eltelt idő | most − START |
| **Hátralévő idő**, várható befejezés | várható ciklusidő − eltelt idő |
| Túllépés | eltelt > várható × (1 + `OverdueTolerance`, alapból 15%) |
| Ismeretlen állapot | nyitott mérés, régebbi a `MaxCycleDuration`-nél (12 óra) → valószínűleg elveszett ZARAS |

### A várható ciklusidő (becslés)

1. **Ciklusidő-adatbázis** (elsődleges): a meglévő adatbázis CSV-exportja (`ReferenceCycleTimes`). Az oszlopnevek
   állíthatók; a ciklusidő lehet másodperc/perc/hh:mm:ss, vagy kezdő + vég időpont. A fájlt módosításkor
   automatikusan újraolvassa – elég rendszeresen felülírni egy friss exporttal. Később közvetlen SQL-lekérdezésre
   cserélhető (`ICycleTimeSampleSource`).
2. **Saját előzmények** (tartalék, automatikusan gyűlik): a rendszer saját lezárt START/ZARAS ciklusai.
   Csak megbízható mérések számítanak (nincs `StartMissing` / `ConflictingEvents` / `DateUncertain`).

Sorrend: először **alkatrész + gép** szinten (adatbázis, majd előzmények), utána **alkatrész, bármely gép**.
Legalább `MinSamples` (3) minta kell. Az érték az **átlag a kiugró értékek nélkül** (a medián harmadánál
kisebb / háromszorosánál nagyobb értékek kimaradnak – pl. megszakított mérés, elfelejtett ZARAS).
A felület minden gépnél kiírja, melyik forrásból és hány mérésből számolt. Ha nincs elég adat:
„nincs becslés”, és csak az eltelt idő látszik.

**Alkatrésztípus a DMC-ből:** az átlagolás alkatrésztípusra történik (az egyedi DMC minden darabnál más).
FELTÉTELEZÉS: a DMC első 10 számjegye a cikkszám (`Estimation.PartKeyPattern`). **Ezt valós DMC-ken
ellenőrizni kell**, és a ciklusidő-adatbázisban is ugyanilyen kulcs kell (vagy DMC-oszlop
`PartColumnContainsDmc = true` beállítással).

### Több gép = több mappa

Minden mérőgépnek saját CALYPSO-ja van, és mindegyik a saját START.txt/ZARAS.txt-jét írja. Egy közös mappában
felülírnák egymást, ezért gépenként egy figyelt mappa van (`Monitor.WatchDirectories`, pl. hálózati
megosztások). A mentéseket a szerver sorba állítja.

### Hálózati elérés és biztonság

Alapból csak a futtató gépen érhető el (`http://localhost:5080`). Ha a mérőszobában több gépről/kijelzőről
is nézni kell: `Web.Urls = "http://0.0.0.0:5080"` – ehhez **IT-engedély és tűzfalszabály** kell. A felületen
**nincs bejelentkezés** (csak olvasható, de belső adatokat mutat), ezért csak belső hálózaton használható.

### API (Power BI / későbbi bővítéshez)

`GET /api/room` (térkép-pillanatkép), `GET /api/events?count=25`, `GET /api/status`.

## NuGet / vállalati proxy (HTTP 407)

Ez **környezeti probléma, nem kódhiba**. Állapot projektenként:

| Fordítható NuGet nélkül | NuGet szükséges |
|---|---|
| Domain, Application, Infrastructure.FileSystem, **Watcher**, **Web** | Infrastructure (EF Core), ConsoleApp, Tests (xUnit) |

Ellenőrizve: üres csomaggyorsítótárral és **minden csomagforrás eltávolításával** a Watcher lefordul,
a ConsoleApp pedig `NU1101`-gyel elbukik (ugyanaz a jelenség, mint a proxy mögött).

Ehhez a verzióhoz **nem került be új NuGet-csomag**; az Application-ből pedig kikerült a
`Microsoft.Extensions.DependencyInjection.Abstractions` (a regisztráció a ConsoleApp-ba költözött).
Naplózás, JSON-beállítások, hash, fájlfigyelés: mind beépített .NET.

Megoldási lehetőségek a teljes (EF Core) változathoz – az IT-val egyeztetve:

1. **Belső NuGet-tükör** (pl. Artifactory/Nexus/Azure Artifacts) – vállalati környezetben ez a szokásos
   út: `dotnet nuget add source <belső-URL> -n internal`, és a nuget.org forrás tiltása.
2. **Proxy-hitelesítés a NuGet-nek** (`nuget.config` → `http_proxy`, `http_proxy.user`,
   `http_proxy.password`) – csak ha a vállalati szabályzat engedi; jelszót ne tegyél verziókezelésbe.
3. **Offline csomagmappa:** egy hálózati hozzáféréssel rendelkező gépen `dotnet restore`, majd a
   `%UserProfile%\.nuget\packages` tartalmát (vagy a `.nupkg` fájlokat) átmásolni, és helyi forrásként
   felvenni: `dotnet nuget add source C:\nuget-offline -n offline`.

Az EF Core-os rész **nem került eltávolításra**: amíg a restore nem működik, a Watcher + JSON-tároló
használható; ha működik, a ConsoleApp `--watch` módja ugyanazzal a logikával SQLite-ba ment (és később
SQL Serverbe). A két tároló között nincs automatikus adatátvitel – a JSON-adatok a prototípus-időszakra valók.

## Javasolt következő lépések

1. A START.txt formátumának igazolása valós (anonimizált) mintán; szükség esetén csak a `Format` beállítás módosul.
2. CALYPSO-oldali kérdések: törölhető-e a forrásfájl; milyen gyorsan követhetik egymást a mérések;
   lehet-e a fájlnévbe időbélyeget vagy hozzáfűzős naplót kérni (ez szüntetné meg az adatvesztési kockázatot).
3. Próbaüzem a mérőszobai gépen `KeepSource` módban, a napló (`logs/`) és az eseménynapló figyelésével.
4. NuGet-hozzáférés rendezése, majd SQL Server + EF Core Migrations; Power BI a `Measurements` és
   `MeasurementEvents` táblákra.
5. A ConsoleApp `--watch` módja Windows-szolgáltatásként vagy ütemezett feladatként futtatható.
6. Mérőszobatérkép: a ciklusidő-adatbázis exportjának beszerzése (oszlopnevek → `ReferenceCycleTimes`),
   a DMC → cikkszám szabály igazolása (`PartKeyPattern`), a valós gépek és elrendezésük (`Room.Machines`),
   a CALYPSO-exportmappák gépenként (`Monitor.WatchDirectories`).
7. Ha a felületet több kijelzőn is nézni kell: futtató gép + IT-engedély (port, tűzfal), szükség esetén bejelentkezés.
