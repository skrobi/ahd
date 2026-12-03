# PZL-EV – aplikacja (.NET 10 / WPF)

Aplikacja PZL-EV rozwijana według planu w `tasks/` (`tasks/README.md`). Powstała z aplikacji testowej stosu
i nadal służy do sprawdzenia uruchomienia jednego `PZL-EV.exe` z dysku sieciowego (O6, sekcja „Test stosu”).

Stan: **Słowniki** (słowniki globalne – F1), **Import RABIT** i **Administracja** (import plików, definicje
źródeł, parsery, lokalizacje – F2), **Programy** (kreator, Performance Objectives, słowniki
projektu, foldery – F4), **Przebiegi** (przebieg P0–P2 uruchamia „Nowy przebieg” w zakładce Przebieg
ekranu projektu, historia – ta sama zakładka – F5), **Pulpit** (stan z bazy, otwarte problemy), **Diagnostyka**
i **Nowy interfejs** (ekran webowy React w WebView2 – fundament modernizacji interfejsu, `docs/architektura.md`, rozdz. 5.4).
Pozycja menu „Przebiegi” – szablony przebiegów i reguły walidacji. Dane są w bazie MS SQL środowiska
(sekcja „Konfiguracja i dane”).

Kod ma strukturę modułową (`docs/architektura.md`, rozdz. 5.3).

## Konfiguracja i dane

**Plik `pzl-ev.json` jest wymagany** – leży obok `PZL-EV.exe`. Wzór z opisem każdego ustawienia to `app\pzl-ev.json`;
`build.cmd` kopiuje go do `app\publish` (zmiany zrobione w `app\publish` nie są nadpisywane, dopóki wzór się nie
zmieni). Brak pliku albo błąd w nim = komunikat przy starcie z nazwą pola – bez cichych wartości domyślnych.
`Env` wybiera środowisko (`TEST` / `PROD`), a sekcja `Environments.<Env>` – jego ustawienia:

| Ustawienie | Znaczenie |
|---|---|
| `Env` | `TEST` albo `PROD`; nazwa środowiska w nagłówku |
| `NetworkRoot` | korzeń folderów środowiska (`docs/architektura.md`, rozdz. 7): `00_Global\RABIT\Do_importu`, blokada importu; docelowo wspólny folder sieciowy; zmienne (np. `%LOCALAPPDATA%`) są rozwijane |
| `Sql.Server`, `Sql.Database` | serwer i baza (TEST: `pzltestdb.intl.lmco.com`, `PZLTEST`); logowanie kontem AD użytkownika, bez hasła w pliku |
| `Sql.Schema`, `Sql.TablePrefix` | schemat i sygnatura tabel: `[FINOP].[PZLEV_META_ImportBatch]` (`docs/model-danych.md`, rozdz. 2); tylko litery, cyfry i `_`; sygnatura domyślnie `PZLEV_` |
| `Sql.TrustServerCertificate` | `true` tylko gdy połączenie zgłasza niezaufany certyfikat serwera |
| `PzlProd.Server`, `PzlProd.Database`, `PzlProd.Schema` | baza ze strukturą P1S (`splmcd03`, `PZLPROD`, schemat `LOG`: tabele `WBS`, `WBS_DIC`) – tylko odczyt kontem AD; sekcja opcjonalna – bez niej struktura P1S (Słowniki → „Struktura P1S (PZLPROD)”, projekty) jest niedostępna z podaniem powodu; **Diagnostyka → Sprawdź PZLPROD** testuje połączenie |
| `PzlHrProd.Server`, `PzlHrProd.Database`, `PzlHrProd.Schema` | baza pracowników (`PZLHRPROD`, schemat `HR`, tabela `ORG`) – tylko odczyt kontem AD; źródło słownika Osoby („Dodaj z HR” na ekranie Słowniki); sekcja opcjonalna; serwer we wzorze (`splmcd03`) do potwierdzenia |

**Baza danych – migracje:** skrypty `sql/mssql/NNN_*.sql` są wbudowane w exe:
- `001_etap1_import_slowniki_projekty.sql` – tabele etapu 1;
- `002_dane_startowe.sql` – presety: definicje źródeł `ACTUALS_PAF` i `ACTUALS_CES`, aktywna lokalizacja RABIT
  E456659, kalendarz okresów 2026–2027, Cost Category (załącznik A);
- `003_usuniecie_plikow_niezgodnych.sql` – usuwa pliki zapisane do wersji 0.11 mimo niezgodności z definicją
  (układ kolumn, typy wartości) wraz z wierszami surowymi (albo treścią i danymi kanonicznymi); kolejny import
  pobierze je ponownie;
- `004_parsery.sql` – parsery w bazie (Administracja → Parsery): parser pilnuje układu pliku (kolumna w pliku → pole,
  typ, wymagane), definicja źródła tylko go wskazuje; parser ACTUALS w układzie raportu z 2026-10 (nowe pola
  `Original Order Number`, `Item`, `Purchase order number`, `Invoice Number`);
- `005_mapowanie_ces_p1s.sql` – parser `MAPOWANIA` i tabela `DICT_MappingCorrection` (usunięte przez 009 i 025);
- `006_problemy_rozwiazywanie.sql` – rozwiązywanie problemów (kto, kiedy, jak); problemy importów wcześniejszych
  niż ostatni zakończony – rozwiązane;
