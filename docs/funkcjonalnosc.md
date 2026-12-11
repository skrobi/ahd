# PZL-EV – Specyfikacja funkcjonalna

Zakres: użytkownicy, ekrany, funkcje aplikacji (projekt i kreator, słowniki, import,
przebiegi, pulpit, administracja), pliki generowane, scenariusze i zakres wersji.

Powiązane: przepływ i etapy – `docs/pipeline-fazy.md`; reguły słowników – `docs/slowniki.md`; nakładka i strona
P1S – `docs/performance-objectives.md`; role – `docs/uprawnienia.md`.

---

## 1. Użytkownicy

| Użytkownik | Jak korzysta |
|---|---|
| **Analityk** (finanse) | aplikacja `PZL-EV.exe` – wszystkie funkcje we wszystkich projektach |
| **CAM** | v1: pliki Excel na dysku sieciowym (`docs/zrodla-danych.md`, rozdz. 7); v2: aplikacja |
| **PM** | v2: aplikacja – przegląd projektów |

Role, zakres danych i egzekwowanie – `docs/uprawnienia.md`.

---

## 2. Ekrany

Menu modułów po lewej (Pulpit, Import RABIT, Programy, CAM, Przebiegi, Słowniki, Administracja, Diagnostyka – kolejność z `Shell/ModuleCatalog.cs`) zwija się do ikon („☰” u góry menu; nazwa modułu w podpowiedzi) – więcej miejsca na ekran modułu.

