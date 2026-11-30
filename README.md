# ZEISS CALYPSO – Mérőszobai nyomonkövetés (MVP prototípus)

C#/.NET 10 konzolalkalmazás a mérési folyamat öt időbélyegének (T1–T5) rögzítésére és a
folyamatszakaszok időtartamának számítására. **Kizárólag fiktív adatokkal dolgozik, éles
Bosch-rendszerhez nem kapcsolódik.**

## Futtatás

Előfeltétel: [.NET 10 SDK](https://dotnet.microsoft.com/download) (Visual Studio 2022 17.14+ / 2026 vagy Rider).

```bash
cd src/ZeissMeasurementTracking.ConsoleApp
dotnet run
```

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

| Projekt | Felelősség | Mire hivatkozik |
|---|---|---|
| `Domain` | A `Measurement` entitás, a sorrend- és adatvalidáció, a státusz és az időtartamok számítása. **Nincs külső NuGet-függősége.** | semmire |
| `Application` | Használati esetek (`MeasurementService`), a külvilág felé mutató interfészek (`IMeasurementRepository`, `IMeasurementImporter`), DTO-k, statisztika. | Domain |
| `Infrastructure` | EF Core + SQLite, a repository megvalósítása, fájlimporterek. **Itt és csak itt** van adatbázis- és fájlformátum-specifikus kód. | Application, Domain |
| `ConsoleApp` | Menü, be- és kimenet, a rétegek összekötése (DI). | Application, Infrastructure |
| `Tests` | xUnit tesztek: domainszabályok, és szolgáltatás + valódi SQLite (memóriában). | minden |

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
2. **Az időbélyeg forrása nincs tárolva.** Később fontos lesz tudni, hogy egy T4 a CALYPSO TXT-ből, az Excelből vagy kézi javításból származik-e (ez az adat megbízhatósága miatt számít). Javaslat a következő körre: `FinishedAtSource`-jellegű mezők, vagy inkább egy külön `MeasurementEvents` tábla (MeasurementId, Type, Timestamp, Source, RecordedAt). Ez a dokumentumban említett „külön mérési események” irány, és auditnaplót is ad.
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
│   ├── ZeissMeasurementTracking.Domain/
│   │   ├── Common/Entity.cs
│   │   ├── Entities/Measurement.cs
│   │   ├── Enums/TimestampType.cs, MeasurementStatus.cs
│   │   ├── Exceptions/DomainException.cs
│   │   └── ValueObjects/ProcessSegment.cs, ProcessDurations.cs
│   ├── ZeissMeasurementTracking.Application/
│   │   ├── Abstractions/IMeasurementRepository.cs, IMeasurementImporter.cs
│   │   ├── Common/TimestampFormat.cs, DurationFormat.cs, NotFoundException.cs
│   │   ├── Contracts/ (DTO-k)
│   │   ├── Services/IMeasurementService.cs, MeasurementService.cs, SampleDataService.cs
│   │   └── DependencyInjection.cs
│   ├── ZeissMeasurementTracking.Infrastructure/
│   │   ├── Persistence/MeasurementDbContext.cs
│   │   ├── Persistence/Configurations/MeasurementConfiguration.cs
│   │   ├── Persistence/Repositories/MeasurementRepository.cs
│   │   ├── Import/TextFileMeasurementImporterBase.cs, DelimitedTextMeasurementImporter.cs
│   │   └── DependencyInjection.cs
│   └── ZeissMeasurementTracking.ConsoleApp/
│       ├── Program.cs              (Composition Root)
│       ├── appsettings.json        (kapcsolati sztring)
│       ├── Menu/                   (MenuCommand, MainMenu, Commands/)
│       ├── UI/                     (ConsoleInput, ConsoleOutput)
│       └── samples/sample_import.csv
└── tests/ZeissMeasurementTracking.Tests/
```

## Import fájlformátum (prototípus)

A pontosvesszővel tagolt CSV/TXT fájl fejlécsorral kezdődik. Az üres mező hiányzó időbélyeget jelent, a `#`-tel kezdődő sor megjegyzés.

```text
DmcId;MachineId;Priority;RegisteredAt;ArrivedAt;StartedAt;FinishedAt;ConfirmedAt
FAKE-IMP-0001;192161;2;2026.11.12 06:00:00;2026.11.12 06:20:00;2026.11.12 06:35:00;2026.11.12 06:51:10;2026.11.12 06:52:00
```

Az elfogadott dátumformátumok: `yyyy.MM.dd HH:mm:ss` (ez a CALYPSO-mintával egyező), `yyyy.MM.dd HH:mm`, `yyyy-MM-dd HH:mm:ss` és ISO.

## Javasolt következő lépések

1. Szerezzetek egy valódi (anonimizált) CALYPSO TXT/Excel-mintát, majd írjatok hozzá egy `CalypsoTxtImporter`-t.
2. Tisztázzátok a T4 forrását: honnan jön a valódi mérésvég?
3. Döntsetek az eseménytábla-modellről (lásd a 2. észrevételt), még az SQL Server-re váltás előtt.
4. Térjetek át SQL Serverre, és vezessétek be az EF Core Migrations-t.