- `007_sloty_danych_kanonicznych.sql` – dane kanoniczne wszystkich parserów w jednej stałej tabeli `CAN_Row`
  (sloty typowane, indeks kolumnowy) i treść plików (`META_SourceFileContent`, usunięta w 008); przenosi dane
  z `CAN_Actuals`, `CAN_MappingReport`, `STG_RawRow` i usuwa te tabele. Wymaga SQL Server 2016+ i poziomu zgodności
  bazy co najmniej 130 (Diagnostyka → **Serwer SQL**); po niej aplikacja nie zmienia tabel – nowy parser i nowe
  pole to tylko zapis parsera (`docs/model-danych.md`, rozdz. 5.1);
- `008_bez_tresci_plikow.sql` – usuwa przechowywaną treść plików (`META_SourceFileContent`): w bazie zostają wersje
  plików i dane kanoniczne, sam plik nie jest przechowywany;
- `009_raport_mapowan_slownik.sql` – tabela `DICT_MappingReport` (usunięta przez 025); usuwa definicje źródeł
  z parserem `MAPOWANIA` i sam parser;
- `010_stawki_mpk.sql` – stawki wydziałów według MPK: klucz MPK + rok, `Department` (opis MPK) i `Overhead`
  opcjonalne; istniejące stawki dostają MPK z dotychczasowego pola `Department`;
- `011_ostatni_import_parsera.sql` – procedura `CAN_LatestImport`: dane kanoniczne parsera z najnowszej wersji każdego
  pliku, pola parsera pod własnymi nazwami (`docs/model-danych.md`, rozdz. 5.1);
- `012_ostatni_import_projektu.sql` – `CAN_LatestImport` z parametrem `@Project`: tylko Project definition z nakładki
  projektu;
- `013_raport_kosztow_projektu.sql` – `CAN_LatestFiles` i procedura raportu kosztów projektu `REP_ProjectCosts`;
- `014_definicje_projektu.sql` – Project definition projektu także z WBS elementu węzłów nakładki;
- `015_osoby_z_hr.sql` – słownik Osoby z HR: kolumny imię, nazwisko, e-mail, MPK, dział, stanowisko, pion, manager, PERNR;
- `016`–`024` – kolejne zmiany schematu i danych startowych (opis w `docs/model-danych.md`);
- `025_bez_mapowania_ces_p1s.sql` – usuwa tabele `DICT_MappingReport` i `DICT_MappingCorrection`;
- `026_zrodla_projektu.sql` – słownik projektu „Źródła danych” (`DICT_ProjectSource`);
- `027_przebiegi.sql` – przebiegi projektu, uruchomienia, dane przypięte i wyniki kontroli, procedura `RUN_PinBalance`;
- `028_konfiguracja_projektu.sql` – słownik projektu „Parametry projektu” (`DICT_ProjectSetting`), pole kwoty ACTUALS w przebiegu.
- `029_narzuty_cas.sql` – narzuty CAS raportu kosztów CES: „Grupa narzutowa CAS” w Cost Category, słowniki „Grupy narzutowe CAS”
  i „Wskaźniki narzutu CAS”;
- `030_dane_narzuty_cas.sql` – (zastąpione przez 034) tylko zapis wersji;
- `031_formuly_narzutow_cas.sql` – słowniki „Kategorie narzutu CAS” i „Formuły narzutów CAS” (podstawy kategorii w danych, edytor formuł);
  grupy narzutowe bez kolumn kategorii;
- `032_dane_formuly_narzutow_cas.sql` – (zastąpione przez 034) tylko zapis wersji;
- `033_narzuty_cas_identyfikatory.sql` – narzuty CAS powiązane identyfikatorem kategorii / grupy zamiast nazwy; formuły z klocków (`DICT_CasFormula`);
- `034_dane_narzuty_cas.sql` – dane startowe narzutów CAS z arkusza finansów (kategorie, grupy, wskaźniki, formuły, grupa elementów kosztowych);
- `035_daty_rzeczywiste_wp.sql` – daty rzeczywiste WP (Actual Start / Actual Koniec) w „Harmonogram i budżet” – nadpisanie dat z produkcji;
- `036_koszty_i_godziny_po_elementach.sql` – `REP_ProjectCostsByElement` z parametrem `@Hours`: kwota i godziny jednym odczytem;
- `037_zestawienie_actuals.sql` – zestawienie ACTUALS po Project definition (`CAN_ActualsBalance`, liczone przy imporcie);
  odczyty kosztów projektu i `RUN_PinBalance` z zestawienia;
- `038_evm_struktury.sql` – dane struktury do EVM: MPK WP, Forecast Start / Koniec, ETC Hours / ETC Material, rodzaj kosztu
  w Cost Category, ACWP według rodzaju kosztu;
- `039_rodzaj_kosztu.sql` – rodzaj kosztu Hours / Materials / Other (zamiast Labor / Material);
- `040_dane_rodzaj_kosztu.sql` – konta materiałowe w Cost Category – rodzaj kosztu Materials;
- `041_waluta_budzetu.sql` – waluta kwot „Harmonogram i budżet” (`DICT_ScheduleBudget.Currency`);
- `042_bez_waluty_transakcji.sql` – zestaw walutowy ACTUALS tylko Object / Report currency (bez waluty transakcji).
- `043_rozliczeniowe_poza_kosztami.sql` – cost element „Rozliczeniowy” poza ACWP struktury i raportem kosztów CES bez
  wyjątku dla klasy partnera „Profit analysis”.
- `044_raport_kosztow_grouping.sql` – raport kosztów: Grouping z drzewa Performance Objectives po elemencie WBS wiersza.
- `045_koszty_cas_z_narzutami.sql` – „Kursy walut” od – do z kolumną Kurs CAS; koszt bazowy projektu CAS po okresach
  (`REP_ProjectCasCosts`) – ACWP, raport CES i przebieg CAS po narzutach.