| Ekran | Zawartość | Główne akcje |
|---|---|---|
| **Pulpit** (ekran webowy) | karty faz globalnych (Import RABIT, Źródła danych, Słowniki globalne) ze stanem, „Wymaga uwagi”, ostatnie zdarzenia (F07) | klik w kartę – przejście do sekcji (Import / Administracja / Słowniki), „Odśwież”, „Rozwiązane” (z potwierdzeniem) |
| **Import RABIT** (ekran webowy) | zakładki „Import” (ostatni import, postęp pobierania plików, wynik dzisiejszego importu: pobrane / nie pobrane z powodem; „Ostatnie dane w bazie” – najnowsza wersja każdego pliku: kiedy, kto, import, wiersze, stan danych) i „Historia importów” (lista → szczegóły importu: liczniki decyzji, problemy, pliki); bez plików spoza maski definicji (F05) | sprawdź źródła, importuj, anuluj import; „Usuń” przy ostatnich danych – wersja pliku z danymi znika z bazy (odczyty biorą poprzednią wersję, plik wraca przy kolejnym imporcie; nie w trakcie importu; wpis w dzienniku – `ImportService.DeleteFile`) |
| **Programy** (lista – ekran webowy: wyszukiwanie, filtry stanu ostatniego przebiegu i typu, domyślnie najpierw programy z błędami / akcją, „Usuń” z potwierdzeniem wpisaniem kodu; „Otwórz” – ekran programu, „Nowy program” – kreator (ekran webowy `#/projects/new`), powrót odświeża listę) | lista programów: kod, nazwa, typ, ostatni przebieg (kod, numer uruchomienia, stan, data), problemy przebiegu (liczba błędów i ostrzeżeń, kolor; podsumowanie w podpowiedzi), folder – sam odczyt projektów (nakładka i gotowość – na ekranie projektu) | nowy program; usuń program (trwale ze wszystkimi danymi, po ostrzeżeniu; folder na dysku zostaje) |
| **Program** (ekran webowy: nagłówek ze stanem ostatniego przebiegu, zakładki Wskaźniki – karta ostatniego przebiegu z etapem (jak asystent zakładki Przebieg), struktura w liczbach, „Skąd są dane” z rozwijanymi szczegółami, wskaźniki w grupach – stan zapisany po ostatnim zakończonym przebiegu (`RUN_Indicators`, `docs/model-danych.md`, migracja 066; otwarcie programu nie buduje struktury; nowszy przebieg w toku – dopisek, że wskaźniki są z poprzedniego; program bez zakończonego przebiegu – puste z „Policz teraz” → zakładka Przebieg); Raporty – raporty Excel z wynikiem i ścieżką pliku; Foldery – stan, podgląd, „Utwórz brakujące”, zgłoszenie do IT z „Kopiuj”; Struktura – podgląd i tryb edycji („Edytuj strukturę”): tabela-drzewo z edycją komórek i drzewa nakładki w tej samej tabeli (menu PPM: przeciąganie, grupowanie, przenieś do, kolejność, węzły wirtualne; „+ Zadanie” – zadania (Tasks) pod węzłem lub wierszem P1S z wagą i % Complete, kolumna „% Complete (Tasks)” rodzica liczona na bieżąco, tylko podgląd – `docs/performance-objectives.md`, rozdz. 4.2b; WP na każdym poziomie; nowe elementy PSP z ACTUALS do dodania; Excel, import źródeł, „Zmiany ACWP”; „Zapisz strukturę”; `docs/performance-objectives.md`, rozdz. 4.2a); Przebieg – asystent przebiegu: stan prostymi słowami, decyzja (sprawdź ponownie / akceptacja z komentarzem), etapy, „Co znalazłem”, porównanie z wcześniejszym uruchomieniem albo zamknięciem okresu, estymacje CAM etapu Zatwierdzenie ETC, szczegóły – wyniki reguł wiersz po wierszu z liniami ACTUALS i Excelem, macierz kontroli, dziennik, opis przebiegu, „Otwórz zamknięcie” (`docs/pipeline-fazy.md`, rozdz. 4.2); Słowniki programu i Konfiguracja – lista słowników programu i edytor jak na ekranie Słowniki (Konfiguracja → Źródła danych – „+ Nowe źródło…”: okno definicji źródła z Administracji, zapisana definicja dopisywana do źródeł programu; Parametry programu – lista „Wartość” zależna od „Parametr”: pole kwoty – zestawy walutowe, Przebieg – szablony przebiegów, inny parametr – wpis tekstem); niezapisane zmiany zostają przy przejściu między słownikami i zakładkami) | zakładki: Wskaźniki (wskaźniki programu w grupach Operational EV, Materials, Financial EV; pierwszy wiersz „Status”: źródło ACTUALS struktury – zatwierdzony przebieg albo ostatni import, niezatwierdzone; data danych RABIT, produkcji PZLPROD, waluta), Struktura (nakładka z rozwinięciem P1S, WP, CAM, Cost Category, budżet i daty – `docs/performance-objectives.md`, rozdz. 4.2), Raporty, Słowniki programu, Konfiguracja (Źródła danych, Parametry programu – w tym wybór przebiegu, `docs/slowniki.md`, rozdz. 3), Przebieg (przebieg programu: etapy, macierz reguł, porównanie uruchomień – F06), Foldery | edycja w komórkach struktury (zapis z „Zapisz strukturę”); dwuklik w ACWP / ACWP Hours / Materials / Other – ekran „Zmiany ACWP” (F06); dołożenie elementów z kolejnego eksportu SAP; Raport kosztów (Excel) na zakładce Raporty (`docs/model-danych.md`, migracja 013), w projektach CAS także Raport kosztów CES – narzuty CAS w formułach Excela (`docs/slowniki.md`, rozdz. 6.1); struktura do Excela i wczytanie uzupełnionej struktury (WP, CAM, budżet, daty); import źródeł projektu (F05); nowy przebieg, dalsze etapy, potwierdzenie etapu z komentarzem, ponowne wykonanie etapu, porównanie dwóch uruchomień, „Zmiany ACWP” (zakładka Przebieg); edycja słowników projektu w tabeli (Cost Category – pozycje globalne i zmiany projektu, `docs/slowniki.md`, rozdz. 6); pobierz / wczytaj słowniki z Excela |
| **CAM** | ekran webowy (`#/cam`, `#/cam/progress`, `#/cam/results`; formularz WP – w osobnym oknie, zamknięcie z niezapisanymi zmianami – potwierdzenie); wybór CAM-a (test – bez uprawnień; później CAM zalogowanego użytkownika), cykle programów z otwartą estymacją (okres albo tydzień przebiegu i termin); zakładki: **Estymacje** – lista zadań od razu, produkcja i koszty programów doczytywane w tle (informacja nad listą; otwarcie WP doczytuje najpierw jego program) – lista zadań (WP CAM-a z programów, w których przebieg doszedł do etapu ETC – w cyklu tego przebiegu: status, czego brakuje, stan / uwaga analityka, ETC godzin i materiałów; filtr „Tylko do zrobienia”) i formularz WP w krokach: 1 harmonogram – daty rzeczywiste (start, koniec; puste – bez zmiany w strukturze) i prognoza (baseline tylko odczyt), 2 godziny ETC w latach od bieżącego roku (propozycja, wartość CAM, różnica, stawka MPK roku – brak: ostatnia wcześniejsza, koszt), 3 koszty materiałowe do poniesienia w latach, 4 uzasadnienie (opcjonalne) i „Co trafi do Finansów” (ETC godzin, robocizny, materiałów, EAC WP wobec BAC); punkt odniesienia (BAC, poniesione, stawki, baseline, poprzednia zatwierdzona) i historia – bez wskaźników EV; **Postęp estymacji** – monitoring finansisty (programy w etapie ETC): wymagane WP (z CAM-em, niezakończone) wobec zatwierdzonych, wysłanych, u CAM-a i bez estymacji – po programach i po CAM-ach, % zatwierdzonych (decyzje – etap przebiegu „Zatwierdzenie ETC”); **Wyniki EV** – tylko odczyt: WP CAM-a w jednej walucie (programu – gdy wspólna, PLN, USD), zakres razem / robocizna / materiały, kafelki BAC, BCWP, ACWP, CPI, SPI, EAC, VAC, TCPI, tabela WP z sumą (wskaźniki z sum), odchylenia CPI / SPI poniżej 0,95 / 0,90 | zapisz szkic, wyślij do analityka (finansisty); odśwież postęp estymacji |
| **Kreator programu** (ekran webowy `#/projects/new`; kontrole i zapis – C# `WizardApi`) | 5 kroków (F01); w kroku 1 także przebieg programu (szablon domyślny dla typu); nad krokami stan kroków, na dole Anuluj / Wstecz / Dalej / Utwórz program / Przejdź do programu (po utworzeniu – bez powrotu do kroków) | utwórz program |
| **Przebiegi** | ekran webowy (`#/runs`) z zakładkami **Szablony** i **Reguły walidacji** (bez przebiegów konkretnych programów); dodanie, zmiana, kopia i usunięcie – w osobnych oknach (przy zamknięciu okna z niezapisanymi zmianami – potwierdzenie odrzucenia): lista szablonów (startowe „Wewnętrzny” i „CAS”) – etapy szablonu w kafelkach: klocki predefiniowane Import źródeł i Przypięcie stanu (konfiguracja programu), klocki systemowe Zatwierdzenie ACTUALS (dane struktury programu), Uruchomienie ETC (powiadomienie CAM-ów, przebieg czeka na ich estymacje) i Zatwierdzenie ETC (Finanse zatwierdzają ETC CAM-ów; cykl estymacji – każdy przebieg: tygodniowy, przebieg zamykający: miesięczny; „Powiadom CAM-ów” – e-mail do CAM-ów z zaległościami), Łączenie źródeł (koszt do WP jak w strukturze, suma kontrolna, koszt bez przypisania), Zamknięcie okresu (ostatni etap, tylko przebieg zamykający – zatwierdzenie zamraża uruchomienie), etapy walidacji z zaznaczonymi regułami (poziom i tabele reguły, szukaj), zatwierdzenie; nazwa (do zmiany – program wskazuje szablon identyfikatorem), typ programu, dla którego szablon jest domyślny, aktywny, programy, które go wybrały; lista **reguł walidacji** (szukaj po nazwie i tabeli; przy regule – poziom i użyte tabele) – edytor reguły: nazwa, poziom, aktywna, opis, **zapytanie SQL** z listą tabel i kolumn danych uruchomienia obok, opis wyniku (kolumny w { }); **Testuj na programie** – reguła (także niezapisana) na ostatnim uruchomieniu wybranego programu i poprzednim, tabela kolumn zwróconych przez SQL z opisem wyniku, błąd SQL Server z linią (`docs/pipeline-fazy.md`, rozdz. 4.1) | nowy / zmień / kopiuj / usuń szablon (akcje wiersza), „Utwórz szablony startowe”, + etap walidacji, + zatwierdzenie, + klocki systemowe, przesuń / usuń etap, zapisz szablon; reguła: nowa, zmień, kopiuj, usuń, anuluj (odrzuć zmiany), zapisz regułę, testuj |
| **Przebieg** | kroki i etapy (F06), panel wybranego etapu, znacznik stanu, problemy, rewizje, dziennik – wdrożony jako zakładka Przebieg programu: przebieg programu (wybrany / domyślny), etapy uruchomienia ze statusem, wyniki etapu, macierz kontroli, porównanie dwóch uruchomień, dziennik przebiegu, baner zamrożonego okresu | akcje etapów, „Otwórz zamknięcie”, „Zmiany ACWP” |
| **Słowniki** (ekran webowy: lista słowników z liczbą wierszy, ostatnią zmianą i znacznikiem niezapisanych zmian, tabela jak arkusz – `docs/slowniki.md`, rozdz. 1; „Formuły narzutów” – `/dictionaries/formulas`, „Struktura P1S” – `/dictionaries/p1s`) | słowniki globalne i projektu: tabela z filtrowaniem, historia zmian (F03); struktura P1S z `PZLPROD` (tylko odczyt) | dodaj / edytuj / zamknij ważność wiersza; „Odśwież” (ponowny odczyt z bazy); pobierz / wczytaj Excel; „Dodaj z HR” (Osoby); „Formuły narzutów” (narzuty CAS – macierz grupy × kategorie, edytor formuły z klocków, `docs/slowniki.md`, rozdz. 6.1); „Struktura P1S (PZLPROD)” |
| **Administracja** (ekran webowy) | zakładki Definicje źródeł, Parsery, Lokalizacje RABIT – lista z akcjami wiersza (Zmień, Historia, Usuń); dodanie, zmiana, historia wersji i usunięcie w osobnych oknach; pola parsera: kolumna w pliku, przykład z pliku, slot, pole w bazie, typ, długość i „zera do” (tekst), wymagane (tylko z kolumną); role i grupy AD – później (F08) | dodaj / zmień / usuń (z potwierdzeniem; parsera wskazanego przez definicję ani parsera ACTUALS nie można usunąć – tylko wyłączyć), „Kolumny z pliku…”, „Dodaj pole”, „Usuń” pole |
| **Diagnostyka** (ekran webowy) | test stosu (runtime, pakiety, ścieżka, konto), połączenie z `PZLPROD`, wersja serwera i schematu, migracje bazy ze stanem (`docs/architektura.md`, rozdz. 8) | Migracja (jedna naraz), Sprawdź PZLPROD, Odśwież |
| **Nowy interfejs** (bez pozycji w menu – adres `#/preview`) | ekran webowy (React w WebView2) demonstrujący fundament nowego interfejsu: kontekst aplikacji i wersja WebView2, przejścia do innych modułów, katalog komponentów, lista z wyszukiwaniem / filtrami / sortowaniem / stronami / szczegółami, operacja w tle z postępem i anulowaniem, obsługa błędów (`docs/architektura.md`, rozdz. 5.4) | przejdź do ekranu, uruchom / anuluj operację |

Nagłówek aplikacji – `docs/architektura.md`, rozdz. 3.

---

## 3. Funkcje

### F01. Projekt i kreator projektu

**Projekt** to projekt PZL-EV, dla którego liczone są wskaźniki EV. Nie jest tym samym co projekt CES ani
`PROJORG` (projekt P1S).
W interfejsie aplikacji (menu, ekrany, komunikaty) projekt PZL-EV nazywa się **Program** („Programy”, „Nowy program”,
„Słowniki programu”, „Parametry programu”); w kodzie, bazie i tej dokumentacji pozostaje nazwa „projekt” (`Project`).
Nazwy arkuszy Excela słowników („Parametry projektu”, „Cost Category projektu”) i folder sieciowy `Projekty` – bez zmian.

| Atrybut | Znaczenie |
|---|---|
| Kod | unikalny; używany w nazwach folderów, plików i przebiegów |
| Nazwa | opis |
| Typ | SAC, CAS albo wewnętrzny – wyznacza zestaw słowników i szablon przebiegu domyślny (`docs/slowniki.md`, rozdz. 4) |
| Zakres | nakładka **Performance Objectives** – struktura kontraktu CES (`docs/performance-objectives.md`) |

Kroki kreatora:

1. **Podstawowe** – kod, nazwa, typ. Waluta kosztów – zestaw walutowy
   ACTUALS (Object / Report currency z odpowiednią kolumną kwoty; waluta transakcji – nie), zapisywany w „Parametrach projektu”
   (`docs/slowniki.md`, rozdz. 3); zmiana później – zakładka Konfiguracja. Waluta projektu (nagłówek ekranu projektu) –
   z kolumny waluty zestawu w danych ACTUALS.
2. **Performance Objectives** – budowa nakładki kontraktu CES (`docs/performance-objectives.md`): wczytanie
   z Excela albo ręcznie, z możliwością grupowania elementów we własnych węzłach (edytor kreatora: węzeł wirtualny, element
   CES, grupowanie, ↑ ↓ ⤒ ⤓, poziom wyżej, „Przenieś do…”, usuwanie – elementy poziom wyżej, zwijanie, zaznaczenie wielu
   z Ctrl / Shift, menu PPM, przeciąganie; Nazwa, Element CES i P1S – edycja w tabeli). Nakładka wyznacza zakres
   projektu; stronę P1S tworzą `Legacy WBS` elementów nakładki i poddrzewa `LOG.WBS` pod nimi (`PZLPROD`).
3. **Słowniki projektu** – wczytanie słowników projektu z Excela (szablon do pobrania z elementami zakresu);
   zawartość i walidacja – `docs/slowniki.md`, rozdz. 3 i 5; słownik z błędem ERROR nie zostaje zapisany.
   Lista słowników globalnych z bieżącym stanem.
4. **Foldery** – podgląd struktury `Projekty\<Projekt>\` (`docs/architektura.md`, rozdz. 7); kontrole:
   dostępność korzenia, prawo zapisu, brak folderu o tym kodzie; informacja o zgłoszeniu do IT dostępu CAM
   do folderu `Zwrocone`.
5. **Podsumowanie (baza analityczna)**:
   - drzewo nakładki Performance Objectives połączone z WP, CAM, BAC i datami,
   - braki: element nakładki bez WP, WP bez budżetu,
   - sumy kontrolne: budżet, godziny, koszty materiałów; zestawienie według CAM; eksport do xlsx,
   - kwoty w walucie projektu: kod z kolumny waluty wybranego zestawu walutowego w ostatnim imporcie ACTUALS dla
     Project definition / WBS element nakładki; budżet z kolumną „Waluta” w innej walucie – przeliczony kursem bieżącym
     („Kursy walut”), brak kursu – kwota pusta i ostrzeżenie; brak danych ACTUALS – waluta nieznana, kwoty bez przeliczenia.

   **Utwórz projekt** – rejestracja w bazie, utworzenie folderów, kontrola struktury.

Na stronie projektu bazę analityczną zastępuje zakładka Struktura (te same sumy i braki, aktualne po każdej zmianie).

### F02. Gotowość projektu (usunięta)

Aplikacja nie sprawdza gotowości projektu „na boku” i nie blokuje uruchomienia przebiegu. Czego wymaga przebieg programu
(np. wypełniony słownik „WP i CAM”, budżet, MPK ze stawką), sprawdzają reguły walidacji w etapach przebiegu – szablon dobiera się
do programu, więc program, dla którego np. brak WP i CAM nie jest problemem, ma przebieg bez tej reguły (`docs/pipeline-fazy.md`,
rozdz. 4.1).

### F03. Słowniki

- Ekran Słowniki: słowniki globalne i słowniki projektu, edycja w tabeli / formularzu, historia zmian każdego
  wiersza.
- Zapis, historia, walidacja, wymiana przez Excel i równoczesna edycja – `docs/slowniki.md`, rozdz. 1 i 5.
- Słownik Osoby: „Dodaj z HR” – okno szukania pracowników `PZLHRPROD` (USRID, PERNR, imię i nazwisko, e-mail, dział);
  wybrane osoby trafiają do podglądu, który pokazuje tylko osoby nowe.
- „Struktura P1S (PZLPROD)” – drzewo P1S z `LOG.WBS` tylko do odczytu: `Z_KAT_ZBIORCZA` → `Z_KATEGORIA` → `Z_OPIS`
  → `PROJORG` → elementy (`docs/zrodla-danych.md`, rozdz. 5.3).
- Przebiegi z wcześniejszym znacznikiem stanu pokazują zmianę (`docs/pipeline-fazy.md`, rozdz. 5).

### F05. Import

- **Importuj** – import ze wszystkich aktywnych lokalizacji RABIT (WebDAV) i z folderu `Do_importu`
  (`docs/pipeline-fazy.md`, G1): logowanie do SharePoint (brama F5, jak Office), lista plików pasujących do
  definicji z datami („zostanie zaimportowany”), import ze zmianą statusu każdego pliku. Pełny import – jedna osoba
  naraz, druga widzi, kto importuje i od kiedy; importy źródeł projektów działają równolegle z nim
  (`docs/pipeline-fazy.md`, rozdz. 1.4).
- **Importuj źródła projektu** (ekran projektu, Struktura) – import plików definicji ze słownika projektu „Źródła
  danych” (np. `ACTUALS_PROGRAM1` – pliki `ACTUALS_PROGRAM1_*`, parser `ACTUALS`); pozostałe pliki są pomijane. Plik
  zapisuje się raz, wspólnie dla wszystkich projektów; po imporcie – ponowny odczyt kosztów i produkcji.
- **Sprawdź źródła** – to samo bez importu.
- **Pobierz** przy pliku po „Sprawdź źródła” (ekran Import, `Import.RunFile`, `ImportService.RunFile`) – wymuszony import
  tylko tego pliku, także zakwalifikowanego jako „bez zmian” (np. wartości w pliku były złe albo import był błędny): plik jest
  pobierany i czytany od nowa; ta sama blokada, wpis w historii i dziennik co pełny import (problemy wcześniejszych importów
  zostają). Treść identyczna z zapisaną wersją – „duplikat” (wersja pliku jest jedna na treść, `UQ_META_SourceFile_Sha256`).
- Import zapisuje dane w bazie; plików z SharePoint nie kopiuje do `Do_importu` (folder na pliki pobrane ręcznie).
- Wynik importu: decyzja dla każdego pliku, liczba wierszy, problemy.
- Historia importów: kto, kiedy, co – widoczna dla wszystkich.
- **Ekran webowy** (React, `docs/architektura.md`, rozdz. 5.4; `ImportApi`, logika `ImportService`). Pliki, których nazwa nie pasuje do maski żadnej definicji źródła (nierozpoznane), ekran pomija wszędzie – w sprawdzeniu,
  postępie, wyniku, historii i szczegółach importu, razem z ich problemami (w bazie zapisane jak dotąd; Pulpit też ich nie pokazuje). Lokalizacje źródeł – w Administracji (na ekranie importu tylko komunikat o lokalizacji niedostępnej).
  Zakładka **Import**: nagłówek „Ostatni import: kiedy (dziś / wczoraj / data), status, numer, kto, czas trwania, Szczegóły”;
  „Importuj” / „Anuluj import”, „Sprawdź źródła”; komunikat, gdy importuje inna osoba (kto i od kiedy). Treść:
  import w toku – „n / m plików” z paskiem postępu i każdy plik do pobrania z krokiem 1–4 (pobieranie, sprawdzenie, zapis do bazy,
  decyzja) i opisem bieżącego kroku; był dziś import – liczby „pobrane / nie pobrane – błąd / nie pobrane – bez zmian”, problemy
  spoza plików (np. lokalizacja niedostępna) i pliki w grupach „Nie pobrano – błąd”, „Pobrano”, „Nie pobrano – bez zmian” (zwinięta)
  z powodem przy każdym pliku; po „Sprawdź źródła” (później niż ostatni import) – „Zostaną pobrane” i „Nie zostaną pobrane – bez zmian”
  z przyciskiem „Pobierz” po prawej przy każdym pliku (wymuszony import tylko tego pliku) („Wynik ostatniego importu” – powrót); dziś bez importu – „Dziś nie było importu” z datą ostatniego i „Importuj”.
  Import trwa przy przejściu do innej zakładki albo modułu – powrót pokazuje jego stan.
  Zakładka **Historia importów**: do 500 importów, wyszukiwanie (numer, użytkownik, komputer, wersja), filtr statusu
  (Zakończony, Z błędami, Przerwany, W toku), sortowanie, po 25 na stronę; klik → **szczegóły importu** (osobny widok):
  kafelki liczników decyzji (klik filtruje pliki), kto, kiedy, czas trwania, komputer, wersja aplikacji, otwarte problemy
  importu, pliki z decyzją i opisem (błędy najpierw), „Starszy” / „Nowszy”.

### F06. Przebieg

- **Nowy przebieg** w zakładce **Przebieg** programu (jedyne miejsce uruchomienia; pierwszy etap – Weryfikacja programu: źródła danych
  i zestaw walutowy ACTUALS, brak – przebieg odrzucony, a asystent proponuje okno „Uzupełnij parametry…” zapisujące je do słowników
  programu i sprawdzające etap ponownie; dalsze wymagania sprawdzają reguły etapów przebiegu) – przebieg liczy się w tle aplikacji
  (analityk pracuje dalej; aplikacja musi być otwarta do końca przebiegu) według definicji przebiegu programu (workflow:
  etapy weryfikacja programu, import źródeł (tylko kompletny zestaw plików – błąd jednego pliku wycofuje
  wszystkie pliki importu i odrzuca przebieg), przypięcie danych ACTUALS, etapy kontroli, zatwierdzenie – `docs/pipeline-fazy.md`, rozdz. 4.1);
  etapy wykonują się kolejno do najbliższej bramki. Przebieg = projekt + tydzień; kolejne uruchomienie w tym samym tygodniu to
  nowe przypięcie tego przebiegu. Jeden przebieg projektu naraz (blokada `run-<Projekt>`, także między komputerami). W trakcie –
  pasek postępu z etapem (np. „Etap 3/5: Walidacja ACTUALS”), regułą etapu kontroli („reguła 7/13: …”) i czasem od uruchomienia.
- Po zatrzymaniu na bramce albo zakończeniu: powiadomienie systemowe Windows z liczbą błędów i ostrzeżeń; stan na liście
  projektów i w zakładce **Przebieg** programu: wybór uruchomienia, etapy (poziomy pasek kafelków) ze statusem (Oczekuje, Do wykonania,
  W toku, Zakończony, Wymaga akcji, Błąd, Nieaktualny) z komentarzem potwierdzenia (kto, kiedy, co), opis etapu, bramka; wyniki
  wybranego etapu po regułach (poziom, liczba problemów); wybrana reguła – co sprawdza (dane i zakres uruchomienia w podpowiedzi), wynik
  zapytania: kolumny zapytania (kwoty do prawej), potem Problem, wskazówka pod tabelą; linie ACTUALS zaznaczonego wiersza (zakres z kolumn wiersza),
  „Wynik do Excela”, „Pokaż zmiany”, „Popraw w aplikacji” – słownik programu albo globalny z filtrem na wiersz (`docs/pipeline-fazy.md`, rozdz. 4.1). Akcje (tylko ostatnie uruchomienie): **Dalsze etapy** – do najbliższej bramki;
  **Potwierdź i dalej** – etap „Wymaga akcji” (WARNING przy bramce „Potwierdzenie” albo zatwierdzenie) z wymaganym komentarzem
  (etap, dziennik), potem dalsze etapy; **Zaakceptuj błędy i dalej** – etap „Błąd” (ERROR, np. znany błąd albo błędna reguła)
  z wymaganym komentarzem: etap zakończony, błędy zostają w wynikach, uruchomienie kończy się stanem „zakończony z błędami”;
  **Zatwierdź dane ACTUALS i dalej** – etap „Zatwierdzenie ACTUALS” (klocek systemowy szablonu) z wymaganym komentarzem: od tej chwili
  struktura programu pokazuje dane ACTUALS tego uruchomienia (stan z przypięcia), a nowy import – dopiero po kolejnym zatwierdzeniu
  (szablon bez tego klocka – zatwierdza zakończony pierwszy etap walidacji, także „Zaakceptuj błędy i dalej”);
  **Zatwierdź zamknięcie okresu** – etap „Zamknięcie okresu” (klocek systemowy, tylko tydzień zamykający) z wymaganym komentarzem:
  uruchomienie zamrożone – akcje etapów, decyzje ETC i nowe uruchomienie w tym tygodniu odrzucone, baner „Okres … zamknięty”;
  **Kontynuuj bez tych elementów** – etap „Łączenie źródeł” z kosztem bez przypisania w środku okresu (wymagany komentarz);
  **Otwórz zamknięcie** – zamrożone uruchomienie, wymagany komentarz: blokada zdjęta, etap znów czeka na zatwierdzenie;
  **Wykonaj ponownie** – etap po poprawie danych lub słowników (wcześniejsze etapy zakończone; późniejsze – Nieaktualne).
  Akcje może wykonać każdy użytkownik – także uruchomienie rozpoczęte przez inną osobę (scenariusz 5; kto wykonał – w etapie i dzienniku).
- Zakładka **Dziennik przebiegu** w zakładce Przebieg programu: zdarzenia przebiegu wybranego uruchomienia – wszystkie uruchomienia
  tygodnia (wpisy obszaru „Przebiegi” z kodem przebiegu: start, etapy z wynikiem, potwierdzenia z komentarzem, ponowne wykonanie,
  zamknięcie i otwarcie okresu) – czas, użytkownik, zdarzenie, od najnowszego.
- Porównania w zakładce **Przebieg** programu: **Reguły – macierz** – reguła (i kontrola etapu: import, przypięcie stanu) ×
  ostatnie 8 zakończonych uruchomień (kolor i liczba wyników ERROR / WARNING / INFO, „OK” – reguła bez wierszy, „–” bez wyników),
  klik w komórkę – wyniki w uruchomieniu z „Pokaż zmiany”; **Porównanie uruchomień** – „było” i „jest” (domyślnie dwa ostatnie
  zakończone; zamiana), wiersze wyników tej samej reguły dopasowane po wartościach kolumn tekstowych: nowy, zmieniony (poziom,
  liczba wierszy, kolumny liczbowe), rozwiązany, bez zmian („Tylko zmiany”), różnice kolumn liczbowych (było → jest), „Pokaż
  zmiany”; „Tylko zamknięcia okresów” – do wyboru same zamknięcia okresów (★ – ostatnie zakończone uruchomienie tygodnia
  zamykającego, `docs/pipeline-fazy.md`, Z), domyślnie dwa ostatnie; przycisk **Zmiany ACWP**.
- Przebieg programu: szablon wybrany w kreatorze albo w Konfiguracji („Parametry programu” → Przebieg), bez wyboru – szablon
  domyślny dla typu, bez szablonów – definicja wbudowana; nazwa i źródło wyboru nad etapami. Uruchomienie zapisuje definicję
  przebiegu, z którą liczyło (migracja 050). Przebieg zamykający okres i w środku okresu – ta sama definicja (oznaczenie
  w dzienniku i na liście uruchomień).
- Ekran **Przebiegi** (wdrożony): szablony przebiegów i edytor reguł walidacji w SQL – tabela ekranów (rozdz. 2),
  `docs/pipeline-fazy.md`, rozdz. 4.1.
- Ekran **Zmiany ACWP** (ekran webowy programu, trasa `/projects/<kod>/acwp`, mostek `Acwp.*` – `Runs/Services/AcwpChangesApi`;
  wejście: zakładka Przebieg – przycisk „Zmiany ACWP” przy wybranym uruchomieniu; struktura programu – dwuklik albo menu PPM
  w komórce ACWP, ACWP Hours, ACWP Materials, ACWP Materials Overhead albo ACWP Other wiersza: rodzaj kosztu kolumny, elementy WBS wiersza z poddrzewem –
  `Projects.AcwpScope`, „Cały program” zdejmuje zakres; zakładka Przebieg – „Pokaż zmiany” przy
  wyniku reguły: element WBS, rodzaj kosztu albo cost element z kolumn wyniku). Układ **od ogółu do szczegółu**:
  - **porównanie** (pasek u góry, zostaje przy przewijaniu): **dwa uruchomienia** – stan narastająco „było” i „jest” (domyślnie
    ostatnie uruchomienie wcześniejszego okresu i najnowsze; z uruchomienia innego niż najnowsze – to uruchomienie i poprzednie
    uruchomienie wcześniejszego tygodnia; zamiana) albo **okres do okresu** – koszt zaksięgowany w dwóch okresach jednego
    uruchomienia; rodzaj kosztu (wszystkie / Hours / Materials / Materials Overhead / Other), „Tylko zmiany”, zakres;
  - **1. Podsumowanie**: opis stron „było” i „jest”; karta **ACWP razem** i karty rodzajów – „jest”, „było”, zmiana kwotowo i %,
    udział rodzaju w zmianie (kolor zmiany bez oceny: wzrost – ostrzegawczy, spadek – niebieski); klik w kartę rodzaju – poziom 2
    tego rodzaju; **sygnały** – skoki przyrostu (przyrost > 3 × średni przyrost z 6 poprzednich okresów, jak reguła startowa
    „Skok przyrostu kosztu”) albo „brak skoków”; **trend** (zwijany): w każdym z 12 okresów do ostatniego okresu danych uruchomienia
    „jest” słupek **przyrostu miesięcznego** każdego rodzaju (lewa oś; skok – obramowanie w kolorze ostrzeżenia) i linia **kosztu
    narastająco** na koniec okresu (łącznie z kosztem sprzed pierwszego okresu wykresu; prawa oś); kwoty okresu pod wykresem;
  - **2. Skąd zmiana**: jeden poziom naraz – rodzaj → cost element (z opisem z Cost Category) → element WBS → okres (w wariancie okres
    do okresu ostatni poziom – element WBS), ścieżka nad tabelą; kolumny było / jest / zmiana / udział w zmianie (pasek), od największej
    zmiany, suma poziomu; 50 pozycji i wiersz „pozostałe: N pozycji” z sumą („Pokaż wszystkie”); klik w pozycję – poziom niżej;
  - **3. Linie źródłowe** (osobne okno; przycisk przy pozycji, „Linie źródłowe tej pozycji”, także dla „pozostałych”): sumy i liczba
    linii „było” i „jest”, zmiana i liczba komórek; stany linii z liczbami (Zmiany, Nowe, Usunięte, Zmienione, Bez zmian), wyszukiwanie
    (WBS, cost element, CO object, partner, materiał, zamówienie, faktura, zlecenie, plik); kolumny podstawowe, „Szczegóły SAP” – ilości,
    waluta i Value TranCurr, partner, materiał, zamówienie, faktura, zlecenie, plik i wiersz;
  - **Do Excela** – arkusze: wszystkie liście drzewa zmian bez limitu (rodzaj, cost element, element WBS, okres, było, jest,
    zmiana – do filtrów i tabel przestawnych), rodzaje ze zmianą %, przyrosty ze skokami, opis porównania; „Skąd są dane
    i ograniczenia” – opis porównania na dole ekranu;
  - linie źródłowe pozycji na dowolnym poziomie – wszystkie komórki (element WBS × cost element × okres) pozycji,
    także ukryte w „pozostałe” i bez zmiany: wiersze ACTUALS obu stron (najnowsze wersje plików zaimportowane do zakończenia
    uruchomienia – stan, który widział przebieg; do 100 000 największych wg kwoty na stronę), liczba i suma wszystkich; linia
    „było” i „jest” w **jednym wierszu** – ta sama linia, gdy równe są pola: WBS Element, Cost Element, CO object name,
    Transaction Currency, Value TranCurr, Partner object, Original material, Purchase order number, Created on (bez wielkości
    liter i spacji na brzegach; powtórzenia łączone po kolei wg pliku i wiersza); stan: **nowa** (tylko „jest”), **usunięta**
    (tylko „było”), **zmieniona** (inna kwota pola kwoty uruchomienia albo ilość), **bez zmian** – ukryte przy „Tylko zmiany”;
    od największej zmiany, w tabeli 2000 linii (wybranego stanu), liczby wszystkich stanów; pola linii „jest”, usuniętej – „było”;
  - koszty jak w przebiegu (CAS – po narzutach CAS), bez rozliczenia wychodzącego; dane przypięte nie uwzględniają słownika
    „Wykluczenia” – ACWP struktury może się różnić o pozycje wykluczone i o importy po uruchomieniu. Porównania linii po
    linii nie ma – zrzut ACTUALS nie ma stałego klucza linii (O50); porównanie na sumach komórki.
- Ekran przebiegu (docelowo): kroki (Przygotowanie przebiegu, Walidacja, Uzgodnienie, Przegląd finansów, Zaawansowanie,
  Obliczenie i przegląd, Publikacja, Zamrożenie) z etapami P0–P9 i Z (`docs/pipeline-fazy.md`, rozdz. 4);
  panel wybranego etapu z jego akcją; znacznik stanu i zmiany po przypięciu; problemy; rewizje EV; dziennik.
- Przebieg zamykający okres jest wyraźnie oznaczony.

### F07. Pulpit i dziennik

- **Karty faz globalnych** – Import RABIT, Źródła danych, Słowniki globalne; klik w kartę przechodzi do sekcji
  (Import RABIT / Administracja / Słowniki). Jedyna akcja Pulpitu to „Odśwież”; lista projektów jest w module Projekty.
- **„Wymaga uwagi”** – otwarte problemy (`docs/pipeline-fazy.md`, rozdz. 1.3) i etapy wymagające akcji, m.in.:
  brak przebiegu w bieżącym tygodniu, etapy z błędem, pliki czekające na potwierdzenie, zmiany po przypięciu; bez
  plików nierozpoznanych (nazwa spoza maski definicji źródeł – `FileDecisions.UnrecognizedCheck`). Przy problemie – „Rozwiązane”
  (ręczne zamknięcie z wpisem w dzienniku); problem znika też sam, gdy przyczyna zniknie. Problemy importu – tylko
  z ostatniego importu (także trwającego); każdy import ocenia pliki od nowa, więc problemy wcześniejszych importów
  nie są pokazywane.
- **„Ostatnie zdarzenia”** – przekrój dzienników wszystkich przebiegów: do 60 najnowszych wpisów.
- **Ekran webowy** (React, `docs/architektura.md`, rozdz. 5.4; `DashboardApi`): karta fazy ma stan
  jednym słowem i kolorem (najgorsza z etykiet: Wymaga działania / Do sprawdzenia / W porządku / W toku / Brak danych);
  „Wymaga uwagi” – liczby błędów i ostrzeżeń, filtry poziomu i źródła, wyszukiwanie, „Rozwiązane” po potwierdzeniu;
  „Ostatnie zdarzenia” – grupy dni (Dzisiaj, Wczoraj, …), pełna treść wpisu, filtr obszaru (6 najczęstszych), wyszukiwanie,
  po 20 na stronę; panele przewijają się osobno, w wąskim obszarze – jeden pod drugim; powrót na Pulpit odświeża dane.
  Zwijanie (strzałka przy tytule): „Fazy globalne” – do wiersza skrótów (nazwa i stan, klik otwiera moduł); „Wymaga uwagi”
  i „Ostatnie zdarzenia” – do wąskiego paska z tytułem i licznikami (drugi panel zajmuje miejsce; oba zwinięte albo wąski
  obszar – nagłówki w poziomie). Stan zwinięcia zapamiętany dla użytkownika (ustawienia widoku – `docs/architektura.md`, rozdz. 5.4).
- Dziennik przebiegu: czas, użytkownik, opis – od najnowszego.

### F11. Moduł CAM – estymacje dla Finansów

- Propozycje systemu w latach: WP produkcyjny – ETC z AHD (`TECH_DO_PON` ÷ produktywność IPT + DJK, suma elementów P1S
  poddrzewa WP) według planowanego roku poniesienia (`vAHDD.R`; rok miniony – rok bieżący, operacje bez roku – rozkład
  liniowy po dniach roboczych do prognozowanego końca); bez danych produkcji – BAC godzin − poniesione, rozłożone liniowo;
  materiały – części niedostarczone `vAPD` według roku planowanej dostawy (`docs/zrodla-danych.md`), bez nich – BAC
  materiałów − poniesione, rozłożone liniowo. Przeliczenie godzin technologicznych na rzeczywiste po latach wskaźnikami
  programu – później (gotowa tabela wskaźników).
- Harmonogram: daty rzeczywiste (Actual Start / Koniec) – wpisuje CAM, gdy struktura (wpis albo produkcja) ich nie ma albo są błędne;
  puste – bez zmiany; prognoza: ostatnio wpisana (Forecast Start / Koniec w „Harmonogram i budżet” – zapisuje ją zatwierdzenie ETC),
  bez niej najwcześniejsza i najpóźniejsza `DATA_PLAN` zleceń WP, a bez danych produkcji – baseline. Uzasadnienie – opcjonalne.
  Inne koszty (usługi, podróże, kooperacja) – wiersz lat „inne koszty”: propozycja – ETC OTHER z „Harmonogram i budżet” rozłożone
  liniowo, bez niego – brak (wpisuje CAM).
  Narzut materiałowy – wiersz lat „narzut materiałowy”: propozycja – ETC MATERIAL OVERHEAD z „Harmonogram i budżet” rozłożone
  liniowo, bez niego – brak (wpisuje CAM); kontekst – poniesiony narzut (ACWP Materials Overhead).
- Koszt godzin = godziny × stawka MPK roku („Stawki wydziałów”: Labor Rate × Overhead) przeliczona na walutę programu
  (USD – kurs z „Kursy walut”).
- Estymacja dzielona – CAM per rodzaj kosztu („WP i CAM”: CAM Hours, CAM Materials, CAM Materials Overhead, CAM Other; puste – CAM WP; `docs/slowniki.md`):
  WP ma osobną estymację w cyklu dla każdego CAM-a z jego rodzajami kosztu (godziny, materiały, narzut materiałowy, inne koszty); CAM główny (kolumna CAM)
  podaje też daty WP. Lista zadań i formularz CAM-a pokazują tylko jego część („Twoja część: …”), powiadomienie idzie do każdego
  CAM-a o jego części, Finanse zatwierdzają i zwracają każdą część osobno, a zatwierdzenie części zapisuje w „Harmonogram i budżet”
  tylko jej kolumny (ETC HOURS, ETC MATERIAL, ETC MATERIAL OVERHEAD, ETC OTHER; daty – część CAM-a głównego). EAC w formularzu części – z bieżącym ETC
  pozostałych rodzajów. Struktura programu – stan każdej części WP (część bez estymacji – brak).
- Cykl estymacji programu – z jego szablonu przebiegu: klocek „Zatwierdzenie ETC” w każdym przebiegu – tygodniowy (tydzień kalendarza
  RRRR-Tnn, termin – koniec tygodnia; nowa estymacja od ostatnio zatwierdzonej: wartości, daty, uzasadnienie), inaczej miesięczny.
  Lista zadań CAM-a łączy WP programów tygodniowych i miesięcznych (nagłówek – oba cykle).
- Zatwierdzenie ETC przez Finanse – etap przebiegu „Zatwierdzenie ETC” programu (`docs/pipeline-fazy.md`, rozdz. 4.1): powiadomienie
  CAM-ów z zaległościami (e-mail z Outlooka, raz w cyklu, „Wyślij ponownie”), zatwierdź (ETC, prognoza i daty rzeczywiste do
  „Harmonogram i budżet”), zwróć z uwagą, otwórz ponownie z komentarzem, popraw i zatwierdź (wartości lat poprawione przez Finanse
  z komentarzem – historia „było → jest”), nowa runda estymacji (wysłane i zatwierdzone wracają do CAM-ów); szczegóły estymacji z historią
  (kto i kiedy) w panelu etapu; moduł CAM decyzji nie ma (zakładka „Postęp estymacji” – monitoring).
- Zadania WP (Tasks ze struktury programu): formularz estymacji WP ma sekcję „Zadania WP – postęp” – CAM odhacza zadania jako
  zrealizowane albo wpisuje % częściowy i daty rzeczywiste, zaawansowanie WP z zadań liczy się z wag na bieżąco (podpowiedź godzin
  do wykonania w sekcji godzin); „Zapisz postęp zadań” niezależnie od statusu estymacji, tylko % i daty zadań tego WP
  (`docs/performance-objectives.md`, rozdz. 4.2b). Tylko podgląd – bez wpływu na EVM i przebieg.
- Kiedy CAM widzi zadanie: lista zadań pokazuje WP programu dopiero, gdy przebieg programu doszedł do etapu Uruchomienie ETC albo
  Zatwierdzenie ETC, w cyklu tego przebiegu (nie w cyklu z dzisiejszej daty), aż do zamknięcia cyklu (przebieg zakończony albo zamrożony);
  nagłówek listy – cykle i programy, a bez nich „Żaden program nie czeka teraz na Twoje estymacje”. „Postęp estymacji” – te same programy.
  Wyniki EV – wszystkie WP CAM-a.
- Struktura programu: kolumna „Estymacja CAM” (stan części każdego CAM-a WP) i kolor wiersza WP w bieżącym cyklu – czerwony:
  któryś CAM nie wysłał swojej części (brak, szkic, zwrócona), zielony: komplet (wszystkie części wysłane albo zatwierdzone); kolory
  znikają, gdy w przebiegu cyklu finansista zatwierdzi „Zamknięcie okresu” albo przebieg dojdzie do końca – najnowsze uruchomienie
  cyklu zamrożone albo zakończone; „Otwórz zamknięcie” albo nowe uruchomienie w cyklu – kolory wracają (`docs/performance-objectives.md`, rozdz. 4.2).
  Przy opisie – ikona i licznik [wprowadzone/wszystkie], np. [1/3]: ilu CAM-ów WP zapisało estymację w cyklu; dwuklik w komórce –
  „kto co wprowadził”: wartości lat każdego CAM-a, kto i kiedy wysłał i ocenił, pełna historia zmian (tylko podgląd).
- Statusy: Do uzupełnienia → Szkic → Wysłana → Zatwierdzona / Zwrócona (z uwagą) → Szkic; zatwierdzona – ponowne otwarcie
  przez finansistę z komentarzem (min. 10 znaków): wraca do CAM-a jako Zwrócona z komentarzem jako uwagą, „Harmonogram
  i budżet” zostaje z wartościami ostatniego zatwierdzenia do ponownego zatwierdzenia; jedna estymacja WP na cykl,
  zapis z kontrolą równoczesnej zmiany, historia zdarzeń, wpis w dzienniku (obszar „CAM”).
- Zatwierdzenie zapisuje sumę lat jako ETC HOURS / ETC MATERIAL / ETC MATERIAL OVERHEAD / ETC OTHER (rodzaje kosztu części) oraz Forecast Start / Koniec w „Harmonogram i budżet”
  (`docs/slowniki.md`) – struktura programu i wyniki EV liczą z nich ETC; estymacja zmieniona od wczytania listy (np. zwrócona
  i wysłana ponownie) – odmowa przed zapisem słownika, do odświeżenia listy.
- Odczyt danych: WP CAM-a – struktura każdego programu (produkcja PZLPROD i koszty ACTUALS czytane równolegle, najwyżej 3 programy
  naraz; czas programu w logu aplikacji); lista wymaganych WP (etap przebiegu, postęp) – bez kosztów ACTUALS. Powrót z formularza
  odświeża tylko estymacje (WP bez ponownego odczytu – „Odśwież”), postęp estymacji – raz na cykl i „Odśwież”; panel etapu przebiegu
  – odczyt przy pierwszym wyborze etapu, po decyzji zmienia się tylko jej wiersz („Odśwież” – ponowny odczyt).
- Formularz: przesunięcie prognozowanego końca na późniejszy rok dodaje wiersze lat (bez propozycji, 0); wartość, której nie da
  się odczytać jako liczby, blokuje zapis szkicu i wysyłkę.
- Wyniki EV: EAC = ACWP + ETC, IEAC = ACWP + (BAC − BCWP) ÷ CPI, TCPI = (BAC − BCWP) ÷ (EAC − ACWP), różnica TCPI − CPI > 0,10
  – EAC mało wiarygodny; WP bez danych produkcji nie mają BCWP (O35).

### F08. Administracja

- Definicje źródeł (`docs/zrodla-danych.md`, rozdz. 2) – z historią: dodanie, zmiana, dezaktywacja, usunięcie.
- Parsery (`docs/zrodla-danych.md`, rozdz. 2) – układ kolumn pliku, typy i pola wymagane; definicja źródła wskazuje
  parser. Z historią: dodanie, zmiana, dezaktywacja, usunięcie (historia i dane zapisanych plików zostają; odmowa, gdy
  parser wskazuje definicja źródła, oraz dla parsera ACTUALS – korzystają z niego raporty i procedury w bazie).
- Lokalizacje RABIT (`docs/zrodla-danych.md`, rozdz. 3): dodanie, zmiana, dezaktywacja, usunięcie (import przestaje
  czytać folder; historia zostaje).
- Role i przypisane grupy AD (`docs/uprawnienia.md`, rozdz. 3).

---

## 4. Pliki generowane

| Plik | Folder | Etap |
|---|---|---|
| `<Projekt>_AC_przeglad_T<NN>.xlsx`, `<Projekt>_ETC_wstepne_T<NN>.xlsx`, `<Projekt>_WBS_bez_mapowania_T<NN>.xlsx` | `Finanse\<RRRR-MM>\` | P4 |
| `<Projekt>_<RRRR-MM>_CAM_<CAM>.xlsx` | `CAM\<RRRR-MM>\Wyslane\` | P6 (przebieg zamykający) |
| `<Projekt>_EV_T<NN>_R<n>.xlsx` | `EV\<RRRR-MM>\` | P9 |
| `<Projekt>_<RRRR-MM>_Cobra_import.csv` | `EV\<RRRR-MM>\` | P9 (SAC) |

`T<NN>` – numer tygodnia z kalendarza okresów; `R<n>` – numer rewizji. Nazwy plików są propozycją do
potwierdzenia.

---

## 5. Scenariusze

1. **Nowy projekt M28** – kreator bez słowników → uzupełnienie słowników z Excela (braki pokaże walidacja w przebiegu).
2. **Przebieg tygodniowy F16** – zapis nakładających się okresów w słowniku odrzucony → poprawa; w łączeniu
   wykryte elementy P1S bez WP → przypisanie → ponowne przypięcie; potwierdzenie plików
   dla finansów; zaawansowanie z produkcji, uzupełnienia, EV wstępne, publikacja.
3. **Odrzucenie plików dla finansów** – komentarz → powrót do łączenia źródeł.
4. **Zmiana stawek** – edycja słownika → baner w przebiegach → ponowne przypięcie.
5. **Kontynuacja przebiegu S70i** rozpoczętego przez inną osobę.
6. **Przebieg zamykający S70i (SAC)** – tydzień oznaczony w kalendarzu jako zamknięcie: zaawansowanie
   z produkcji, pliki CAM z podpowiedzią, odrzucenie pliku (zmiana poza polami), ponowny import, 100% wartości
   od CAM, EV, plik dla Cobra, zamrożenie okresu.

---

## 6. Zakres wersji

| Wersja | Zakres |
|---|---|
| **v1** | rola Analityk; import źródeł i definicje źródeł; słowniki w aplikacji (Excel jako format wymiany); kreator projektu; przebieg tygodniowy i zamykający dla projektów SAC, CAS i wewnętrznych; zaawansowanie z produkcji; CAM przez pliki Excel; silnik EVM; pliki wynikowe i plik dla Cobra; widoki dla BI |
| **v2** | CAM w aplikacji (zaawansowanie, ETC, komentarz, przekazanie; zakres – cały projekt); rola PM |
| **później** | zawężenie zakresu CAM do jego węzłów; raporty Power BI (budowane osobno na widokach bazy) |

---

## 7. Otwarte kwestie

| # | Kwestia |
|---|---|
| O3 | Plik CAM: jeden na CAM (rekomendacja) czy jeden na projekt? |
| O16 | Zawartość plików dla finansów (P4) – lista i układ |
| O17 | Układ pliku CAM – które pola uzupełnia CAM (zaawansowanie %, ETC, komentarz) |
| O26 | Panel „Koszty wg kategorii P1S” na stronie projektu – w v1 czy później? |
