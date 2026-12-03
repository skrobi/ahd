# PZL-EV – Architektura

Zakres: technologia, uruchomienie i dystrybucja, warstwy i moduły aplikacji, podział logiki między aplikację
i bazę, dysk sieciowy, środowiska, wymagania niefunkcjonalne i ryzyka.

Powiązane: `docs/model-danych.md` (dane i wersjonowanie), `docs/pipeline-fazy.md` (przepływ),
`docs/uprawnienia.md` (role), `docs/funkcjonalnosc.md` (ekrany i funkcje).

---

## 1. Cele architektury

1. **Jedno źródło stanu** – wszystkie dane w centralnej bazie MS SQL; każdy widzi, co przetworzono, kto
   i na jakich danych.
2. **Odtwarzalność** – każdy wynik EV można odtworzyć (`docs/model-danych.md`, rozdz. 4).
3. **Kontrola jakości danych** – dane są sprawdzane, zanim zostaną użyte (`docs/pipeline-fazy.md`, rozdz. 1.3).
4. **Niezależność projektów** – przebieg dotyczy jednego projektu, projekty nie czekają na siebie.
5. **Prostota wdrożenia i utrzymania** – jeden plik aplikacji, bez serwera aplikacyjnego i bez lokalnej bazy.

---

## 2. Technologia

Kierunek **wstępny** – do potwierdzenia testem na stanowisku PZL (O6, aplikacja `app/`).

**Bez SQLite.** Wszystkie słowniki, konfiguracja, definicje źródeł, wersje reguł, użytkownicy i role,
zakresy uprawnień oraz historia zmian są w bazie MS SQL; aplikacja nie ma lokalnej bazy ani bazy plikowej
na dysku sieciowym.

| Obszar | Rozwiązanie |
|---|---|
| Język i platforma | C#, .NET 10 LTS |
| Interfejs | WPF, wzorzec MVVM; nowe ekrany – React + TypeScript w Microsoft Edge WebView2, osadzone w oknie WPF (rozdz. 5.4) |
| Baza danych | MS SQL Server – centralna baza `PZL_EV`, osobna dla TEST i PROD |
| Dostęp do bazy | Microsoft.Data.SqlClient i Dapper (wywołania procedur, odczyt widoków); SqlBulkCopy – ładowanie wierszy importu |
| Excel | ClosedXML – generowanie plików i wymiana słowników; OpenXML SDK – strumieniowy odczyt dużych plików RABIT |
| Źródła plikowe | WebDAV (SharePoint RABIT przez usługę WebClient Windows), SMB (dysk sieciowy) |
| Log techniczny | Serilog; zdarzenia biznesowe (kto, co, kiedy) – dziennik w bazie |
| Uwierzytelnienie | konto Windows / AD (Windows Authentication do MS SQL) |

---

## 3. Uruchomienie i dystrybucja

- **`PZL-EV.exe`** – jedna aplikacja dla wszystkich ról, publikowana jako *self-contained, single-file*:
  nie wymaga instalacji .NET, nie uruchamia lokalnego serwera i nie ma lokalnej bazy. Działa na komputerze
  użytkownika i łączy się bezpośrednio z bazą MS SQL oraz źródłami plikowymi.
- Funkcje dostępne w aplikacji wynikają z roli użytkownika (`docs/uprawnienia.md`) – stan docelowy; ról w aplikacji
  jeszcze nie ma (RBAC brak).
- Profil środowiska (TEST / PROD) określa serwer bazy i korzeń folderów; konfiguracja nie zawiera haseł.
  Nagłówek aplikacji pokazuje środowisko i użytkownika, stopka menu – wersję aplikacji i bazę (wykonane migracje –
  Diagnostyka); rolę – docelowo (RBAC brak – `docs/uprawnienia.md`).
- Przy starcie aplikacja sprawdza w bazie **minimalną wymaganą wersję aplikacji** (najwyższa `MinAppVersion`
  wykonanych migracji, `META_SchemaVersion`); starsza aplikacja odmawia pracy i informuje, którą wersję uruchomić.
  Dzięki temu wszyscy liczą EV tą samą wersją silnika. Brakujące migracje (schemat starszy niż aplikacja) – pytanie
  przy starcie; użytkownik może odmówić i pracować na starszym schemacie (`app/README.md`).
- Długie operacje (import, łączenie źródeł) działają w tle z widocznym postępem.
- Ekrany webowe (rozdz. 5.4) są wbudowane w `PZL-EV.exe` (bez serwera HTTP i plików obok exe); wymagają na stanowisku
  **Microsoft Edge WebView2 Runtime** (Evergreen – składnik Windows 10/11 aktualizowany przez Windows Update; przy jego
  braku ekran webowy pokazuje komunikat, pozostałe ekrany działają). Dane przeglądarki – `%LOCALAPPDATA%\PZL-EV\WebView2`.
- Forma dystrybucji pliku wymaga potwierdzenia testem na stanowisku PZL (O6).

---

## 4. Widok ogólny

```text
 Stanowisko użytkownika                               Centralnie
 ┌──────────────────────────────┐            ┌────────────────────────────────────┐
 │ PZL-EV.exe (WPF)             │  konto AD  │ MS SQL – baza PZL_EV (TEST / PROD) │
 │  – ekrany według roli        │◄──────────►│  procedury i widoki                │
 │  – orkiestracja etapów       │            │  importy, słowniki, projekty,      │
 │  – import i walidacja        │            │  przebiegi, rewizje, wyniki,       │
 │  – silnik EVM                │            │  problemy, dziennik                │
 │  – pliki Excel               │            └─────────────────┬──────────────────┘
 └──────┬──────────────┬────────┘                              │ odczyt
        │ WebDAV       │ SMB                 ┌─────────────────▼──────────────────┐
        ▼              ▼                     │ splmcd03: PZLPROD.LOG, PZL_SAP     │
 SharePoint RABIT   Dysk sieciowy            │ struktura P1S,                     │
 (raporty SAP CES)  (pliki dla finansów,     │ zaawansowanie z produkcji          │
                     CAM, wyniki EV)         └────────────────────────────────────┘
```