- `046_dane_kursy_usd.sql` (dane startowe) – przybliżone kursy USD (Kurs = Kurs CAS) miesięcy 2024-01 … 2026-10 w „Kursy walut”;
  tylko miesiące bez kursu USD, wiersze `RecordedBy = migracja 046 – kursy przybliżone` – do zastąpienia kursami finansów;
- `047_kontrole_przebiegu.sql` – słownik globalny „Kontrole przebiegu” (`DICT_RunCheck`): reguły kontroli przebiegu dla typu
  programu i wariantu przebiegu (aktywna, poziom, próg); bez danych startowych;
- `048_definicja_w_uruchomieniu.sql` – `META_RunPin.CheckSettings`: ustawienia reguł kontroli użyte w uruchomieniu (ekran Przebiegi);
- `049_reguly_uzgodnien.sql` – słownik globalny „Reguły uzgodnień” (`DICT_RunReconciliation`): własne kontrole przebiegu z formuł
  na miarach programu; bez danych startowych;
- `050_definicje_przebiegow.sql` – definicje przebiegów (workflow): słowniki „Definicje przebiegów”, „Etapy przebiegów”,
  „Elementy kontrolne etapów”; etapy uruchomienia `META_RunStep`, definicja w uruchomieniu (`META_RunPin.Definition`), etap
  wyniku (`RUN_Issue.StepNo`); bez danych startowych (definicja wbudowana);
- `051_reguly_walidacji.sql` – reguły walidacji przebiegu w SQL: słownik globalny „Reguły walidacji” (`DICT_RunValidation` –
  zapytanie, poziom, opis wyniku; edytor na ekranie Przebiegi), dane jak w strukturze programu (`RUN_BalanceEv` – tabela `ev`
  reguł), wiersz wyniku reguły (`RUN_Issue.Details`); sprzątanie – usuwa słowniki 047 i 049 oraz kolumny `CheckSettings` (048)
  i `Level` / `Threshold` (050); bez danych startowych (reguły startowe aplikacji);
- `052_naprawa_regul_walidacji.sql` – naprawa bazy z migracją 051 z aplikacji 0.58.0 (stara tabela reguł z formułami → reguły SQL,
  brakujące zmiany 051);
- `053_dane_reguly_i_przebiegi.sql` (dane startowe) – reguły startowe w słowniku „Reguły walidacji” i szablony przebiegów
  „Wewnętrzny” i „CAS” z etapami walidacji; usuwa elementy etapów „Uzgodnienie: …”;
- `054_struktura_na_zatwierdzonym_przebiegu.sql` – procedury kosztów struktury z parametrem `@AsOf` (dane ACTUALS zatwierdzonego
  przebiegu – klocek „Zatwierdzenie ACTUALS”).

Migracje wykonuje przycisk **Diagnostyka → Migracja** – uruchamia po kolei skrypty, których numeru nie ma
w `META_SchemaVersion`, a wykonane pomija. Lista na tym ekranie pokazuje, które skrypty są wykonane (kiedy, kto)
i które czekają. Przy starcie aplikacja pyta o brakujące migracje: **Tak** – wykonuje je od razu, **Nie** – startuje
bez nich. Gdy baza wymaga nowszej aplikacji (najwyższa `MinAppVersion` wykonanych migracji w `META_SchemaVersion` jest
wyższa niż wersja aplikacji), aplikacja pokazuje komunikat i się zamyka. Migracje uruchamia konto AD z prawem tworzenia i zmiany tabel w schemacie; pozostali użytkownicy
takiego prawa nie potrzebują. Dwie osoby uruchamiające migrację jednocześnie nie
wykonają skryptu dwa razy (`sp_getapplock`). Skrypty można też uruchomić ręcznie, po kolei – tylko oczekujące (`docs/model-danych.md`, rozdz. 5):
`sqlcmd -S pzltestdb.intl.lmco.com -d PZLTEST -E -f 65001 -v Schema=FINOP Prefix=PZLEV_ -i sql\mssql\001_etap1_import_slowniki_projekty.sql`
(i tak samo kolejne; `-f 65001` – skrypty są w UTF-8). Dane startowe są tylko w migracji – aplikacja sama nic nie dopisuje;
usunięta definicja nie wraca.

Ustawienia, baza (także wersja SQL Server, edycja i poziom zgodności bazy – wiersz **Serwer SQL**) i ścieżki widać
na ekranie **Diagnostyka** i w stopce okna.

**Ręczny test F1 / F2:**

1. **Słowniki** – kalendarz okresów i Cost Category mają dane startowe (migracja 002). Zmień wartość, **Zapisz**; zaznacz wiersz –
   historia pokazuje poprzednią wersję. **Pobierz do Excela** → zmień / dodaj / usuń wiersz → **Wczytaj z Excela** –
   podgląd różnic (+/~/−), **Zatwierdź wczytanie**. Błędna wartość (np. tekst w liczbie) – wynik walidacji, brak zapisu.
2. **Import RABIT** – skopiuj `testdata/RABIT/ACTUALS_PAF_01.csv` do folderu `Do_importu` (ścieżka na ekranie),
   **Importuj** – w trakcie status pliku pokazuje etap (1/4 pobieranie na dysk, 2/4 sprawdzanie, 3/4 odczyt i zapis
   wierszy, 4/4 kontrola w bazie) z postępem i czasem; potem „zaimportowany”, 6 wierszy, sumy jak
   w `testdata/README.md`; ponowny import – „pominięty”;
   ta sama treść pod inną nazwą – „duplikat”; plik o nieznanym prefiksie – „nierozpoznany”.