Źródła i ich znaczenie – `docs/zrodla-danych.md`.

---

## 5. Warstwy i moduły

Aplikacja jest jednym plikiem wykonywalnym, wewnętrznie podzielonym na warstwy i moduły. Nie ma mikroserwisów
ani osobnych aplikacji.

### 5.1 Warstwy

| Warstwa | Odpowiedzialność |
|---|---|
| UI (WPF, ekrany webowe) | ekrany i widoki według roli; bez logiki biznesowej – ekran WPF (MVVM) albo ekran webowy (React w WebView2, rozdz. 5.4) |
| Application | przypadki użycia: uruchamianie etapów, sprawdzanie bramek i roli, obsługa długich operacji |
| Domain | pojęcia i reguły: projekt, przebieg, rewizja, słowniki, walidacja przy zapisie |
| Processing | parsery źródeł (wersjonowane) – przekształcenie wierszy pliku do postaci kanonicznej |
| EVM | silnik obliczeń EV (`docs/ev-obliczenia.md`) – bez zależności od pozostałych warstw poza Domain |
| Authorization | rola użytkownika z grup AD, dostęp do funkcji (`docs/uprawnienia.md`) |
| Excel | odczyt i generowanie plików: słowniki, pliki dla finansów i CAM, wyniki |
| File Connectors | WebDAV, SMB |
| SQL Access | wywołania procedur, odczyt widoków, ładowanie wsadowe |

### 5.2 Moduły funkcjonalne

Każdy moduł jest folderem `Modules/<Folder>/` i właścicielem swoich ekranów oraz etapów przebiegu
(`docs/pipeline-fazy.md`). Moduł bez własnego ekranu pokazuje panele swoich etapów na ekranie Przebiegu.