3. **Administracja** – definicje `ACTUALS_PAF`, `ACTUALS_CES` (kod, prefiks, typ raportu, parser ACTUALS, aktywna);
   lokalizacja RABIT E456659 (migracja 002 – aktywna). Nowe źródło o znanym układzie: **Nowa definicja** → kod,
   prefiks, parser → **Zapisz definicję**. Nowy układ raportu: **Parsery** → wybierz parser → **Kolumny z pliku…**
   (nowe kolumny dochodzą jako pola tekstowe, brakujące są oznaczone, siatka pokazuje przykładowe wartości) →
   popraw pole w bazie, typ, **Wymagane** → **Zapisz parser** (nowe pola dostają sloty w `CAN_Row` – kolumna **Slot**;
   bez zmian tabel); import utworzy dane kanoniczne według parsera. Zmiana typu istniejącego pola (np. kwota → tekst)
   jest odrzucana – dodaj nowe pole.
4. **Import z SharePoint (brama F5)** – **Importuj**: okno logowania do SharePoint jak w Office (przy ważnej sesji
   zamyka się samo) → lista plików pasujących do definicji z datami, „zostanie zaimportowany” → import, status
   każdego pliku zmienia się na bieżąco; w historii od razu wpis „w toku”. Druga osoba w tym czasie widzi „Trwa
   import: kto, od kiedy” i nie uruchomi importu. **Sprawdź źródła** – to samo bez importu (**Pokaż wszystkie
   pliki** – także nierozpoznane). Import zapisuje dane w bazie, nie kopiuje plików do `Do_importu`.
5. **Import nie widzi plików** – **Sprawdź źródła** pokazuje dla każdej lokalizacji czytaną ścieżkę (WebDAV), dostęp
   albo pełny błąd, liczbę plików i podfoldery (import czyta tylko główny folder lokalizacji). Szczegóły, decyzja dla
   każdego pliku importu i pełna treść wyjątków – `logs\pzl-ev-RRRRMMDD.log` obok `.exe`.
6. **Administracja** – definicję źródła, parser (niewskazany przez definicję, inny niż ACTUALS) i lokalizację można usunąć (**Usuń** w wierszu → **Potwierdź usunięcie**); historia zostaje.
7. **Struktura P1S** – **Diagnostyka → Sprawdź PZLPROD**: liczba elementów `LOG.WBS`, grup `WBS_DIC`
   i faktyczne wartości `Z_ACTIVE` / `LOEKZ` (aplikacja przyjmuje: `LOEKZ` niepuste = usunięty; `Z_ACTIVE` puste,
   `0` albo `N` = nieaktywny). **Słowniki → Struktura P1S (PZLPROD)**: drzewo Z_KAT_ZBIORCZA → Z_KATEGORIA → Z_OPIS →
   PROJORG → elementy (nieaktywne i usunięte – kursywą), szukanie po kodzie i opisie; tylko do odczytu.
8. **Pulpit → Wymaga uwagi** – otwarte problemy wszystkich obszarów, błędy najpierw. Plik z błędem → import (problem)
   → poprawiony plik → import: problem poprzedniego importu znika sam. **Rozwiązane** przy problemie – zamknięcie
   ręczne (wpis w dzienniku).
9. **Programy** – **+ Nowy program**: kod `M28`, nazwa, typ → **Performance Objectives**: **Wczytaj Excel**
   `testdata/Projekty/PO_M28.xlsx` (8 elementów; strona P1S – kolumna Legacy WBS), dodaj węzeł wirtualny i przeciągnij do niego elementy →
   **Słowniki programu**: **Pobierz szablon Excel** (arkusz „WP i CAM” z elementami P1S z zakresu) albo
   **Wczytaj skoroszyt** `testdata/Projekty/Slowniki_M28.xlsx` → **Foldery** → **Podsumowanie**: baza analityczna
   (3 WP, 2 250 h, 75 000,50 materiałów) → **Utwórz program**. Bez słowników projekt też powstaje (braki
   pokaże walidacja w przebiegu – reguły etapów). Drugi projekt z tym samym kodem albo z tym
   samym elementem CES – odrzucony.

## Test stosu – co aplikacja sprawdza

| Założenie | Jak sprawdzane |
|---|---|
| C# / .NET 10, WPF + MVVM | powłoka i moduły: widoki (`…View.xaml`) związane z `…ViewModel` |
| self-contained, single-file, bez instalacji .NET | publikacja `build.cmd` → jeden `PZL-EV.exe`; uruchomienie na komputerze bez .NET |
| uruchomienie z dysku sieciowego | start `PZL-EV.exe` ze ścieżki UNC; ekran Diagnostyka pokazuje „Uruchomiono z” |
| Dapper, Microsoft.Data.SqlClient, ClosedXML (OpenXML) | pakiety są w projekcie; ekran **Diagnostyka** pokazuje wersje wczytane w runtime z bundla (bez łączenia z bazą) |
| Serilog | log w `logs\pzl-ev-RRRRMMDD.log` obok `.exe` (sprawdza też prawo zapisu w tym miejscu); profilowanie: polecenia SQL dłuższe niż 200 ms („SQL 1234 ms [baza] (krok): tekst polecenia”, błędy SQL zawsze – `SqlProfiler`, wszystkie bazy) i czasy kroków wczytania projektu od najdłuższego („Projekt M28: wczytanie 180000 ms – koszty ACWP (ACTUALS) 150000 ms, …”); każde polecenie SQL – osobny log `logs\sql-RRRRMMDD.log` (czas, baza, krok `StepTimer`, tekst, błąd; 14 dni); przy zamknięciu aplikacji – podsumowanie sesji w obu logach (`SqlStatistics`: 20 poleceń o największym łącznym czasie – liczba wykonań, średni i najdłuższy czas – oraz polecenia z błędem) |
| konto Windows / AD | panel pokazuje `DOMENA\użytkownik` |