| Moduł | Folder | Zakres | Etapy | Opis |
|---|---|---|---|---|
| Shell (powłoka, nie moduł) | `Shell/` | okno, nagłówek, menu, nawigacja, lista modułów | – | `docs/funkcjonalnosc.md`, rozdz. 2 |
| Pulpit | `Dashboard` | pulpit, „Wymaga uwagi”, ostatnie zdarzenia (F07) – ekran webowy (`Services/DashboardApi`), ekran WPF przez `WebUi.LegacyScreens` | – | `docs/funkcjonalnosc.md` |
| Import | `Import` | pobranie i załadowanie plików, parsery źródeł (F05) – ekran webowy (`Services/ImportApi`: przebieg logowanie → sprawdzenie → import ze zdarzeniami `Import.*`), ekran WPF przez `WebUi.LegacyScreens` | G1 | `docs/zrodla-danych.md` |
| Master Data | `MasterData` | ekran Słowniki – słowniki globalne (F03), struktura P1S z `PZLPROD` (tylko odczyt); mechanizm słowników jest wspólny (`Shared/Utils/Dictionaries`) – ekran webowy: metody `Dictionaries.*` wspólnego mostka słowników (`Shared/Utils/Dictionaries/DictionaryApi` z zakresem `IDictionaryScope` – tu `Services/GlobalDictionaryScope`), akcje szczególne (`Services/MasterDataApi`: „Dodaj z HR”, „Uzupełnij z ACTUALS”; `Services/CasFormulasApi` – `CasFormulas.*`, macierz i edytor formuł; `Services/P1sApi` – `P1s.*`, drzewo i wyszukiwarka P1S); „Popraw w aplikacji” – `WebNavigationTarget` → `DictionaryApi.Open` (słownik z filtrem); ekran WPF przez `WebUi.LegacyScreens` | G3 | `docs/slowniki.md`, `docs/zrodla-danych.md` |
| Projects | `Projects` | projekty, kreator, Performance Objectives, słowniki projektu, foldery projektu (F01) – lista programów i ekran programu (Wskaźniki, Struktura, Raporty, Przebieg, Foldery) jako ekran webowy (`Services/ProjectsApi`, `ProjectOverviewService`, `StructureApi` / `StructureSession`, `ObjectivesApi`, `RunApi` – zakładka Przebieg przez `IRunLauncher`, szczegóły przebiegu – metody `Runs.*` modułu Przebiegi rejestrowane przez kontrakt `IRunPanels.Register`, „Popraw w aplikacji” – `Projects.FixTarget`; wskaźniki i statusy danych wspólne z ekranem WPF – `ProjectIndicators`), funkcje Excel struktury, import źródeł z ekranu webowego – `StructureApi.RegisterFiles` (okna plików i logowania otwiera C# przez `StructureUi`; frontend dostaje tylko wynik i token odczytanego pliku), ekran „Zmiany ACWP” (`/projects/<kod>/acwp`) – metody `Acwp.*` modułu Przebiegi rejestrowane na ekranie programu przez kontrakt `IAcwpChanges.Register`, zakres z komórki struktury – `Projects.AcwpScope`, zakładki Słowniki programu i Konfiguracja – ten sam edytor słowników co ekran Słowniki (`DictionaryApi` z `Services/ProjectDictionaryScope`, metody `Dictionaries.*` z kodem programu; definicje źródeł – `Projects.GetSourceDefinitions`; zapis unieważnia sesję struktury), kreator programu – ekran webowy `/projects/new` (`Services/WizardApi`, metody `Wizard.*`; pliki słowników wybrane w oknie pliku i bazę analityczną trzyma C#, nakładkę – ekran) (ekran programu WPF – tylko całość przez `WebUi.LegacyScreens`) | – | `docs/performance-objectives.md` |
| CAM | `Cam` | estymacje WP dla Finansów (godziny i materiały w latach, harmonogram – daty rzeczywiste i prognoza), postęp estymacji (monitoring), wyniki EV WP CAM-a (F11; zatwierdzenie ETC przez Finanse i powiadomienia – etap przebiegu „Zatwierdzenie ETC”; test – bez uprawnień) – ekran webowy (`Services/CamApi`, metody `Cam.*`; teksty i wyliczenia ekranu – `Services/CamScreen`, wspólne z ekranem WPF), ekran WPF przez `WebUi.LegacyScreens` | – | `docs/funkcjonalnosc.md` (moduł CAM) |
| Runs | `Runs` | przebiegi, ekran przebiegu, przypięcie stanu, walidacja, zamknięcie (F06) – ekran Przebiegi (szablony, reguły walidacji) jako ekran webowy (`Services/RunTemplatesApi`, metody `RunTemplates.*` i `RunRules.*`; zapis i walidacja – `RunTemplateService`), ekran WPF przez `WebUi.LegacyScreens` | P0, P1, P2, Z | `docs/pipeline-fazy.md`, `docs/model-danych.md` |
| Reconciliation | `Reconciliation` | łączenie źródeł, pliki dla finansów | P3, P4 | `docs/pipeline-fazy.md` |
| CAM / Progress | `Progress` | zaawansowanie: produkcja, uzupełnienia, pliki CAM | P5, P6, P7 | `docs/pipeline-fazy.md` |
| EVM Engine | `Evm` | obliczenia EV | P8 | `docs/ev-obliczenia.md` |
| Export | `Export` | pliki wynikowe, plik dla Cobra | P9 | `docs/funkcjonalnosc.md`, rozdz. 4 |
| Administration | `Administration` | definicje źródeł, parsery, lokalizacje RABIT, role (F08) – ekran webowy (`Services/AdministrationApi`, metody `Admin.*`; „Kolumny z pliku…” – okno pliku otwiera C#, porównanie z nagłówkiem – `SourceConfigService.ColumnsFromFile`, wspólne z ekranem WPF), ekran WPF przez `WebUi.LegacyScreens` | – | `docs/zrodla-danych.md`, `docs/uprawnienia.md` |
| Diagnostyka | `Diagnostics` | test stosu (runtime, pakiety, ścieżka, konto), połączenie z `PZLPROD`, migracje bazy – ekran webowy (`Services/DiagnosticsApi`, metody `Diagnostics.*`; logika wspólna z ekranem WPF – `Services/EnvironmentDiagnostics`), ekran WPF przez `WebUi.LegacyScreens` | – | rozdz. 8, `app/README.md` |
| Nowy interfejs | `WebPreview` | ekran demonstracyjny ekranów webowych: mostek, zdarzenia, błędy, przejścia do ekranów WPF, katalog komponentów (bez danych biznesowych) | – | rozdz. 5.4 |

Kontrola jakości (`META_Problem`; kontrole przebiegu – `RUN_Issue`) i dziennik zdarzeń nie są modułami – to mechanizmy wspólne (`Shared`),
z których korzysta każdy moduł; pokazują je Pulpit i ekran Przebiegu.

### 5.3 Struktura kodu

Jeden projekt, moduły jako foldery; przestrzeń nazw odpowiada ścieżce folderu (`PzlEv.Modules.Dashboard.ViewModels`
↔ `Modules/Dashboard/ViewModels/`). Wzorzec pokazuje kod `app/src/` – moduły z pełnym ekranem
(Pulpit, Słowniki, Import, Projekty, Administracja, Diagnostyka) i ekrany zastępcze z przypisanymi etapami dla pozostałych.

```text
App.xaml(.cs)                      start: konfiguracja → usługi wspólne → moduły → powłoka; logowanie
Shell/                             okno, menu, nawigacja; ModuleCatalog.cs – lista modułów
Modules/<Moduł>/
  <Moduł>Module.cs                 plik wejścia: klucz, menu, dokumentacja, etapy, utworzenie ekranu
  Views/ ViewModels/               ekran i jego logika prezentacji (WPF)
  Models/                          modele modułu
  Data/                            magazyn danych modułu: I<Moduł>Store (kontrakt) + Sql<Moduł>Store
  Services/                        przypadki użycia, walidacja, parsery, akcje etapów
Shared/
  Utils/Ui/                        MVVM (w tym BusyState – operacja w tle), konwertery, okna wyboru pliku, kontrakt modułu i nawigacji (WPF)
  Utils/Config/                    konfiguracja pzl-ev.json
  Utils/Data/                      baza MS SQL (Sql/: połączenie, migracje, dziennik, problemy), czas, użytkownik, blokady operacji, usługi wspólne
  Utils/Files/                     Excel, CSV/TXT, liczby polskie, daty, sygnatura kolumn, SHA-256
  Utils/Mail/                      wysyłka e-mail (IMailSender; OutlookMailSender – Outlook stanowiska przez COM, bez pakietów) – powiadomienia CAM
  Utils/Mapping/                   klucze porównań kodów elementów P1S / CES (`MappingKeys`: bez spacji i wielkości liter, numery bez zer wiodących)
  Utils/Web/                       mostek ekranów webowych (BridgeRouter – biała lista metod, koperty JSON), metody wspólne, zasoby z exe (WebAssets) – bez WPF, z testami
  Utils/Ui/Web/                    host WebView2 ekranu webowego (WebScreen, WebScreenHost, WebViewRuntime) – WPF
  Utils/Dictionaries/              mechanizm słowników (walidacja, zapis z historią, wymiana przez Excel, magazyn SQL) i słowniki globalne – używają go moduły Słowniki i Projekty; DictionaryApi – metody mostka `Dictionaries.*` edytora słowników ekranów webowych (zakres: IDictionaryScope)
  Models/                          modele wspólne, klucze modułów, wynik kontroli (Issue), kontrakt etapu (Pipeline), opisy słowników (Dictionaries), modele `PZLPROD` – struktura P1S i dane produkcji (PzlProd), pracownicy HR (Hr), dni robocze (`WorkingDays`)
  Models/Db/                       wiersze tabel schematu (meta, stg, can, dict) – wspólne jak schemat bazy
  Models/Sources/                  parsery i układy kolumn źródeł (kontrakt danych)
  Views/Templates/                 wygląd całej aplikacji: paleta, style, tabele, układ strony
  Views/Partials/                  fragmenty wielokrotnego użytku: pigułka statusu, wynik kontroli, nagłówek ekranu, pasek „Trwa: …” (BusyBar), ekran zastępczy
```

Ekrany webowe (rozdz. 5.4) – osobny projekt `app/web/` (React + TypeScript, Vite): `src/screens/<ekran>/` (ekrany),
`src/ui/` (design system), `src/bridge/` (klient mostka i kontrakty metod), `src/router/` (trasy w części „#” adresu).

Podfolder modułu powstaje dopiero, gdy ma zawartość. Warstwy z rozdz. 5.1 mieszczą się w tym układzie:
UI – `Views`, `ViewModels`, `Shared/Views`; Application i Processing – `Services`, `Stages`; Domain – `Models`
modułu i `Shared/Models`; Excel, File Connectors, SQL Access – `Shared/Utils` (wspólne) albo `Data` (modułu).

**Zależności** – sprawdzane przy każdej budowie (`app/ArchitectureRules.targets`, błąd `PZLARCH`):

- moduł korzysta tylko z `Shared`; nie zna innego modułu ani `Shell`,
- `Shared` nie zna modułów ani `Shell`,
- `Shell` zna konkretne moduły tylko w `ModuleCatalog.cs`; poza nim – wyłącznie kontrakt `IModule`,
- moduły komunikują się przez bazę (etapy – `docs/pipeline-fazy.md`, rozdz. 1.1), nawigację po kluczu
  (`INavigator`, `ModuleKeys`; z parametrem – typ ze `Shared`, np. `DictionaryLink`, który ekran celu przyjmuje przez `INavigationTarget`)
  albo kontrakt w `Shared`: moduł rejestruje implementację w `Initialize`
  (`AppServices.Contracts`), inny pobiera ją przy użyciu – np. `ISourceImport` (moduł Import) dla „Importuj źródła
  projektu” i przebiegu, `IRunLauncher` (moduł Przebiegi) dla listy projektów i zakładki Przebieg ekranu webowego (etapy, bramki etapów, start / kontynuacja / potwierdzenie / ponowne wykonanie, zdarzenie postępu), `IRunPanels` – panel przebiegu programu (zakładka Przebieg; uruchomienie przebiegu – bez kontroli gotowości, wymagania sprawdzają reguły etapów; „Popraw w aplikacji” – zdarzenie `IRunPanel.FixRequested` ze słownikiem do pokazania), `IAcwpChanges` – „Zmiany ACWP”: okno WPF i mostek ekranu webowego (`Services/AcwpChangesApi`, moduł Projekty), `ICamWorkPackages` – WP CAM-ów ze wszystkich programów z wartościami EV i stawkami MPK oraz zapis zatwierdzonej estymacji w „Harmonogram i budżet” (moduł Projekty dla modułu CAM), `ICostAssignment` – przypisanie kosztów elementów CES do WP, CAM i Cost Category jak w strukturze programu (moduł Projekty dla etapu przebiegu „Łączenie źródeł”), `ICamReview` – estymacje CAM programu w cyklu, decyzje finansisty i powiadomienia CAM (moduł CAM dla etapu przebiegu „Zatwierdzenie ETC” i kolorów struktury programu; statusy – `Shared/Models/CamStatuses.cs`);
  powiadomienia – `Shared/Utils/Ui/Notifications` (Windows),
- silnik EVM zależy wyłącznie od modeli (rozdz. 5.1).

**Warstwa danych.** Aplikacja pracuje wyłącznie na bazie MS SQL środowiska (`pzl-ev.json`, rozdz. 8). Moduł korzysta
z danych przez swój magazyn `Data/I<Moduł>Store` (kontrakt odpowiadający procedurom i widokom) w implementacji
`Data/Sql<Moduł>Store`; wiersze tabel – `Shared/Models/Db`. Moduły wymieniają dane przez wspólne tabele, nie przez
swoje typy. Aplikacja i testy nie mają wersji danych w pamięci; Pulpit także czyta
wyłącznie z bazy (`Dashboard/Data/SqlDashboardData`).

**Testy** (`app/tests`, xUnit, `net10.0`): projekt kompiluje pliki logiki aplikacji – wszystko poza `Views`,
`ViewModels`, `Shell`, `Shared/Utils/Ui` i plikami `*Module.cs` – więc logika nie może używać typów WPF i testy
działają także poza Windows. Testy magazynów i serwisów działają na bazie SQL (`TestDatabase`, atrybut `[SqlFact]`);
baza to sekcja TEST z `pzl-ev.json` (konto AD, jak aplikacja) albo zmienna `PZLEV_TEST_SQL`; bazy niedostępnej – pomijane z powodem. Dane wzorcowe z oczekiwanymi sumami – `app/testdata`.
`build.cmd` uruchamia testy przed publikacją.

**Konwencje:** jeden typ w pliku, nazwa pliku = nazwa typu; sufiksy `…Module`, `…View`, `…ViewModel`,
`I…Store`, `Sql…Store`, `…Service`; kolory i style wyłącznie z `Shared/Views/Templates`; fragment trafia do
`Shared/Views/Partials`, gdy używa go drugi moduł; log z kontekstem modułu (`Log.ForContext("Module", …)`).

**Responsywność:** odczyt i zapis w bazie, PZLPROD, pliki Excel i dysk sieciowy nie wykonują się w wątku okna.
Ekran uruchamia je przez `BusyState` (`Shared/Utils/Ui/Mvvm`) – praca w tle, pasek „Trwa: … (n s)” (`BusyBar`),
kursor „praca w tle”, polecenia ekranu nieaktywne do końca operacji; wynik wraca do wątku okna. Dane duże i rzadko
zmieniane (struktura P1S z `LOG.WBS`) są czytane raz na sesję, z przyciskiem odświeżenia; kontrole wywoływane przy
każdej edycji działają na danych w pamięci (zapis sprawdza je ponownie w bazie).

**Etapy** (`Shared/Models/Pipeline`): `StageDescriptor` (kod, nazwa, krok, zakres, czy wymaga decyzji człowieka) –
opis etapu deklarowany przez moduł-właściciela (ekran zastępczy modułu, dziennik startu). Wykonanie etapów przebiegu –
definicja przebiegu i silnik etapów (`RunWorkflow`, `RunWorkflowEngine`, `RunService`; `docs/pipeline-fazy.md`, rozdz. 4.1):
łańcuch zatrzymuje się na etapie wymagającym decyzji albo z wynikiem ERROR. Ogólnego kontraktu `IStage` nie ma (usunięty
nieużywany szkic – etapy P3–P9, Z dojdą jako akcje etapów `RunActions`). Tam też reguły walidacji przebiegu w SQL (`RunRules` – model, tabele danych
uruchomienia, kontrola zapytania, reguły startowe; wykonanie w module Przebiegi, `docs/pipeline-fazy.md`, rozdz. 4.1).

**Nowy moduł:**

1. Wiersz w tabeli 5.2 (folder, zakres, etapy, dokument).
2. Klucz w `Shared/Models/ModuleKeys.cs`.
3. `Modules/<Moduł>/<Moduł>Module.cs` implementujący `IModule`; do czasu implementacji ekran zastępczy
   (`PlaceholderView.Create`).
4. Dane: tabele w nowej migracji `sql/mssql/NNN_*.sql` (dane startowe – osobna migracja `NNN_dane_*.sql`), `Data/I<Moduł>Store` + `Data/Sql<Moduł>Store` (wiersze w
   `Shared/Models/Db`) i testy `[SqlFact]` na bazie testowej;
   ekran: `Views/<Moduł>View.xaml`, `ViewModels/<Moduł>ViewModel.cs`.
5. Jedna linia w `Shell/ModuleCatalog.cs`.
6. Budowa (`build.cmd`) – reguły zależności i przestrzeni nazw oraz testy muszą przejść.

### 5.4 Ekrany webowe (React w WebView2)

Interfejs jest modernizowany **ekran po ekranie**: moduł może pokazywać ekran WPF (MVVM) albo ekran webowy – React +
TypeScript w kontrolce Microsoft Edge WebView2. Oba rodzaje działają w tym samym oknie i menu powłoki; powłoka nie
rozróżnia ich (`IModule.CreateView` zwraca `FrameworkElement`). Logika biznesowa zostaje w C# (serwisy i magazyny modułu
bez zmian); ekran webowy zastępuje wyłącznie widok i ViewModel.

```text
 Powłoka WPF (menu modułów)                        PZL-EV.exe
 ┌───────────────┬───────────────────────────────────────────────────────────────┐
 │ Pulpit (WPF)  │ WebScreenHost (WebView2)                                      │
 │ Import  (web) │  React: src/screens/<ekran>  ──postMessage(JSON)──►  BridgeRouter│
 │ Słowniki(WPF) │  design system src/ui         ◄──odpowiedź / zdarzenie──  (biała lista)
 │ …             │  zasoby https://pzl-ev.example/ ◄── WebAssets (zasoby w exe)   │──► serwisy modułu
 └───────────────┴───────────────────────────────────────────────────────────────┘    (C#, bez zmian)
```

**Mostek** (`Shared/Utils/Web/BridgeRouter`): ekran wywołuje wyłącznie metody zarejestrowane przez moduł
(„Obszar.Operacja”, np. `Import.GetHistory`); nie ma obiektów hosta w JavaScript, dostępu do SQL ani plików. Wiadomości to
koperty JSON (tekst): żądanie `{kind:"request", id, method, params}`, anulowanie `{kind:"cancel", id}`, odpowiedź
`{kind:"response", id, ok, result | error:{code, message}}`, zdarzenie `{kind:"event", event, payload}` (np. `Import.Progress`).
Dane – rekordy C# (DTO) serializowane camelCase, wyliczenia jako tekst; typy TypeScript odpowiadające rekordom –
`app/web/src/bridge/contracts/<moduł>.ts`. Parametry z nieznanym polem albo złego typu – błąd `InvalidParams`.

- **Wątki:** metody działają poza wątkiem okna (`Task.Run`); długa operacja zwraca wynik od razu (np. identyfikator)
  i raportuje postęp i koniec zdarzeniami; anulowanie – osobna metoda (np. `Import.Cancel`) albo `cancel` wywołania.
- **Błędy:** `BridgeException(kod, komunikat)` – błąd oczekiwany pokazywany użytkownikowi; inny wyjątek – kod `Internal`
  bez szczegółów (szczegóły w logu). Ekran: powiadomienie z komunikatem, `ErrorBoundary` dla błędu renderowania.
- **Log:** każde wywołanie – metoda, identyfikator, czas, wynik (bez treści parametrów); błędy JavaScript i wywołań –
  metoda `App.Log` do logu aplikacji (`logs\pzl-ev-*.log`).
- **Metody wspólne** każdego ekranu (`CommonBridgeMethods`): `App.GetInfo`, `App.Log`, `Shell.Navigate` (przejście do
  ekranu innego modułu po kluczu `ModuleKeys` – także do ekranu WPF); zdarzenie `Screen.Activated` (powrót na ekran).
- **Ustawienia widoku użytkownika** (np. zwinięte panele): `App.GetSettings` / `App.SaveSetting` – tylko w zakresie ekranu
  (klucz modułu), klucz `[A-Za-z][A-Za-z0-9._-]*`, wartość JSON do 4000 znaków, do 50 ustawień ekranu. Zapis: `FileUserSettings`
  – `%LOCALAPPDATA%\PZL-EV\ustawienia-uzytkownika.json` (profil Windows; sekcja konta AD), bez bazy – ustawienia nie przechodzą
  na inny komputer (kontrakt `IUserSettings` pozwala przenieść je do bazy). Frontend: `useUserSetting(klucz, domyślna)`
  (`src/settings/userSettings.ts`) – wczytanie przed pierwszym renderem, brak dostępu – wartości domyślne.

**Bezpieczeństwo hosta** (`Shared/Utils/Ui/Web/WebScreenHost`): zasoby wyłącznie z exe pod `https://pzl-ev.example/`
z nagłówkiem Content-Security-Policy (`connect-src 'none'` – ekran nie łączy się z siecią), inne adresy i nowe okna
blokowane, wiadomości spoza tego źródła odrzucane, bez narzędzi F12 i menu przeglądarki (włączane tylko
`WebUi.DevTools`), bez autouzupełniania i zapisu haseł.

**Zasoby:** `app/web` budowany (`npm run build`) do `app/web/dist` i wbudowany w exe (`EmbeddedResource PzlEv.Web.*`);
`build.cmd` buduje frontend przed publikacją. Brak WebView2 Runtime, brak zasobów albo awaria procesu przeglądarki –
komunikat w miejscu ekranu z „Spróbuj ponownie”.

**Biblioteki frontendu** (`app/web/package.json`, wersje dokładne): React, React DOM; tabela struktury – TanStack Table
(`@tanstack/react-table`, model tabeli: drzewo wierszy, grupy kolumn, filtr, szerokości) i TanStack Virtual
(`@tanstack/react-virtual`, wirtualizacja wierszy). Bez bibliotek UI – komponenty z `src/ui`.

**Wycofanie ekranu:** `pzl-ev.json` → `WebUi.LegacyScreens` (np. `[ "import" ]`) – moduł pokazuje dotychczasowy ekran
WPF; ekran WPF modułu zostaje w kodzie do akceptacji ekranu webowego.

**Nowy ekran webowy modułu:**

1. Metody mostka modułu: `Modules/<Moduł>/Services/<Moduł>Api.cs` rejestruje metody (`router.Register(...)`) wywołujące
   istniejące serwisy; DTO – `Modules/<Moduł>/Models/`; testy metod na `BridgeRouter` (bez WPF).
2. `CreateView`: `WebScreen.Create(context, Key, "<trasa>", api.Register)`; gdy `context.Services.Config.Web.UsesLegacy(Key)` –
   dotychczasowy widok WPF.
3. Frontend: kontrakty `src/bridge/contracts/<moduł>.ts` (dołączone w `contracts.ts`), atrapy `src/bridge/mock/`
   (praca w przeglądarce), ekran `src/screens/<ekran>/` z komponentów `src/ui/components`, trasy w `src/App.tsx`.
4. Testy: `npm test` (logika ekranu), testy C# metod mostka; `build.cmd`.

---

## 6. Podział logiki między aplikację i bazę

| Baza (procedury i widoki) | Aplikacja |
|---|---|
| wybór danych projektu według znacznika stanu | orkiestracja etapów przebiegu (każdy etap uruchamia użytkownik) |
| łączenie źródeł i agregacje dużych wolumenów | import plików: odczyt, rozpoznanie, parsowanie |
| reguły procesu: jeden przebieg na projekt i tydzień, bramki etapów, zamrożenie | walidacja przy zapisie słowników |
| historia zmian i dziennik | silnik EVM |
| widoki dla raportów BI | generowanie plików Excel i pliku dla Cobra |

- Stan docelowy (F10.2): aplikacja korzysta z bazy wyłącznie przez procedury i widoki. Użytkownicy nie mają praw
  do tabel – mają prawo wykonywania procedur i odczytu widoków. Wyjątkiem jest ładowanie wsadowe wierszy importu
  (SqlBulkCopy) do tabeli przyjęć, na której rola ma wyłącznie prawo INSERT.
- Stan obecny: magazyny (`Data/Sql<Moduł>Store`) wykonują sparametryzowane polecenia SQL bezpośrednio na tabelach
  oraz wywołują procedury (np. `CAN_LatestImport`, `REP_ProjectCosts`, `RUN_PinBalance`) – konto użytkownika
  (`pzl_ev_user`) potrzebuje dziś praw do tabel.
- Reguły procesu są wymuszane w procedurach (docelowo; dziś część reguł sprawdza tylko aplikacja, np. bramki
  etapów przebiegu – `docs/pipeline-fazy.md`, rozdz. 4.1) – aplikacja działa na stanowisku użytkownika i nie może
  być jedyną kontrolą.
- Każda procedura zapisuje użytkownika AD (`ORIGINAL_LOGIN()`) w dzienniku.

### 6.1 Proces projektu i warianty typów

Wszystkie typy projektu przechodzą tę samą ścieżkę: import i przypięcie ACTUALS, struktura, BCWS / BCWP, wskaźniki,
kontrole przebiegu. Różnice typu są zamknięte w **procesie projektu** (`Shared/Utils/Process`): klasa bazowa
`ProjectProcess` („golden template”) to ścieżka wspólna – koszt projektu = koszt z ACTUALS z pola kwoty „Parametrów
projektu”, bez przekształceń. Typ, który liczy inaczej, ma podklasę nadpisującą wyłącznie punkty zmienności:

| Punkt zmienności | Proces bazowy (wewnętrzny, SAC – do czasu własnych reguł) | CAS (`CasProcess`) |
|---|---|---|
| `AmountField` – pole kwoty ACTUALS | z „Parametrów projektu” | zawsze PLN (`Value in Obj. Crcy`) |
| `TransformsCosts`, `Costs` – koszt projektu | suma ACTUALS w bazie (`REP_ProjectCostsByElement`) | z kosztów po okresach (`REP_ProjectCasCosts`): narzuty CAS, kurs CAS, TOTAL COST (`CasCosts`) |
| `Currency` – waluta kosztów | waluta pola kwoty | zestaw walutowy projektu (USD – kursem CAS) |
| `CostsCheck` – kontrola przebiegu | – | „Koszty po narzutach CAS” |
| `AcwpDescription`, `HasBurdenReport` – ekran projektu | opis wspólny, bez raportu z narzutami | opis kosztu po narzutach, raport kosztów CES |

Wariant wybiera jedna fabryka (`ProjectService.Process`) według typu projektu; poza nią kod nie sprawdza typu (wyjątki:
deklaratywna lista słowników wymaganych dla typu – `ProjectDictionaries`, nazwa typu na ekranie). Moduł Przebiegi
dostaje proces kontraktem `IProjectProcessSource` (rejestruje go moduł Projekty). Nowa reguła typu (np. ETC / EAC CAS –
`tasks/F4.7-cas-etc-eac-z-narzutami.md`, stawki i USD w SAC) to nowy punkt zmienności w klasie bazowej z zachowaniem
wspólnym i nadpisanie w podklasie – bez warunków na typ w modułach.

---

## 7. Dysk sieciowy

```text
\\serwer\udział\PZL-EV\                 korzeń środowiska (osobny dla TEST i PROD)
├── 00_Global\RABIT\Do_importu\         pliki RABIT pobrane ręcznie (powyżej limitu WebDAV)
├── 00_Global\RABIT\*.lock              blokady importu i przebiegu: pełny import, pliki, trwające importy, przebiegi (docs/pipeline-fazy.md, rozdz. 1.4)
└── Projekty\<Projekt>\
    ├── Finanse\<RRRR-MM>\              pliki dla finansów (P4)
    ├── CAM\<RRRR-MM>\Wyslane\          pliki dla CAM (P6, przebieg zamykający)
    ├── CAM\<RRRR-MM>\Zwrocone\         pliki zwrócone przez CAM
    └── EV\<RRRR-MM>\                   wyniki EV i plik dla Cobra (P9)
```

- Ścieżki UNC (nie litery dysków); w bazie zapisywane są ścieżki **względne** od korzenia środowiska.
- Aplikacja sprawdza strukturę folderów przy otwarciu projektu.
- Uprawnienia do folderów – `docs/uprawnienia.md`, rozdz. 5.
- Oryginalne pliki RABIT nie są archiwizowane ani przechowywane w bazie – w bazie są ich wersje (SHA-256, kolumny, liczba wierszy) i dane kanoniczne (`docs/model-danych.md`, rozdz. 5.1).

---

## 8. Środowiska i wdrożenia

- **Konfiguracja środowiska:** plik `pzl-ev.json` obok `PZL-EV.exe` – przełącznik `Env` (`TEST` / `PROD`) i sekcja
  `Environments.<Env>`: `NetworkRoot` (korzeń folderów środowiska, rozdz. 7), `Sql` (serwer, baza, schemat,
  sygnatura tabel – logowanie kontem AD) i `PzlProd` (struktura P1S: serwer `splmcd03`, baza `PZLPROD`, schemat
  `LOG` – tylko odczyt kontem AD; sekcja opcjonalna – bez niej struktura P1S (kolumna Braki), okno „Struktura P1S (PZLPROD)” na ekranie Słowniki i Diagnostyka pokazują, czego brakuje) oraz `PzlHrProd` (baza
  pracowników `PZLHRPROD`, schemat `HR` – źródło słownika Osoby, „Dodaj z HR”; tylko odczyt, sekcja opcjonalna –
  `app/README.md`). Plik jest wymagany – wzór z opisem ustawień `app/pzl-ev.json` kopiowany
  obok exe przy budowie; brak pliku albo pola = komunikat przy starcie (`app/README.md`). TEST: `pzltestdb.intl.lmco.com`, baza `PZLTEST`, schemat `FINOP`, sygnatura `PZLEV_`.
- **TEST** – developer; osobna baza i osobny korzeń folderów.
- **PROD** – wdraża administrator (IT).
- Zmiany bazy jako numerowane, idempotentne skrypty migracyjne w repozytorium (`sql/mssql/NNN_*.sql`, zmienne
  sqlcmd `$(Schema)` i `$(Prefix)`); baza przechowuje wersję schematu i minimalną wymaganą wersję aplikacji
  (`META_SchemaVersion`). Skrypty są wbudowane w exe; brakujące wykonuje przycisk Diagnostyka → Migracja (wykonane
  pomija, `sp_getapplock` chroni przed równoczesnym uruchomieniem) albo pytanie przy starcie. Dane startowe (presety)
  – osobne migracje `NNN_dane_*.sql` (`002_dane_startowe.sql`); aplikacja nie dopisuje danych z kodu.
  Aplikacja nie zmienia schematu poza migracjami (w PROD użytkownicy nie mają prawa tworzenia i zmiany tabel):
  dane kanoniczne wszystkich parserów są w jednej stałej tabeli `CAN_Row` ze slotami typowanymi (migracja 007,
  `docs/model-danych.md`, rozdz. 5.1) – nowy parser albo nowe pole to tylko zapis parsera. Migracje uruchamia osoba
  z prawem zmiany schematu (Diagnostyka → Migracja albo sqlcmd).
- **Serwer SQL:** SQL Server 2016 lub nowszy, poziom zgodności bazy co najmniej 130 (indeks kolumnowy, `OPENJSON`,
  `COMPRESS`); Diagnostyka pokazuje wersję serwera, edycję i poziom zgodności bazy.
- Paczka wdrożeniowa: skrypty bazy, plik `PZL-EV.exe`, instrukcja dla administratora.
- **Pakiety (NuGet):** zależności (Dapper, Microsoft.Data.SqlClient, ClosedXML/OpenXML, Serilog) przywracane
  są z firmowego proxy **eFOSS (Nexus)** – `https://nexus.global.lmco.com/repository/nuget-proxy-v3/index.json`,
  nie z nuget.org; połączenie bezpośrednie, bez proxy (wymagana sieć LM / VPN). Źródło ustawia wersjonowany
  `NuGet.config`; logowanie: NTID +
  token dostępu eFOSS (generowany w `efoss.global.lmco.com/accesstoken`, wymaga charge number i CAM).
  Token trzymany poza repozytorium (Windows Credential Manager albo zmienna środowiskowa budowy); nigdy nie
  jest commitowany.
  Konfiguracja i rozwiązywanie problemów – `app/README.md`.

---

## 9. Wymagania niefunkcjonalne

| Obszar | Wymaganie |
|---|---|
| Wydajność | import plików ACTUALS z milionami wierszy w czasie akceptowalnym dla przebiegu tygodniowego – plik pobierany na dysk lokalny, odczyt strumieniowy (wiersz po wierszu, także Excel – bez modelu dokumentu), jeden przebieg z parsowaniem równolegle z ładowaniem wsadowym do `CAN_Row` (indeks kolumnowy), bez podglądu danych; pamięć stała (ok. 0,3 GB niezależnie od rozmiaru pliku). Pomiar bez pobierania (SQL Server 2022 lokalnie): CSV 87 MB / 560 tys. wierszy – 10 s; Excel 67 MB / 1 mln wierszy – 21 s |
| Wydajność – ekran projektu | edycja struktury zapisywana wsadowo (jeden zapis na słownik niezależnie od liczby wierszy; zamknięcie wersji jednym `UPDATE … IN`, identyfikatory nowych wierszy jednym `sp_sequence_get_range`, wielowierszowy `INSERT`); odświeżenie po zapisie czyta każdy słownik projektu raz, dane referencyjne (osoby, nakładki innych projektów, foldery na dysku sieciowym) – raz na otwarcie ekranu i przy „Odśwież” (`docs/performance-objectives.md`, rozdz. 4.2) |
| Odtwarzalność | każdy wynik EV odtwarzalny ze znacznika stanu i wersji silnika (`docs/model-danych.md`, rozdz. 4) |
| Audyt | każda akcja z użytkownikiem AD i czasem; historia słowników |
| Spójność | ta sama wersja silnika EV u wszystkich (kontrola minimalnej wersji aplikacji) |
| Odporność | przerwana operacja nie zostawia częściowych danych (transakcje, idempotentny import) |
| Utrzymanie | definicje źródeł, lokalizacje RABIT, reguły walidacji źródeł i kalendarz okresów konfigurowane w aplikacji, bez zmiany kodu |

---

## 10. Ryzyka

| # | Ryzyko | Ograniczenie |
|---|---|---|
| 1 | Różne wersje aplikacji u użytkowników dają różne wyniki EV | kontrola minimalnej wersji w bazie; wersja silnika w rewizji |
| 2 | Uruchamianie pliku exe zablokowane (AppLocker, antywirus) | test przed decyzją o formie dystrybucji (O6); podpis kodu; alternatywnie instalacja zarządzana przez IT |
| 3 | Przebiegi trwające dni | trwały stan w bazie, kontynuacja przez inną osobę, unieważnianie etapów |
| 4 | Zmiana słowników lub nowe importy w trakcie przebiegu | znacznik stanu, decyzja „kontynuuj / przypnij ponownie” w dzienniku |
| 5 | Zmiana istniejących wierszy w `PZLPROD` (założenie przyrostowości) | odczyt bez kopiowania; zmiana `LOG.WBS` nie jest wykrywana i może zmienić wynik odtworzenia rewizji |
| 6 | Nieaktualne dane produkcyjne (`vAHDD`) | kontrola świeżości w P0 (niewdrożona) |
| 7 | Mieszanie źródeł zaawansowania | zapis pochodzenia; w przebiegu zamykającym wyłącznie CAM |
| 8 | Nowe elementy SAP bez przypisania | kolumna Braki struktury (element nakładki bez `Legacy WBS`) i P3; blokada w przebiegu zamykającym |
| 9 | Pliki CAM zmienione poza polami lub z innego przebiegu | identyfikator i blokady w szablonie, kontrola przy imporcie |
| 10 | Excel zmienia typy (WBS jako liczba, daty, zera wiodące) | walidacja typów; CSV z RABIT, jeśli dostępny |
| 11 | Reguły procesu omijane przez bezpośrednie połączenie z bazą | reguły w procedurach, brak praw do tabel (stan docelowy – rozdz. 6; dziś część reguł tylko w aplikacji) |
| 12 | Różne litery dysków | ścieżki UNC, w bazie ścieżki względne |
| 13 | Etykiety poufności / szyfrowanie plików | do weryfikacji z IT |
| 14 | Przyrost danych w bazie (wiersze importów co tydzień – dane wszystkich wersji plików zostają) | kompresja kolumnowa `CAN_Row`; sam plik nie jest przechowywany (`docs/model-danych.md`, rozdz. 5.1) |
| 15 | Wsparcie .NET 10 LTS kończy się w listopadzie 2028 | przejście na kolejną wersję LTS przed tym terminem |
| 16 | Brak albo zablokowany Microsoft Edge WebView2 Runtime na stanowisku (polityka IT, wyłączone aktualizacje Edge) | komunikat w miejscu ekranu webowego, pozostałe ekrany działają; wersja Runtime na ekranie „Nowy interfejs”; ekran WPF przez `WebUi.LegacyScreens` do czasu akceptacji; potwierdzenie z IT (O54) |
| 17 | Pakiety npm (React, Vite) niedostępne w eFOSS na maszynie budującej | `build.cmd` używa istniejącego `app/web/dist`, gdy brak npm; potwierdzenie rejestru npm w eFOSS (O55) |
| 18 | Kontrolka WebView2 jest zawsze nad elementami WPF w swoim obszarze (okno natywne) | okna i komunikaty WPF jako osobne okna; ekran webowy zajmuje cały obszar strony; okna modalne ekranu – w React |

---

## 11. Otwarte kwestie

| # | Kwestia |
|---|---|
| O5 | Serwer bazy `PZL_EV` – na instancji z `PZLPROD` (odczyt w procedurach między bazami) czy osobny serwer (serwer połączony) |
| O54 | WebView2 Runtime na stanowiskach PZL: czy jest zainstalowany (wersja Evergreen) i aktualizowany; czy polityka IT nie blokuje `msedgewebview2.exe` ani folderu `%LOCALAPPDATA%\PZL-EV\WebView2`. Sprawdzenie: ekran „Nowy interfejs” (wersja Runtime) albo komunikat w miejscu ekranu |
| O55 | Rejestr npm w eFOSS (Nexus) dla maszyny budującej: nazwa repozytorium (`build.cmd` przyjmuje `npm-proxy`, zmiana – `EFOSS_NPM_REGISTRY`; logowanie tym samym NTID i tokenem co NuGet, certyfikat LM – `EFOSS_CA_FILE`, `app/README.md`) i zatwierdzenie pakietów z `app/web/package-lock.json` |
| O6 | Forma dystrybucji `PZL-EV.exe`. Test na stanowisku PZL: (1) uruchomienie pliku z dysku lokalnego i z udziału sieciowego, potrzeba podpisu kodu; (2) połączenie z MS SQL TEST kontem Windows; (3) odczyt lokalizacji RABIT przez WebDAV; (4) czas załadowania pliku RABIT ok. 85 MB do bazy. Aplikacja `app/` (lista kontrolna testu stosu w `app/README.md`) sprawdza punkt (1) i pakiety z rozdz. 2; punkty (2)–(4) wymagają osobnego testu |