## Budowa (maszyna developera, Windows)

Wymagane: **.NET 10 SDK** (tylko do budowy) i dostęp do pakietów NuGet z `src/PzlEv.csproj`.
Źródło pakietów ustawia wersjonowany `app/NuGet.config` (feed **eFOSS**, nie nuget.org); wersje
pakietów można dostosować w `.csproj`.

```bat
build.cmd
```

### Pakiety NuGet w środowisku LM (eFOSS)

W LM pakiety pobiera się z proxy **eFOSS (Nexus)**, nie z nuget.org:

- **Źródło:** `https://nexus.global.lmco.com/repository/nuget-proxy-v3/index.json` (ustawione w `NuGet.config`).
- **Token dostępu:** wygeneruj w `https://efoss.global.lmco.com/accesstoken` (wymaga charge number i CAM;
  CAM znajdziesz w `https://ces-lookup.us.lmco.com`). Token zapisz u siebie – pokazywany jest raz.
- **Logowanie:** użytkownik = **NTID**, hasło = **token dostępu**.
- **Gdzie trzymać poświadczenia (nie w repozytorium):**
  - Visual Studio: przy pierwszym użyciu feedu eFOSS zaznacz „zapamiętaj” – trafią do **Windows Credential Manager**;
  - budowa z wiersza poleceń (`build.cmd`, CI): zmienna środowiskowa sesji
    `NuGetPackageSourceCredentials_eFOSS=Username=<NTID>;Password=<token>`;
  - albo użytkownikowy `NuGet.config` (poza repo) z sekcją `<packageSourceCredentials>`.
- **Bez proxy:** `nexus.global.lmco.com` łączy się **bezpośrednio**, bez proxy (dokumentacja eFOSS, Quick start
  pkt 4); wymagana sieć LM (w biurze albo VPN). `build.cmd` ustawia `NO_PROXY=.lmco.com`, więc ewentualne
  `HTTP_PROXY` stanowiska nie obejmuje nexusa. Jeśli wcześniej ustawiono proxy w konfiguracji użytkownika, usuń je:

  ```powershell
  dotnet nuget config unset http_proxy --configfile "$env:APPDATA\NuGet\NuGet.Config"
  ```

**Token dla `build.cmd` (zalecane).** Utwórz obok `build.cmd` plik `eFOSS.local.cmd` (jest w `.gitignore`,
nie trafi do repozytorium) z jedną linią – `build.cmd` wczyta go sam:

```bat
set NuGetPackageSourceCredentials_eFOSS=Username=<NTID>;Password=<TOKEN>
```

**Poświadczenia z wiersza poleceń (na maszynie developera, nie w repo).** Źródło `eFOSS` jest już w
`app/NuGet.config`, więc dodaj tylko poświadczenia do **konfiguracji użytkownika** (`%APPDATA%\NuGet\NuGet.Config`):

```bat
dotnet nuget disable source nuget.org
dotnet nuget update source eFOSS -u <NTID> -p <TOKEN> --store-password-in-clear-text --configfile "%APPDATA%\NuGet\NuGet.Config"
```

Bezpieczniej (token nie ląduje w żadnym pliku) – zmienna środowiskowa sesji budowy:

```bat
set NuGetPackageSourceCredentials_eFOSS=Username=<NTID>;Password=<TOKEN>
build.cmd
```

To samo w PowerShell:

```powershell
$env:NuGetPackageSourceCredentials_eFOSS = "Username=<NTID>;Password=<TOKEN>"
.\build.cmd
```

**Diagnostyka restore (PowerShell, w `app/`):**

```powershell
dotnet nuget list source                  # oczekiwane: tylko eFOSS (włączone)
curl.exe -s -o NUL -w "%{http_code}`n" --noproxy "*" https://nexus.global.lmco.com/repository/nuget-proxy-v3/index.json
git diff -- NuGet.config                  # token nie może trafić do pliku w repo
```

| Wynik | Znaczenie |
|---|---|
| NU1301 „Żądana nazwa jest prawidłowa, ale dane żądanego typu nie zostały znalezione” (`nexus.global.lmco.com:443`) | stanowisko nie widzi nexusa – sprawdź sieć LM / VPN (`curl` poniżej) |
| NU1301 z nazwą proxy (np. `proxy-lmi…`) | NuGet idzie przez proxy, a nie powinien – usuń `http_proxy` z konfiguracji użytkownika (wyżej) |
| `curl` → `200` albo `401` | połączenie z nexusem działa (`401` – feed wymaga logowania) |
| `curl` → `000` / błąd połączenia | brak połączenia z nexusem – sprawdź VPN |
| NU1301 z `401 Unauthorized` | brak poświadczeń albo nieważny token – wygeneruj nowy token |
| `407 Proxy Authentication Required` | proxy wymaga logowania – zgłoszenie do IT / konfiguracja `http_proxy.user` w konfiguracji użytkownika |

Nie uruchamiaj `dotnet nuget add/update source` w katalogu `app/` bez `--configfile` – dopisałoby token do
wersjonowanego `NuGet.config`. Używaj konfiguracji użytkownika albo zmiennej środowiskowej.

**Tokenu nie wpisujemy do `app/NuGet.config` ani nie commitujemy do repozytorium.**

Wynik: `publish\PZL-EV.exe` (ok. 70–100 MB – zawiera runtime .NET i WPF).

**Testy** (`tests/PzlEv.Tests.csproj`, xUnit): `build.cmd` uruchamia je przed publikacją; ręcznie – `dotnet test tests\PzlEv.Tests.csproj`.
Testy magazynów i serwisów (import, administracja, słowniki, Pulpit, migracje) działają tylko na bazie SQL – nie ma
wersji w pamięci. Domyślnie łączą się z tą samą bazą i tym samym kontem AD co aplikacja – sekcja
`Environments.TEST.Sql` wzoru `app/pzl-ev.json` (tylko gdy `Env` = `TEST`; PROD nigdy). Inna baza (np. lokalny SQL
Server) – zmienna środowiskowa `PZLEV_TEST_SQL` z ciągiem połączenia, ma pierwszeństwo. Gdy baza jest niedostępna
(np. poza siecią LM), testy SQL są pomijane z powodem w wyniku testów. Na zdalnej bazie TEST pełny przebieg testów SQL trwa
kilkadziesiąt minut (każdy test zakłada swoje tabele migracjami), dlatego `build.cmd` wykonuje je tylko na żądanie –
`build.cmd sql` – albo przy ustawionej `PZLEV_TEST_SQL`; bez tego testy SQL są pominięte (zmienna `PZLEV_SQL_TESTS=0`),
a testy logiki działają zawsze. `dotnet test` uruchomione ręcznie wykonuje testy SQL. Konto musi mieć prawo zakładania i usuwania
tabel i procedur w schemacie `FINOP` bazy testowej (jak przy migracji); schematów testy nie zakładają. Każdy test zakłada w schemacie `FINOP` tabele z losową sygnaturą (`T…_`)
i usuwa je po sobie – nie dotyka tabel aplikacji (`PZLEV_*`).
Test wydajności importu (`ImportPerformanceTests`, plik ACTUALS z powtórzonych wierszy wzorcowych) działa tylko ze
zmienną `PZLEV_PERF_ROWS` (liczba wierszy, np. `1000000`; `PZLEV_PERF_FORMAT=xlsx` – plik Excel, domyślnie CSV):
`dotnet test tests\PzlEv.Tests.csproj --filter ImportPerformanceTests --logger "console;verbosity=detailed"` – wypisuje
czas i pamięć procesu w czasie importu. Plik jest generowany raz (`%TEMP%\pzl-ev-perf`) – pamięć mierzy dopiero kolejne
uruchomienie. Pomiar (SQL Server 2022 lokalnie): CSV 87 MB / 560 tys. wierszy – 10 s; Excel 67 MB / 1 mln wierszy – 21 s;
pamięć ok. 0,3 GB.
Pakiety testowe (xUnit) przy pierwszym pobraniu z eFOSS trafiają do zatwierdzenia – do tego czasu `build.cmd`
pomija testy z ostrzeżeniem.

## Ekrany webowe (app/web)

Nowe ekrany powstają w React + TypeScript i są pokazywane w oknie aplikacji przez Microsoft Edge WebView2
(`docs/architektura.md`, rozdz. 5.4). Na maszynie budującej potrzebny jest **Node.js LTS (z npm)**; u użytkowników – nie.

```bat
cd app\web
npm ci            :: pakiety z package-lock.json
npm run dev       :: ekrany w przeglądarce (http://localhost:5173) z atrapą C# – praca nad wyglądem
npm test          :: testy logiki ekranów (vitest)
npm run build     :: dist\ – wbudowywane w PZL-EV.exe przy budowie aplikacji
npm run build:demo :: dist-demo\pzl-ev-podglad.html – jeden plik do akceptacji: ekrany webowe w kopii powłoki, atrapa C#
```

- `build.cmd` wykonuje `npm ci`, `npm test` i `npm run build` przed publikacją; bez npm używa istniejącego `web\dist`
  (ostrzeżenie), bez npm i bez `dist` – przerywa. Budowa w Visual Studio bez `web\dist` – ostrzeżenie `PZLWEB`, ekrany
  webowe pokażą komunikat.
- Praca z aplikacją na żywo: `npm run dev` i w `pzl-ev.json` obok exe `"WebUi": { "DevServerUrl": "http://localhost:5173",
  "DevTools": true }` – ekrany z serwera Vite z odświeżaniem po zapisie, F12 – narzędzia przeglądarki. W wersji dla
  użytkowników oba ustawienia puste / `false`.
- **Pakiety npm w środowisku LM – jak NuGet, z eFOSS (Nexus).** `build.cmd` na czas budowy (plik w `%TEMP%`, usuwany po
  npm) ustawia rejestr `https://nexus.global.lmco.com/repository/npm-proxy/` i loguje się **tym samym NTID i tokenem**
  co NuGet (`NuGetPackageSourceCredentials_eFOSS` z `eFOSS.local.cmd`; npm dostaje `_auth` = base64 „NTID:token”). Sieć LM
  przechwytuje HTTPS (inspekcja TLS), więc Node musi ufać certyfikatowi LM: `build.cmd` ustawia `NODE_EXTRA_CA_CERTS` na
  `C:\LM_CERT\Combined_pem.pem`, jeśli plik istnieje. Nazwa repozytorium npm w Nexusie (`npm-proxy`) – do potwierdzenia
  (O55); inna nazwa albo inny plik certyfikatu – dopisz do `eFOSS.local.cmd`:

  ```bat
  set EFOSS_NPM_REGISTRY=https://nexus.global.lmco.com/repository/<repozytorium-npm>/
  set EFOSS_CA_FILE=<ścieżka do pliku .pem>
  ```

  Sprawdzenie adresu (PowerShell) – `200` adres i token dobre, `401` token, `404` zła nazwa repozytorium, `000` sieć LM / VPN:

  ```powershell
  curl.exe -s -o NUL -w "%{http_code}`n" --noproxy "*" -u <NTID>:<TOKEN> https://nexus.global.lmco.com/repository/npm-proxy/react
  ```

  | Błąd `npm ci` | Znaczenie |
  |---|---|
  | `SELF_SIGNED_CERT_IN_CHAIN` (długo kręci się wskaźnik, potem błąd) | Node nie ufa certyfikatowi LM – brak pliku `EFOSS_CA_FILE` |
  | `E401` | brak albo nieważny token eFOSS (`eFOSS.local.cmd`) |
  | `E404` | zła nazwa repozytorium npm (`EFOSS_NPM_REGISTRY`) albo pakiet czeka na zatwierdzenie w eFOSS |
  | `ETIMEDOUT` / `ECONNREFUSED` | brak sieci LM / VPN |

  Ręczne `npm ci` w `app\web` (poza `build.cmd`) używa konfiguracji użytkownika: `npm config set registry <adres>`,
  `npm config set cafile C:\LM_CERT\Combined_pem.pem` i logowanie do Nexusa (`npm login --registry <adres>`). Tokenu nie
  zapisujemy w repozytorium (`app/web` nie ma `.npmrc`).
- Wycofanie ekranu webowego bez nowej wersji: `"WebUi": { "LegacyScreens": [ "<klucz modułu>" ] }` – moduł pokaże
  dotychczasowy ekran WPF.

## Test stosu (stanowisko użytkownika)

1. Skopiuj `publish\PZL-EV.exe` do folderu na dysku sieciowym, np. `\\serwer\udzial\PZL-EV\_test\`.
2. Na komputerze **bez zainstalowanego .NET** uruchom go ze ścieżki UNC (dwuklik albo
   `\\serwer\udzial\PZL-EV\_test\PZL-EV.exe`).
3. Sprawdź:
   - [ ] okno się otwiera, widać Pulpit z danymi z bazy: ostatni import, źródła importu, liczba wierszy słowników
     globalnych, projekty, ostrzeżenia ostatniego importu i dziennik (na pustej bazie – „Brak importów w bazie”,
     „Brak projektów w bazie”),
   - [ ] menu **Diagnostyka**: Runtime `.NET 10…`, 4 pakiety z wersjami, „Uruchomiono z” = ścieżka UNC,
   - [ ] konto Windows = Twoje konto AD,
   - [ ] w folderze `.exe` powstał `logs\pzl-ev-*.log` z wpisami startu, listą modułów i – po wejściu
     w Diagnostykę – pakietów (jeśli folder jest tylko do odczytu – aplikacja się nie uruchomi; to też wynik testu),
   - [ ] menu **Nowy interfejs**: ekran webowy się otwiera, „WebView2 Runtime” pokazuje wersję (brak Runtime – komunikat
     w miejscu ekranu), „Pulpit” / „Import RABIT” przełączają na ekrany WPF, powrót do „Nowy interfejs” zachowuje stan,
     „Operacja w tle” pokazuje postęp i anulowanie; w logu wpisy `Bridge web-preview: …`,
   - [ ] pozostałe pozycje menu pokazują ekran zastępczy z dokumentacją i etapami modułu; „Wróć do Pulpitu” wraca.
4. Powtórz na 2–3 stanowiskach (różni użytkownicy, różne polityki).

## Możliwe blokady (co oznaczają)

| Objaw | Prawdopodobna przyczyna | Kierunek |
|---|---|---|
| „Ta aplikacja została zablokowana” / AppLocker / WDAC | polityka IT blokuje `.exe` spoza `Program Files` lub z sieci | wpis do listy dozwolonych (ścieżka UNC albo podpis cyfrowy) – decyzja IT |
| SmartScreen „Nieznany wydawca” | brak podpisu kodu | podpis certyfikatem firmowym |
| długi pierwszy start | single-file rozpakowuje biblioteki natywne do `%TEMP%\.net` | normalne przy pierwszym uruchomieniu; kolejne szybsze |
| brak pliku logu | brak prawa zapisu w folderze `.exe` | docelowo log w `%LOCALAPPDATA%` albo w osobnym folderze sieciowym |
| import: „…was deadlocked on lock resources with another process…” | zapis pliku zakleszczył się z inną sesją bazy (np. ekran Projekty innej osoby, testy na tej samej bazie, zadania serwera na indeksie kolumnowym) | import powtarza zapis pliku sam (do 3 prób, wpis w logu); gdy błąd zostaje – graf zakleszczenia z `system_health` (zapytanie w `docs/zrodla-danych.md`, rozdz. 2) pokaże drugą sesję |
| ekran webowy: „Brak składnika Microsoft Edge WebView2 Runtime” | Runtime nie zainstalowany albo zablokowany | instalacja „WebView2 Runtime (Evergreen)” przez IT; do tego czasu `WebUi.LegacyScreens` (ekrany WPF) |
| ekran webowy: „Proces przeglądarki ekranu zakończył się błędem” | awaria / zablokowanie `msedgewebview2.exe` (antywirus, polityka) | „Spróbuj ponownie”; log `logs\pzl-ev-*.log`; wyjątek dla `msedgewebview2.exe` – decyzja IT |
| błąd restore pakietu przy budowie | brak sieci LM / VPN, brak poświadczeń do eFOSS, zły/wygasły token albo pakiet niedostępny w feedzie | diagnostyka w sekcji „Pakiety NuGet… eFOSS”; jeśli pakietu nie ma w feedzie – lista do zatwierdzenia / lokalny cache |

## Struktura

Zasady, warstwa danych (magazyny MS SQL), testy i przepis „Nowy moduł” – `docs/architektura.md`, rozdz. 5.3.

```
app/
├── build.cmd                    restore, testy, publikacja self-contained single-file win-x64
├── NuGet.config                 źródło pakietów = feed eFOSS (bez poświadczeń)
├── ArchitectureRules.targets    granice modułów sprawdzane przy każdej budowie (błąd PZLARCH)
├── testdata/                    dane wzorcowe z oczekiwanymi sumami (F0.9)
├── tests/PzlEv.Tests.csproj     testy logiki (xUnit, net10.0 – bez WPF), testy kontraktu magazynów
├── web/                         ekrany webowe: React + TypeScript (Vite) – src/screens, src/ui (design system), src/bridge (mostek), src/router
└── src/
    ├── PzlEv.csproj             net10.0-windows, WPF, pakiety z założeń
    ├── .editorconfig            przestrzeń nazw = folder (IDE0130)
    ├── App.xaml(.cs)            start: konfiguracja → usługi wspólne → moduły → powłoka
    ├── Shell/                   okno, menu, nawigacja; ModuleCatalog.cs – lista modułów
    ├── Modules/
    │   ├── MasterData/          Słowniki globalne (F1), podgląd struktury P1S (PZLPROD); ekran webowy – GlobalDictionaryScope, MasterDataApi, CasFormulasApi, P1sApi
    │   ├── Import/              Import RABIT (F2)
    │   ├── Administration/      definicje źródeł, parsery, lokalizacje RABIT (F2); ekran webowy – AdministrationApi (mostek Admin.*)
    │   ├── Dashboard/           Pulpit: import, źródła, słowniki, otwarte problemy, dziennik (z bazy)
    │   ├── Diagnostics/         test stosu, konfiguracja środowiska, migracje, sprawdzenie PZLPROD (EnvironmentDiagnostics); ekran webowy – DiagnosticsApi (mostek Diagnostics.*)
    │   ├── Projects/            Projekty (F4): kreator (ekran webowy – WizardApi, mostek Wizard.*), Performance Objectives, słowniki projektu, struktura, przebiegi projektu
    │   ├── Cam/                 moduł CAM (F11): estymacje WP dla Finansów (CamEstimates – propozycje w latach, wyliczenia, walidacja), zatwierdzanie (CamService), wyniki EV (CamResults); ekran webowy (CamApi, mostek Cam.*; web/src/screens/cam; teksty i wyliczenia ekranu – CamScreen, wspólne z ekranem WPF przez `WebUi.LegacyScreens`); WP z modułu Projekty – kontrakt ICamWorkPackages (CamWorkPackagesSource)
    │   ├── Runs/                przebieg programu etapami wg szablonu (RunService, RunWorkflowEngine – bramki; reguły walidacji w SQL – Shared/Models/Pipeline/RunRules*, wykonanie SqlRunStore.RunRule); ekran Przebiegi – szablony i edytor reguł; panel przebiegu programu – etapy, macierz reguł, porównanie uruchomień (RunPanel, kontrakt IRunPanels, RunOverview); szczegóły przebiegu na zakładce Przebieg ekranu webowego (RunDetailsApi, mostek Runs.*); ekran „Przebiegi” – ekran webowy (RunTemplatesApi, mostek RunTemplates.* / RunRules.*; web/src/screens/runs), ekran WPF przez `WebUi.LegacyScreens` (RunsView, RunStepTile; RunTemplateService wspólny); „Zmiany ACWP” – ekran webowy programu (AcwpChangesApi, mostek Acwp.*; obliczenia AcwpChanges) i okno WPF ekranu programu WPF (`WebUi.LegacyScreens`; AcwpChangesWindow, AcwpChartWindow)
    │   ├── WebPreview/          Nowy interfejs: ekran demonstracyjny ekranów webowych (PreviewApi – metody mostka)
    │   └── Reconciliation/ Progress/ Evm/ Export/   pozostałe moduły: plik wejścia + etapy, bez pozycji w menu
    └── Shared/
        ├── Utils/Ui/            MVVM, konwertery, okna wyboru pliku, kontrakt modułu, tabela słownika do edycji (WPF); Web/ – host WebView2, WebNavigationTarget
        ├── Utils/Web/           mostek ekranów webowych (BridgeRouter), metody wspólne, zasoby z exe (WebAssets)
        ├── Utils/Config|Data|Files|Process/  konfiguracja, baza MS SQL (Data/Sql), dziennik, problemy, Excel/CSV, proces projektu i warianty typów
        ├── Models/              modele wspólne; Db/ – tabele schematu; Sources/ – układy źródeł; Pipeline/ – kontrakt etapu
        └── Views/
            ├── Templates/       Theme.xaml – paleta z prototypu, style, tabele, układ strony
            └── Partials/        pigułka statusu, wynik kontroli, nagłówek ekranu, ekran zastępczy, tabela słownika (DictionaryGrid)
```
